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

namespace ASC.Files.Tests.Tests._03_Rooms.NewItems;

/// <summary>
/// Files and folders are numbered separately, so a new file can have the id of a folder it is not in. Its "new" mark
/// must not count in the mark of that folder. It did: the ids and the types of the marked entries were looked up apart.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomNewItemsSameIdTests(
    AspireAppFixture fixture)
    : RoomNewItemsTestBase(fixture)
{
    [Fact]
    public async Task News_FileWithTheIdOfAnotherFolder_DoesNotCountInTheMarkOfThatFolder()
    {
        // Arrange
        var (room, member) = await CreateRoomWithVisitor("Autotest News Same Id", FileShare.Read);
        var section = (await _foldersApi.GetFolderInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response.RootFolderId;

        var first = await CreateFile("Autotest News First.docx", room.Id);
        await PollFileMarkAsync(member, first);
        await MarkFoldersWithNextFileIdsAsync(member, first.Id);

        // Act - the marks of a portal are written one after another, so with the mark of the last file those of the file are complete
        var file = await CreateFile("Autotest News Same Id.docx", room.Id);
        await PollFileMarkAsync(member, file);
        var last = await CreateFile("Autotest News Last.docx", room.Id);
        var marks = await PollFileMarkAsync(member, last);

        // Assert
        marks.Should().Contain($"{member.Id} File {last.Id} 1");
        marks.Should().Contain(m => m.StartsWith($"{member.Id} Folder {file.Id} "), "setup: a folder with the id of the file has a mark");
        marks.Where(m => m.Contains(" Folder ") && !m.EndsWith(" 1"))
            .Should().OnlyContain(m => m.Contains($" Folder {room.Id} ") || m.Contains($" Folder {section} "));
    }

    /// <summary>
    /// Gives the member a mark with the count 1 for each folder id that one of the next 1000 files can get. The API cannot
    /// choose an id, so the rows are written directly.
    /// </summary>
    private async Task MarkFoldersWithNextFileIdsAsync(User member, int fileId)
    {
        await using var db = await Fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken);

        var tags = await db.Tag
            .Where(t => t.TenantId == TenantId && t.Type == TagType.New && t.Owner == member.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        tags.Should().NotBeEmpty("setup: the member has a mark");

        var tagIds = tags.Select(t => t.Id).ToList();
        var marked = (await db.TagLink
            .Where(l => l.TenantId == TenantId && l.EntryType == CoreFileEntryType.Folder && tagIds.Contains(l.TagId))
            .Select(l => new { l.TagId, l.EntryId })
            .ToListAsync(TestContext.Current.CancellationToken))
            .Select(l => (l.TagId, l.EntryId))
            .ToHashSet();

        db.TagLink.AddRange(
            from tag in tags
            from n in Enumerable.Range(1, 1000)
            let entryId = (fileId + n).ToString(CultureInfo.InvariantCulture)
            where !marked.Contains((tag.Id, entryId))
            select new DbFilesTagLink
            {
                TenantId = tag.TenantId,
                TagId = tag.Id,
                EntryType = CoreFileEntryType.Folder,
                EntryId = entryId,
                CreateBy = tag.Owner,
                CreateOn = DateTime.UtcNow,
                Count = 1
            });

        (await db.SaveChangesAsync(TestContext.Current.CancellationToken)).Should().BePositive("setup: the marks are written");
    }

    /// <summary>The stored marks, polled until the member has the one of the file.</summary>
    private async Task<List<string>> PollFileMarkAsync(User member, FileDto file)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var marks = await MarksAsync();

            if (marks.Contains($"{member.Id} File {file.Id} 1") || DateTime.UtcNow >= deadline)
            {
                return marks;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
