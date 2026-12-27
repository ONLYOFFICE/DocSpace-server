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

namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// A change is decided on the role as stored, also when this process still has the earlier one in its cache: a recovery
/// administrator who was demoted and an owner who gave the portal away change nothing. Another process made the change,
/// so it is written in the database here.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryStoredRoleTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Theory]
    [InlineData("create")]
    [InlineData("list")]
    [InlineData("member")]
    [InlineData("owner")]
    public async Task ADemotedAdministrator_WhomTheCacheStillHas_Is403_AndChangesNothing(string route)
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: route is "member" or "owner");
        var successor = await KeyedMember(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(scene.RoomOwner);
        if (route == "owner")
        {
            await InviteToRoom(scene.RoomId, successor, FileShare.RoomManager);
        }

        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);
        await _filesClient.Authenticate(admin);
        RecoveryCaller = admin;
        (await ReadAdmins()).UserIds.Should().Equal(admin.Id);

        await ExecuteSql($"UPDATE core_usergroup SET removed = 1 WHERE tenant = {TenantId} AND userid = '{admin.Id}';");

        (await StatusOf()).Should().Be(403);
        (await StoredAdmins()).Should().Equal(admin.Id);
        (await Scalar($"SELECT COUNT(*) FROM files_security WHERE tenant_id = {TenantId} AND entry_id = '{scene.RoomId}' AND subject = '{successor.Id}';"))
            .Should().Be(route == "owner" ? "1" : "0");
        (await Scalar($"SELECT create_by FROM files_folder WHERE id = {scene.RoomId};")).Should().Be(scene.RoomOwner.Id.ToString());
        if (route == "create")
        {
            await _filesClient.Authenticate(Owner);
            (await RecoveryKeyInSettings()).Should().BeNull();
        }

        async Task<int> StatusOf() => route switch
        {
            "create" => (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status,
            "list" => (await SetAdmins()).Status,
            "member" => (await AddRecoveryMember(scene.RoomId, successor.Id, FileShare.Read)).Status,
            _ => await AssignOwner(scene.RoomId, successor.Id)
        };
    }

    [Fact]
    public async Task AFormerPortalOwner_WhomTheCacheStillHas_Is403_AndCreatesNoKey()
    {
        var next = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await ReadAdmins()).OwnerId.Should().Be(Owner.Id);

        await ExecuteSql($"UPDATE tenants_tenants SET owner_id = '{next.Id}' WHERE id = {TenantId};");

        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(403);
        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    private async Task<int> AssignOwner(int roomId, Guid userId)
    {
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Put, $"api/2.0/privacyroom/recoveryKey/rooms/{roomId}/owner", JsonSerializer.Serialize(new { userId }));

        return (int)response.StatusCode;
    }
}
