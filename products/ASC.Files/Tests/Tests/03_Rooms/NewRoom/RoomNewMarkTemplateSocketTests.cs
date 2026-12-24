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
/// Who hears that a room template became public or stopped being it. Everyone gets the access, but only a DocSpace admin and
/// a Room admin can read a template, so the clients of Users and Guests are told nothing.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Bug", "76802")]
public class RoomNewMarkTemplateSocketTests(AspireAppFixture fixture) : SocketTestBase(fixture)
{
    [Theory]
    [InlineData(true, "create")]
    [InlineData(false, "delete")]
    public async Task ChangedPublicSetting_ReachesTheRoomAdminAlone(bool makePublic, string command)
    {
        var templateId = await CreateTemplateAsync(!makePublic);
        var roomAdmin = await InviteMember(EmployeeType.RoomAdmin);
        var user = await InviteMember(EmployeeType.User);
        var guest = await InviteMember(EmployeeType.Guest);
        var sectionId = await GetTemplatesSectionIdAsync();
        await using var adminSocket = await ConnectAndWatch(roomAdmin, sectionId, templateId);
        await using var userSocket = await ConnectAndWatch(user, sectionId, templateId);
        await using var guestSocket = await ConnectAndWatch(guest, sectionId, templateId);

        await SetPublicAsync(templateId, makePublic);

        await WaitForModified(adminSocket, command, "folder", templateId);
        (await HearsAnythingAsync(userSocket, templateId)).Should().BeFalse("a User cannot read a template");
        (await HearsAnythingAsync(guestSocket, templateId)).Should().BeFalse("a Guest cannot read a template");
    }

    [Fact]
    public async Task InvitedGroup_ReachesItsRoomAdminAlone()
    {
        var templateId = await CreateTemplateAsync(false);
        var roomAdmin = await InviteMember(EmployeeType.RoomAdmin);
        var user = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var groupId = (await _groupApi.AddGroupAsync(
            new GroupRequestDto([roomAdmin.Id, user.Id], Owner.Id, $"Autotest Template {Guid.NewGuid():N}"),
            TestContext.Current.CancellationToken)).Response.Id;
        var sectionId = await GetTemplatesSectionIdAsync();
        await using var adminSocket = await ConnectAndWatch(roomAdmin, sectionId);
        await using var userSocket = await ConnectAndWatch(user, sectionId);

        await _roomsApi.SetRoomSecurityAsync(
            templateId,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = groupId, Access = FileShare.Read }], Notify = false },
            TestContext.Current.CancellationToken);

        await WaitForModified(adminSocket, "create", "folder", templateId);
        (await HearsAnythingAsync(userSocket, templateId)).Should().BeFalse("a User cannot read a template");
    }

    [Fact]
    public async Task Closed_WhenItWasSharedWithNobody_SendsNothing()
    {
        var templateId = await CreateTemplateAsync(false);
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        var roomAdmin = await InviteMember(EmployeeType.RoomAdmin);
        var sectionId = await GetTemplatesSectionIdAsync();
        await using var adminSocket = await ConnectAndWatch(admin, sectionId, templateId);
        await using var roomAdminSocket = await ConnectAndWatch(roomAdmin, sectionId, templateId);

        await SetPublicAsync(templateId, false);
        await SetPublicAsync(templateId, true);

        // Opening it comes after whatever the first call sent
        foreach (var socket in new[] { adminSocket, roomAdminSocket })
        {
            await WaitForModified(socket, "create", "folder", templateId);
            socket.CountOf(ModifyFolder, OfFolder(templateId)).Should().Be(1, "the template was shared with nobody before");
            socket.CountOf(ChangeAccessRights, _ => true).Should().Be(0, "no role changed");
        }
    }

    private static async Task<bool> HearsAnythingAsync(PortalSocket socket, int templateId)
    {
        return await socket.ArrivesWithinAsync(ModifyFolder, OfFolder(templateId), _noDeliveryWindow, TestContext.Current.CancellationToken)
               || await socket.ArrivesWithinAsync(ChangeAccessRights, _ => true, TimeSpan.Zero, TestContext.Current.CancellationToken);
    }

    private async Task<int> CreateTemplateAsync(bool isPublic)
    {
        var room = await CreateCustomRoom("Autotest Template Source");
        await _roomsApi.CreateRoomTemplateAsync(
            new RoomTemplateDto(roomId: room.Id, title: "Autotest Template", share: [], groups: [], @public: isPublic),
            TestContext.Current.CancellationToken);

        return await WaitForRoomTemplate();
    }

    private async Task<int> GetTemplatesSectionIdAsync()
    {
        await _filesClient.Authenticate(Owner);

        return (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.Templates, cancellationToken: TestContext.Current.CancellationToken)).Response.Current.Id;
    }

    private async Task SetPublicAsync(int templateId, bool isPublic)
    {
        await _filesClient.Authenticate(Owner);
        await _roomsApi.SetPublicSettingsAsync(new SetPublicDto(templateId, isPublic), TestContext.Current.CancellationToken);
    }
}
