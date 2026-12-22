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

namespace ASC.Files.Tests.Tests._03_Rooms.Links;

/// <summary>
/// Links of an archived room that is not private: served read-only while the room is archived (shared-links, "Links of an archived room"); a link in Trash stays invalid. The private room's side is in <c>PrivateLinkGateTests</c>.
/// </summary>
[Trait("Category", "Rooms")]
public class ArchivedRoomLinkTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task PrimaryLinkOfAnArchivedPublicRoom_ListsAndOpensItsContent()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Autotest Archived Public Link");
        var file = await CreateFile("Autotest Archived Public Link.docx", room.Id);
        var token = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        await ArchiveRoom(room.Id);

        await _filesClient.Authenticate(null);
        (await StatusOf(token)).Should().Be(ExternalShareStatus.Ok);

        var content = await WithToken(token, () => _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken));
        content.Response.Files.Should().ContainSingle(f => f.Title == file.Title);

        var opened = await WithToken(token, () => _filesApi.OpenEditFileAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken));
        opened.Response.File.Id.Should().Be(file.Id);
        opened.Response.File.Access.Should().Be(FileShare.Read);
    }

    [Fact]
    public async Task EditorLinkOfAnArchivedCustomRoom_OpensReadOnly_AndTheRestoreGivesItsRoleBack()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Archived Editor Link");
        var file = await CreateFile("Autotest Archived Editor Link.docx", room.Id);
        var token = (await _roomsApi.SetRoomLinkAsync(
            room.Id,
            new RoomLinkRequest(access: FileShare.Editing, linkType: LinkType.External, title: "Autotest Editor Link", denyDownload: false),
            TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        await ArchiveRoom(room.Id);

        await _filesClient.Authenticate(null);
        (await StatusOf(token)).Should().Be(ExternalShareStatus.Ok);

        // The entry keeps reporting the link's role in `access`, as for a member of an archived room; the editor decides by the Archive rules and opens for viewing
        var opened = await WithToken(token, () => _filesApi.OpenEditFileAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken));
        opened.Response.EditorConfig.Mode.Should().Be("view");

        await _filesClient.Authenticate(Owner);
        await _roomsApi.UnarchiveRoomAsync(room.Id, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        await _filesClient.Authenticate(null);
        var reopened = await WithToken(token, () => _filesApi.OpenEditFileAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken));
        reopened.Response.EditorConfig.Mode.Should().Be("edit");
    }

    [Fact]
    public async Task PrimaryLinkOfAnArchivedPublicRoom_ForASignedInNonMember_DoesNotPutTheRoomIntoTheirLists()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Autotest Archived Link Member " + Guid.NewGuid().ToString()[..8]);
        var token = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        await ArchiveRoom(room.Id);
        var member = await InviteContact(EmployeeType.User);

        await _filesClient.Authenticate(member);
        var data = (await _sharingApi.GetExternalShareDataAsync(token, folderId: room.Id.ToString(), cancellationToken: TestContext.Current.CancellationToken)).Response;
        data.Status.Should().Be(ExternalShareStatus.Ok);
        data.Shared.Should().BeFalse();

        // Once the room is active again, a resolution that had joined it would list it in the member's Rooms section
        await _filesClient.Authenticate(Owner);
        await _roomsApi.UnarchiveRoomAsync(room.Id, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        await _filesClient.Authenticate(member);
        var rooms = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.Active, cancellationToken: TestContext.Current.CancellationToken)).Response;
        (rooms.Folders ?? []).OfType<FolderDto>().Should().NotContain(f => f.Id == room.Id);
    }

    [Fact]
    public async Task FileLinkInAnArchivedRoom_AddedToRecentByASignedInNonMember_DoesNotJoinTheirSharedList()
    {
        await _filesClient.Authenticate(Owner);
        var activeRoom = await CreateCustomRoom("Autotest Active File Link Recent");
        var activeFile = await CreateFile("Autotest Active File Link Recent " + Guid.NewGuid().ToString()[..8] + ".docx", activeRoom.Id);
        var activeToken = (await _filesApi.SetFileExternalLinkAsync(
            activeFile.Id, new FileLinkRequest(Guid.NewGuid(), FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;

        var archivedRoom = await CreateCustomRoom("Autotest Archived File Link Recent");
        var archivedFile = await CreateFile("Autotest Archived File Link Recent " + Guid.NewGuid().ToString()[..8] + ".docx", archivedRoom.Id);
        var archivedToken = (await _filesApi.SetFileExternalLinkAsync(
            archivedFile.Id, new FileLinkRequest(Guid.NewGuid(), FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        await ArchiveRoom(archivedRoom.Id);

        var member = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(member);
        await WithToken(activeToken, () => _filesApi.AddFileToRecentAsync(activeFile.Id, TestContext.Current.CancellationToken));
        await WithToken(archivedToken, () => _filesApi.AddFileToRecentAsync(archivedFile.Id, TestContext.Current.CancellationToken));

        // Once the room is active again, a mark by the link would list the file in the member's Shared with me
        await _filesClient.Authenticate(Owner);
        await _roomsApi.UnarchiveRoomAsync(archivedRoom.Id, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        await _filesClient.Authenticate(member);
        var shared = (await _foldersApi.GetFolderByFolderIdAsync(await GetShareFolderIdAsync(member), cancellationToken: TestContext.Current.CancellationToken)).Response;
        shared.Files.Should().Contain(f => f.Title == activeFile.Title, "setup control: a file of an active room joins through its link");
        shared.Files.Should().NotContain(f => f.Title == archivedFile.Title);
    }

    [Fact]
    public async Task FileLinkInAnArchivedRoom_OpensTheFile()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Archived File Link");
        var file = await CreateFile("Autotest Archived File Link.docx", room.Id);
        var token = (await _filesApi.SetFileExternalLinkAsync(
            file.Id, new FileLinkRequest(Guid.NewGuid(), FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        await ArchiveRoom(room.Id);

        await _filesClient.Authenticate(null);
        (await StatusOf(token)).Should().Be(ExternalShareStatus.Ok);

        var opened = await WithToken(token, () => _filesApi.OpenEditFileAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken));
        opened.Response.File.Id.Should().Be(file.Id);
    }

    [Fact]
    public async Task FileLinkOfAFileInTrash_IsInvalid()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Trashed File Link");
        var file = await CreateFile("Autotest Trashed File Link.docx", room.Id);
        var token = (await _filesApi.SetFileExternalLinkAsync(
            file.Id, new FileLinkRequest(Guid.NewGuid(), FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;

        // Setup control: the link opens before the file is moved to Trash
        await _filesClient.Authenticate(null);
        (await StatusOf(token)).Should().Be(ExternalShareStatus.Ok);

        await _filesClient.Authenticate(Owner);
        await _filesApi.DeleteFileAsync(file.Id, new DeleteFileRequest { Immediately = false }, cancellationToken: TestContext.Current.CancellationToken);
        await WaitLongOperation();

        await _filesClient.Authenticate(null);
        (await StatusOf(token)).Should().Be(ExternalShareStatus.Invalid);
    }

    private async Task<ExternalShareStatus> StatusOf(string token)
    {
        return (await _sharingApi.GetExternalShareDataAsync(token, cancellationToken: TestContext.Current.CancellationToken)).Response.Status;
    }

    private async Task<T> WithToken<T>(string token, Func<Task<T>> call)
    {
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, token);

        try
        {
            return await call();
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }
}
