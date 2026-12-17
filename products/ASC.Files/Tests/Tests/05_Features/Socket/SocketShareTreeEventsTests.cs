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

namespace ASC.Files.Tests.Tests._05_Features.Socket;

/// <summary>
/// Who gets the event of an entry, by the access records that reach it: those of the folders above it, so a member of
/// the room is found through the folder in between, and the entry's own, so a file shared on its own reaches its
/// recipient and the file next to it does not.
/// </summary>
[Trait("Category", "Socket")]
public class SocketShareTreeEventsTests(AspireAppFixture fixture) : SocketTestBase(fixture)
{
    [Fact]
    public async Task CreateFolderInAFolderOfTheRoom_ReachesTheMember_AndNotAStranger()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateRoom(new CreateRoomRequestDto("Socket Nested Folder Room", roomType: RoomType.CustomRoom));
        var parent = await CreateFolder("Socket Nested Parent", room.Id);
        var member = await InviteContact(EmployeeType.User);
        var stranger = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await using var memberSocket = await ConnectAndWatch(member, parent.Id);
        await using var strangerSocket = await ConnectAndWatch(stranger, parent.Id);

        await _filesClient.Authenticate(Owner);
        var folder = await CreateFolder("Socket Nested Folder", parent.Id);

        await WaitForModified(memberSocket, "create", "folder", folder.Id);
        (await strangerSocket.ArrivesWithinAsync(ModifyFolder, Modified("create", "folder", folder.Id), _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the stranger cannot read the room the folder is in");
    }

    [Fact]
    public async Task CreateFileInAFolderOfTheRoom_ReachesTheMember_AndNotAStranger()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateRoom(new CreateRoomRequestDto("Socket Nested File Room", roomType: RoomType.CustomRoom));
        var parent = await CreateFolder("Socket Nested Parent", room.Id);
        var member = await InviteContact(EmployeeType.User);
        var stranger = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);
        await using var memberSocket = await ConnectAndWatch(member, parent.Id);
        await using var strangerSocket = await ConnectAndWatch(stranger, parent.Id);

        await _filesClient.Authenticate(Owner);
        var file = await CreateFile("Socket Nested File.docx", parent.Id);

        await WaitForModified(memberSocket, "create", "file", file.Id);
        (await strangerSocket.ArrivesWithinAsync(ModifyFolder, Modified("create", "file", file.Id), _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the stranger cannot read the room the file is in");
    }

    [Fact]
    public async Task RenameFileSharedOnItsOwn_ReachesItsRecipient_AndTheFileNextToItDoesNot()
    {
        await _filesClient.Authenticate(Owner);
        var recipient = await InviteContact(EmployeeType.User);
        var folder = await CreateFolderInMy("Socket Own Share Folder", Owner);
        var shared = await CreateFile("Socket Own Share.docx", folder.Id);
        var other = await CreateFile("Socket Own Other.docx", folder.Id);
        await _sharingApi.SetFileSecurityInfoAsync(
            shared.Id,
            new SecurityInfoSimpleRequestDto { Share = [new() { ShareTo = recipient.Id, Access = FileShare.Read }] },
            TestContext.Current.CancellationToken);
        // the recipient cannot read the folder the file is in, so the event comes to its Shared with me section
        var sharedWithMeId = await GetShareFolderIdAsync(recipient);
        await using var socket = await ConnectAndWatch(recipient, sharedWithMeId, folder.Id);

        await _filesClient.Authenticate(Owner);
        await _filesApi.UpdateFileAsync(other.Id, new UpdateFileRequest { Title = "Socket Own Other Renamed.docx" }, TestContext.Current.CancellationToken);
        await _filesApi.UpdateFileAsync(shared.Id, new UpdateFileRequest { Title = "Socket Own Share Renamed.docx" }, TestContext.Current.CancellationToken);

        await WaitForModified(socket, "update", "file", shared.Id);
        (await socket.ArrivesWithinAsync(ModifyFolder, Modified("update", "file", other.Id), _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the recipient has no access to the file next to the shared one");
    }
}
