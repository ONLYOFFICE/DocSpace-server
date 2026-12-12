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

namespace ASC.Files.Tests.Tests._01_Files.FormFilling.FillForm;

/// <summary>
/// Shared setup for <c>POST /api/2.0/docs/fillForm</c> and <c>GET /api/2.0/docs/formFields/{fileId}</c>. Both endpoints
/// are called over raw HTTP because the SDK 4.1.0 does not expose them.
/// </summary>
public abstract class FillFormTestBase(AspireAppFixture fixture) : FormFillingTestBase(fixture)
{
    private static readonly Dictionary<string, string> _anyField = new() { ["name"] = "John" };

    protected async Task<HttpResponseMessage> FillFormAsync(int fileId, Dictionary<string, string>? fields = null, bool submit = false)
    {
        return await new RawApiClient(_filesClient).PostAsync(
            "api/2.0/docs/fillForm",
            new { fileId, fields = fields ?? _anyField, submit },
            TestContext.Current.CancellationToken);
    }

    protected async Task<HttpResponseMessage> GetFormFieldsAsync(int fileId, bool mine = false)
    {
        return await new RawApiClient(_filesClient).GetAsync(
            $"api/2.0/docs/formFields/{fileId}?mine={(mine ? "true" : "false")}",
            TestContext.Current.CancellationToken);
    }

    /// <summary>The fill was accepted and queued; the operation is waited out so that it does not outlive the test.</summary>
    protected async Task AssertQueuedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(200, body);

        using var json = JsonDocument.Parse(body);
        var operation = json.RootElement.GetProperty("response");
        var id = operation.GetProperty("id").GetString();
        id.Should().NotBeNullOrEmpty();
        if (!operation.GetProperty("finished").GetBoolean())
        {
            await WaitLongOperation(id);
        }
    }

    protected async Task AssertFillSucceededAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(200, body);
        using var json = JsonDocument.Parse(body);
        var operation = json.RootElement.GetProperty("response");
        var id = operation.GetProperty("id").GetString();
        id.Should().NotBeNullOrEmpty();
        if (operation.GetProperty("finished").GetBoolean())
        {
            operation.GetProperty("error").GetString().Should().BeNullOrEmpty();
            return;
        }

        var statuses = await WaitLongOperation(id, TimeSpan.FromMinutes(3));
        var result = statuses.Should().ContainSingle(status => status.Id == id).Which;
        result.Error.Should().BeNullOrEmpty();
        result.Finished.Should().BeTrue();
    }

    /// <summary>The text of a refusal by the right: the API answers every SecurityException with it.</summary>
    protected const string AccessDenied = "Access denied";

    /// <summary>
    /// The call was refused with the status and the message given: a status alone is reached on several paths.
    /// </summary>
    protected static async Task AssertRefusedAsync(HttpResponseMessage response, int status, string message)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(status, body);

        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("error").GetProperty("message").GetString().Should().Be(message);
    }

    // the sign-in check answers before the endpoint runs any check of its own, so the status is the whole answer
    protected static async Task AssertUnauthorizedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(401, body);
    }

    /// <summary>A form filling room with a started form and a member who may fill it.</summary>
    protected async Task<(FolderDto Room, FileDto Form, User Filler)> CreateStartedFillingRoomAsync()
    {
        var filler = await InviteMember(EmployeeType.User);

        await _filesClient.Authenticate(Owner);
        var room = await CreateFillingFormsRoom("Autotest FillForm Room " + Guid.NewGuid().ToString()[..8]);
        await InviteToRoom(room.Id, filler, FileShare.FillForms);
        var form = await CreateFormInRoom(room.Id);
        await StartFormFilling(form.Id);

        return (room, form, filler);
    }

    /// <summary>A virtual data room with a form and two members who may fill it.</summary>
    protected async Task<(FolderDto Room, FileDto Form, User First, User Second)> CreateVdrFormAsync()
    {
        var first = await InviteMember(EmployeeType.User);
        var second = await InviteMember(EmployeeType.User);

        await _filesClient.Authenticate(Owner);
        var room = await CreateVDRRoom("Autotest FillForm VDR " + Guid.NewGuid().ToString()[..8]);
        await InviteToRoom(room.Id, first, FileShare.FillForms);
        await InviteToRoom(room.Id, second, FileShare.FillForms);
        var form = await CreateFormInRoom(room.Id);

        return (room, form, first, second);
    }

    /// <summary>Assigns one role per user, in the order given: the first fills first.</summary>
    protected async Task AssignRolesAsync(int roomId, int formId, params User[] users)
    {
        var roles = users.Select((user, i) => new FormRoleRequest
        {
            UserId = user.Id,
            RoleName = "Role " + (i + 1),
            RoomId = roomId,
            RoleColor = "ffefbf",
            Sequence = i + 1
        }).ToList();

        await _filesApi.SaveFormRoleMappingAsync(formId.ToString(), new SaveFormRoleMappingDto(formId, roles), TestContext.Current.CancellationToken);
    }
}
