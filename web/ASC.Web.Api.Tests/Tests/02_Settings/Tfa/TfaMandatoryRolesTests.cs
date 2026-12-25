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
/// PUT /api/2.0/settings/tfaapp - <c>mandatoryRoles</c>: the accounts of the listed user types pass the second factor
/// from an address of <c>trustedIps</c> too, like the accounts of <c>mandatoryUsers</c> and the members of
/// <c>mandatoryGroups</c>. A role is the exact type of the account: "RoomAdmin" does not take in a DocSpace admin, and
/// the owner counts as a DocSpace admin.
///
/// The requests are raw: the generated SDK does not carry <c>mandatoryRoles</c> until it is regenerated. The trusted
/// ranges match every address, as in <c>TfaTrustedIpsOverrideTests</c>.
/// </summary>
[Trait("Category", "Settings")]
public class TfaMandatoryRolesTests(
    AspireAppFixture fixture)
    : TfaTestBase(fixture)
{
    private const string TfaPath = "api/2.0/settings/tfaapp";

    private static readonly List<string> _anyIpTrustedRanges =
    [
        "0.0.0.0-255.255.255.255",
        "::-ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff"
    ];

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin, EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.RoomAdmin, EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.User, EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.Guest, EmployeeType.User)]
    public async Task MandatoryRoles_OverrideTrustedIps_ForAccountsOfTheListedRoleOnly(EmployeeType role, EmployeeType otherRole)
    {
        // Arrange
        var listed = await InviteMember(role);
        var other = await InviteMember(otherRole);

        using var saved = await PutPolicyAsync(new { type = "App", trustedIps = _anyIpTrustedRanges, mandatoryRoles = new[] { role.ToString() } });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        await _webApiClient.Authenticate(null);
        var listedLogin = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: listed.Email, password: listed.Password), TestContext.Current.CancellationToken);
        var otherLogin = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: other.Email, password: other.Password), TestContext.Current.CancellationToken);

        // Assert
        listedLogin.Response.Token.Should().BeNullOrEmpty("an account of a mandatory role gets no token without the second factor");
        listedLogin.Response.Tfa.Should().BeTrue();
        otherLogin.Response.Tfa.Should().BeFalse("an account of another role is exempt at a trusted address");
        otherLogin.Response.Token.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task MandatoryRoles_DocSpaceAdmin_TakesInTheOwner()
    {
        // Arrange
        using var saved = await PutPolicyAsync(new { type = "App", trustedIps = _anyIpTrustedRanges, mandatoryRoles = new[] { "DocSpaceAdmin" } });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        await _webApiClient.Authenticate(null);
        var ownerLogin = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: Owner.Email, password: Owner.Password), TestContext.Current.CancellationToken);

        // Assert
        ownerLogin.Response.Token.Should().BeNullOrEmpty();
        ownerLogin.Response.Tfa.Should().BeTrue();
    }

    [Fact]
    public async Task MandatoryRoles_Saved_AreListedAndALaterRequestWithoutThemClearsThem()
    {
        // Arrange - the owner is of neither role, so the trusted address still signs the owner in with a password
        using var saved = await PutPolicyAsync(new { type = "App", trustedIps = _anyIpTrustedRanges, mandatoryRoles = new[] { "User", "Guest" } });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act - switching the method on ended the owner's session, so the owner signs in again
        await _webApiClient.Authenticate(Owner, forceRefresh: true);
        var listed = await GetAppMethodAsync();

        using var again = await PutPolicyAsync(new { type = "App", trustedIps = _anyIpTrustedRanges });
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        await _webApiClient.Authenticate(Owner, forceRefresh: true);
        var cleared = await GetAppMethodAsync();

        // Assert
        listed.MandatoryRoles.Should().BeEquivalentTo("User", "Guest");
        cleared.MandatoryRoles.Should().BeEmpty("the list is replaced whole, like the other lists");
    }

    [Fact]
    public async Task MandatoryRoles_DocSpaceAdminListedByAnAdminWhoIsNotTheOwner_IsSavedAndTakesInTheOwner()
    {
        // Arrange - mandatoryUsers refuses an admin who names the owner; a role that takes the owner in is accepted
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _webApiClient.Authenticate(admin);

        // Act
        using var saved = await _webApi.PutAsync(
            TfaPath,
            new { type = "App", trustedIps = _anyIpTrustedRanges, mandatoryRoles = new[] { "DocSpaceAdmin" } },
            TestContext.Current.CancellationToken);

        await _webApiClient.Authenticate(null);
        var ownerLogin = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: Owner.Email, password: Owner.Password), TestContext.Current.CancellationToken);

        // Assert
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        ownerLogin.Response.Token.Should().BeNullOrEmpty();
        ownerLogin.Response.Tfa.Should().BeTrue();
    }

    [Theory]
    [InlineData("""["user"]""")]
    [InlineData("""[4]""")]
    public async Task MandatoryRoles_ATypeNameInAnotherCaseOrItsNumber_IsStoredAsThatType(string roles)
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act - the owner is no User, so the trusted address signs the owner in again with a password
        using var saved = await _webApi.PutRawAsync(
            TfaPath,
            $$"""{"type":"App","trustedIps":["0.0.0.0-255.255.255.255","::-ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff"],"mandatoryRoles":{{roles}}}""",
            TestContext.Current.CancellationToken);
        await _webApiClient.Authenticate(Owner, forceRefresh: true);
        var listed = await GetAppMethodAsync();

        // Assert
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        listed.MandatoryRoles.Should().BeEquivalentTo("User");
    }

    [Theory]
    [InlineData("""["All"]""")]
    [InlineData("""[0]""")]
    [InlineData("""[5]""")]
    [InlineData("""[99]""")]
    [InlineData("""["Owner"]""")]
    [InlineData("""["RoomAdmin, Guest"]""")]
    [InlineData("""["DocSpaceAdmin,RoomAdmin"]""")]
    [InlineData("""["All, User"]""")]
    public async Task MandatoryRoles_NotAUserType_Returns400AndStoresNothing(string roles)
    {
        // Act - a string that joins several names is no type either, also when the joined values add up to one
        using var refused = await _webApi.PutRawAsync(
            TfaPath, $$"""{"type":"App","mandatoryRoles":{{roles}}}""", TestContext.Current.CancellationToken);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetAppMethodAsync()).Enabled.Should().BeFalse("a refused request does not switch the method on");
    }

    [Fact]
    public async Task MandatoryRoles_NotAUserType_OnTheRouteWithALink_Returns400AndStoresNothing()
    {
        // Act
        using var refused = await _webApi.PutRawAsync(
            "api/2.0/settings/tfaappwithlink", """{"type":"App","mandatoryRoles":["All"]}""", TestContext.Current.CancellationToken);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetAppMethodAsync()).Enabled.Should().BeFalse("a refused request does not switch the method on");
    }

    [Fact]
    public async Task MandatoryRoles_OnTheRouteWithALink_GiveACallerOfAListedTypeTheirLinkAtATrustedAddress()
    {
        // Arrange - the owner counts as a DocSpace admin. Without the role the trusted address leaves the caller exempt
        // and the route answers an empty string (TfaOwnerGuardTests.UpdateTfaSettingsLink_AppWithCallerOnTrustedAddress_ReturnsEmptyString)
        await _webApiClient.Authenticate(Owner);

        // Act
        using var saved = await _webApi.PutAsync(
            "api/2.0/settings/tfaappwithlink",
            new { type = "App", trustedIps = _anyIpTrustedRanges, mandatoryRoles = new[] { "DocSpaceAdmin" } },
            TestContext.Current.CancellationToken);

        // Assert
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await _webApi.ReadAsync<string>(saved, TestContext.Current.CancellationToken))
            .Should().NotBeNullOrEmpty("the caller's type is listed, so the trusted address does not exempt them");
    }

    [Fact]
    public async Task MandatoryRoles_StringThatIsNoTypeName_OnTheRouteThatReadsOnlyId_Returns400()
    {
        // Act - PUT settings/tfaappnewapp binds the same body, so its reader refuses the element there too
        using var refused = await _webApi.PutRawAsync(
            "api/2.0/settings/tfaappnewapp", """{"mandatoryRoles":["Owner"]}""", TestContext.Current.CancellationToken);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<HttpResponseMessage> PutPolicyAsync(object body)
    {
        await _webApiClient.Authenticate(Owner);

        return await _webApi.PutAsync(TfaPath, body, TestContext.Current.CancellationToken);
    }

    private async Task<TfaMethod> GetAppMethodAsync()
    {
        using var response = await _webApi.GetAsync(TfaPath, TestContext.Current.CancellationToken);
        var methods = await _webApi.ReadAsync<List<TfaMethod>>(response, TestContext.Current.CancellationToken);

        return methods.Single(m => m.Id == "app");
    }

    private sealed record TfaMethod(string Id, bool Enabled, List<string>? MandatoryRoles);
}
