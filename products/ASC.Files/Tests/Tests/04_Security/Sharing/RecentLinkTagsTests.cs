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

namespace ASC.Files.Tests.Tests._04_Security.Sharing;

/// <summary>
/// What is left of the marks an external link leaves (<c>RecentByLink</c>: one tag per account and link, linked to every
/// entry the account opened by it) when an entry goes to the trash or a link is revoked: the links of that entry go, and
/// a tag goes with its last link only.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class RecentLinkTagsTests(AspireAppFixture fixture) : FileSecurityInfoTestBase(fixture)
{
    [Fact]
    public async Task DeleteFile_ToTheTrash_DetachesItsMarksAndKeepsTheMarkOfAnotherFile()
    {
        var (first, second, ofFolder, ofFile) = await FilesOpenedByLinksAsync();

        await _filesClient.Authenticate(Owner);
        await DeleteFileAndWait(first, immediately: false);

        (await MarksAsync()).Should().BeEquivalentTo([$"{ofFolder.Id} File {second}"], $"the mark of the link {ofFile.Id} lost its only file");
    }

    [Fact]
    public async Task RevokeFileLink_DeletesTheMarksOfThatLinkOnly()
    {
        var (first, second, ofFolder, ofFile) = await FilesOpenedByLinksAsync();

        await _filesClient.Authenticate(Owner);
        await _filesApi.SetFileExternalLinkAsync(first, new FileLinkRequest(linkId: ofFile.Id, access: FileShare.None), TestContext.Current.CancellationToken);

        (await MarksAsync()).Should().BeEquivalentTo([$"{ofFolder.Id} File {first}", $"{ofFolder.Id} File {second}"]);
    }

    [Fact]
    public async Task RevokeFolderLink_DetachesTheFolderAndKeepsTheMarkOfAFileInIt()
    {
        await _filesClient.Authenticate(Owner);
        var folder = await CreateFolderInMy("Autotest Link Marks", Owner);
        var file = await CreateFile("Autotest Link Marks.docx", folder.Id);
        var link = await FolderLinkAsync(folder.Id);

        await _filesClient.Authenticate(await InviteContact(EmployeeType.User));
        await OpenFolderAsync(link);
        await OpenFileAsync(file.Id, link);

        await _filesClient.Authenticate(await InviteContact(EmployeeType.User));
        await OpenFolderAsync(link);

        (await MarksAsync()).Should().BeEquivalentTo([$"{link.Id} Folder {folder.Id}", $"{link.Id} File {file.Id}", $"{link.Id} Folder {folder.Id}"], "setup");

        await _filesClient.Authenticate(Owner);
        await _foldersApi.SetFolderPrimaryExternalLinkAsync(folder.Id, new FolderLinkRequest(linkId: link.Id, access: FileShare.None), TestContext.Current.CancellationToken);

        (await MarksAsync()).Should().BeEquivalentTo([$"{link.Id} File {file.Id}"], "the mark of the account that opened only the folder lost its only entry");
    }

    /// <summary>One account opens two files of a folder by the link of the folder, another opens the first by its own link.</summary>
    private async Task<(int First, int Second, FileShareLink OfFolder, FileShareLink OfFile)> FilesOpenedByLinksAsync()
    {
        await _filesClient.Authenticate(Owner);
        var folder = await CreateFolderInMy("Autotest Link Marks", Owner);
        var first = (await CreateFile("Autotest Link Marks A.docx", folder.Id)).Id;
        var second = (await CreateFile("Autotest Link Marks B.docx", folder.Id)).Id;
        var ofFolder = await FolderLinkAsync(folder.Id);
        var ofFile = (await _filesApi.SetFileExternalLinkAsync(first, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink;

        await _filesClient.Authenticate(await InviteContact(EmployeeType.User));
        await OpenFileAsync(first, ofFolder);
        await OpenFileAsync(second, ofFolder);

        await _filesClient.Authenticate(await InviteContact(EmployeeType.User));
        await OpenFileAsync(first, ofFile);

        (await MarksAsync()).Should().BeEquivalentTo([$"{ofFolder.Id} File {first}", $"{ofFolder.Id} File {second}", $"{ofFile.Id} File {first}"], "setup");

        return (first, second, ofFolder, ofFile);
    }

    private async Task<FileShareLink> FolderLinkAsync(int folderId)
    {
        return (await _foldersApi.GetFolderPrimaryExternalLinkAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink;
    }

    private async Task OpenFolderAsync(FileShareLink link)
    {
        var data = (await _sharingApi.GetExternalShareDataAsync(link.RequestToken, cancellationToken: TestContext.Current.CancellationToken)).Response;
        data.Status.Should().Be(ExternalShareStatus.Ok, "setup");
    }

    private async Task OpenFileAsync(int fileId, FileShareLink link)
    {
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, link.RequestToken);

        try
        {
            await _filesApi.AddFileToRecentAsync(fileId, TestContext.Current.CancellationToken);
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }

    /// <summary>The marks of the portal as "link type id"; a tag without any link reads as "link - -".</summary>
    private async Task<List<string>> MarksAsync()
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            SELECT CONCAT(t.name, ' ', COALESCE(ELT(l.entry_type, 'Folder', 'File'), '-'), ' ', COALESCE(l.entry_id, '-'))
            FROM files_tag t LEFT JOIN files_tag_link l ON l.tenant_id = t.tenant_id AND l.tag_id = t.id
            WHERE t.tenant_id = @tenant AND t.flag = @recentByLink
            """;
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@recentByLink", (int)TagType.RecentByLink);

        var marks = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            marks.Add(reader.GetString(0));
        }

        return marks;
    }
}
