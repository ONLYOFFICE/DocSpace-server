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

namespace ASC.Files.Tests.Tests._08_Privacy.ExternalLinks;

/// <summary>
/// The file handler serves the content of a private item only on the check of <c>FileSecurity</c>: a picture or a
/// video, which the handler otherwise lets through on a link's share record or to a DocSpace admin of the rooms
/// section, is refused on the link token alone and to an admin outside the room. The room's owner downloads the same
/// file, so a refusal here is the private item's rule and not a broken file.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateLinkContentTests(AspireAppFixture fixture) : PrivateLinkTestBase(fixture)
{
    private async Task<int> ContentStatus(int fileId, string action, string? token = null)
    {
        var share = token == null ? "" : $"&share={Uri.EscapeDataString(token)}";
        using var response = await _filesClient.GetAsync(
            $"filehandler.ashx?action={action}&fileid={fileId}{share}", TestContext.Current.CancellationToken);

        return (int)response.StatusCode;
    }

    /// <summary>Uploads a file of an ordinary room, without the encrypted flag.</summary>
    private async Task<int> UploadPlainFile(int folderId, string title)
    {
        var content = new byte[1024];
        var session = (await _filesOperationsApi.CreateUploadSessionInFolderAsync(
            folderId, new SessionRequest(Guid.NewGuid() + Path.GetExtension(title), content.Length), TestContext.Current.CancellationToken)).Response;

        await _filesOperationsApi.UploadAsyncSessionAsync(folderId, session.Id, 1, new FileParameter(new MemoryStream(content)), TestContext.Current.CancellationToken);

        return (await _filesOperationsApi.FinalizeSessionAsync(folderId, session.Id, TestContext.Current.CancellationToken)).Response.Id;
    }

    private async Task<string> TokenOf(HttpResponseMessage response)
    {
        ((int)response.StatusCode).Should().Be(200);

        return (await SharedLinkOf(response)).GetProperty("requestToken").GetString()!;
    }

    [Theory]
    [InlineData("linked.png", "download")]
    [InlineData("linked.png", "view")]
    [InlineData("linked.mp4", "download")]
    [InlineData("linked.docx", "download")]
    public async Task FileLink_ServesNoContentOnItsToken(string title, string action)
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, title);
        using var response = await PutFileLink(fileId, new LinkBody { ExpirationDate = InAWeek() });
        var token = await TokenOf(response);

        (await ContentStatus(fileId, action)).Should().Be(200);

        await _filesClient.Authenticate(null);

        (await ContentStatus(fileId, action, token)).Should().Be(403);
    }

    [Theory]
    [InlineData("inside.png")]
    [InlineData("inside.docx")]
    public async Task FolderLink_ServesNoContentOnItsToken(string title)
    {
        var room = await CreateRoomAsOwner();
        var folderId = await CreateFolderIn(room.Id);
        var fileId = await UploadEncryptedFile(folderId, title);
        using var response = await PutFolderLink(folderId, new LinkBody());
        var token = await TokenOf(response);

        await _filesClient.Authenticate(null);

        (await ContentStatus(fileId, "download", token)).Should().Be(403);
    }

    /// <summary>The file's own API entry is not served on the token alone either: no proof, no link session.</summary>
    [Fact]
    public async Task FileLink_FileInfoOnTheTokenAlone_IsRefused()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "info.docx");
        using var response = await PutFileLink(fileId, new LinkBody { ExpirationDate = InAWeek() });
        var token = await TokenOf(response);
        (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response.Id.Should().Be(fileId);

        await _filesClient.Authenticate(null);
        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            CallOnLink(token, [], () => _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)));

        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task ADocSpaceAdminOutsideTheRoom_GetsNoPicture()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "photo.png");
        var ordinaryRoom = await CreateCustomRoom("Autotest Ordinary " + Guid.NewGuid().ToString("N")[..6]);
        var ordinaryId = await UploadPlainFile(ordinaryRoom.Id, "photo.png");
        (await ContentStatus(fileId, "download")).Should().Be(200, "the room's owner gets the picture");
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(admin);

        // The same picture in an ordinary room the admin is no member of is served to them, so the refusal below is the
        // private room's rule and not a route closed to the admin.
        (await ContentStatus(ordinaryId, "download")).Should().Be(200);
        (await ContentStatus(fileId, "download")).Should().Be(403);
    }

    /// <summary>
    /// A member who may read the room still sees a picture in a private Virtual Data Room that restricts downloading,
    /// while a document there is refused to them: the fallback for pictures and media serves whoever may read them.
    /// </summary>
    [Fact]
    public async Task AReaderOfAPrivateRoomThatRestrictsDownloading_StillGetsThePicture()
    {
        var member = await InviteWithKeys(EmployeeType.User);
        var room = await CreateRoomAsOwner(RoomType.VirtualDataRoom);
        await InviteToRoom(room.Id, member, FileShare.Read);
        var pictureId = await UploadEncryptedFile(room.Id, "photo.png");
        var documentId = await UploadEncryptedFile(room.Id, "document.docx");
        await _roomsApi.UpdateRoomAsync(room.Id, new UpdateRoomRequest(denyDownload: true), TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(member);

        (await ContentStatus(documentId, "download")).Should().Be(403);
        (await ContentStatus(pictureId, "download")).Should().Be(200);
    }
}
