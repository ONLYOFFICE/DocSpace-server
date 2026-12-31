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
/// A link to a folder of a room, used by a signed-in account that is no member of the room. The link opens the folder
/// and what lies in it, a folder of it and the file in that folder too; the file and the folder next to the linked
/// folder and the room are refused. The right is given on the folder, so the folder is the entry the answer calls
/// the target of the link and names a sharer for; the entries in it are neither.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Inheritance")]
public class FolderLinkScopeTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task FolderLink_OfAFolderInARoom_ListsItsContent_OnlyTheFolderIsTheTargetOfTheLink()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Folder Link Content Room");
        var folder = await CreateFolder("Autotest Folder Link Content", room.Id);

        for (var i = 0; i < 2; i++)
        {
            await CreateFile($"Autotest Folder Link Content {i}.docx", folder.Id);
            await CreateFolder($"Autotest Folder Link Content {i}", folder.Id);
        }

        var token = await CreateLinkAsync(folder);
        await SignInAsVisitorAsync(token);

        try
        {
            // Act
            var listing = (await _foldersApi.GetFolderByFolderIdAsync(folder.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

            // Assert
            var files = listing.Files.OfType<FileDto>().ToList();
            var folders = listing.Folders.OfType<FolderDto>().ToList();
            files.Select(f => f.Title).Should().BeEquivalentTo("Autotest Folder Link Content 0.docx", "Autotest Folder Link Content 1.docx");
            folders.Select(f => f.Title).Should().BeEquivalentTo("Autotest Folder Link Content 0", "Autotest Folder Link Content 1");
            files.Should().OnlyContain(f => !string.IsNullOrEmpty(f.RequestToken), "setup: the files are read through the link");
            folders.Should().OnlyContain(f => !string.IsNullOrEmpty(f.RequestToken), "setup: the folders are read through the link");

            listing.Current.External.Should().BeTrue("the link was made for the folder");
            listing.Current.SharedBy.Should().NotBeNull();
            listing.Current.SharedBy.Id.Should().Be(Owner.Id);

            files.Should().OnlyContain(f => f.External == false);
            folders.Should().OnlyContain(f => f.External == false);
            files.Should().OnlyContain(f => f.SharedBy == null);
            folders.Should().OnlyContain(f => f.SharedBy == null);
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }

    [Fact]
    public async Task FolderLink_OfAFolderInARoom_OpensWhatLiesInItAndInAFolderOfIt_SiblingsAndRoomRefused()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Folder Link Scope Room");
        var folder = await CreateFolder("Autotest Folder Link Scope", room.Id);
        var file = await CreateFile("Autotest Folder Link Scope File.docx", folder.Id);
        var inner = await CreateFolder("Autotest Folder Link Scope Inner", folder.Id);
        var deepFile = await CreateFile("Autotest Folder Link Scope Deep File.docx", inner.Id);
        var siblingFile = await CreateFile("Autotest Folder Link Scope Sibling File.docx", room.Id);
        var siblingFolder = await CreateFolder("Autotest Folder Link Scope Sibling", room.Id);

        var token = await CreateLinkAsync(folder);
        await SignInAsVisitorAsync(token);

        try
        {
            // Act
            var fileInfo = (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
            var deepFileInfo = (await _filesApi.GetFileInfoAsync(deepFile.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
            var innerListing = (await _foldersApi.GetFolderByFolderIdAsync(inner.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

            var siblingFileRefusal = await Assert.ThrowsAsync<ApiException>(
                async () => await _filesApi.GetFileInfoAsync(siblingFile.Id, cancellationToken: TestContext.Current.CancellationToken));
            var siblingFolderRefusal = await Assert.ThrowsAsync<ApiException>(
                async () => await _foldersApi.GetFolderByFolderIdAsync(siblingFolder.Id, cancellationToken: TestContext.Current.CancellationToken));
            var roomRefusal = await Assert.ThrowsAsync<ApiException>(
                async () => await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken));

            // Assert
            fileInfo.Title.Should().Be(file.Title);
            fileInfo.Access.Should().Be(FileShare.Read);
            fileInfo.External.Should().BeFalse();
            deepFileInfo.Title.Should().Be(deepFile.Title);
            deepFileInfo.Access.Should().Be(FileShare.Read);
            deepFileInfo.External.Should().BeFalse();
            innerListing.Files.OfType<FileDto>().Select(f => f.Id).Should().Equal(deepFile.Id);
            innerListing.Current.External.Should().BeFalse("the link was made for the folder above this one");

            siblingFileRefusal.ErrorCode.Should().Be(403);
            siblingFolderRefusal.ErrorCode.Should().Be(403);
            roomRefusal.ErrorCode.Should().Be(403);
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }

    private async Task<string> CreateLinkAsync(FolderDto folder)
    {
        var link = (await _foldersApi.SetFolderPrimaryExternalLinkAsync(
            folder.Id,
            new FolderLinkRequest(access: FileShare.Read, title: "Autotest Folder Link"),
            TestContext.Current.CancellationToken)).Response;

        return link.SharedLink.RequestToken;
    }

    /// <summary>Signs the client in as an account that is no member of the room, with the token of the link in the header.</summary>
    private async Task SignInAsVisitorAsync(string token)
    {
        await _filesClient.Authenticate(await InviteContact(EmployeeType.User));
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, token);
    }
}
