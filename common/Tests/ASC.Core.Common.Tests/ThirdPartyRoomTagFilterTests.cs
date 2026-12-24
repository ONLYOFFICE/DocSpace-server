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
/// The filter of third-party rooms by tag that the DAOs of the connected storages share: the ids, the links and the tags
/// are read for the portal only, not for the whole installation.
/// </summary>
public class ThirdPartyRoomTagFilterTests
{
    private const string RoomId = "webdav-1-room";
    private const string Hash = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FilterByTags_ReadsTheTagsOfThePortalOnly(bool withoutTags)
    {
        var (rooms, commands) = await FilterAsync(RoomId, withoutTags);

        rooms.Should().Equal(RoomId);
        commands.Should().HaveCount(withoutTags ? 2 : 3);
        commands.Should().Contain(c => c.Sql.Contains("`files_tag_link`"));

        foreach (var command in commands)
        {
            // every table of the statement is limited to the portal, a joined one too
            Regex.Count(command.Sql, @"`tenant_id` = @\w+").Should().Be(Regex.Count(command.Sql, @"(FROM|JOIN) `files_"), command.Sql);
        }
    }

    /// <summary>
    /// Whether a room has a tag is asked for that room, so the answer does not read the other tag links of the portal.
    /// </summary>
    [Fact]
    public async Task FilterByTags_WithoutTags_AsksForTheLinksOfTheRoomOnly()
    {
        var (_, commands) = await FilterAsync(RoomId, true);

        var links = commands.Should().ContainSingle(c => c.Sql.Contains("`files_tag_link`")).Subject;
        links.Sql.Should().Contain("EXISTS").And.MatchRegex(@"`entry_id` = @\w+");
    }

    [Fact]
    public async Task FilterByTags_WithoutTags_LeavesOutARoomWithATag()
    {
        var (rooms, _) = await FilterAsync(RoomId, true, hasTag: true);

        rooms.Should().BeEmpty();
    }

    /// <summary>A room gets its row of the id mapping with its first tag or share, so one without a row has no tags.</summary>
    [Fact]
    public async Task FilterByTags_WithoutTags_KeepsARoomThatHasNoMapping()
    {
        const string unmapped = "webdav-2-room";

        var (rooms, commands) = await FilterAsync(unmapped, true);

        rooms.Should().Equal(unmapped);
        commands.Should().NotContain(c => c.Sql.Contains("`files_tag_link`"));
    }

    private static async Task<(List<string> Rooms, List<RecordedCommandException> Commands)> FilterAsync(string roomId, bool withoutTags, bool hasTag = false)
    {
        var rooms = new List<string>();

        var commands = await RecordedFilesCommand.RunAsync(sql => Answer(sql, hasTag), async context =>
        {
            var all = new[] { new Folder<string>(null) { Id = roomId } }.ToAsyncEnumerable();

            rooms = await ThirdPartyProviderDao.FilterByTags(all, withoutTags, ["name"], context, 1).Select(r => r.Id).ToListAsync();
        });

        return (rooms, commands);
    }

    /// <summary>One mapped room with one tag; whether a room has a tag at all is answered with <paramref name="hasTag"/>.</summary>
    private static DataTable Answer(string sql, bool hasTag)
    {
        if (sql.Contains("`files_thirdparty_id_mapping`"))
        {
            return Table([typeof(string), typeof(string), typeof(int)], [Hash, RoomId, 1]);
        }

        if (sql.Contains("EXISTS"))
        {
            return Table([typeof(bool)], [hasTag]);
        }

        if (sql.Contains("JOIN"))
        {
            return new DataTable();
        }

        return sql.Contains("`files_tag_link`")
            ? Table([typeof(int), typeof(int), typeof(string), typeof(int), typeof(int), typeof(string), typeof(DateTime)], [1, 7, Hash, 1, 0, Guid.Empty.ToString(), DateTime.UtcNow])
            : Table([typeof(int), typeof(string), typeof(string), typeof(int), typeof(int)], [7, "name", Guid.Empty.ToString(), 1, 64]);
    }

    private static DataTable Table(Type[] columns, object[] row)
    {
        var table = new DataTable();
        foreach (var column in columns)
        {
            table.Columns.Add(null, column);
        }

        table.Rows.Add(row);

        return table;
    }
}
