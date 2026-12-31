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
/// The statements of the tag reads whose cost must not grow with the portal: the pins of an account, whether it has a
/// "new" mark at all, and the first link of a tag found by name.
/// </summary>
public class TagQueriesTests
{
    [Fact]
    public async Task PinnedFolderIdsAsync_ThePinsOfAnAccount_TakesNoListOfFolders()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(async context => await context.PinnedFolderIdsAsync(1, Guid.NewGuid()).ToListAsync());

        recorded.Parameters.Should().Be(3, "the tenant goes in, and the account as the owner of the tag and as the one who linked it");
        recorded.Sql.Should().Contain("`create_by` = @").And.Contain("`owner` = @").And.NotContain(" IN (");
    }

    /// <summary>
    /// Both conditions start the index of the links: without the tenant the database reads the links of every portal,
    /// and a file that goes to the trash waits for it.
    /// </summary>
    [Fact]
    public async Task DeleteTagsOfEntryAsync_ReadsTheLinksOfTheEntryByTheirIndex()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.DeleteTagsOfEntryAsync(1, "5", FileEntryType.File, TagType.RecentByLink));

        Regex.IsMatch(recorded.Sql, @"FROM `files_tag_link` AS `(\w+)`.*`\1`\.`tenant_id` = @\w+\) AND \(`\1`\.`entry_id` = @\w+\)\) AND \(`\1`\.`entry_type` = @")
            .Should().BeTrue(recorded.Sql);
    }

    /// <summary>
    /// The entry has one tag per account that opened it by a link, and the ids are written into the text of the
    /// statement, so they go to the database in portions; each portion first loses its links to the entry, then the tags
    /// without any link are deleted.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(1000, 1)]
    [InlineData(1001, 2)]
    public async Task DeleteTagsOfEntryAsync_ManyTags_AreDeletedInPortions(int tags, int portions)
    {
        var ids = new DataTable();
        ids.Columns.Add("id", typeof(int));
        for (var i = 1; i <= tags; i++)
        {
            ids.Rows.Add(i);
        }

        var commands = await RecordedFilesCommand.RunAsync(_ => ids, context => context.DeleteTagsOfEntryAsync(1, "5", FileEntryType.File, TagType.RecentByLink));

        commands.Select(c => c.Sql.Split(' ')[0]).Should().Equal(Enumerable.Repeat("DELETE", 2 * portions).Prepend("SELECT"));

        for (var i = 1; i < commands.Count; i += 2)
        {
            commands[i].Sql.Should().Contain("`files_tag_link`").And.Contain("`entry_id` = @");
            commands[i + 1].Sql.Should().Contain("`files_tag`").And.Contain("NOT EXISTS");

            // the tenant, the entry and its type; the ids are in the text
            commands[i].Parameters.Should().Be(3);
            commands[i + 1].Parameters.Should().Be(1);
            IdsInText(commands[i].Sql).Should().Be(Math.Min(1000, tags - (i / 2 * 1000)));
            IdsInText(commands[i + 1].Sql).Should().Be(IdsInText(commands[i].Sql));
        }
    }

    /// <summary>
    /// The read of the bulk removal names the portal on the links and on the tags, and takes the entries as one list.
    /// </summary>
    [Fact]
    public async Task DeleteTagsOfEntriesAsync_ReadsTheTagsOfAllTheEntriesAtOnce()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.DeleteTagsOfEntriesAsync(1, ["5", "6", "7"], FileEntryType.File, TagType.RecentByLink));

        recorded.Sql.Should().StartWith("SELECT");
        Regex.IsMatch(recorded.Sql, @"FROM `files_tag_link` AS `(\w+)`.*INNER JOIN `files_tag` AS `(\w+)`.*`\1`\.`tenant_id` = @.*`\1`\.`entry_id` IN \(.*`\1`\.`entry_type` = @.*`\2`\.`tenant_id` = @.*`\2`\.`flag` = @", RegexOptions.Singleline)
            .Should().BeTrue(recorded.Sql);
    }

    [Fact]
    public async Task DeleteTagsOfEntriesAsync_NoEntries_AsksTheDatabaseNothing()
    {
        var commands = await RecordedFilesCommand.RunAsync(_ => new DataTable(), context => context.DeleteTagsOfEntriesAsync(1, [], FileEntryType.File, TagType.RecentByLink));

        commands.Should().BeEmpty();
    }

    /// <summary>
    /// As for one entry: the ids of the tags go to the database in portions, each portion first loses its links to
    /// the entries of the call, then the tags without any link are deleted. No tag found, no write.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(1000, 1)]
    [InlineData(1001, 2)]
    public async Task DeleteTagsOfEntriesAsync_ManyTags_AreDeletedInPortions(int tags, int portions)
    {
        var ids = new DataTable();
        ids.Columns.Add("id", typeof(int));
        for (var i = 1; i <= tags; i++)
        {
            ids.Rows.Add(i);
        }

        var commands = await RecordedFilesCommand.RunAsync(_ => ids, context => context.DeleteTagsOfEntriesAsync(1, ["5", "6"], FileEntryType.File, TagType.RecentByLink));

        commands.Select(c => c.Sql.Split(' ')[0]).Should().Equal(Enumerable.Repeat("DELETE", 2 * portions).Prepend("SELECT"));

        for (var i = 1; i < commands.Count; i += 2)
        {
            commands[i].Sql.Should().Contain("`files_tag_link`").And.Contain("`tenant_id` = @").And.Contain("`entry_id` IN (").And.Contain("`entry_type` = @");
            commands[i + 1].Sql.Should().Contain("`files_tag`").And.Contain("NOT EXISTS");
            IdsInText(commands[i].Sql).Should().Be(Math.Min(1000, tags - (i / 2 * 1000)));
            IdsInText(commands[i + 1].Sql).Should().Be(IdsInText(commands[i].Sql));
        }
    }

    /// <summary>The number of ids the condition on the tag names: a list, or a single value for one id.</summary>
    private static int IdsInText(string sql)
    {
        var list = Regex.Match(sql, @"`(tag_id|id)` (IN \(|= )(?<ids>\d+(, \d+)*)");
        list.Success.Should().BeTrue(sql);

        return list.Groups["ids"].Value.Split(',').Length;
    }

    [Fact]
    public async Task AnyNewTagAsync_AnAccount_AsksForALinkedTagOfThatAccountOnly()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(context => context.AnyNewTagAsync(1, Guid.NewGuid()));

        recorded.Parameters.Should().Be(2);
        recorded.Sql.Should().Contain("`owner` = @").And.Contain("EXISTS").And.Contain("files_tag_link");
    }

    /// <summary>
    /// A section reports what its own mark counts, so the statement asks for the marks of the folders themselves next to
    /// the marks of the folders and of the files that lie directly in them.
    /// </summary>
    [Fact]
    public async Task NewTagsWithParentsAsync_TheMarksOfTheFoldersThemselves_AreAskedForWithWhatLiesInThem()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(async context => await context.NewTagsWithParentsAsync(1, Guid.NewGuid(), [5, 7], ["5", "7"]).ToListAsync());

        // a link to a folder: one of the folders themselves, or a folder directly in one of them
        Regex.IsMatch(recorded.Sql, @"\(`(\w+)`\.`entry_type` = 1\) AND \(`\1`\.`entry_id` IN \('5', '7'\) OR EXISTS \(\s+SELECT 1\s+FROM `files_folder_tree` AS `(\w+)`\s+WHERE .*`\2`\.`parent_id` IN \(5, 7\)\) AND \(`\2`\.`level` = 1\)")
            .Should().BeTrue(recorded.Sql);

        // a link to a file directly in one of them
        Regex.IsMatch(recorded.Sql, @"\(`\w+`\.`entry_type` = 2\) AND EXISTS \(\s+SELECT 1\s+FROM `files_file` AS `(\w+)`\s+WHERE .*CAST\(`\1`\.`folder_id` AS char\) IN \('5', '7'\)")
            .Should().BeTrue(recorded.Sql);
    }

    [Fact]
    public async Task TagsInfoAsync_TheFirstLinkOfATag_IsLookedUpInThePortalInAFixedOrder()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(async context => await context.TagsInfoAsync(1, ["name"], TagType.Custom).ToListAsync());

        // a row number means that MySQL numbers the whole table of links, of every portal, on each call
        recorded.Sql.Should().NotContain("ROW_NUMBER");

        // the two lookups, of the id of the entry and of its type, have to pick the same link
        Regex.Matches(recorded.Sql, @"`files_tag_link` AS `(\w+)`\s+WHERE \(`\1`\.`tenant_id` = @tenantId\) AND \(`\1`\.`tag_id` = `f`\.`id`\)\s+ORDER BY `\1`\.`entry_id`, `\1`\.`entry_type`\s+LIMIT 1")
            .Should().HaveCount(2);
    }

    /// <summary>
    /// The origins of the entries of a trash page: the ids of the page are compared with the column of the links as
    /// text, next to the portal, in both reads of the links, and the column is not cast. The text of the statement is
    /// what is asserted here; which index MySQL takes for it is not.
    /// </summary>
    [Fact]
    public async Task OriginsDataAsync_ComparesTheIdsOfThePageWithTheColumnAsText()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(async context => await context.OriginsDataAsync(1, ["5", "6"]).ToListAsync());

        Regex.IsMatch(recorded.Sql, @"CAST\(`\w+`\.`entry_id` AS").Should().BeFalse(recorded.Sql);

        // the links are read twice: for the names of the origins and for the entries of each origin
        Regex.Matches(recorded.Sql, @"\(`(\w+)`\.`tenant_id` = @\w+\) AND `\1`\.`entry_id` IN \('5', '6'\)")
            .Should().HaveCount(2, recorded.Sql);
    }

    /// <summary>The warm-up of the precompiled queries calls with no list: the statement is still sent, and asks for nothing.</summary>
    [Fact]
    public async Task OriginsDataAsync_NoListAsTheWarmUpCalls_SendsAStatementThatAsksForNothing()
    {
        var recorded = await RecordedFilesCommand.RecordAsync(async context => await context.OriginsDataAsync(int.MaxValue, null).ToListAsync());

        recorded.Sql.Should().Contain("FALSE");
    }
}
