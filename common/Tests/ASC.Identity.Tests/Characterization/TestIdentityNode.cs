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

using System.Collections.Immutable;
using System.Security.Claims;
using System.Security.Cryptography;

using ASC.Common.Logging;
using ASC.Identity.Core.EF;
using ASC.Identity.Core.EF.Model;
using ASC.Identity.Extensions;
using ASC.Identity.Settings;

using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;

using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;

using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace ASC.Identity.Tests.Characterization;

/// <summary>
/// One identity node of one region: OpenIddict in degraded mode (no stores) on a real Kestrel port,
/// with the lifetimes and the internal issuer of the service's default settings.
/// The user is not authenticated by the node: the test passes the portal and the user in headers,
/// the way the real service takes them from the x-signature JWT.
/// The stores are the service's own (<see cref="ServiceCollectionExtensions.AddIdentityStores"/>) on the database of
/// IDENTITY_TESTS_MYSQL; the nodes of one test share the client <see cref="ClientId"/> in it.
/// </summary>
public sealed class TestIdentityNode : IAsyncDisposable
{
    public const string ClientId = "6c7cf17b-1bd3-47d5-94c6-be2d3570e168";
    public const string ClientSecret = "test-secret";
    public const string RedirectUri = "https://app.example/callback";
    public const string PersonalAccessTokenGrant = "personal_access_token";
    public const string PortalHeader = "X-Test-Portal";
    public const string UserHeader = "X-Test-User";
    public const string TenantHeader = "X-Test-Tenant";
    public const string ForwardedHeader = "X-Test-Forwarded";

    public const string InternalIssuer = IdentitySettings.DefaultInternalIssuer;

    private const string PortalClaim = "tenant_url";
    private const string PortalProperty = "test:portal";

    private static readonly SemaphoreSlim _clientLock = new(1, 1);
    private static int _clientUsers;
    private static int _tenantId;

    private readonly WebApplication _app;

    public string Region { get; }
    public Uri Address { get; }

    /// <summary>Region name → base address of a node of that region, for forwarding.</summary>
    public Dictionary<string, Uri> Peers { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Set to false to see the default OpenIddict output with no handler of ours.</summary>
    public TestNodeOptions Options { get; }

    private TestIdentityNode(WebApplication app, string region, TestNodeOptions options)
    {
        _app = app;
        Region = region;
        Options = options;
        Address = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());
    }

    public static async Task<TestIdentityNode> StartAsync(string region, TestNodeOptions? nodeOptions = null)
    {
        IdentityDatabase.SkipWithoutDatabase();

        nodeOptions ??= new TestNodeOptions();
        var settings = IdentitySettings.Read(new ConfigurationBuilder().Build(), NullLogger.Instance);
        TestIdentityNode? server = null;

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:default:name"] = "default",
            ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
            ["ConnectionStrings:default:providerName"] = "MySql.Data.MySqlClient"
        });
        builder.Services.AddSingleton<EFLoggerFactory>();

        builder.Services.AddIdentityStores().AddServer(options =>
        {
            options.SetAuthorizationEndpointUris("oauth2/authorize")
                .SetTokenEndpointUris("oauth2/token")
                .SetJsonWebKeySetEndpointUris("oauth2/jwks")
                .SetConfigurationEndpointUris(
                    ".well-known/openid-configuration",
                    "oauth2/.well-known/openid-configuration",
                    ".well-known/oauth-authorization-server");

            options.AllowAuthorizationCodeFlow()
                .AllowRefreshTokenFlow()
                .AllowCustomFlow(PersonalAccessTokenGrant);

            options.RegisterScopes("files:read", "files:write", "rooms:read", "rooms:write");

            options.SetAccessTokenLifetime(settings.AccessTokenLifetime)
                .SetAuthorizationCodeLifetime(settings.AuthorizationCodeLifetime)
                .SetRefreshTokenLifetime(settings.RefreshTokenLifetime);

            // Each region has its own keys, as the Java service does.
            options.AddSigningKey(new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP256)) { KeyId = "key-" + region });
            options.AddEphemeralEncryptionKey();
            options.DisableAccessTokenEncryption();

            // By default a code and a refresh token are bound to the host that issued them (see the
            // "ByDefault" test): one internal issuer lets the shared host accept a code of a portal host.
            if (nodeOptions.FixedInternalIssuer)
            {
                options.SetIssuer(settings.InternalIssuer);

                // The discovery document still answers for the host it was asked on.
                options.AddEventHandler<HandleConfigurationRequestContext>(b => b.UseInlineHandler(context =>
                {
                    if (context.BaseUri != null)
                    {
                        context.Issuer = context.BaseUri;
                    }

                    return default;
                }).SetOrder(int.MaxValue - 1000));
            }

            options.UseAspNetCore()
                .EnableAuthorizationEndpointPassthrough()
                .EnableTokenEndpointPassthrough()
                .DisableTransportSecurityRequirement();

            // Region prefix, incoming: strip it before OpenIddict reads the code or the refresh token.
            options.AddEventHandler<ValidateTokenRequestContext>(b => b.UseInlineHandler(context =>
            {
                if (TokenRegion.TrySplit(context.Request.Code, out _, out var code))
                {
                    context.Request.Code = code;
                }

                if (TokenRegion.TrySplit(context.Request.RefreshToken, out _, out var refreshToken))
                {
                    context.Request.RefreshToken = refreshToken;
                }

                return default;
            }).SetOrder(int.MinValue + 1000));

            // Region prefix, outgoing: add it once the code and the refresh token exist.
            options.AddEventHandler<ProcessSignInContext>(b => b.UseInlineHandler(context =>
            {
                if (server!.Options.PrefixTokens && !string.IsNullOrEmpty(context.AuthorizationCode))
                {
                    context.AuthorizationCode = TokenRegion.Join(server.Region, context.AuthorizationCode);
                }

                return default;
            }).SetOrder(OpenIddictServerHandlers.GenerateAuthorizationCode.Descriptor.Order + 1));

            options.AddEventHandler<ProcessSignInContext>(b => b.UseInlineHandler(context =>
            {
                if (server!.Options.PrefixTokens && !string.IsNullOrEmpty(context.RefreshToken))
                {
                    context.RefreshToken = TokenRegion.Join(server.Region, context.RefreshToken);
                }

                return default;
            }).SetOrder(OpenIddictServerHandlers.GenerateRefreshToken.Descriptor.Order + 1));

            // The portal the user authorized on travels in the code and the refresh token
            // (a claim without a destination); the access token gets it as its issuer.
            options.AddEventHandler<ProcessSignInContext>(b => b.UseInlineHandler(context =>
            {
                var portal = context.Principal?.FindFirst(PortalClaim)?.Value;
                if (portal != null)
                {
                    context.Transaction.Properties[PortalProperty] = portal;
                }

                return default;
            }).SetOrder(int.MinValue + 1000));

            options.AddEventHandler<GenerateTokenContext>(b => b.UseInlineHandler(context =>
            {
                if (context.TokenType != TokenTypeIdentifiers.AccessToken)
                {
                    return default;
                }

                if (server!.Options.IssuerFromPortal
                    && context.Transaction.Properties.TryGetValue(PortalProperty, out var portal) && portal is string portalUrl)
                {
                    context.SecurityTokenDescriptor.Issuer = portalUrl + "/oauth2";
                }

                if (server.Options.ScopeAsArray)
                {
                    var scopes = context.Principal.GetScopes().Where(s => s != Scopes.OfflineAccess).ToArray();
                    context.SecurityTokenDescriptor.Claims ??= new Dictionary<string, object>();
                    context.SecurityTokenDescriptor.Claims[Claims.Scope] = scopes;
                }

                return default;
            }).SetOrder(OpenIddictServerHandlers.Protection.GenerateIdentityModelToken.Descriptor.Order - 1));
        });

        var app = builder.Build();

        // Stands in for the reverse proxy of the real service: a token request whose code or refresh
        // token belongs to another region is sent there as it is, client credentials included.
        app.Use(async (http, next) =>
        {
            if (HttpMethods.IsPost(http.Request.Method)
                && http.Request.Path == "/oauth2/token"
                && !http.Request.Headers.ContainsKey(ForwardedHeader)
                && http.Request.HasFormContentType)
            {
                var form = await http.Request.ReadFormAsync();
                var token = form["code"].FirstOrDefault() ?? form["refresh_token"].FirstOrDefault();

                if (TokenRegion.TrySplit(token, out var tokenRegion, out _)
                    && !string.Equals(tokenRegion, server!.Region, StringComparison.OrdinalIgnoreCase)
                    && server.Peers.TryGetValue(tokenRegion, out var peer))
                {
                    using var client = new HttpClient { BaseAddress = peer };
                    using var forwarded = new HttpRequestMessage(HttpMethod.Post, "/oauth2/token")
                    {
                        Content = new FormUrlEncodedContent(form.Select(p => new KeyValuePair<string, string>(p.Key, p.Value.ToString())))
                    };
                    forwarded.Headers.Host = http.Request.Host.Value;
                    forwarded.Headers.Add(ForwardedHeader, server.Region);

                    using var response = await client.SendAsync(forwarded);
                    http.Response.StatusCode = (int)response.StatusCode;
                    http.Response.ContentType = response.Content.Headers.ContentType?.ToString();
                    await http.Response.WriteAsync(await response.Content.ReadAsStringAsync());

                    return;
                }
            }

            await next();
        });

        app.UseAuthentication();

        app.MapGet("/oauth2/authorize", async (HttpContext http) =>
        {
            var request = http.GetOpenIddictServerRequest()!;
            var identity = CreateIdentity(http, request.ClientId!, request.GetScopes(), server!.Region);

            // OpenIddict returns a refresh token only for offline_access; the Java service always returns one.
            identity.SetScopes(identity.GetScopes().Add(Scopes.OfflineAccess));

            // The code rests on a stored authorization of its own with the portal, as the service ties it: the one
            // OpenIddict would create has no portal.
            identity.SetAuthorizationId(await AuthorizationAsync(http.RequestServices, identity));

            return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        });

        app.MapPost("/oauth2/token", async (HttpContext http) =>
        {
            var request = http.GetOpenIddictServerRequest()!;

            if (request.GrantType == PersonalAccessTokenGrant)
            {
                var identity = CreateIdentity(http, request.ClientId!, request.GetScopes(), server!.Region);

                return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
            }

            // authorization_code and refresh_token: the principal stored in the code or the refresh token.
            var result = await http.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

            return Results.SignIn(result.Principal!, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        });

        await EnsureClientAsync(app.Services);

        try
        {
            await app.StartAsync();
        }
        catch
        {
            await ReleaseClientAsync(app.Services);
            await app.DisposeAsync();

            throw;
        }

        server = new TestIdentityNode(app, region, nodeOptions);

        return server;
    }

    private static ClaimsIdentity CreateIdentity(HttpContext http, string clientId, ImmutableArray<string> scopes, string region)
    {
        var portal = http.Request.Headers[PortalHeader].ToString();

        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Claims.Subject, Claims.Role);
        identity.SetClaim(Claims.Subject, http.Request.Headers[UserHeader].ToString());
        identity.SetClaim("tid", long.Parse(http.Request.Headers[TenantHeader].ToString()));
        identity.SetClaim("cid", clientId);
        identity.SetClaim("region", region);
        identity.SetClaim(PortalClaim, portal);
        identity.SetScopes(scopes);
        identity.SetResources(portal);

        identity.SetDestinations(claim => claim.Type == PortalClaim ? [] : [Destinations.AccessToken]);

        return identity;
    }

    public HttpClient CreateClient()
    {
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = Address };
    }

    public async ValueTask DisposeAsync()
    {
        await ReleaseClientAsync(_app.Services);
        await _app.DisposeAsync();
    }

    /// <summary>The first node of a test stores the client; a run that stopped half-way leaves one to replace.</summary>
    private static async Task EnsureClientAsync(IServiceProvider services)
    {
        await _clientLock.WaitAsync();

        try
        {
            if (_clientUsers++ > 0)
            {
                return;
            }

            await using var scope = services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            _tenantId = await context.Set<ASC.Core.Common.EF.Model.DbTenant>().OrderBy(t => t.Id).Select(t => t.Id).FirstAsync();

            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            if (await manager.FindByClientIdAsync(ClientId) is { } stale)
            {
                await manager.DeleteAsync(stale);
            }

            var application = new OAuthApplication { TenantId = _tenantId, CreatedOn = DateTime.UtcNow, CreatedBy = Guid.NewGuid() };
            await manager.PopulateAsync(application, new OpenIddictApplicationDescriptor
            {
                ClientId = ClientId,
                ClientType = ClientTypes.Confidential,
                DisplayName = nameof(TestIdentityNode),
                RedirectUris = { new Uri(RedirectUri) },
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.GrantTypes.RefreshToken,
                    Permissions.Prefixes.GrantType + PersonalAccessTokenGrant,
                    Permissions.ResponseTypes.Code,
                    Permissions.Prefixes.Scope + "files:read",
                    Permissions.Prefixes.Scope + "files:write",
                    Permissions.Prefixes.Scope + "rooms:read",
                    Permissions.Prefixes.Scope + "rooms:write"
                }
            });
            await manager.CreateAsync(application, ClientSecret);
        }
        catch
        {
            _clientUsers--;

            throw;
        }
        finally
        {
            _clientLock.Release();
        }
    }

    /// <summary>The last node of a test removes the client; its authorizations and tokens go with it.</summary>
    private static async Task ReleaseClientAsync(IServiceProvider services)
    {
        await _clientLock.WaitAsync();

        try
        {
            if (--_clientUsers > 0)
            {
                return;
            }

            await using var scope = services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            if (await manager.FindByClientIdAsync(ClientId) is { } application)
            {
                await manager.DeleteAsync(application);
            }
        }
        finally
        {
            _clientLock.Release();
        }
    }

    private static async Task<string> AuthorizationAsync(IServiceProvider services, ClaimsIdentity identity)
    {
        var applications = services.GetRequiredService<IOpenIddictApplicationManager>();
        var authorizations = services.GetRequiredService<IOpenIddictAuthorizationManager>();
        var application = await applications.FindByClientIdAsync(ClientId) ?? throw new InvalidOperationException("No client");

        var authorization = new OAuthAuthorization { TenantId = _tenantId, ModifiedOn = DateTime.UtcNow };
        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = await applications.GetIdAsync(application),
            Subject = identity.GetClaim(Claims.Subject),
            Type = AuthorizationTypes.AdHoc,
            Status = Statuses.Valid,
            CreationDate = DateTimeOffset.UtcNow
        };
        descriptor.Scopes.UnionWith(identity.GetScopes());
        await authorizations.PopulateAsync(authorization, descriptor);
        await authorizations.CreateAsync(authorization);

        return (await authorizations.GetIdAsync(authorization))!;
    }
}

public sealed class TestNodeOptions
{
    public bool PrefixTokens { get; set; } = true;
    public bool FixedInternalIssuer { get; set; } = true;
    public bool IssuerFromPortal { get; set; } = true;
    public bool ScopeAsArray { get; set; } = true;
}

/// <summary>The "region:" prefix of a code or a refresh token.</summary>
public static class TokenRegion
{
    public static string Join(string region, string token)
    {
        return region.ToLowerInvariant() + ":" + token;
    }

    public static bool TrySplit(string? value, out string region, out string token)
    {
        region = "";
        token = value ?? "";

        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var index = value.IndexOf(':');
        if (index is < 1 or > 16 || !value.AsSpan(0, index).ToString().All(char.IsAsciiLetterOrDigit))
        {
            return false;
        }

        region = value[..index];
        token = value[(index + 1)..];

        return true;
    }
}
