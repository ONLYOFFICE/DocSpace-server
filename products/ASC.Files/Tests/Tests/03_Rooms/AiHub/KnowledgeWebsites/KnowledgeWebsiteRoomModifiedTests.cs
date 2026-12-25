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

namespace ASC.Files.Tests.Tests._03_Rooms.AiHub.KnowledgeWebsites;

/// <summary>
/// The date and the author of the last change of a Knowledge room: adding a website moves them, as saving a file in the
/// room does, a refused add and a delete leave them, as deleting a file does. Each test first puts the change of the room into the
/// past by SQL, since the room was created moments before.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteRoomModifiedTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int Failed = 2;

    private static readonly DateTime _past = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    [Fact]
    public async Task Add_ByAContentCreator_MovesTheLastChangeOfTheRoomToThem()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await SetModifiedAsync(roomId, Owner.Id);

        await _filesClient.Authenticate(creator);
        await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        var (modifiedOn, modifiedBy) = await StoredModifiedAsync(roomId);
        modifiedOn.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        modifiedBy.Should().Be(creator.Id);
    }

    [Fact]
    public async Task Add_AddressTheRoomHolds_LeavesTheLastChangeOfTheRoom()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");
        await SetModifiedAsync(roomId, Owner.Id);

        await _filesClient.Authenticate(creator);
        using var response = await AddWebsiteResponseAsync(roomId, "https://203.0.113.1/pricing");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await StoredModifiedAsync(roomId)).Should().Be((_past, Owner.Id));
    }

    [Fact]
    public async Task Delete_LeavesTheLastChangeOfTheRoom()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", creator.Id, Failed);
        await SetModifiedAsync(roomId, creator.Id);

        await DeleteWebsiteAsync(roomId, websiteId);

        (await StoredModifiedAsync(roomId)).Should().Be((_past, creator.Id));
    }

    private async Task SetModifiedAsync(int roomId, Guid modifiedBy)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_folder SET modified_on = @modifiedOn, modified_by = @modifiedBy WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@modifiedOn", _past);
        command.Parameters.AddWithValue("@modifiedBy", modifiedBy.ToString());
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", roomId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    private async Task<(DateTime ModifiedOn, Guid ModifiedBy)> StoredModifiedAsync(int roomId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT modified_on, modified_by FROM files_folder WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", roomId);

        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).Should().BeTrue();

        return (reader.GetDateTime(0), Guid.Parse(Convert.ToString(reader.GetValue(1))!));
    }
}
