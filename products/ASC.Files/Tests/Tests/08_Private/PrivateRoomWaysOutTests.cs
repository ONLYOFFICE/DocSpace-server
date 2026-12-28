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

namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// Ways out of a private room (and into one) the client never takes, each with the control that the same call works on an
/// ordinary room: copying a file out by naming it as the template of a new file, deleting a folder of a private room, and
/// marking a file of an ordinary room as encrypted.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomWaysOutTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    private async Task<List<int>> MyDocumentFileIds(int myDocuments) =>
        [.. (await _foldersApi.GetFolderByFolderIdAsync(myDocuments, cancellationToken: TestContext.Current.CancellationToken)).Response.Files.OfType<FileDto>().Select(f => f.Id).Order()];

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85723")]
    public async Task AReadMember_CannotCopyAFileOfAPrivateRoomIntoMyDocuments_ByNamingItAsTheTemplate()
    {
        var viewer = await KeyedMember(EmployeeType.User);
        var plainRoom = (await CreateCustomRoom("Autotest WaysOut Plain")).Id;
        var privRoom = await OwnerRoom();
        var plain = (await CreateFile("Autotest.docx", plainRoom)).Id;
        var priv = await UploadBytes(privRoom);

        foreach (var room in new[] { plainRoom, privRoom })
        {
            await InviteToRoom(room, viewer, FileShare.Read);
        }

        await _filesClient.Authenticate(viewer);
        var myDocuments = (await _foldersApi.GetMyFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Current.Id;

        Task<int> CopyAsTemplate(int templateId, string title) => StatusOf(() => _filesApi.CreateFileWithHttpInfoAsync(
            myDocuments, new CreateFileRequest(title, new CreateFileRequestTemplateId(templateId)), TestContext.Current.CancellationToken));

        // The control: a Read member makes a file from an ordinary file this way.
        (await CopyAsTemplate(plain, "control.docx")).Should().Be(200);
        var before = await MyDocumentFileIds(myDocuments);

        var status = await CopyAsTemplate(priv.Id, "copy.docx");

        status.Should().BeLessThan(500, "a server error is not a refusal");
        status.Should().Be(403, "the stored ciphertext must not be copied out of the room as an ordinary file");
        (await MyDocumentFileIds(myDocuments)).Should().Equal(before);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85725")]
    public async Task AFolderDeletedFromAPrivateRoom_DoesNotGoToTheTrash()
    {
        await _filesClient.Authenticate(Owner);
        var plainRoom = (await CreateCustomRoom("Autotest WaysOut Plain")).Id;
        var privRoom = await OwnerRoom();

        async Task<List<int>> TrashFolders() =>
            [.. (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Folders.OfType<FolderDto>().Select(f => f.Id)];

        async Task ToTrash(int folderId)
        {
            await _foldersApi.DeleteFolderAsync(folderId, new DeleteFolderRequest(deleteAfter: false, immediately: false), TestContext.Current.CancellationToken);
            await WaitLongOperation();
        }

        // The control: a folder of an ordinary room goes to the Trash.
        var plainFolder = (await CreateSubfolder(plainRoom, "Autotest Plain Folder")).Id;
        await ToTrash(plainFolder);
        (await PollUntil(TrashFolders, ids => ids.Contains(plainFolder))).Should().Contain(plainFolder, "control: the folder is in the Trash");

        var privFolder = (await CreateSubfolder(privRoom, "Autotest Private Folder")).Id;
        await UploadBytes(privFolder);
        await ToTrash(privFolder);

        // A file of a private room bypasses the Trash, so a folder must not land there either.
        (await TrashFolders()).Should().NotContain(privFolder);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85726")]
    public async Task AnEditor_CannotMarkAnotherUsersFileOfAnOrdinaryRoomAsEncrypted()
    {
        var editor = await KeyedMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var room = (await CreateCustomRoom("Autotest WaysOut Plain")).Id;
        var file = (await CreateFile("Autotest.docx", room)).Id;
        var bytes = (await DownloadVia(file)).Bytes!;
        await InviteToRoom(room, editor, FileShare.Editing);

        async Task<int> Update(bool encrypted)
        {
            await _filesClient.Authenticate(editor);
            using var content = new MultipartFormDataContent
            {
                { new ByteArrayContent(bytes), "file", "content.docx" },
                { new StringContent(encrypted ? "true" : "false"), "encrypted" }
            };
            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/2.0/files/{file}/update") { Content = content };
            using var response = await _filesClient.SendAsync(request, TestContext.Current.CancellationToken);

            return (int)response.StatusCode;
        }

        async Task<bool?> Encrypted()
        {
            await _filesClient.Authenticate(Owner);

            return (await _filesApi.GetFileInfoAsync(file, cancellationToken: TestContext.Current.CancellationToken)).Response.Encrypted;
        }

        // The control: the Editor replaces the content of the owner's file.
        (await Update(false)).Should().Be(200);
        (await Encrypted()).Should().NotBe(true);

        var status = await Update(true);

        status.Should().BeLessThan(500, "a server error is not a refusal");
        (await Encrypted()).Should().NotBe(true, "the flag is accepted outside a private room");
    }
}
