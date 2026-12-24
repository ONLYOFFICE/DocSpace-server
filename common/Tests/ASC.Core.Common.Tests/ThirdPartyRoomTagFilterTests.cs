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
/// The filter of third-party rooms by tag, in the two copies the DAOs have: the ids, the links and the tags are read for
/// the portal only, not for the whole installation.
/// </summary>
public class ThirdPartyRoomTagFilterTests
{
    private const string RoomId = "webdav-1-room";
    private const string Hash = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task FilterByTags_ReadsTheTagsOfThePortalOnly(bool ofProviderDao, bool withoutTags)
    {
        var rooms = new List<string>();

        var commands = await RecordedFilesCommand.RunAsync(Answer, async context =>
        {
            var all = new[] { new Folder<string>(null) { Id = RoomId } }.ToAsyncEnumerable();
            var filtered = ofProviderDao
                ? ProviderDaoFilter.Filter(all, withoutTags, ["name"], context, 1)
                : new FolderDaoFilter().Filter(all, withoutTags, ["name"], context, 1);

            rooms = await filtered.Select(r => r.Id).ToListAsync();
        });

        rooms.Should().Equal(RoomId);
        commands.Should().HaveCount(withoutTags ? 2 : 3);
        commands.Should().Contain(c => c.Sql.Contains("`files_tag_link`"));

        foreach (var command in commands)
        {
            Regex.IsMatch(command.Sql, @"`tenant_id` = @\w+").Should().BeTrue(command.Sql);
        }
    }

    /// <summary>One mapped room with one tag; a question for a tag of a room without tags is answered with none.</summary>
    private static DataTable Answer(string sql)
    {
        if (sql.Contains("`files_thirdparty_id_mapping`"))
        {
            return Table([typeof(string), typeof(string), typeof(int)], [Hash, RoomId, 1]);
        }

        if (sql.Contains("EXISTS"))
        {
            return Table([typeof(bool)], [false]);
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

    private abstract class ProviderDaoFilter : ThirdPartyProviderDao
    {
        public static IAsyncEnumerable<Folder<string>> Filter(IAsyncEnumerable<Folder<string>> rooms, bool withoutTags, IEnumerable<string> tags, FilesDbContext context, int tenantId)
        {
            return FilterByTags(rooms, withoutTags, tags, context, tenantId);
        }
    }

    private sealed class FolderDaoFilter : BaseFolderDao
    {
        public IAsyncEnumerable<Folder<string>> Filter(IAsyncEnumerable<Folder<string>> rooms, bool withoutTags, IEnumerable<string> tags, FilesDbContext context, int tenantId)
        {
            return FilterByTags(rooms, withoutTags, tags, context, tenantId);
        }
    }
}
