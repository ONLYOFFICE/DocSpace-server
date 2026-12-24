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

namespace ASC.Files.Tests.Tests._02_Folders.Favorites;

/// <summary>
/// The listings that find portal files and folders by their tags (Favorites, Recent, the origin of trashed entries),
/// for a user who also has a tag on an entry of a third-party storage. The id of such an entry is a hash, not a number:
/// PostgreSQL refuses to cast it, so one such tag made the whole listing fail there.
/// </summary>
[Trait("Category", "Folders")]
[Trait("Feature", "Favorites")]
public class ThirdPartyTagLinkListingTests(
    AspireAppFixture fixture)
    : FavoritesTestBase(fixture)
{
    [Fact]
    public async Task GetFavorites_WithAThirdPartyFavorite_StillReturnsThePortalFileAndFolder()
    {
        // Arrange
        var file = await CreateFileInMy("Autotest Third-Party Favorite.docx", Owner);
        var folder = await CreateFolderInMy("Autotest Third-Party Favorite Folder", Owner);
        await ToggleFavorite(file.Id);
        await AddFoldersToFavorites(folder.Id);
        await PollFavorites(f => f.Files.Any(r => r.Title == file.Title) && f.Folders.Any(r => r.Title == folder.Title));

        await AddThirdPartyLinksToTagsOfAsync(file.Id);
        await AddThirdPartyLinksToTagsOfAsync(folder.Id);

        // Act
        var favorites = await GetFavorites();

        // Assert
        favorites.Files.Should().ContainSingle(r => r.Title == file.Title);
        favorites.Folders.Should().ContainSingle(r => r.Title == folder.Title);
    }

    [Fact]
    public async Task GetRecent_WithAThirdPartyRecentFile_StillReturnsThePortalFile()
    {
        // Arrange
        var file = await CreateFileInMy("Autotest Third-Party Recent.docx", Owner);
        await _filesApi.AddFileToRecentAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken);

        await AddThirdPartyLinksToTagsOfAsync(file.Id);

        // Act
        var recent = (await _foldersApi.GetRecentFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        recent.Files.Should().ContainSingle(r => r.Title == file.Title);
    }

    [Fact]
    public async Task GetTrash_WithATaggedThirdPartyEntryInThePortal_StillNamesTheOriginOfTheFile()
    {
        // Arrange
        var folder = await CreateFolderInMy("Autotest Third-Party Origin", Owner);
        var file = await CreateFile("Autotest Third-Party Origin.docx", folder.Id);
        await DeleteFileToTrash(file.Id);

        await AddThirdPartyLinksToTagsOfAsync(file.Id);

        // Act
        var trash = (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        trash.Files.OfType<FileDto>().Should().ContainSingle(r => r.Title == file.Title).Which.OriginTitle.Should().Be(folder.Title);
    }

    /// <summary>
    /// Puts every tag of the given portal entry on a third-party entry as well, the row a tag set through a connected
    /// storage leaves. Written to the database: a connected storage needs an account the stand does not have.
    /// </summary>
    private async Task AddThirdPartyLinksToTagsOfAsync(int entryId)
    {
        await using var db = await Fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken);

        var id = entryId.ToString();
        var links = await db.TagLink
            .AsNoTracking()
            .Where(r => r.TenantId == TenantId && r.EntryId == id)
            .ToListAsync(TestContext.Current.CancellationToken);

        links.Should().NotBeEmpty("the tag of the portal entry is what the third-party link is added to");

        foreach (var link in links)
        {
            link.EntryId = Guid.NewGuid().ToString("N");
            db.TagLink.Add(link);
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
