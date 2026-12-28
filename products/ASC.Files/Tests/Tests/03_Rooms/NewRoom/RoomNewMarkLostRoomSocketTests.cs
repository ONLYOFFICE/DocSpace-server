// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY; without even the implied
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

namespace ASC.Files.Tests.Tests._03_Rooms.NewRoom;

/// <summary>
/// What an open client is told when its account is taken out of a room: to drop the room when the room list of that kind of
/// room no longer holds it, and to read it again when the list still does, because the account is a DocSpace admin or
/// joined through a link.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Bug", "76802")]
public class RoomNewMarkLostRoomSocketTests(AspireAppFixture fixture) : SocketTestBase(fixture)
{
    protected override bool PlantsAiProfile => true;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemovedAdmin_OfAnAiRoom_ReceivesDeleteFolder(bool throughAGroup)
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateRoom(new CreateRoomRequestDto($"Autotest Lost Instructions {Guid.NewGuid():N}", roomType: RoomType.InstructionsRoom));
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        var subject = throughAGroup ? await CreateGroupOf(admin) : admin.Id;
        await SetAccess(room.Id, subject, FileShare.Read);
        await using var socket = await ConnectAndWatch(admin, await GetSectionIdAsync(SearchArea.AiHub));

        await SetAccess(room.Id, subject, FileShare.None);

        await WaitForModified(socket, "delete", "folder", room.Id);
    }

    [Fact]
    public async Task RemovedAdmin_OfAPrivateRoom_ReceivesDeleteFolder()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        await EnsureEncryptionKeys();
        await _filesClient.Authenticate(Owner);
        var room = await CreatePrivateRoom("Autotest Lost Private", RoomType.CustomRoom);
        await SetAccess(room.Id, admin.Id, FileShare.Read);
        await using var socket = await ConnectAndWatch(admin, room.ParentId);

        await SetAccess(room.Id, admin.Id, FileShare.None);

        await WaitForModified(socket, "delete", "folder", room.Id);
    }

    [Fact]
    public async Task TemplateNoLongerPublic_AdminReceivesDeleteFolder()
    {
        var room = await CreateCustomRoom("Autotest Lost Template Source");
        await _roomsApi.CreateRoomTemplateAsync(
            new RoomTemplateDto(roomId: room.Id, title: "Autotest Lost Template", share: [], groups: [], @public: true),
            TestContext.Current.CancellationToken);
        var templateId = await WaitForRoomTemplate();
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await using var socket = await ConnectAndWatch(admin, await GetSectionIdAsync(SearchArea.Templates));

        await _roomsApi.SetPublicSettingsAsync(new SetPublicDto(templateId, false), TestContext.Current.CancellationToken);

        await WaitForModified(socket, "delete", "folder", templateId);
    }

    [Fact]
    public async Task RemovedAdmin_WhoOpenedTheRoom_ReceivesUpdateFolder()
    {
        var room = await CreateCustomRoom("Autotest Lost Opened");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await SetAccess(room.Id, admin.Id, FileShare.Read);
        await _filesClient.Authenticate(admin);
        await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        await using var socket = await ConnectAndWatch(admin, room.ParentId);

        await SetAccess(room.Id, admin.Id, FileShare.None);

        await AssertStaysListedAsync(socket, room.Id);
    }

    [Fact]
    public async Task RemovedGroup_ItsMemberWhoJoinedThroughALink_ReceivesUpdateFolderInstead()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Autotest Lost Joined By Link");
        var link = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, TestContext.Current.CancellationToken)).Response;
        var member = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(member);
        await _sharingApi.GetExternalShareDataAsync(
            link.SharedLink.RequestToken, folderId: room.Id.ToString(), cancellationToken: TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        var groupId = await CreateGroupOf(member);
        await SetAccess(room.Id, groupId, FileShare.ContentCreator);
        await using var socket = await ConnectAndWatch(member, room.ParentId, room.Id);

        await SetAccess(room.Id, groupId, FileShare.None);

        await AssertStaysListedAsync(socket, room.Id);
        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.Read, "the link still lets the member read");
        await _filesClient.Authenticate(member);
        var listed = await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.Active, cancellationToken: TestContext.Current.CancellationToken);
        listed.Response.Folders.OfType<FolderDto>().Should().Contain(f => f.Id == room.Id, "the room list still holds the room");
    }

    [Fact]
    public async Task RemovedPersonalAccess_OfAMemberOfAGroup_IsToldTheRoleOfTheGroup()
    {
        var room = await CreateCustomRoom("Autotest Lost Personal Role");
        var member = await InviteMember(EmployeeType.User);
        var groupId = await CreateGroupOf(member);
        await SetAccess(room.Id, member.Id, FileShare.ContentCreator);
        await SetAccess(room.Id, groupId, FileShare.Read);
        await using var socket = await ConnectAndWatch(member, room.ParentId, room.Id);

        await SetAccess(room.Id, member.Id, FileShare.None);

        await AssertStaysListedAsync(socket, room.Id);
        (await RoleToldAsync(socket, member)).Should().Be((int)FileShare.Read);
    }

    /// <summary>
    /// The invitation that follows is a sentinel: its <c>create-folder</c> comes after whatever the removal sent.
    /// </summary>
    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin, true, 1)]
    [InlineData(EmployeeType.User, true, 1)]
    [InlineData(EmployeeType.User, false, 1)]
    [InlineData(EmployeeType.User, true, 2)]
    public async Task RemovedSubject_ThatWasNotInTheRoom_SendsNothing(EmployeeType type, bool throughAGroup, int timesListed)
    {
        var room = await CreateCustomRoom("Autotest Lost Never Held");
        var member = await InviteMember(type);
        var subject = throughAGroup ? await CreateGroupOf(member) : member.Id;
        await using var socket = await ConnectAndWatch(member, room.ParentId, room.Id);

        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations = [.. Enumerable.Range(0, timesListed).Select(_ => new RoomInvitation { Id = subject, Access = FileShare.None })],
                Notify = false
            },
            TestContext.Current.CancellationToken);
        await SetAccess(room.Id, member.Id, FileShare.Read);

        await WaitForModified(socket, "create", "folder", room.Id);
        socket.CountOf(ModifyFolder, OfFolder(room.Id)).Should().Be(1, "only the invitation changed the room list");
        socket.CountOf(ChangeAccessRights, _ => true).Should().Be(0, "no role changed");
    }

    [Fact]
    public async Task InvitedAndRemoved_InOneRequest_ReceivesDeleteFolder()
    {
        var room = await CreateCustomRoom("Autotest Lost In One Request");
        var member = await InviteMember(EmployeeType.User);
        await using var socket = await ConnectAndWatch(member, room.ParentId);

        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = member.Id, Access = FileShare.Read }, new RoomInvitation { Id = member.Id, Access = FileShare.None }],
                Notify = false
            },
            TestContext.Current.CancellationToken);

        await WaitForModified(socket, "delete", "folder", room.Id);
    }

    /// <summary>The client is told to read the room again, and is not told to take it off the list.</summary>
    private static async Task AssertStaysListedAsync(PortalSocket socket, int roomId)
    {
        await WaitForModified(socket, "update", "folder", roomId);
        (await socket.ArrivesWithinAsync(ModifyFolder, Modified("delete", "folder", roomId), _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the room list of the account still holds the room");
    }

    private async Task<int> GetSectionIdAsync(SearchArea area)
    {
        return (await _roomsApi.GetRoomsFolderAsync(searchArea: area, cancellationToken: TestContext.Current.CancellationToken)).Response.Current.Id;
    }

    private async Task<Guid> CreateGroupOf(User member)
    {
        return (await _groupApi.AddGroupAsync(
            new GroupRequestDto([member.Id], Owner.Id, $"Autotest Lost Room {Guid.NewGuid():N}"),
            TestContext.Current.CancellationToken)).Response.Id;
    }

    private async Task SetAccess(int roomId, Guid subjectId, FileShare access)
    {
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = subjectId, Access = access }], Notify = false },
            TestContext.Current.CancellationToken);
    }
}
