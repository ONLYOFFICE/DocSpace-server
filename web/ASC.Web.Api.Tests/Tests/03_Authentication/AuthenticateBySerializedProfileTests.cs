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

namespace ASC.Web.Api.Tests.Tests._03_Authentication;

/// <summary>
/// POST /api/2.0/authentication with a <c>serializedProfile</c>, the value a sign-in through an external account
/// carries from its callback to this call. No OAuth provider is configured here, so the value is built the way the
/// callback builds it (<see cref="CarriedLoginProfile"/>). A value written on the portal is read and its account
/// looked up by the email; the accounts of the stand have no activated address, so the call ends at that check with
/// its own message. A value written on another portal, or on none, is refused before any account is looked up.
/// </summary>
[Trait("Category", "Authentication")]
public class AuthenticateBySerializedProfileTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task AuthenticateMe_ProfileWrittenOnThePortal_ReachesTheAccountItsEmailNames()
    {
        // Arrange
        await _webApiClient.Authenticate(null);
        var profile = await SerializeProfileAsync(Owner.Email, TenantId);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _authenticationApi.AuthenticateMeAsync(
                new AuthRequestDto(serializedProfile: profile), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("User with this email is already registered");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuthenticateMe_ProfileWrittenOnAnotherPortalOrOnNone_IsRefusedBeforeAnyAccount(bool onAnotherPortal)
    {
        // Arrange
        await _webApiClient.Authenticate(null);
        int? portal = onAnotherPortal ? TenantId + 1 : null;
        var profile = await SerializeProfileAsync(Owner.Email, portal);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _authenticationApi.AuthenticateMeAsync(
                new AuthRequestDto(serializedProfile: profile), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("User authentication failed");
    }

    private Task<string> SerializeProfileAsync(string email, int? portal)
    {
        return CarriedLoginProfile.WriteAsync(
            Fixture.GetAppHostSetting("core:machinekey"), $"Id→{Guid.NewGuid():N}·APr→google·E→{email}", portal);
    }
}
