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
/// POST /api/2.0/authentication/logout ends the session of the caller and no other: with two users signed in, logging
/// the first one out leaves the second one's cookie and token working, and the first can sign in again as themselves.
/// Raw requests, because the typed client keeps one identity and the test needs the session cookie and the token of two
/// users side by side.
/// </summary>
[Trait("Category", "Authentication")]
public class LogoutIsolationTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const string AuthCookie = "asc_auth_key";

    private sealed record Session(string Token, string Cookie);

    [Fact]
    public async Task Logout_OneUser_LeavesTheSessionOfAnotherUserActive_AndTheFirstCanLogInAgain()
    {
        // Arrange: both accounts exist before either of them signs in
        var first = await InviteContact(EmployeeType.User);
        var second = await InviteContact(EmployeeType.User);
        first.Id.Should().NotBe(second.Id);
        await _webApiClient.Authenticate(null);

        await _peopleClient.Authenticate(null);
        var firstSession = await LoginAsync(first);
        var secondSession = await LoginAsync(second);

        firstSession.Cookie.Should().NotBeNullOrEmpty();
        secondSession.Cookie.Should().NotBeNullOrEmpty();
        firstSession.Cookie.Should().NotBe(secondSession.Cookie, "the two cookies are different");
        firstSession.Token.Should().NotBe(secondSession.Token, "the two tokens are different");
        (await SelfEmailAsync(cookie: firstSession.Cookie)).Should().Be(first.Email);
        (await SelfEmailAsync(bearer: firstSession.Token)).Should().Be(first.Email);
        (await SelfEmailAsync(cookie: secondSession.Cookie)).Should().Be(second.Email);
        (await SelfEmailAsync(bearer: secondSession.Token)).Should().Be(second.Email);

        // Act
        using (var logout = await SendAsync(HttpMethod.Post, "api/2.0/authentication/logout", cookie: firstSession.Cookie))
        {
            logout.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // Assert: the first user's session is over, cookie and token
        (await IsAuthenticatedAsync(cookie: firstSession.Cookie)).Should().BeFalse();
        (await IsAuthenticatedAsync(bearer: firstSession.Token)).Should().BeFalse();

        // the second user's session is untouched and still theirs
        (await IsAuthenticatedAsync(cookie: secondSession.Cookie)).Should().BeTrue();
        (await SelfEmailAsync(bearer: secondSession.Token)).Should().Be(second.Email);

        // the first user logs in again and is the first user, not the second
        var again = await LoginAsync(first);
        again.Token.Should().NotBe(firstSession.Token);
        (await SelfEmailAsync(bearer: again.Token)).Should().Be(first.Email);
        (await IsAuthenticatedAsync(cookie: secondSession.Cookie)).Should().BeTrue("the second user's session survives the first user's new login");
    }

    private async Task<Session> LoginAsync(User user)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/2.0/authentication")
        {
            Content = JsonContent.Create(new { userName = user.Email, password = user.Password })
        };
        using var response = await _webApiClient.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);

        using var document = JsonDocument.Parse(body);
        var token = document.RootElement.GetProperty("response").GetProperty("token").GetString()!;
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.Select(v => v.Split(';')[0]).FirstOrDefault(v => v.StartsWith(AuthCookie + "=", StringComparison.Ordinal))
            : null;

        return new Session(token, cookie ?? string.Empty);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? bearer = null, string? cookie = null, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(method, path);

        if (bearer is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        }

        if (!string.IsNullOrEmpty(cookie))
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        return await (client ?? _webApiClient).SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<bool> IsAuthenticatedAsync(string? bearer = null, string? cookie = null)
    {
        using var response = await SendAsync(HttpMethod.Get, "api/2.0/authentication", bearer, cookie);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return document.RootElement.GetProperty("response").GetBoolean();
    }

    private async Task<string?> SelfEmailAsync(string? bearer = null, string? cookie = null)
    {
        using var response = await SendAsync(HttpMethod.Get, "api/2.0/people/@self", bearer, cookie, _peopleClient);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return document.RootElement.GetProperty("response").GetProperty("email").GetString();
    }
}
