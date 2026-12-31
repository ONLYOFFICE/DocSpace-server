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

namespace ASC.Core.Common.Tests;

/// <summary>
/// How <c>TagDao.GetNewTagsOfFoldersAsync</c> sorts the marks one statement finds for several folders: the mark of a
/// folder that was asked for goes to that folder, a mark of an entry to the folder the entry lies in. The rows of the
/// statement are given here, no database is asked; the statement itself is in <see cref="TagQueriesTests"/>.
/// </summary>
public class TagDaoNewTagsOfFoldersTests
{
    private const int MyDocuments = 5;
    private const int ArchiveRoot = 9;
    private const int Subfolder = 51;
    private const int File = 70;

    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task MarkOfAnAskedFolder_IsAmongTheMarksOfThatFolder_WithTheMarksOfWhatLiesInIt()
    {
        var contexts = new AnsweredContexts(
            new PlacedMark(1, FileEntryType.Folder, MyDocuments, 3, null),
            new PlacedMark(2, FileEntryType.Folder, Subfolder, 2, MyDocuments),
            new PlacedMark(3, FileEntryType.File, File, 1, MyDocuments),
            new PlacedMark(4, FileEntryType.Folder, ArchiveRoot, 6, null));

        var marks = await CreateDao(contexts).GetNewTagsOfFoldersAsync(_account, [Folder(MyDocuments, FolderType.USER), Folder(ArchiveRoot, FolderType.Archive)]);

        marks.Keys.Should().BeEquivalentTo([MyDocuments, ArchiveRoot]);
        marks[MyDocuments].Select(Read).Should().BeEquivalentTo([
            (1, FileEntryType.Folder, (object)MyDocuments, 3),
            (2, FileEntryType.Folder, (object)Subfolder, 2),
            (3, FileEntryType.File, (object)File, 1)]);
        marks[ArchiveRoot].Select(Read).Should().Equal((4, FileEntryType.Folder, (object)ArchiveRoot, 6));
        contexts.PlacedReads.Should().Be(1);
    }

    /// <summary>A folder asked for together with the folder it lies in: its mark is its own and one of the parent's.</summary>
    [Fact]
    public async Task MarkOfAnAskedFolderThatLiesInAnotherAskedFolder_IsAmongTheMarksOfBoth()
    {
        var contexts = new AnsweredContexts(new PlacedMark(2, FileEntryType.Folder, Subfolder, 2, MyDocuments));

        var marks = await CreateDao(contexts).GetNewTagsOfFoldersAsync(_account, [Folder(MyDocuments, FolderType.USER), Folder(Subfolder, FolderType.DEFAULT)]);

        marks[Subfolder].Select(Read).Should().Equal((2, FileEntryType.Folder, (object)Subfolder, 2));
        marks[MyDocuments].Select(Read).Should().Equal((2, FileEntryType.Folder, (object)Subfolder, 2));
    }

    /// <summary>A file can have the id of an asked folder: its mark is not the mark of that folder.</summary>
    [Fact]
    public async Task MarkOfAFileWithTheIdOfAnAskedFolder_IsNotTheMarkOfThatFolder()
    {
        var contexts = new AnsweredContexts(new PlacedMark(3, FileEntryType.File, ArchiveRoot, 1, MyDocuments));

        var marks = await CreateDao(contexts).GetNewTagsOfFoldersAsync(_account, [Folder(MyDocuments, FolderType.USER), Folder(ArchiveRoot, FolderType.Archive)]);

        marks[ArchiveRoot].Should().BeEmpty();
        marks[MyDocuments].Select(Read).Should().Equal((3, FileEntryType.File, (object)ArchiveRoot, 1));
    }

    private static (int Id, FileEntryType EntryType, object EntryId, int Count) Read(Tag tag)
    {
        return (tag.Id, tag.EntryType, tag.EntryId, tag.Count);
    }

    private static TagDao CreateDao(AnsweredContexts contexts)
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal"));

        // no request: the memo of the owners of "new" tags asks each time, and the contexts answer that the account owns one
        return new TagDao(null!, null!, contexts, tenantManager, null!, null!, null!, null!, null!, null!, null!, null!, null!, new NewTagOwnerMemo(null!), new GetRequestReads(null!));
    }

    private static Folder<int> Folder(int id, FolderType type)
    {
        return new Folder<int>(null!) { Id = id, FolderType = type };
    }

    /// <summary>A row of the statement: a "new" tag of the account, its link to an entry and the folder the entry lies in.</summary>
    private sealed record PlacedMark(int TagId, FileEntryType EntryType, int EntryId, int Count, int? ParentId);

    /// <summary>
    /// Contexts that answer the statement of the marks with the given rows and the question whether the account owns a
    /// "new" tag with a yes; every other read finds nothing. No database is asked.
    /// </summary>
    private sealed class AnsweredContexts(params PlacedMark[] rows) : DbCommandInterceptor, IDbContextFactory<FilesDbContext>
    {
        public int PlacedReads { get; private set; }

        public FilesDbContext CreateDbContext()
        {
            return new FilesDbContext(RecordedFilesCommand.ClosedOptions().AddInterceptors(this).Options);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            var table = new DataTable { Locale = CultureInfo.InvariantCulture };

            if (command.CommandText.StartsWith("SELECT EXISTS", StringComparison.Ordinal))
            {
                table.Columns.Add("exists", typeof(bool));
                table.Rows.Add(true);
            }
            else if (command.CommandText.Contains("AS `ParentId`", StringComparison.Ordinal))
            {
                PlacedReads++;
                FillPlacedMarks(table);
            }

            return new ValueTask<InterceptionResult<DbDataReader>>(InterceptionResult<DbDataReader>.SuppressWithResult(table.CreateDataReader()));
        }

        // the columns in the order the statement selects them: the tag, its link, the folder of the entry
        private void FillPlacedMarks(DataTable table)
        {
            table.Columns.Add("id", typeof(int));
            table.Columns.Add("name", typeof(string));
            table.Columns.Add("owner", typeof(string));
            table.Columns.Add("tenant_id", typeof(int));
            table.Columns.Add("flag", typeof(int));
            table.Columns.Add("link_tenant_id", typeof(int));
            table.Columns.Add("tag_id", typeof(int));
            table.Columns.Add("entry_id", typeof(string));
            table.Columns.Add("entry_type", typeof(int));
            table.Columns.Add("tag_count", typeof(int));
            table.Columns.Add("create_by", typeof(string));
            table.Columns.Add("create_on", typeof(DateTime));
            table.Columns.Add("ParentId", typeof(int));

            foreach (var row in rows)
            {
                table.Rows.Add(row.TagId, "new", _account.ToString(), 1, (int)TagType.New, 1, row.TagId, row.EntryId.ToString(CultureInfo.InvariantCulture), (int)row.EntryType, row.Count,
                    _account.ToString(), DateTime.UnixEpoch, row.ParentId ?? (object)DBNull.Value);
            }
        }
    }
}
