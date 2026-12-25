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
/// The address of the caller is decided by the portal, not by a header the caller writes (SEC-008, SEC-009). Two things
/// of the first login step depend on it: the two-factor step is skipped for the addresses on <c>trustedIps</c>, and a
/// failed login is counted against the account. The tests send the headers on the first step and look at what the
/// portal does. The <c>...InTheQuery...</c> tests name the address in the <c>request-x-real-ip</c> query parameter
/// instead, which the document server's callback URL carries; the portal takes it only from a verified callback.
///
/// Only <c>request-x-real-ip</c> and <c>X-Real-IP</c> are tried. <c>X-Forwarded-For</c> of the TS suite is left out on
/// purpose: the test client reaches the service over the loopback, which the services trust as the proxy
/// (<c>forwardedHeadersOptions:knownProxies</c>, see <c>IpRestrictionsEnforcementTests</c>), so on this stack the header
/// is the caller's address by configuration and the TS expectation cannot hold. The "real address on trustedIps skips
/// the second factor" control of the TS suite is covered by <c>TfaTrustedIpsOverrideTests</c>.
/// </summary>
[Trait("Category", "Authentication")]
public class AuthenticationSpoofedIpTests(
    AspireAppFixture fixture)
    : _02_Settings.Tfa.TfaTestBase(fixture)
{
    // TEST-NET-3 (RFC 5737): never the caller's address, never routable.
    private const string ForeignTrustedIp = "203.0.113.7";

    public static TheoryData<string> SpoofHeaders => ["request-x-real-ip", "X-Real-IP"];

    [Theory]
    [MemberData(nameof(SpoofHeaders))]
    public async Task AuthenticateMe_TrustedAddressNamedOnlyInAHeader_DoesNotSkipTheSecondFactor(string header)
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        await EnableTfaAppAsync(trustedIps: [ForeignTrustedIp]);
        await _webApiClient.Authenticate(null);

        var plain = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: member.Email, password: member.Password), TestContext.Current.CancellationToken);
        plain.Response.Tfa.Should().BeTrue("control: the real address is not on the list");
        plain.Response.Token.Should().BeNullOrEmpty();

        // Act
        _webApiClient.DefaultRequestHeaders.Add(header, ForeignTrustedIp);
        var spoofed = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: member.Email, password: member.Password), TestContext.Current.CancellationToken);

        // Assert: the token first, it is the thing that must never appear
        spoofed.Response.Token.Should().BeNullOrEmpty("no token without the second factor");
        spoofed.Response.Tfa.Should().BeTrue("the second factor is still asked");
    }

    [Fact]
    public async Task AuthenticateMe_FailedLoginsFromDifferentHeaderAddresses_StillLockTheAccount()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        var attemptCount = (await _loginSettingsApi.GetLoginSettingsAsync(TestContext.Current.CancellationToken)).Response.AttemptCount;
        attemptCount.Should().BePositive();

        // The lockout is per account: a fresh user, never the owner
        var user = await InviteContact(EmployeeType.User);
        await _webApiClient.Authenticate(null);

        // Act
        for (var i = 0; i < attemptCount; i++)
        {
            SetAddress($"198.51.100.{i + 10}");
            var wrong = await Assert.ThrowsAsync<ApiException>(
                async () => await _authenticationApi.AuthenticateMeAsync(
                    new AuthRequestDto(userName: user.Email, password: "definitely-wrong-password"), TestContext.Current.CancellationToken));
            wrong.ErrorCode.Should().Be(401, $"wrong password #{i + 1} is a plain 401");
        }

        SetAddress("203.0.113.99");
        var locked = await Assert.ThrowsAsync<ApiException>(
            async () => await _authenticationApi.AuthenticateMeAsync(
                new AuthRequestDto(userName: user.Email, password: user.Password), TestContext.Current.CancellationToken));

        // Assert
        locked.ErrorCode.Should().Be(403, "locked out despite the header");
        locked.ErrorContent!.ToString().Should().Contain("Too many login attempts. Please try again later");

        // The lock is the account's: another account still logs in
        _webApiClient.DefaultRequestHeaders.Remove("request-x-real-ip");
        var owner = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: Owner.Email, password: Owner.Password), TestContext.Current.CancellationToken);
        owner.Response.Token.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task AuthenticateMe_TrustedAddressNamedOnlyInTheQuery_DoesNotSkipTheSecondFactor()
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        await EnableTfaAppAsync(trustedIps: [ForeignTrustedIp]);
        await _webApiClient.Authenticate(null);

        var plain = await LoginAsync(member, address: null);
        plain.Tfa.Should().BeTrue("control: the real address is not on the list");
        plain.Token.Should().BeNullOrEmpty();

        // Act
        var spoofed = await LoginAsync(member, ForeignTrustedIp);

        // Assert: the token first, it is the thing that must never appear
        spoofed.Token.Should().BeNullOrEmpty("no token without the second factor");
        spoofed.Tfa.Should().BeTrue("the second factor is still asked");
    }

    [Fact]
    public async Task AuthenticateMe_FailedLoginsFromDifferentQueryAddresses_StillLockTheAccount()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        var attemptCount = (await _loginSettingsApi.GetLoginSettingsAsync(TestContext.Current.CancellationToken)).Response.AttemptCount;
        attemptCount.Should().BePositive();

        // The lockout is per account: a fresh user, never the owner
        var user = await InviteContact(EmployeeType.User);
        await _webApiClient.Authenticate(null);

        // Act
        for (var i = 0; i < attemptCount; i++)
        {
            using var wrong = await PostLoginAsync(user.Email, "definitely-wrong-password", $"198.51.100.{i + 10}");
            wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"wrong password #{i + 1} is a plain 401");
        }

        using var locked = await PostLoginAsync(user.Email, user.Password, "203.0.113.99");

        // Assert
        locked.StatusCode.Should().Be(HttpStatusCode.Forbidden, "locked out despite the query parameter");
        (await locked.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .Should().Contain("Too many login attempts. Please try again later");
    }

    [Fact]
    public async Task AuthenticateMe_AddressInTheQuery_IsNotTheAddressTheLoginHistoryRecords()
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        await _webApiClient.Authenticate(null);

        // Act
        var login = await LoginAsync(member, ForeignTrustedIp);
        login.Token.Should().NotBeNullOrEmpty("control: no second factor on this portal, the login succeeds");

        await _webApiClient.Authenticate(Owner);
        var loginEvent = await PollLoginEventOfAsync(member.Id);

        // Assert
        loginEvent.Should().NotBeNull("the successful login is recorded");
        loginEvent!.Ip.Should().NotBeNullOrEmpty();
        loginEvent.Ip.Should().NotContain(ForeignTrustedIp, "the history records the address the request came from");
    }

    private void SetAddress(string address)
    {
        _webApiClient.DefaultRequestHeaders.Remove("request-x-real-ip");
        _webApiClient.DefaultRequestHeaders.Add("request-x-real-ip", address);
    }

    /// <summary>The first login step, raw: the generated SDK cannot add a query parameter to the call.</summary>
    private async Task<HttpResponseMessage> PostLoginAsync(string userName, string password, string? address)
    {
        var path = address == null
            ? "api/2.0/authentication"
            : $"api/2.0/authentication?request-x-real-ip={Uri.EscapeDataString(address)}";

        return await _webApi.PostAsync(path, new { userName, password }, TestContext.Current.CancellationToken);
    }

    private async Task<LoginAnswer> LoginAsync(User user, string? address)
    {
        using var response = await PostLoginAsync(user.Email, user.Password, address);

        return await _webApi.ReadAsync<LoginAnswer>(response, TestContext.Current.CancellationToken);
    }

    /// <summary>The newest login event of <paramref name="userId"/>, waited for: the history is written asynchronously.</summary>
    private async Task<LoginEventDto?> PollLoginEventOfAsync(Guid userId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var events = (await _loginHistoryApi.GetLastLoginEventsAsync(TestContext.Current.CancellationToken)).Response ?? [];
            var found = events.FirstOrDefault(e => e.UserId == userId);

            if (found != null || DateTime.UtcNow >= deadline)
            {
                return found;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private sealed record LoginAnswer(string? Token, bool? Tfa);
}
