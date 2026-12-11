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


namespace ASC.Files.Tests.Tests._02_Folders.Read;

/// <summary>
/// A search through the subfolders (<c>GET files/{folderId}</c> with a filter and <c>withSubFolders=true</c>) returns
/// entries that lie in several folders. The access check of each entry works on the chain of its own parent, and the
/// page reads those chains with one query; these cases pin that an entry found by the search carries the rights the
/// listing of its own folder shows for it, for a member whose rights come from the room and for the owner.
/// </summary>
[Trait("Category", "Folders")]
[Trait("Feature", "Listing")]
public class FolderSubtreeSearchRightsTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task SubtreeSearch_AskedByARoomViewer_ShowsEachEntryWithTheRightsOfItsOwnFolderListing()
    {
        // Arrange
        var tree = await CreateTree("Autotest Subtree Viewer");
        var viewer = await InviteMember(EmployeeType.User);
        await InviteToRoom(tree.RoomId, viewer, FileShare.Read);
        await _filesClient.Authenticate(viewer);

        // Act
        var foundFiles = await SearchSubtree(tree.RoomId, FilterType.DocumentsOnly);
        var foundFolders = await SearchSubtree(tree.RoomId, FilterType.FoldersOnly);
        var listed = await ListEachFolder(tree);

        // Assert
        foundFiles.Files.Select(f => f.Id).Should().BeEquivalentTo(tree.FileIds);
        foundFolders.Folders.Select(f => f.Id).Should().BeEquivalentTo(tree.FolderIds);

        foundFiles.Files.Should().AllSatisfy(f => f.Security.Should().BeEquivalentTo(listed.Files[f.Id].Security));
        foundFolders.Folders.Should().AllSatisfy(f => f.Security.Should().BeEquivalentTo(listed.Folders[f.Id].Security));

        foundFiles.Files.Should().AllSatisfy(f => (f.Security.Read, f.Security.Edit, f.Security.Delete).Should().Be((true, false, false)));
        foundFolders.Folders.Should().AllSatisfy(f => (f.Security.Read, f.Security.Create, f.Security.Delete).Should().Be((true, false, false)));
    }

    [Fact]
    public async Task SubtreeSearch_AskedByTheOwner_ShowsEachEntryWithTheRightsOfItsOwnFolderListing()
    {
        // Arrange
        var tree = await CreateTree("Autotest Subtree Owner");

        // Act
        var foundFiles = await SearchSubtree(tree.RoomId, FilterType.DocumentsOnly);
        var foundFolders = await SearchSubtree(tree.RoomId, FilterType.FoldersOnly);
        var listed = await ListEachFolder(tree);

        // Assert
        foundFiles.Files.Select(f => f.Id).Should().BeEquivalentTo(tree.FileIds);
        foundFolders.Folders.Select(f => f.Id).Should().BeEquivalentTo(tree.FolderIds);

        foundFiles.Files.Should().AllSatisfy(f => f.Security.Should().BeEquivalentTo(listed.Files[f.Id].Security));
        foundFolders.Folders.Should().AllSatisfy(f => f.Security.Should().BeEquivalentTo(listed.Folders[f.Id].Security));

        foundFiles.Files.Should().AllSatisfy(f => (f.Security.Read, f.Security.Edit, f.Security.Delete).Should().Be((true, true, true)));
        foundFolders.Folders.Should().AllSatisfy(f => (f.Security.Read, f.Security.Create, f.Security.Delete).Should().Be((true, true, true)));
    }

    /// <summary>
    /// A room with a folder, a folder inside that one and a folder next to the first, and a document in the room and
    /// in each of the three folders: the entries of a search through the room lie in four folders of three depths.
    /// </summary>
    private async Task<Tree> CreateTree(string title)
    {
        var room = await CreateCustomRoom(title);
        var nested = await CreateFolder($"{title} Nested", room.Id);
        var deep = await CreateFolder($"{title} Deep", nested.Id);
        var sibling = await CreateFolder($"{title} Sibling", room.Id);

        var files = new List<int>();

        foreach (var folderId in (int[])[room.Id, nested.Id, deep.Id, sibling.Id])
        {
            files.Add((await CreateFile($"{title} {folderId}.docx", folderId)).Id);
        }

        return new Tree(room.Id, [nested.Id, deep.Id, sibling.Id], files);
    }

    private async Task<(List<FileDto> Files, List<FolderDto> Folders)> SearchSubtree(int folderId, FilterType filterType)
    {
        var page = (await _foldersApi.GetFolderByFolderIdAsync(folderId, filterType: filterType, withSubFolders: true, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return (page.Files.OfType<FileDto>().ToList(), page.Folders.OfType<FolderDto>().ToList());
    }

    /// <summary>The entries of the tree as the listing of the folder each of them lies in shows them.</summary>
    private async Task<(Dictionary<int, FileDto> Files, Dictionary<int, FolderDto> Folders)> ListEachFolder(Tree tree)
    {
        var files = new Dictionary<int, FileDto>();
        var folders = new Dictionary<int, FolderDto>();

        foreach (var folderId in tree.FolderIds.Prepend(tree.RoomId))
        {
            var page = (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;

            foreach (var file in page.Files.OfType<FileDto>())
            {
                files.Add(file.Id, file);
            }

            foreach (var folder in page.Folders.OfType<FolderDto>())
            {
                folders.Add(folder.Id, folder);
            }
        }

        return (files, folders);
    }

    private sealed record Tree(int RoomId, List<int> FolderIds, List<int> FileIds);
}
