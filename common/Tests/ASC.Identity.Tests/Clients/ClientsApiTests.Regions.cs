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

using System.Net;

using ASC.Identity.Authorization;
using ASC.Identity.Core.EF;
using ASC.Identity.Tests.Security;

using FluentAssertions;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ASC.Identity.Tests.Clients;

/// <summary>
/// Regions on two in-process hosts over one database. The second region runs with another instance key, so it
/// holds keys of its own and cannot read what the first issues, as a region with its own database cannot.
/// </summary>
public sealed partial class ClientsApiTests
{
    private const string OwnRegion = "local";

    [Fact]
    public async Task CodeAndRefreshToken_StartWithTheRegion_TheAccessTokenCarriesIt_AndThePrefixedTokenIsReadBack()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var (id, secret) = await CreateAsync(NewUser());
        var code = await CodeAsync(id, NewUser());

        var (accessToken, refreshToken) = await ExchangeAsync(_client, id, secret, code);
        using var introspection = await Post(_client, "oauth2/introspect", new() { ["token"] = refreshToken, ["client_id"] = id, ["client_secret"] = secret });
        using var refresh = await Post(_client, "oauth2/token", RefreshGrant(id, secret, refreshToken));
        var renewed = (await Json(refresh)).GetProperty("refresh_token").GetString()!;
        using var revocation = await Post(_client, "oauth2/revoke", new() { ["token"] = renewed, ["client_id"] = id, ["client_secret"] = secret });
        using var afterRevocation = await Post(_client, "oauth2/token", RefreshGrant(id, secret, renewed));

        code.Should().StartWith(OwnRegion + ":");
        refreshToken.Should().StartWith(OwnRegion + ":");
        renewed.Should().StartWith(OwnRegion + ":");
        Part(accessToken, 1).GetProperty("region").GetString().Should().Be(OwnRegion);
        (await Json(introspection)).GetProperty("active").GetBoolean().Should().BeTrue();
        revocation.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeError(afterRevocation, HttpStatusCode.BadRequest, "invalid_grant");
    }

    [Fact]
    public async Task CodeOfAnotherRegion_IsAnsweredByTheIssuingRegion_ThroughForwarding()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var other = await StartRegionAsync(_client.BaseAddress!.ToString());
        var (id, secret) = await CreateAsync(NewUser());

        var (accessToken, refreshToken) = await ExchangeAsync(other, id, secret, await CodeAsync(id, NewUser()));
        using var introspection = await Post(other, "oauth2/introspect", new() { ["token"] = accessToken });
        using var refresh = await Post(other, "oauth2/token", RefreshGrant(id, secret, refreshToken));
        var renewed = (await Json(refresh)).GetProperty("refresh_token").GetString()!;
        using var revocation = await Post(other, "oauth2/revoke", new() { ["token"] = renewed, ["client_id"] = id, ["client_secret"] = secret });
        using var afterRevocation = await Post(_client, "oauth2/token", RefreshGrant(id, secret, renewed));
        var ownKeys = await _client.GetStringAsync("oauth2/jwks", TestContext.Current.CancellationToken);
        var otherKeys = await other.GetStringAsync("oauth2/jwks", TestContext.Current.CancellationToken);

        refreshToken.Should().StartWith(OwnRegion + ":");
        renewed.Should().StartWith(OwnRegion + ":");
        Part(accessToken, 1).GetProperty("region").GetString().Should().Be(OwnRegion);
        var kid = Part(accessToken, 0).GetProperty("kid").GetString()!;
        ownKeys.Should().Contain(kid);
        otherKeys.Should().NotContain(kid);
        (await Json(introspection)).GetProperty("active").GetBoolean().Should().BeTrue();
        revocation.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeError(afterRevocation, HttpStatusCode.BadRequest, "invalid_grant");
    }

    [Fact]
    public async Task WrongSecret_InAnotherRegion_IsRefusedByTheIssuingRegion()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var other = await StartRegionAsync(_client.BaseAddress!.ToString());
        var (id, _) = await CreateAsync(NewUser());

        using var response = await Post(other, "oauth2/token", CodeGrant(id, "wrong", await CodeAsync(id, NewUser())));

        await ShouldBeError(response, HttpStatusCode.Unauthorized, "invalid_client");
    }

    /// <summary>What forwarding does: without it, or once a request was forwarded, the other region cannot read the code.</summary>
    [Fact]
    public async Task CodeOfAnotherRegion_WithoutAPeer_OrAlreadyForwarded_IsNotRead()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var withoutPeer = await StartRegionAsync(null);
        var withPeer = await StartRegionAsync(_client.BaseAddress!.ToString());
        var (id, secret) = await CreateAsync(NewUser());

        using var notForwarded = await Post(withoutPeer, "oauth2/token", CodeGrant(id, secret, await CodeAsync(id, NewUser())));
        using var marked = new HttpRequestMessage(HttpMethod.Post, "oauth2/token") { Content = new FormUrlEncodedContent(CodeGrant(id, secret, await CodeAsync(id, NewUser()))) };
        marked.Headers.Add(RegionForwardingMiddleware.ForwardedHeader, "eu");
        using var forwardedOnce = await withPeer.SendAsync(marked, TestContext.Current.CancellationToken);

        await ShouldBeError(notForwarded, HttpStatusCode.BadRequest, "invalid_grant");
        await ShouldBeError(forwardedOnce, HttpStatusCode.BadRequest, "invalid_grant");
    }

    [Fact]
    public async Task IssuingRegion_NotAnswering_OrFailing_Is502_AndTheCodeIsNotSpent()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var unreachable = await StartRegionAsync("http://127.0.0.1:1/");
        var failing = await StartRegionAsync(await StartFailingNodeAsync());
        var (id, secret) = await CreateAsync(NewUser());
        var code = await CodeAsync(id, NewUser());

        using var notAnswered = await Post(unreachable, "oauth2/token", CodeGrant(id, secret, code));
        using var failed = await Post(failing, "oauth2/token", CodeGrant(id, secret, code));
        using var atHome = await Post(_client, "oauth2/token", CodeGrant(id, secret, code));

        notAnswered.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        failed.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        atHome.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<(string AccessToken, string RefreshToken)> ExchangeAsync(HttpClient client, string id, string secret, string code)
    {
        using var response = await Post(client, "oauth2/token", CodeGrant(id, secret, code));
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        var tokens = await Json(response);

        return (tokens.GetProperty("access_token").GetString()!, tokens.GetProperty("refresh_token").GetString()!);
    }

    /// <summary>A node of region "us" whose peer for this test's region is <paramref name="peer"/>; the keys it creates are removed with the test.</summary>
    private async Task<HttpClient> StartRegionAsync(string? peer)
    {
        await using var context = await _apps[0].Services.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
        _keysBefore ??= await context.Keys.Select(k => k.Id).ToListAsync(TestContext.Current.CancellationToken);

        var settings = new Dictionary<string, string?> { ["identity:region"] = "us", ["core:machinekey"] = SignatureTokens.OtherMachineKey };
        if (peer != null)
        {
            settings["identity:peers:" + OwnRegion] = peer;
        }

        return await StartAsync(settings);
    }

    private async Task<string> StartFailingNodeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.MapPost("oauth2/token", () => Results.StatusCode(StatusCodes.Status500InternalServerError));
        await app.StartAsync(TestContext.Current.CancellationToken);
        _apps.Add(app);

        return app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First() + "/";
    }
}
