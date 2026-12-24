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

namespace ASC.Files.Tests.Tests._03_Rooms.Listing;

/// <summary>
/// The tag filters of a rooms list look at the tag links of the portal only: a link of another portal with the same entry
/// id, which the API does not produce and is written to the database here, neither finds nor hides a room.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomsFolderForeignTagTests(AspireAppFixture fixture) : RoomsFolderTestBase(fixture)
{
    [Fact]
    public async Task GetRoomsFolder_TagLinkOfAnotherPortal_IsNotCounted()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Foreign Tag");
        var tag = $"Foreign{Guid.NewGuid():N}";
        await LinkForeignTagAsync(room.Id, tag);

        var byTag = await ListRoomsAsync(tags: JsonSerializer.Serialize(new[] { tag }));
        var withoutTags = await ListRoomsAsync(withoutTags: true);

        using var both = new AssertionScope();
        byTag.Folders.Should().BeEmpty();
        withoutTags.Folders.Select(f => f.Id).Should().Contain(room.Id);
    }

    private async Task LinkForeignTagAsync(int roomId, string tag)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO files_tag (tenant_id, name, owner, flag) SELECT MIN(id), @tag, @owner, @custom FROM tenants_tenants WHERE id > 0 AND id <> @tenant;
            INSERT INTO files_tag_link (tenant_id, tag_id, entry_type, entry_id, create_by, create_on, tag_count)
            SELECT tenant_id, id, 1, @room, @owner, UTC_TIMESTAMP(), 0 FROM files_tag WHERE id = LAST_INSERT_ID();
            """;
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@tag", tag);
        command.Parameters.AddWithValue("@owner", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@custom", (int)TagType.Custom);
        command.Parameters.AddWithValue("@room", roomId.ToString(CultureInfo.InvariantCulture));

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(2);
    }
}
