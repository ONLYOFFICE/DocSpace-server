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
/// What <c>GET /api/2.0/files/{folderId}</c> and <c>GET /api/2.0/files/file/{fileId}</c> say about a link in use to a
/// signed-in account that is no member of the room: <c>external</c> is true for the entry the link was made for and
/// false for an entry reached through a link to the room around it, and only the entry the link was made for names
/// who shared it.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomLinkContentTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetFolder_PublicRoomThroughItsLink_OnlyTheRoomIsTheTargetOfTheLink()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Autotest Room Link Content");

        for (var i = 0; i < 3; i++)
        {
            await CreateFile($"Autotest Room Link Content {i}.docx", room.Id);
            await CreateFolder($"Autotest Room Link Content {i}", room.Id);
        }

        var token = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;

        // Act
        var listing = await AsVisitorAsync(token, async () =>
            (await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response);

        // Assert
        var files = listing.Files.OfType<FileDto>().ToList();
        var folders = listing.Folders.OfType<FolderDto>().ToList();
        files.Should().HaveCount(3);
        folders.Should().HaveCount(3);
        files.Should().OnlyContain(f => !string.IsNullOrEmpty(f.RequestToken), "setup: the files are read through the link");
        folders.Should().OnlyContain(f => !string.IsNullOrEmpty(f.RequestToken), "setup: the folders are read through the link");

        listing.Current.External.Should().BeTrue("the link was made for the room");
        files.Should().OnlyContain(f => f.External == false);
        folders.Should().OnlyContain(f => f.External == false);
        files.Should().OnlyContain(f => f.SharedBy == null);
        folders.Should().OnlyContain(f => f.SharedBy == null);
    }

    [Fact]
    public async Task GetFileInfo_FileOfAPublicRoom_IsTheTargetOfItsOwnLinkOnly()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Autotest Room Link Own File");
        var file = await CreateFile("Autotest Room Link Own File.docx", room.Id);
        await CreateFile("Autotest Room Link Other File.docx", room.Id);

        var roomToken = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        var fileToken = (await _filesApi.GetFilePrimaryExternalLinkAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        var visitor = await InviteContact(EmployeeType.User);

        // Act
        var throughItsLink = await AsVisitorAsync(fileToken, async () =>
            (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response, visitor);
        var throughTheRoomLink = await AsVisitorAsync(roomToken, async () =>
            (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response, visitor);

        // Assert
        fileToken.Should().NotBe(roomToken, "setup: the file has a link of its own");

        throughItsLink.External.Should().BeTrue();
        throughItsLink.SharedBy.Should().NotBeNull();
        throughItsLink.SharedBy.Id.Should().Be(Owner.Id);

        throughTheRoomLink.External.Should().BeFalse();
        throughTheRoomLink.SharedBy.Should().BeNull();
    }

    /// <summary>
    /// Makes the call as a signed-in account that is no member of the room, with the token of the link in the header.
    /// Leaves the client signed in as that account, without the header.
    /// </summary>
    private async Task<T> AsVisitorAsync<T>(string token, Func<Task<T>> call, User? visitor = null)
    {
        await _filesClient.Authenticate(visitor ?? await InviteContact(EmployeeType.User));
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
