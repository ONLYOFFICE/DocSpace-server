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
/// The routes of the recovery key serve a browser session only: the session cookie, or the same session token in the
/// <c>Authorization</c> header. Basic authentication, an OAuth token and an API key get 403 there, also for the portal
/// owner, who is a recovery administrator. The routes of an ordinary member take an API key as a session.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PrivacyRoom")]
public class RecoverySessionOnlyTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string FilesSettings = "api/2.0/files/settings";

    [Fact]
    public async Task ASessionTokenInTheHeader_IsServed()
    {
        var routes = await SessionOnlyRoutes();

        var statuses = await Statuses(routes, request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Owner.Token));

        statuses.Should().HaveCount(24).And.NotContain([401, 403]).And.OnlyContain(status => status < 500);
    }

    [Fact]
    public async Task ASessionCookie_IsServed()
    {
        var routes = await SessionOnlyRoutes();
        var withTheHeader = await Statuses(routes, request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Owner.Token));

        var withTheCookie = await Statuses(routes, request => request.Headers.Add("Cookie", $"asc_auth_key={Owner.Token}"));

        withTheCookie.Should().Equal(withTheHeader).And.NotContain([401, 403]).And.OnlyContain(status => status < 500);
    }

    [Fact]
    public async Task BasicAuthentication_Is403()
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Owner.Email}:{Owner.Password}"));

        await AssertRefusedOnEveryRoute(await SessionOnlyRoutes(), request => request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic));
    }

    [Fact]
    public async Task AnOAuthToken_Is403()
    {
        // The stack does not validate the signature, issuer and audience of a token (core:oidc:disableValidateToken in
        // buildtools/config), so an unsigned token of the owner signs in through the OAuth handler.
        var token = UnsignedToken(Owner.Id, "files:write");

        await AssertRefusedOnEveryRoute(await SessionOnlyRoutes(), request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token));
    }

    [Fact]
    public async Task AnApiKeyOfARecoveryAdministrator_Is403()
    {
        var routes = await SessionOnlyRoutes();
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        foreach (var caller in new[] { Owner, admin })
        {
            var apiKey = await ApiKeyOf(caller);

            await AssertRefusedOnEveryRoute(routes, request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey));
        }
    }

    [Fact]
    public async Task TheRoutesOfAMember_TakeAnApiKey()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(scene.Member);
        var apiKey = await ApiKeyOf(scene.Member);
        Route[] routes =
        [
            new(HttpMethod.Get, FilesSettings),
            new(HttpMethod.Get, PinPath),
            new(HttpMethod.Put, "api/2.0/files/access", "[]"),
            new(HttpMethod.Put, $"api/2.0/files/{fileId}/access", "{}"),
            new(HttpMethod.Get, $"api/2.0/privacyroom/{scene.RoomId}/recoveryKey/missing"),
            new(HttpMethod.Delete, $"api/2.0/files/{fileId}/access/own")
        ];

        var withASession = await Statuses(routes, request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", scene.Member.Token));
        var withTheKey = await Statuses(routes, request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey));

        withTheKey.Should().Equal(withASession).And.NotContain([401, 403]).And.OnlyContain(status => status < 500);
    }

    private sealed record Route(HttpMethod Method, string Path, string? Json = null);

    /// <summary>
    /// The credential signs its user in, as the file settings show, and every route of the recovery key answers 403
    /// to it.
    /// </summary>
    private async Task AssertRefusedOnEveryRoute(Route[] routes, Action<HttpRequestMessage> sign)
    {
        (await Statuses([new(HttpMethod.Get, FilesSettings)], sign)).Should().Equal([200], "the credential signs its user in");
        (await Statuses(routes, sign)).Should().HaveCount(24).And.OnlyContain(status => status == 403);
    }

    /// <summary>
    /// Every route of the recovery key, on a private room of another user with a keyed member and the portal's
    /// recovery key. A write gets an empty object: the routes refuse it or change nothing the test reads.
    /// </summary>
    private async Task<Route[]> SessionOnlyRoutes()
    {
        var scene = await RecoveryRoomOfAnother();
        await _filesClient.Authenticate(Owner);
        var (user, room) = (scene.Member.Id, scene.RoomId);
        const string key = "api/2.0/privacyroom/recoveryKey";

        return
        [
            new(HttpMethod.Post, key, "{}"),
            new(HttpMethod.Put, key, "{}"),
            new(HttpMethod.Get, $"{key}/coverage"),
            new(HttpMethod.Get, $"{key}/admins"),
            new(HttpMethod.Put, $"{key}/admins", "{}"),
            new(HttpMethod.Get, $"{key}/users/{user}/rooms"),
            new(HttpMethod.Get, $"{key}/users/{user}/rooms/{room}/files"),
            new(HttpMethod.Post, $"{key}/users/{user}/rooms/{room}/wraps", "{}"),
            new(HttpMethod.Get, $"{key}/users/{user}/keys"),
            new(HttpMethod.Put, $"{key}/users/{user}/rooms/{room}/access", "{}"),
            new(HttpMethod.Get, $"{key}/rooms"),
            new(HttpMethod.Put, $"{key}/rooms/{room}/members", "{}"),
            new(HttpMethod.Put, $"{key}/rooms/{room}/owner", "{}"),
            new(HttpMethod.Get, $"{key}/rooms/{room}/wraps"),
            new(HttpMethod.Post, $"{key}/rooms/{room}/headers", "{}"),
            new(HttpMethod.Delete, $"{key}/rooms/{room}/wraps", "{}"),
            new(HttpMethod.Put, $"{key}/verified", "{}"),
            new(HttpMethod.Put, $"{key}/disable", "{}"),
            new(HttpMethod.Put, $"{key}/enable", "{}"),
            new(HttpMethod.Delete, key, "{}"),
            new(HttpMethod.Put, $"{key}/phraseConfirmed", "{}"),
            new(HttpMethod.Put, $"{key}/rooms/{room}/wraps", "{}"),
            new(HttpMethod.Delete, $"{key}/former", "{}"),
            new(HttpMethod.Get, $"{key}/former/users")
        ];
    }

    /// <summary>The status of each route, sent by a client of the portal that carries only what <paramref name="sign"/> sets.</summary>
    private async Task<List<int>> Statuses(IEnumerable<Route> routes, Action<HttpRequestMessage> sign)
    {
        var client = CreateClientWithoutRedirects(ResourceNames.Files);
        var statuses = new List<int>();
        foreach (var route in routes)
        {
            using var request = new HttpRequestMessage(route.Method, route.Path);
            if (route.Json != null)
            {
                request.Content = new StringContent(route.Json, Encoding.UTF8, "application/json");
            }

            sign(request);
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            statuses.Add((int)response.StatusCode);
        }

        return statuses;
    }

    /// <summary>A new API key of <paramref name="user"/> with every permission.</summary>
    private async Task<string> ApiKeyOf(User user)
    {
        await _peopleClient.Authenticate(user);
        var api = new DocSpace.API.SDK.Api.ApiKeys.ApiKeysApi(_peopleClient, new Configuration { BasePath = _peopleClient.BaseAddress!.ToString().TrimEnd('/') });

        return (await api.CreateApiKeyAsync(new CreateApiKeyRequestDto("Autotest recovery " + Guid.NewGuid().ToString("N")[..6]), TestContext.Current.CancellationToken)).Response.Key;
    }

    /// <summary>A JWT without a signature whose subject is <paramref name="userId"/>, with the scopes given.</summary>
    private static string UnsignedToken(Guid userId, params string[] scopes)
    {
        static string Part(object value) =>
            Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        return $"{Part(new { alg = "none", typ = "JWT" })}.{Part(new { sub = userId, scope = scopes, iat = now, exp = now + 3600 })}.";
    }
}
