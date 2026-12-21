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

namespace ASC.Notify.Tests.Invites;

/// <summary>
/// The room letters of the Files module print the room's name. These are mostly push bodies, which
/// <c>LetterTestBase</c> cannot render, so what reaches the letter is read off the tags the action's own
/// <c>Init</c> sets: a private room is named neutrally, and an ordinary one keeps its title. Bug 85753: the neutral
/// name was "Private room" after the room type had been renamed "Encrypted room" in the client; the resources now say
/// "Encrypted room".
/// </summary>
public class PrivateRoomTitleInLettersTests
{
    private const string SecretTitle = "Autotest secret room title";
    private const string SecretFolderTitle = "Autotest secret folder title";
    private const string NeutralTitle = "Encrypted room";

    public static TheoryData<string> Actions =>
    [
        nameof(InvitedToRoomNotifyAction),
        nameof(RoomUpdateAccessForUserNotifyAction),
        nameof(DocumentsUploadedToRoomNotifyAction),
        nameof(DocumentUploadedToRoomNotifyAction),
        nameof(DocumentCreatedInRoomNotifyAction),
        nameof(FolderCreatedInRoomNotifyAction),
        nameof(FormSubmittedNotifyAction),
        nameof(FormReceivedNotifyAction),
        nameof(FormStartedFillingNotifyAction)
    ];

    private static async Task<Dictionary<string, string?>> TagsOf(string actionName, bool isPrivate)
    {
        var stack = await TestContext.Current.GetFixture<LetterStackFixture>()
            ?? throw new InvalidOperationException($"No {nameof(LetterStackFixture)} in the test context.");

        using var scope = await LetterScope.OpenAsync(stack, CultureInfo.GetCultureInfo(LetterCultures.DefaultCultureName));
        var services = scope.Services;

        var room = services.GetRequiredService<Folder<int>>();
        room.Title = SecretTitle;
        room.SettingsPrivate = isPrivate;

        var file = services.GetRequiredService<File<int>>();
        file.Title = "Encrypted.docx";

        var folder = services.GetRequiredService<Folder<int>>();
        folder.Title = SecretFolderTitle;

        NotifyAction action;
        switch (actionName)
        {
            case nameof(InvitedToRoomNotifyAction):
                var invited = services.GetRequiredService<InvitedToRoomNotifyAction>();
                invited.Init(room);
                action = invited;
                break;
            case nameof(RoomUpdateAccessForUserNotifyAction):
                var access = services.GetRequiredService<RoomUpdateAccessForUserNotifyAction>();
                access.Init(room, ASC.Files.Core.Security.FileShare.Read, "Viewer");
                action = access;
                break;
            case nameof(DocumentsUploadedToRoomNotifyAction):
                var uploadedMany = services.GetRequiredService<DocumentsUploadedToRoomNotifyAction>();
                uploadedMany.Init(room, 2);
                action = uploadedMany;
                break;
            case nameof(DocumentUploadedToRoomNotifyAction):
                var uploaded = services.GetRequiredService<DocumentUploadedToRoomNotifyAction>();
                uploaded.Init(room, file);
                action = uploaded;
                break;
            case nameof(DocumentCreatedInRoomNotifyAction):
                var created = services.GetRequiredService<DocumentCreatedInRoomNotifyAction>();
                created.Init(room, file);
                action = created;
                break;
            case nameof(FolderCreatedInRoomNotifyAction):
                var folderCreated = services.GetRequiredService<FolderCreatedInRoomNotifyAction>();
                folderCreated.Init(room, folder);
                action = folderCreated;
                break;
            case nameof(FormSubmittedNotifyAction):
                var submitted = services.GetRequiredService<FormSubmittedNotifyAction>();
                submitted.Init(room, file, file, scope.PortalUrl, scope.PortalUrl, scope.PortalUrl, scope.Recipient, scope.PortalUrl, scope.Culture, "Open");
                action = submitted;
                break;
            case nameof(FormReceivedNotifyAction):
                var received = services.GetRequiredService<FormReceivedNotifyAction>();
                received.Init(room, file, file, scope.PortalUrl, scope.PortalUrl, scope.PortalUrl, "Filler", scope.PortalUrl, scope.Culture, "Open");
                action = received;
                break;
            case nameof(FormStartedFillingNotifyAction):
                var started = services.GetRequiredService<FormStartedFillingNotifyAction>();
                started.Init(room, file, "Filler", scope.PortalUrl, scope.PortalUrl);
                action = started;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(actionName), actionName, null);
        }

        return action.Tags.ToDictionary(tag => tag.Tag, tag => tag.Value?.ToString());
    }

    [Fact]
    [Trait("Bug", "85753")]
    public async Task InvitationLetters_WithNoTitle_NameTheRoomNeutrally()
    {
        var stack = await TestContext.Current.GetFixture<LetterStackFixture>()
            ?? throw new InvalidOperationException($"No {nameof(LetterStackFixture)} in the test context.");

        using var scope = await LetterScope.OpenAsync(stack, CultureInfo.GetCultureInfo(LetterCultures.DefaultCultureName));

        var room = scope.Services.GetRequiredService<SaasRoomInviteNotifyAction>();
        room.Init(scope.Culture.Name, null, scope.PortalUrl, EmployeeType.User);

        var agent = scope.Services.GetRequiredService<SaasAgentInviteNotifyAction>();
        agent.Init(scope.Culture.Name, null, scope.PortalUrl, EmployeeType.User);

        var existingAgent = scope.Services.GetRequiredService<SaasAgentInviteExistingUserNotifyAction>();
        existingAgent.Init(scope.Recipient, null, scope.PortalUrl);

        foreach (var tags in new[] { room.Tags, agent.Tags, existingAgent.Tags })
        {
            tags.Single(tag => tag.Tag == CommonTags.Message).Value.Should().Be(NeutralTitle);
        }
    }

    /// <summary>
    /// The email about a new role in a room. Its caller passes no title for a private room: it used to pass the real one,
    /// which reached the letter while the push about the same change was already neutral.
    /// </summary>
    [Fact]
    [Trait("Bug", "85753")]
    public async Task RoleChangedLetters_WithNoTitle_NameTheRoomNeutrally()
    {
        var stack = await TestContext.Current.GetFixture<LetterStackFixture>()
            ?? throw new InvalidOperationException($"No {nameof(LetterStackFixture)} in the test context.");

        using var scope = await LetterScope.OpenAsync(stack, CultureInfo.GetCultureInfo(LetterCultures.DefaultCultureName));

        var room = scope.Services.GetRequiredService<UserRoleChangedNotifyAction>();
        room.Init(scope.Recipient, null, scope.PortalUrl, "Editing", "Editor");

        var agent = scope.Services.GetRequiredService<UserAgentRoleChangedNotifyAction>();
        agent.Init(scope.Recipient, null, scope.PortalUrl, "Editing", "Editor");

        foreach (var tags in new[] { room.Tags, agent.Tags })
        {
            tags.Single(tag => tag.Tag == "RoomTitle").Value.Should().Be(NeutralTitle);
        }
    }

    /// <summary>
    /// The room letters of Files take the neutral name in the culture of the thread that sends them, so
    /// <see cref="PrivateRoom_IsNamedNeutrally"/> compares with the resource; the English value is pinned here.
    /// </summary>
    [Fact]
    [Trait("Bug", "85753")]
    public void NeutralTitle_InEnglish_IsEncryptedRoom()
    {
        var english = CultureInfo.GetCultureInfo(LetterCultures.DefaultCultureName);

        FilesPatternResource.ResourceManager.GetString(nameof(FilesPatternResource.PrivateRoomTitle), english).Should().Be(NeutralTitle);
        WebstudioNotifyPatternResource.ResourceManager.GetString(nameof(WebstudioNotifyPatternResource.PrivateRoomTitle), english).Should().Be(NeutralTitle);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task PrivateRoom_IsNamedNeutrally(string actionName)
    {
        var tags = await TagsOf(actionName, isPrivate: true);

        tags.Should().ContainKey(NotifyConstants.RoomTitle).WhoseValue.Should().Be(FilesPatternResource.PrivateRoomTitle);
        tags.Values.Should().NotContain(SecretTitle).And.NotContain(SecretFolderTitle);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task OrdinaryRoom_KeepsItsTitle(string actionName)
    {
        var tags = await TagsOf(actionName, isPrivate: false);

        tags.Should().ContainKey(NotifyConstants.RoomTitle).WhoseValue.Should().Be(SecretTitle);
    }
}
