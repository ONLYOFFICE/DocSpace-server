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

namespace ASC.Files.Tests.Tests._03_Rooms.ThirdParty;

/// <summary>
/// The tag filters of <c>GET /files/rooms</c> over rooms on a connected storage, for the two queries that read them: an
/// administrator's listing and that of a member who is no administrator.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Requires", "Nextcloud")]
public class ThirdPartyRoomTagFilterTests(AspireAppFixture fixture) : ThirdPartyTestBase(fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetRoomsFolder_TagFilters_SplitTheTaggedAndTheUntaggedThirdPartyRoom(bool asMember)
    {
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var tag = $"Tag{Guid.NewGuid():N}";
        var (_, _, tagged) = await CreateNextcloudRoom(UniqueTitle("TP Tagged"));
        var (_, _, untagged) = await CreateNextcloudRoom(UniqueTitle("TP Untagged"));
        await _roomsApi.AddRoomTagsAsync(tagged, new BatchTagsRequestDto([tag]), TestContext.Current.CancellationToken);

        if (asMember)
        {
            var member = await InviteContact(EmployeeType.User);
            await ShareWithAsync(tagged, member);
            await ShareWithAsync(untagged, member);
            await _filesClient.Authenticate(member);
        }

        var all = await ListRoomIdsAsync();
        var withoutTags = await ListRoomIdsAsync(withoutTags: true);
        var byTag = await ListRoomIdsAsync(tag: tag);

        using var scope = new AssertionScope();
        all.Should().BeEquivalentTo(tagged, untagged);
        withoutTags.Should().Equal(untagged);
        byTag.Should().Equal(tagged);
    }

    /// <summary>
    /// A tag link of another portal with the entry id of the room, which the API does not produce and is written to the
    /// database here, neither finds nor hides the room.
    /// </summary>
    [Fact]
    public async Task GetRoomsFolder_TagLinkOfAnotherPortal_IsNotCountedForAThirdPartyRoom()
    {
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var (_, _, roomId) = await CreateNextcloudRoom(UniqueTitle("TP Foreign Tag"));
        var tag = $"Foreign{Guid.NewGuid():N}";
        // the share gives the room the hashed id that a tag link names
        await ShareWithAsync(roomId, await InviteContact(EmployeeType.User));
        await LinkForeignTagAsync(roomId, tag);

        var withoutTags = await ListRoomIdsAsync(withoutTags: true);
        var byTag = await ListRoomIdsAsync(tag: tag);

        using var scope = new AssertionScope();
        withoutTags.Should().Equal(roomId);
        byTag.Should().BeEmpty();
    }

    private async Task ShareWithAsync(string roomId, User member)
    {
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = member.Id, Access = FileShare.Read }], Notify = false },
            TestContext.Current.CancellationToken);
    }

    private async Task<List<string>> ListRoomIdsAsync(bool? withoutTags = null, string? tag = null)
    {
        var rooms = (await _roomsApi.GetRoomsFolderAsync(
            withoutTags: withoutTags,
            tags: tag == null ? null : JsonSerializer.Serialize(new[] { tag }),
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        return (rooms.Folders ?? []).OfType<ThirdPartyFolderDto>().Select(f => f.Id).ToList();
    }

    private async Task LinkForeignTagAsync(string roomId, string tag)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO files_tag (tenant_id, name, owner, flag) SELECT MIN(id), @tag, @owner, @custom FROM tenants_tenants WHERE id > 0 AND id <> @tenant;
            INSERT INTO files_tag_link (tenant_id, tag_id, entry_type, entry_id, create_by, create_on, tag_count)
            SELECT t.tenant_id, t.id, 1, m.hash_id, @owner, UTC_TIMESTAMP(), 0 FROM files_tag t JOIN files_thirdparty_id_mapping m ON m.id = @room WHERE t.id = LAST_INSERT_ID();
            """;
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@tag", tag);
        command.Parameters.AddWithValue("@owner", Guid.NewGuid().ToString());
        command.Parameters.AddWithValue("@custom", (int)TagType.Custom);
        command.Parameters.AddWithValue("@room", roomId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(2);
    }
}
