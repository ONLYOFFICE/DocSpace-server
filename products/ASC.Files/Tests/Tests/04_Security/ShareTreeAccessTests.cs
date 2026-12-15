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

namespace ASC.Files.Tests.Tests._04_Security;

/// <summary>
/// Access that comes from a record set above the entry or on the entry itself: a member of a room reads what lies
/// below it, a file shared on its own is read by its recipient, and neither opens what the record does not reach.
/// </summary>
[Trait("Category", "Security")]
public class ShareTreeAccessTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task GetFolderInfo_FolderBelowAFolderOfTheRoom_IsReadByTheMember_AndRefusedToAStranger()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateRoom(new CreateRoomRequestDto("Share Tree Folder Room", roomType: RoomType.CustomRoom));
        var parent = await CreateFolder("Share Tree Parent", room.Id);
        var folder = await CreateFolder("Share Tree Folder", parent.Id);
        var member = await InviteContact(EmployeeType.User);
        var stranger = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        var read = (await _foldersApi.GetFolderInfoAsync(folder.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        read.Title.Should().Be("Share Tree Folder");

        await _filesClient.Authenticate(stranger);
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _foldersApi.GetFolderInfoAsync(folder.Id, cancellationToken: TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("enough permission to view the folder content");
    }

    [Fact]
    public async Task GetFileInfo_FileBelowAFolderOfTheRoom_IsReadByTheMember_AndRefusedToAStranger()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateRoom(new CreateRoomRequestDto("Share Tree File Room", roomType: RoomType.CustomRoom));
        var parent = await CreateFolder("Share Tree Parent", room.Id);
        var file = await CreateFile("Share Tree File.docx", parent.Id);
        var member = await InviteContact(EmployeeType.User);
        var stranger = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        var read = await GetFile(file.Id);

        read.Title.Should().Be("Share Tree File.docx");

        await _filesClient.Authenticate(stranger);
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await GetFile(file.Id));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("enough permission to view the file");
    }

    [Fact]
    public async Task GetFileInfo_FileSharedOnItsOwn_IsReadByItsRecipient_AndTheFileNextToItIsRefused()
    {
        await _filesClient.Authenticate(Owner);
        var recipient = await InviteContact(EmployeeType.User);
        var folder = await CreateFolderInMy("Share Tree Own Folder", Owner);
        var shared = await CreateFile("Share Tree Shared.docx", folder.Id);
        var other = await CreateFile("Share Tree Other.docx", folder.Id);
        await _sharingApi.SetFileSecurityInfoAsync(
            shared.Id,
            new SecurityInfoSimpleRequestDto { Share = [new() { ShareTo = recipient.Id, Access = FileShare.Read }] },
            TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(recipient);
        var read = await GetFile(shared.Id);

        read.Title.Should().Be("Share Tree Shared.docx");

        var exception = await Assert.ThrowsAsync<ApiException>(async () => await GetFile(other.Id));

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("enough permission to view the file");
    }

    [Fact]
    public async Task GetFileInfo_FileSharedOnItsOwnInASharedFolder_HasItsOwnAccessAndTheFileNextToItTheFolders()
    {
        await _filesClient.Authenticate(Owner);
        var recipient = await InviteContact(EmployeeType.User);
        var folder = await CreateFolderInMy("Share Tree Shared Folder", Owner);
        var own = await CreateFile("Share Tree Own Access.docx", folder.Id);
        var other = await CreateFile("Share Tree Folder Access.docx", folder.Id);
        await _sharingApi.SetFolderSecurityInfoAsync(
            folder.Id,
            new SecurityInfoSimpleRequestDto { Share = [new() { ShareTo = recipient.Id, Access = FileShare.Read }] },
            TestContext.Current.CancellationToken);
        await _sharingApi.SetFileSecurityInfoAsync(
            own.Id,
            new SecurityInfoSimpleRequestDto { Share = [new() { ShareTo = recipient.Id, Access = FileShare.Editing }] },
            TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(recipient);

        (await GetFile(own.Id)).Access.Should().Be(FileShare.Editing);
        (await GetFile(other.Id)).Access.Should().Be(FileShare.Read);
    }
}
