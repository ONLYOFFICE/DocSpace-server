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
using System.Security.Claims;
using System.Text.Encodings.Web;

using ASC.Api.Core.Auth;
using ASC.Identity.Extensions;
using ASC.Identity.Security;

using FluentAssertions;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ASC.Identity.Tests.Security;

/// <summary>
/// The signature scheme behind the authentication and authorization set-up of the DocSpace host: a default
/// scheme that signs a portal session in, the global filter that requires an authenticated user and the
/// host's policy provider. Kestrel on a loopback port, no database.
/// </summary>
public class SignatureAuthenticationTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddSingleton(SignatureTokens.Keys());
        builder.Services.AddSingleton<IAuthorizationHandler, ScopesAuthorizationHandler>();
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, AuthorizationPolicyProvider>();
        builder.Services.AddAuthentication(PortalSessionHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, PortalSessionHandler>(PortalSessionHandler.SchemeName, _ => { });
        builder.Services.AddSignatureAuthentication();
        builder.Services.AddAuthorization();
        builder.Services
            .AddMvcCore(options => options.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())))
            .AddApplicationPart(typeof(SignatureProbeController).Assembly);

        _app = builder.Build();
        _app.UseRouting();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();

        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _client = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = new Uri(address) };
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task SignatureInTheHeader_AuthenticatesTheCaller()
    {
        using var response = await Send("probe/any", header: SignatureTokens.Create());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .Should().Be($"{SignatureTokens.UserId}|7|{SignatureTokens.TenantUrl}|User");
    }

    [Theory]
    [InlineData("x-signature")]
    [InlineData("X-Signature")]
    public async Task SignatureInTheCookie_AuthenticatesTheCaller_WhateverTheCaseOfItsName(string cookieName)
    {
        using var response = await Send("probe/any", cookie: SignatureTokens.Create(), cookieName: cookieName);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cookie_IsReadBeforeTheHeader()
    {
        var guest = SignatureTokens.Create(SignatureTokens.Claims(isGuest: true));
        var admin = SignatureTokens.Create(SignatureTokens.Claims(isAdmin: true));

        using var cookieWins = await Send("probe/any", header: admin, cookie: guest);
        using var badCookie = await Send("probe/any", header: admin, cookie: "a.b.c");

        (await cookieWins.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().EndWith("|Guest");
        badCookie.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("probe/any")]
    [InlineData("probe/member")]
    [InlineData("probe/admin")]
    public async Task NoSignature_Answers403_AlsoWithAPortalSession(string path)
    {
        using var anonymous = await Send(path);
        using var session = await Send(path, portalSession: true);

        anonymous.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        session.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task InvalidSignature_Answers403()
    {
        using var expired = await Send("probe/any", header: SignatureTokens.Create(expires: DateTime.UtcNow.AddMinutes(-5)));
        using var foreign = await Send("probe/any", header: SignatureTokens.Create(machineKey: SignatureTokens.OtherMachineKey));

        expired.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        foreign.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>The roles of the application API: member operations for admin and user, one for every role, one for admin only.</summary>
    [Theory]
    [InlineData(true, false, true, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData(false, false, true, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    [InlineData(false, true, true, HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(false, false, false, HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(true, false, false, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK)]
    public async Task Role_DecidesWhichOperationsAnswer(bool isAdmin, bool isGuest, bool isPublic, HttpStatusCode any, HttpStatusCode member, HttpStatusCode admin)
    {
        var signature = SignatureTokens.Create(SignatureTokens.Claims(isAdmin, isGuest, isPublic));

        using var anyResponse = await Send("probe/any", header: signature);
        using var memberResponse = await Send("probe/member", header: signature);
        using var adminResponse = await Send("probe/admin", header: signature);

        anyResponse.StatusCode.Should().Be(any);
        memberResponse.StatusCode.Should().Be(member);
        adminResponse.StatusCode.Should().Be(admin);
    }

    [Fact]
    public async Task ActionWithoutTheAttribute_IsNotOpenedByASignature()
    {
        using var signature = await Send("probe/session", header: SignatureTokens.Create(SignatureTokens.Claims(isAdmin: true)));
        using var session = await Send("probe/session", portalSession: true);

        signature.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        session.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task<HttpResponseMessage> Send(string path, string? header = null, string? cookie = null, string cookieName = "x-signature", bool portalSession = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        if (header is not null)
        {
            request.Headers.Add("x-signature", header);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{cookieName}={cookie}");
        }

        if (portalSession)
        {
            request.Headers.Add(PortalSessionHandler.Header, "1");
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Stands for the host's default scheme: a request with the header is a signed-in member of the portal.</summary>
    private sealed class PortalSessionHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "PortalSession";
        public const string Header = "X-Test-Portal-Session";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.ContainsKey(Header))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, SignatureDefaults.AdminRole)], SchemeName));

            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }
}

[ApiController]
[Route("probe")]
public class SignatureProbeController : ControllerBase
{
    [HttpGet("any")]
    [SignatureAuthorize]
    public string Any()
    {
        var caller = User.GetSignatureCaller();

        return $"{caller.UserId}|{caller.TenantId}|{caller.TenantUrl}|{caller.Role}";
    }

    [HttpGet("member")]
    [SignatureAuthorize(SignatureRole.Admin, SignatureRole.User)]
    public string Member() => "member";

    [HttpGet("admin")]
    [SignatureAuthorize(SignatureRole.Admin)]
    public string Admin() => "admin";

    [HttpGet("session")]
    public string Session() => "session";
}
