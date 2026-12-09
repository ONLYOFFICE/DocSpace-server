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

namespace ASC.Files.Tests.Tests._03_Rooms.AiChat;

/// <summary>
/// What a DocSpace admin gets of a skill set they neither created nor were invited to: the administrator
/// bypass of the read check skips the rooms of the AI Chat section, as it skips AI agents, so the room is not
/// listed to the admin and every call on it is refused. Invited to the room, the admin works with it as any member;
/// a member of an agent that links the room reads it through the agent and does not see it listed. A knowledge
/// base needs vectorization, which the test environment does not have, so the rooms here are skill sets.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "AiChat")]
public class AiChatRoomAdminAccessTests(AspireAppFixture fixture) : AiChatTestBase(fixture)
{
    [Theory]
    [InlineData("info")]
    [InlineData("content")]
    [InlineData("file")]
    [InlineData("pin")]
    [InlineData("tags")]
    public async Task RoomCalls_DocSpaceAdminOutsideTheRoom_Return403(string call)
    {
        // Arrange
        var roomId = await CreateSkillSetAsync();
        var fileId = await UploadSkillAsync(roomId, "pdf-review");
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);

        // Act
        Func<Task> act = call switch
        {
            "info" => () => _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken),
            "content" => () => _foldersApi.GetFolderByFolderIdAsync(roomId, cancellationToken: TestContext.Current.CancellationToken),
            "file" => () => _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken),
            "pin" => () => _roomsApi.PinRoomAsync(roomId, TestContext.Current.CancellationToken),
            _ => () => _roomsApi.AddRoomTagsAsync(roomId, new BatchTagsRequestDto(["autotest"]), TestContext.Current.CancellationToken)
        };
        var exception = await Assert.ThrowsAsync<ApiException>(act);

        // Assert
        exception.ErrorCode.Should().Be(403, $"{call}: {exception.ErrorContent!}");
    }

    [Fact]
    public async Task GetAiChatFolders_DocSpaceAdminInvitedToTheRoom_ListsAndReadsIt()
    {
        // Arrange
        var roomId = await CreateSkillSetAsync();
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await ShareRoomAsync(roomId, admin.Id, FileShare.Read);
        await _filesClient.Authenticate(admin);

        // Act
        var listing = (await GetAiChatFoldersAsync()).Select(f => f.Id).ToList();
        var room = await GetRoomInfoAsync(roomId);

        // Assert
        listing.Should().Contain(roomId);
        room.Id.Should().Be(roomId);
    }

    [Fact]
    public async Task GetRoomInfo_DocSpaceAdminInAnAgentThatLinksTheRoom_ReadsItWithoutListingIt()
    {
        // Arrange
        var (roomId, agentIds) = await CreateRoomWithAgentsAsync("Autotest Agent");
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await ShareRoomAsync(agentIds[0], admin.Id, FileShare.ContentCreator);
        await _filesClient.Authenticate(admin);

        // Act
        var room = await GetRoomInfoAsync(roomId);
        var listing = (await GetAiChatFoldersAsync()).Select(f => f.Id).ToList();

        // Assert
        room.Id.Should().Be(roomId);
        listing.Should().Contain(agentIds[0]).And.NotContain(roomId);
    }

    [Fact]
    public async Task DemoteRoomAdminToUser_OwnSkillSet_PassesToReassignTargetAndFormerOwnerStaysContentCreator()
    {
        // Arrange
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(roomAdmin);
        var roomId = await CreateSkillSetAsync();

        // Act
        var progress = await DemoteToUserAsync(roomAdmin.Id);

        // Assert
        progress.Error.Should().BeEmpty();
        progress.IsCompleted.Should().BeTrue();
        await _filesClient.Authenticate(Owner);
        var shares = (await _roomsApi.GetRoomSecurityInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response
            .Where(s => s.SubjectType == SubjectType.User)
            .ToList();
        shares.Should().ContainSingle(s => s.IsOwner).Which.SharedToUser.Id.Should().Be(Owner.Id);
        shares.Should().ContainSingle(s => s.SharedToUser.Id == roomAdmin.Id).Which.Access.Should().Be(FileShare.ContentCreator);
    }
}
