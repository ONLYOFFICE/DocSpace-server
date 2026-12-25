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

namespace ASC.Files.Tests.Tests._03_Rooms;

/// <summary>
/// A custom tag of another portal linked to the entry id of a room of this one. The API does not produce such a link, so
/// it is written to the database; disposing deletes the tag and the link.
/// </summary>
internal sealed class ForeignTagLink : IAsyncDisposable
{
    private readonly AspireAppFixture _fixture;
    private readonly string _entryId;

    private ForeignTagLink(AspireAppFixture fixture, string entryId)
    {
        _fixture = fixture;
        _entryId = entryId;
    }

    public string Name { get; } = $"Foreign{Guid.NewGuid():N}";

    /// <summary>Links a tag to an internal room.</summary>
    public static Task<ForeignTagLink> CreateAsync(AspireAppFixture fixture, int tenantId, int roomId)
    {
        return CreateAsync(fixture, tenantId, roomId.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Links a tag to a third-party room, which has to be tagged or shared before: a link names its hashed id.</summary>
    public static async Task<ForeignTagLink> CreateForThirdPartyAsync(AspireAppFixture fixture, int tenantId, string roomId)
    {
        await using var connection = await fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT hash_id FROM files_thirdparty_id_mapping WHERE id = @room;";
        command.Parameters.AddWithValue("@room", roomId);

        var hash = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
        hash.Should().NotBeNullOrEmpty();

        return await CreateAsync(fixture, tenantId, hash!);
    }

    public async ValueTask DisposeAsync()
    {
        await ExecuteAsync(
            """
            DELETE l FROM files_tag_link l JOIN files_tag t ON t.id = l.tag_id WHERE t.name = @tag;
            DELETE FROM files_tag WHERE name = @tag;
            """,
            0);
    }

    private static async Task<ForeignTagLink> CreateAsync(AspireAppFixture fixture, int tenantId, string entryId)
    {
        var link = new ForeignTagLink(fixture, entryId);

        await link.ExecuteAsync(
            """
            INSERT INTO files_tag (tenant_id, name, owner, flag) SELECT MIN(id), @tag, @owner, @custom FROM tenants_tenants WHERE id > 0 AND id <> @tenant;
            INSERT INTO files_tag_link (tenant_id, tag_id, entry_type, entry_id, create_by, create_on, tag_count)
            SELECT tenant_id, id, 1, @entry, @owner, UTC_TIMESTAMP(), 0 FROM files_tag WHERE id = LAST_INSERT_ID();
            """,
            tenantId);

        return link;
    }

    private async Task ExecuteAsync(string sql, int tenantId)
    {
        await using var connection = await _fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@tenant", tenantId);
        command.Parameters.AddWithValue("@tag", Name);
        command.Parameters.AddWithValue("@owner", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@custom", (int)TagType.Custom);
        command.Parameters.AddWithValue("@entry", _entryId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(2);
    }
}
