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

namespace ASC.Web.Api.Tests.Tests._07_Migration;

/// <summary>
/// What the import (<c>POST api/2.0/migration/migrate</c>) pushes to open clients: an account created as a Room admin
/// is a paid user, so the portal's paid-user count changes and goes to the quota room, as it does for an invitation by e-mail.
/// </summary>
[Trait("Category", "Migration")]
public class MigrationImportSocketTests(
    AspireAppFixture fixture)
    : MigrationTestBase(fixture)
{
    private const string PaidUsersFeature = "manager";

    /// <summary>
    /// Open (bug 86532): the account is created with no group, which already reads as a Room admin, so adding it to the Room admin
    /// group changes no paid count and sends nothing; the branch after it that sends the count is never reached.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86532")]
    public async Task StartMigration_RoomAdminImported_SendsThePaidUserCount()
    {
        // Arrange
        var email = NewEmail();
        await UploadBackup("nc.zip", new NextcloudBackup().Account("dave", "Dave Import", email).ToZip());
        (await Parse("Nextcloud"))!.Error.Should().BeEmpty();
        await using var socket = await ConnectToQuotaRoomAsync();

        // Act
        var status = await Import(new MigrationApiInfo(migratorName: "Nextcloud", users: [Select("dave", email, EmployeeType.RoomAdmin)]));

        // Assert
        status.Should().NotBeNull();
        status!.Error.Should().BeEmpty();
        status.ParseResult.SuccessedUsers.Should().Be(1);
        await socket.WaitForAsync("s:change-quota-used-value", IsPaidUsers, cancellationToken: Ct);
    }

    /// <summary>The control: a Room admin invited by e-mail sends the paid-user count to the same room.</summary>
    [Fact]
    public async Task InviteUsers_RoomAdmin_SendsThePaidUserCount()
    {
        // Arrange
        await using var socket = await ConnectToQuotaRoomAsync();
        await _peopleClient.Authenticate(Owner);

        // Act
        await _profilesApi.InviteUsersAsync(
            new InviteUsersRequestDto([new UserInvitationRequestDto { Type = EmployeeType.RoomAdmin, Email = NewEmail() }]),
            Ct);

        // Assert - the wait throws when no such event arrives
        await socket.WaitForAsync("s:change-quota-used-value", IsPaidUsers, cancellationToken: Ct);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static bool IsPaidUsers(JsonElement payload) => payload.GetProperty("featureId").GetString() == PaidUsersFeature;

    private async Task<PortalSocket> ConnectToQuotaRoomAsync()
    {
        await Fixture.WaitForSocketHubAsync().WaitAsync(Ct);
        var socket = await Clients.ConnectSocketAsync(Owner, Ct);
        await socket.SubscribeAsync(false, Ct, "quota");

        return socket;
    }
}
