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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Tfa;

/// <summary>
/// PUT /api/2.0/settings/tfaapp — updating the portal's two-factor authentication policy: enabling
/// or disabling TFA App, and the field-level validation of the request body.
/// </summary>
[Trait("Category", "Settings")]
public class TfaSettingsUpdateTests(
    AspireAppFixture fixture)
    : TfaTestBase(fixture)
{
    [Fact]
    public async Task UpdateTfaSettings_Owner_EnablesApp_ReturnsTrue()
    {
        // Act
        var result = await _tfaSettingsApi.UpdateTfaSettingsAsync(
            new TfaRequestDto(TfaType.App), TestContext.Current.CancellationToken);

        // Assert
        result.Response.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateTfaSettings_Owner_DisablesTfa_Returns200()
    {
        // Act
        var result = await _tfaSettingsApi.UpdateTfaSettingsWithHttpInfoAsync(
            new TfaRequestDto(TfaType.None), TestContext.Current.CancellationToken);

        // Assert
        result.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // Docs: PUT /settings/tfaapp returns 405 "SMS settings are not available" when no SMS provider
    // is configured. Live API returns 403 instead.
    [Trait("Bug", "82970")]
    [Fact]
    public async Task UpdateTfaSettings_NoSmsProviderConfigured_ShouldReturn405()
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _tfaSettingsApi.UpdateTfaSettingsAsync(
                new TfaRequestDto(TfaType.Sms), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(405);
    }

    /// <summary>
    /// A number outside the enum used to be taken as None: the call answered 200 false and switched
    /// two-factor authentication off for the whole portal. It is refused with 400 now, and the policy
    /// stays as it was.
    /// </summary>
    // The DTO's Type is a plain enum, so an out-of-range value isn't a value the typed
    // constructor can reject client-side — it's an ordinary int on the wire, so this stays a typed
    // call via an explicit cast. 3 and -1 are the first values past each end of 0, 1, 2.
    [Theory]
    [InlineData(3)]
    [InlineData(-1)]
    [InlineData(99)]
    public async Task UpdateTfaSettings_OutOfRangeType_Returns400AndKeepsThePolicy(int type)
    {
        // Arrange: switching the method on signs every session out, so the owner signs in again with a code
        await EnableTfaAppAsync();
        await LinkTfaAppAsync(Owner);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _tfaSettingsApi.UpdateTfaSettingsAsync(
                new TfaRequestDto((TfaType)type), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);

        var settings = (await _tfaSettingsApi.GetTfaSettingsAsync(TestContext.Current.CancellationToken)).Response;
        settings.Should().ContainSingle(s => s.Id == "app").Which.Enabled.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateTfaSettings_NonExistentMandatoryUsersId_IsIgnored_ReturnsFalse()
    {
        // Act
        var result = await _tfaSettingsApi.UpdateTfaSettingsAsync(
            new TfaRequestDto(TfaType.None, mandatoryUsers: [Guid.Empty]), TestContext.Current.CancellationToken);

        // Assert
        result.Response.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateTfaSettings_NonExistentMandatoryGroupsId_IsIgnored_ReturnsFalse()
    {
        // Act
        var result = await _tfaSettingsApi.UpdateTfaSettingsAsync(
            new TfaRequestDto(TfaType.None, mandatoryGroups: [Guid.Empty]), TestContext.Current.CancellationToken);

        // Assert
        result.Response.Should().BeFalse();
    }

    /// <summary>
    /// A body without <c>type</c> used to bind as None: the call answered 200 false and switched two-factor
    /// authentication off for the whole portal. It is refused with 400 now, on both routes, and the policy stays as
    /// it was.
    /// </summary>
    // The typed constructor always sends type, so the body without it goes raw.
    [Theory]
    [InlineData("api/2.0/settings/tfaapp")]
    [InlineData("api/2.0/settings/tfaappwithlink")]
    public async Task UpdateTfaSettings_WithoutType_Returns400AndKeepsThePolicy(string route)
    {
        // Arrange: switching the method on signs every session out, so the owner signs in again with a code
        await EnableTfaAppAsync();
        await LinkTfaAppAsync(Owner);

        // Act
        using var response = await _webApi.PutAsync(
            route,
            new { mandatoryUsers = Array.Empty<string>() },
            TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var settings = (await _tfaSettingsApi.GetTfaSettingsAsync(TestContext.Current.CancellationToken)).Response;
        settings.Should().ContainSingle(s => s.Id == "app").Which.Enabled.Should().BeTrue();
    }

    // The typed model sends the number, so the name of the method goes raw. The web client sends the lower-case name
    // to tfaappwithlink.
    [Theory]
    [InlineData("api/2.0/settings/tfaapp", "App")]
    [InlineData("api/2.0/settings/tfaappwithlink", "app")]
    public async Task UpdateTfaSettings_TypeAsMethodName_SwitchesTheMethodOn(string route, string type)
    {
        // Act
        using var response = await _webApi.PutAsync(route, new { type }, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);

        // Switching the method on signs every session out, so the owner signs in again with a code
        await LinkTfaAppAsync(Owner);
        var settings = (await _tfaSettingsApi.GetTfaSettingsAsync(TestContext.Current.CancellationToken)).Response;
        settings.Should().ContainSingle(s => s.Id == "app").Which.Enabled.Should().BeTrue();
    }

    // mandatoryUsers is typed List<Guid> — a malformed id ("not-a-guid") is a value the typed
    // constructor cannot carry at all, so this goes raw.
    [Fact]
    public async Task UpdateTfaSettings_MalformedMandatoryUsersId_ReturnsValidationError()
    {
        // Act
        using var response = await _webApi.PutAsync(
            "api/2.0/settings/tfaapp",
            new { type = 0, mandatoryUsers = new[] { "not-a-guid" } },
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body.Should().Contain("$.mandatoryUsers[0]");
    }

    // BUG 82994: a malformed trustedIps entry used to be accepted with no format validation (200)
    // and stored as-is; every subsequent login attempt by any user on the portal then crashed with
    // 500 (System.FormatException) when TfaEnabledForUserAsync tried to parse it as an IP. The
    // entry is now rejected on write, so nothing unparseable can reach the login path and login
    // keeps working.
    [Trait("Bug", "82994")]
    [Fact]
    public async Task UpdateTfaSettings_MalformedTrustedIpsEntry_ShouldNotCrashSubsequentLogin()
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _tfaSettingsApi.UpdateTfaSettingsAsync(
                new TfaRequestDto(TfaType.App, trustedIps: ["not-an-ip"]), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);

        await _webApiClient.Authenticate(null);
        var login = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: Owner.Email, password: Owner.Password), TestContext.Current.CancellationToken);

        login.Response.Should().NotBeNull();
        login.Response.Token.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task UpdateTfaSettings_MandatoryUser_ForcesTfaSetupOnLogin()
    {
        // Arrange
        var mandatory = await InviteContact(EmployeeType.User);
        await EnableTfaAppAsync(mandatoryUsers: [mandatory.Id]);

        // Act
        await _webApiClient.Authenticate(null);
        var login = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: mandatory.Email, password: mandatory.Password), TestContext.Current.CancellationToken);

        // Assert
        login.Response.Tfa.Should().BeTrue();
        login.Response.TfaKey.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task UpdateTfaSettings_DocSpaceAdmin_EnablesApp_ReturnsTrue()
    {
        // Arrange
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _webApiClient.Authenticate(admin);

        // Act
        var result = await _tfaSettingsApi.UpdateTfaSettingsAsync(
            new TfaRequestDto(TfaType.App), TestContext.Current.CancellationToken);

        // Assert
        result.Response.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateTfaSettings_DocSpaceAdmin_DisablesTfa_Returns200()
    {
        // Arrange
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _webApiClient.Authenticate(admin);

        // Act
        var result = await _tfaSettingsApi.UpdateTfaSettingsWithHttpInfoAsync(
            new TfaRequestDto(TfaType.None), TestContext.Current.CancellationToken);

        // Assert
        result.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UpdateTfaSettings_EnablingApp_InvalidatesOwnersOwnToken()
    {
        // Arrange
        await EnableTfaAppAsync();

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _tfaSettingsApi.GetTfaSettingsAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
    }

    // Confirmed live: this isn't a self-invalidation of just the caller's own token — it's a
    // portal-wide security-stamp reset. An already-authenticated DocSpaceAdmin who never touched
    // TFA settings gets logged out too, purely as a side effect of the Owner's action.
    [Fact]
    public async Task UpdateTfaSettings_EnablingApp_InvalidatesEveryPortalSession()
    {
        // Arrange
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _webApiClient.Authenticate(admin);
        var before = await _tfaSettingsApi.GetTfaSettingsWithHttpInfoAsync(TestContext.Current.CancellationToken);
        before.StatusCode.Should().Be(HttpStatusCode.OK);

        await EnableTfaAppAsync();

        // Act
        await _webApiClient.Authenticate(admin);
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _tfaSettingsApi.GetTfaSettingsAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
    }
}
