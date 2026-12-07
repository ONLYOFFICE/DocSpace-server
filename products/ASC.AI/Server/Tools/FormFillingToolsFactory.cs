// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.AI.Tools;

/// <summary>
/// The tools the chat fills PDF forms with: read the fields, fill or submit them, read the roles and assign people to
/// them. Each tool acts as the user of the chat, through the same services as the API.
/// </summary>
[Scope(typeof(IAiToolFactory))]
public class FormFillingToolsFactory(
    DocumentBuilderFormFiller formFiller,
    FileBuilderOperationsManager builderOperationsManager,
    FileOperationDtoHelper fileOperationDtoHelper,
    FileStorageService fileStorageService,
    FileSharing fileSharing,
    IDaoFactory daoFactory,
    UserManager userManager,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    BaseCommonLinkUtility baseCommonLinkUtility) : IAiToolFactory
{
    private const string GetFieldsName = "get_form_fields";
    private const string FillName = "fill_form";
    private const string GetRolesName = "get_form_roles";
    private const string AssignRolesName = "assign_form_roles";

    // the fill runs in the background; the tool waits for it so the model reads the outcome in the same turn
    private static readonly TimeSpan _fillWait = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _fillPoll = TimeSpan.FromSeconds(2);

    private const int MaxRoomMembers = 100;

    private static readonly HashSet<string> _toolNames = new(StringComparer.Ordinal)
    {
        GetFieldsName,
        FillName,
        GetRolesName,
        AssignRolesName
    };

    public bool Owns(string toolName)
    {
        return _toolNames.Contains(toolName);
    }

    public Task<ToolBundle> BuildAsync(ResolvedToolContext context)
    {
        if (context.FormSubAgent)
        {
            return Task.FromResult(ToolBundle.Empty);
        }

        var attachedId = context.Form is File<int> { IsPdf: true } form ? form.Id : 0;

        var prompt = attachedId > 0
            ? $"""
               <form_filling>
               The user attached the PDF form "{context.Form!.Title}" (file id {attachedId}). The form tools use it when
               you leave `fileId` out. Call {GetFieldsName} before {FillName} or {AssignRolesName}: it gives the keys,
               kinds, options and roles of the fields.
               </form_filling>
               """
            : $"""
               <form_filling>
               To fill a PDF form or assign its roles, call {GetFieldsName} first: it gives the keys, kinds, options
               and roles of the fields. The form tools need the file id of the form; ask the user to attach the form
               if you do not know it.
               </form_filling>
               """;

        return Task.FromResult(new ToolBundle(prompt,
        [
            new AiTool(GetFieldsName, MakeGetFieldsFunction(attachedId)),
            new AiTool(FillName, MakeFillFunction(attachedId)),
            new AiTool(GetRolesName, MakeGetRolesFunction(attachedId)),
            new AiTool(AssignRolesName, MakeAssignRolesFunction(attachedId))
        ]));
    }

    private AIFunction MakeGetFieldsFunction(int attachedId)
    {
        return AIFunctionFactory.Create(Function, new AIFunctionFactoryOptions
        {
            Name = GetFieldsName,
            Description = "Returns the fields of a PDF form: key, kind, whether it can be filled, its role, whether it is the " +
                          "user's, whether it is required, the hint, the options of a list or radio buttons, the date " +
                          "format, the length limit and the current value. Also the user's roles and canFill: whether " +
                          "fill_form would accept the form from the user now."
        });

        async Task<ToolResponse<FormFieldsDto>> Function(
            [Description("The file id of the form; leave it out for the attached form")] int? fileId,
            [Description("True lists only the fields the user has to fill")] bool? mine,
            CancellationToken cancellationToken)
        {
            return await RunAsync(() => formFiller.GetFieldsAsync(ResolveFileId(fileId, attachedId), mine ?? false, cancellationToken));
        }
    }

    private AIFunction MakeFillFunction(int attachedId)
    {
        return AIFunctionFactory.Create(Function, new AIFunctionFactoryOptions
        {
            Name = FillName,
            Description = "Fills the fields of a PDF form with values, keyed by the field keys from get_form_fields, and " +
                          "submits it when `submit` is true. Text as it should appear; a date as yyyy-MM-dd; a list item " +
                          "or a radio button by one of its options; a check box as true or false. Only the user's fields " +
                          "of a form with roles can be filled, and only on the user's turn. Ask the user before submitting."
        });

        async Task<ToolResponse<FormFillResult>> Function(
            [Description("Values keyed by the field key")] Dictionary<string, string> fields,
            [Description("True submits the form, as the Submit button of the editor; false only saves the values")] bool submit,
            [Description("The file id of the form; leave it out for the attached form")] int? fileId,
            CancellationToken cancellationToken)
        {
            return await RunAsync(() => FillAsync(ResolveFileId(fileId, attachedId), fields, submit, cancellationToken));
        }
    }

    private AIFunction MakeGetRolesFunction(int attachedId)
    {
        return AIFunctionFactory.Create(Function, new AIFunctionFactoryOptions
        {
            Name = GetRolesName,
            Description = "Returns the roles of a PDF form in a virtual data room in the order of their turns: who fills " +
                          "each, and whether it is submitted. An empty list means nobody is assigned yet. Also lists the " +
                          "members of the room the form is in, who can be assigned to the roles."
        });

        async Task<ToolResponse<FormRolesResult>> Function(
            [Description("The file id of the form; leave it out for the attached form")] int? fileId)
        {
            return await RunAsync(() => GetRolesAsync(ResolveFileId(fileId, attachedId)));
        }
    }

    private AIFunction MakeAssignRolesFunction(int attachedId)
    {
        return AIFunctionFactory.Create(Function, new AIFunctionFactoryOptions
        {
            Name = AssignRolesName,
            Description = "Assigns a member of the room to each role of a PDF form in a virtual data room and starts the " +
                          "filling. The order of the list is the order of the turns. Name every role the form defines " +
                          "(the role of its fields in get_form_fields). A person is given by the user id, the email or the " +
                          "name from the members get_form_roles lists. Ask the user before assigning."
        });

        async Task<ToolResponse<FormRolesResult>> Function(
            [Description("One entry per role, in the order of the turns")] List<FormRoleAssignment> roles,
            [Description("The file id of the form; leave it out for the attached form")] int? fileId)
        {
            return await RunAsync(() => AssignRolesAsync(ResolveFileId(fileId, attachedId), roles));
        }
    }

    private async Task<FormFillResult> FillAsync(int fileId, Dictionary<string, string> fields, bool submit, CancellationToken cancellationToken)
    {
        var taskId = await builderOperationsManager.PublishFormFilling(fileId, fields, submit, baseCommonLinkUtility.ServerRootPath);

        var deadline = DateTime.UtcNow + _fillWait;
        while (true)
        {
            var operation = (await builderOperationsManager.GetOperationResults(taskId)).FirstOrDefault();
            if (operation is { Finished: true })
            {
                if (!string.IsNullOrEmpty(operation.Error))
                {
                    throw new InvalidOperationException(operation.Error);
                }

                var dto = await fileOperationDtoHelper.GetAsync(operation);
                var files = dto.Files?
                    .OfType<FileDto<int>>()
                    .Select(f => new FormFileResult(f.Id, f.Title, $"/doceditor?fileId={f.Id}"))
                    .ToList() ?? [];

                return new FormFillResult(submit ? "submitted" : "saved", files);
            }

            if (DateTime.UtcNow >= deadline)
            {
                return new FormFillResult("still running", []);
            }

            await Task.Delay(_fillPoll, cancellationToken);
        }
    }

    private async Task<FormRolesResult> GetRolesAsync(int fileId)
    {
        var roles = await fileStorageService.GetAllFormRoles(fileId)
            .Select(r => new FormRoleState(r.RoleName, r.User?.Id, r.User?.DisplayName, r.Sequence, r.Submitted, r.RoleStatus.ToString()))
            .ToListAsync();

        return new FormRolesResult(roles, await GetMembersAsync(fileId));
    }

    private async Task<FormRolesResult> AssignRolesAsync(int fileId, List<FormRoleAssignment> assignments)
    {
        if (assignments is not { Count: > 0 })
        {
            throw new ArgumentException("Name at least one role and the person to fill it");
        }

        var room = await GetRoomAsync(fileId);
        var members = await GetMembersAsync(room);

        var roles = new List<FormRole>();
        foreach (var assignment in assignments)
        {
            if (string.IsNullOrWhiteSpace(assignment.RoleName))
            {
                throw new ArgumentException("A role has no name");
            }

            var member = FindMember(members, assignment.User);
            roles.Add(new FormRole { RoomId = room.Id, RoleName = assignment.RoleName.Trim(), UserId = member.UserId });
        }

        await fileStorageService.SaveFormRoleMapping(fileId, roles);

        return await GetRolesAsync(fileId);
    }

    private static RoomMember FindMember(List<RoomMember> members, string user)
    {
        if (string.IsNullOrWhiteSpace(user))
        {
            throw new ArgumentException("A role has no person to fill it");
        }

        user = user.Trim();

        if (Guid.TryParse(user, out var userId))
        {
            return members.FirstOrDefault(m => m.UserId == userId)
                ?? throw new ArgumentException($"The user {user} is not a member of the room");
        }

        var byEmail = members.Where(m => string.Equals(m.Email, user, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byEmail.Count == 1)
        {
            return byEmail[0];
        }

        // a name may be written in either order, so every word has to be in the display name
        var words = user.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var byName = members
            .Where(m => words.All(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        return byName.Count switch
        {
            1 => byName[0],
            0 => throw new ArgumentException($"No member of the room matches \"{user}\""),
            _ => throw new ArgumentException($"Several members of the room match \"{user}\": {string.Join(", ", byName.Select(m => m.Name))}")
        };
    }

    private async Task<List<RoomMember>> GetMembersAsync(int fileId)
    {
        return await GetMembersAsync(await GetRoomAsync(fileId));
    }

    private async Task<List<RoomMember>> GetMembersAsync(Folder<int> room)
    {
        var aces = await fileSharing.GetPureSharesAsync(room, ShareFilterType.User, null, null, 0, MaxRoomMembers).ToListAsync();

        var members = new List<RoomMember>();
        foreach (var ace in aces.Where(a => a.SubjectType == SubjectType.User))
        {
            var user = await userManager.GetUsersAsync(ace.Id);
            if (user.Id == ASC.Core.Users.Constants.LostUser.Id)
            {
                continue;
            }

            members.Add(new RoomMember(user.Id, displayUserSettingsHelper.GetFullUserName(user, false), user.Email, ace.Access.ToString()));
        }

        return members;
    }

    private async Task<Folder<int>> GetRoomAsync(int fileId)
    {
        var file = (await daoFactory.GetFileDao<int>().GetFileAsync(fileId)).NotFoundIfNull("File not found");

        return await DocSpaceHelper.GetParentRoom(file, daoFactory.GetFolderDao<int>())
            ?? throw new ArgumentException("The form is not in a room");
    }

    private static int ResolveFileId(int? fileId, int attachedId)
    {
        return fileId is > 0 ? fileId.Value
            : attachedId > 0 ? attachedId
            : throw new ArgumentException("Give the file id of the form, or ask the user to attach the form");
    }

    // a refusal of the services reaches the model as the error of the tool, which it can explain to the user
    private static async Task<ToolResponse<T>> RunAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return new ToolResponse<T> { Data = await action() };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new ToolResponse<T> { Error = e.Message };
        }
    }
}

public class FormRoleAssignment
{
    [Description("The name of a role of the form")]
    public string RoleName { get; init; } = string.Empty;

    [Description("Who fills the role: the user id, the email or the name of a member of the room")]
    public string User { get; init; } = string.Empty;
}

public record FormFileResult(int Id, string Title, string Url);

public record FormFillResult(string Status, List<FormFileResult> Files);

public record FormRoleState(string RoleName, Guid? UserId, string? UserName, int Sequence, bool Submitted, string Status);

public record RoomMember(Guid UserId, string Name, string Email, string Access);

public record FormRolesResult(List<FormRoleState> Roles, List<RoomMember> RoomMembers);
