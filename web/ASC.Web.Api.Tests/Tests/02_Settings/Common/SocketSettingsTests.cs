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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Common;

/// <summary>
/// GET /api/2.0/settings/socket — reading the socket hub URL. No permission demand on the
/// product side, so every role can read it.
/// </summary>
[Trait("Category", "Settings")]
public class SocketSettingsTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetSocketSettings_Owner_ReturnsSettings()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        var socket = await _commonSettingsApi.GetSocketSettingsAsync(TestContext.Current.CancellationToken);

        // Assert
        socket.StatusCode.Should().Be(200);
        socket.Response.Should().NotBeNull();
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task GetSocketSettings_Member_ReturnsSettings(EmployeeType employeeType)
    {
        // Arrange
        var member = await InviteMember(employeeType);
        await _webApiClient.Authenticate(member);

        // Act
        var socket = await _commonSettingsApi.GetSocketSettingsAsync(TestContext.Current.CancellationToken);

        // Assert
        socket.StatusCode.Should().Be(200);
        socket.Response.Should().NotBeNull();
    }

    /// <summary>
    /// Bug 86124: the url of the socket settings has to contain the hub address the portal settings give as
    /// <c>socketUrl</c>; the TS suite expects it and marks the test as a known failure.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86124")]
    public async Task GetSocketSettings_Owner_ReturnsTheHubUrlThePortalSettingsGive()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        var portal = await _commonSettingsApi.GetPortalSettingsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var socket = await _commonSettingsApi.GetSocketSettingsAsync(TestContext.Current.CancellationToken);

        // Assert
        portal.Response.SocketUrl.Should().NotBeNullOrEmpty();
        socket.Response.Url.Should().Contain(portal.Response.SocketUrl);
    }
}
