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


namespace ASC.Data.Backup.Tests.Tests.Restore;

/// <summary>
/// Routes of the backup controller that are not in the published contract: the hidden
/// <c>GET backup/backuptmp</c>, and <c>cancelrestore</c>, whose action is commented out, so a restore
/// cannot be cancelled through the API.
/// </summary>
public class BackupUnpublishedRoutesTests(
    AspireAppFixture fixture)
    : BackupPermissionsTests(fixture)
{
    [Fact]
    public async Task GetBackupTmp_Owner_ReturnsTheTemporaryFolder()
    {
        // Act
        using var response = await _backup.GetAsync("api/2.0/backup/backuptmp", TestContext.Current.CancellationToken);
        var folder = await _backup.ReadAsync<string>(response, TestContext.Current.CancellationToken);

        // Assert
        folder.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task GetBackupTmp_Anonymous_ReturnsUnauthorized()
    {
        // Arrange
        await _backupClient.Authenticate(null);

        // Act
        using var response = await _backup.GetAsync("api/2.0/backup/backuptmp", TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(401);
    }

    /// <summary>
    /// The route checked no right and gave any signed-in member the absolute path of the worker's temporary folder.
    /// It now takes the right to manage backups, as the other backup calls do.
    /// </summary>
    [Theory]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.Guest)]
    public async Task GetBackupTmp_MemberWithoutBackupRight_Returns403(EmployeeType employeeType)
    {
        // Arrange
        await AuthenticateAsMemberAsync(employeeType);

        // Act
        using var response = await _backup.GetAsync("api/2.0/backup/backuptmp", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(403, body);
        body.Should().Contain(AccessDenied);
    }

    [Fact]
    public async Task CancelRestore_IsNotARoute()
    {
        // Act
        using var response = await _backup.PostRawAsync("api/2.0/backup/cancelrestore", "", TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(404);
        await ExpectRestoreNotStartedAsync();
    }
}
