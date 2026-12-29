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

namespace ASC.Core.Common.Tests;

/// <summary>
/// Which requests of a signed-in caller <see cref="CrossSiteRequestMiddleware"/> lets through. The portal is
/// portal.example.com, with files.company.example as its own domain and other.example.com as another portal.
/// </summary>
public class CrossSiteRequestMiddlewareTests
{
    private const string AnotherSite = "https://another-site.example";

    [Theory]
    [InlineData("POST", "cross-site")]
    [InlineData("PUT", "cross-site")]
    [InlineData("PATCH", "cross-site")]
    [InlineData("DELETE", "cross-site")]
    [InlineData("POST", "same-site")]
    public async Task Invoke_FetchSiteOfAnotherSite_Refused(string method, string fetchSite)
    {
        var passed = await InvokeAsync(method, ("Sec-Fetch-Site", fetchSite), ("Origin", AnotherSite));

        passed.Should().BeFalse();
    }

    [Theory]
    [InlineData(AnotherSite)]
    [InlineData("https://other.example.com")]
    [InlineData("null")]
    public async Task Invoke_OriginOfAnotherSiteWithoutFetchSite_Refused(string origin)
    {
        var passed = await InvokeAsync("POST", ("Origin", origin));

        passed.Should().BeFalse();
    }

    [Theory]
    [InlineData("same-origin")]
    [InlineData("none")]
    public async Task Invoke_FetchSiteOfThePortal_Passes(string fetchSite)
    {
        var passed = await InvokeAsync("POST", ("Sec-Fetch-Site", fetchSite), ("Origin", "https://portal.example.com"));

        passed.Should().BeTrue();
    }

    [Theory]
    [InlineData("http://portal.example.com")]
    [InlineData("http://PORTAL.example.com:8092")]
    [InlineData("https://files.company.example")]
    [InlineData("http://portal")]
    public async Task Invoke_OriginOfThePortalWithoutFetchSite_Passes(string origin)
    {
        var passed = await InvokeAsync("POST", ("Origin", origin));
        var passedBehindAProxy = await InvokeAsync("POST", CreatePortalTenantManager(), "internal", ("Origin", origin));

        passed.Should().BeTrue();
        passedBehindAProxy.Should().BeTrue();
    }

    [Theory]
    [InlineData("cross-site", "https://portal.example.com", false)]
    [InlineData("same-site", "https://portal.example.com:8443", false)]
    [InlineData("cross-site", null, false)]
    [InlineData("same-origin", "https://unregistered.example", true)]
    public async Task Invoke_FetchSiteAndOriginDisagree_FetchSiteDecides(string fetchSite, string? origin, bool expected)
    {
        var passed = origin is null
            ? await InvokeAsync("POST", ("Sec-Fetch-Site", fetchSite))
            : await InvokeAsync("POST", ("Sec-Fetch-Site", fetchSite), ("Origin", origin));

        passed.Should().Be(expected);
    }

    /// <summary>
    /// The host of the request is an internal one when the proxy before the service is not a trusted one: the address the
    /// browser opened is then only in the header of the proxy.
    /// </summary>
    [Theory]
    [InlineData("192.168.1.10:8092", true)]
    [InlineData("proxy.example, 192.168.1.10", true)]
    [InlineData("another-site.example", false)]
    [InlineData("", false)]
    public async Task Invoke_OriginBehindAnUntrustedProxy_ComparedWithItsHeader(string forwardedHost, bool expected)
    {
        var tenantManager = CreateTenantManager(new Tenant(1, "localhost"), _ => null, "localhost");

        var passed = await InvokeAsync("POST", tenantManager, "internal:5000", ("Origin", "http://192.168.1.10:8092"), ("X-Forwarded-Host", forwardedHost));

        passed.Should().Be(expected);
    }

    /// <summary>The options are those of <c>BaseStartup</c> with the trusted proxy of the default configuration.</summary>
    [Theory]
    [InlineData("127.0.0.1", "portal.example.com", "")]
    [InlineData("10.0.0.5", "internal:5000", "portal.example.com")]
    public async Task ForwardedHeadersMiddleware_ProxyIsNotTrusted_LeavesItsHeader(string proxy, string expectedHost, string expectedHeader)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(proxy);
        context.Request.Host = new HostString("internal:5000");
        context.Request.Headers["X-Forwarded-For"] = "192.168.1.20";
        context.Request.Headers["X-Forwarded-Host"] = "portal.example.com";
        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost, ForwardLimit = null };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        options.KnownProxies.Add(IPAddress.Loopback);

        await new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options)).Invoke(context);

        context.Request.Host.Value.Should().Be(expectedHost);
        context.Request.Headers["X-Forwarded-Host"].ToString().Should().Be(expectedHeader);
    }

    /// <summary>The portal's own domain can be stored with a scheme or a path.</summary>
    [Theory]
    [InlineData("https://files.company.example", "https://files.company.example", true)]
    [InlineData("files.company.example/path", "https://files.company.example", true)]
    [InlineData("xn--a.example", AnotherSite, false)]
    [InlineData("xn--a.example", "https://portal.example.com", true)]
    public async Task Invoke_OwnDomainWithMoreThanAName_ComparedByItsHost(string mappedDomain, string origin, bool expected)
    {
        var portal = new Tenant(1, "portal") { MappedDomain = mappedDomain };

        var passed = await InvokeAsync("POST", CreateTenantManager(portal, _ => null), "internal", ("Origin", origin));

        passed.Should().Be(expected);
    }

    /// <summary>
    /// A self-hosted installation answers the search by an unknown name with its first portal, and that answer stays in
    /// the cache under the name: a search that finds the current portal does not make the name one of its own.
    /// </summary>
    [Fact]
    public async Task Invoke_AnotherSiteWhoseNameFindsThePortal_Refused()
    {
        var passed = await InvokeAsync("POST", CreateTenantManager(new Tenant(1, "portal"), _ => new Tenant(1, "portal")), "portal.example.com", ("Origin", AnotherSite));

        passed.Should().BeFalse();
    }

    /// <summary>A browser writes a national domain name in punycode, while the host of the request is read decoded.</summary>
    [Theory]
    [InlineData("xn--e1afmkfd.example", null)]
    [InlineData("internal", "пример.example")]
    [InlineData("internal", "xn--e1afmkfd.example")]
    public async Task Invoke_OriginOfThePortalOnANationalDomain_Passes(string host, string? mappedDomain)
    {
        var portal = new Tenant(1, "portal") { MappedDomain = mappedDomain };

        var passed = await InvokeAsync("POST", CreateTenantManager(portal, _ => null), host, ("Origin", "http://xn--e1afmkfd.example:8092"));

        passed.Should().BeTrue();
    }

    [Theory]
    [InlineData("file://")]
    [InlineData("about:blank")]
    [InlineData("http://xn--a.example")]
    public async Task Invoke_OriginWithoutAHostOrWithInvalidPunycode_Refused(string origin)
    {
        var passed = await InvokeAsync("POST", ("Origin", origin));

        passed.Should().BeFalse();
    }

    [Fact]
    public async Task Invoke_NeitherFetchSiteNorOrigin_Passes()
    {
        var passed = await InvokeAsync("POST");

        passed.Should().BeTrue();
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    [InlineData("TRACE")]
    public async Task Invoke_ReadingMethodFromAnotherSite_Passes(string method)
    {
        var passed = await InvokeAsync(method, ("Sec-Fetch-Site", "cross-site"), ("Origin", AnotherSite));

        passed.Should().BeTrue();
    }

    [Theory]
    [InlineData("token")]
    [InlineData("Bearer token")]
    [InlineData("Basic dXNlcjpwYXNzd29yZA==")]
    public async Task Invoke_AuthorizationHeaderFromAnotherSite_Passes(string authorization)
    {
        var passed = await InvokeAsync("POST", ("Sec-Fetch-Site", "cross-site"), ("Origin", AnotherSite), ("Authorization", authorization));

        passed.Should().BeTrue();
    }

    [Fact]
    public async Task Invoke_AnonymousFromAnotherSite_Passes()
    {
        var passed = await InvokeAsync("POST", signedIn: false, cors: "*", ("Sec-Fetch-Site", "cross-site"), ("Origin", AnotherSite));

        passed.Should().BeTrue();
    }

    [Theory]
    [InlineData(AnotherSite, AnotherSite, true)]
    [InlineData("https://*.another-site.example", "https://app.another-site.example", true)]
    [InlineData("https://trusted.example", AnotherSite, false)]
    [InlineData("*", AnotherSite, false)]
    [InlineData(null, AnotherSite, false)]
    public async Task Invoke_AnotherSite_PassesOnlyWhenCorsAllowsItsCredentials(string? cors, string origin, bool expected)
    {
        var withFetchSite = await InvokeAsync("POST", signedIn: true, cors, ("Sec-Fetch-Site", "cross-site"), ("Origin", origin));
        var withoutFetchSite = await InvokeAsync("POST", signedIn: true, cors, ("Origin", origin));

        withFetchSite.Should().Be(expected);
        withoutFetchSite.Should().Be(expected);
    }

    /// <summary>
    /// A self-hosted installation picks the portal by <c>Origin</c> first, so a value that is no address has to leave the
    /// choice to the host of the request: the check above runs only after the portal is known.
    /// </summary>
    [Theory]
    [InlineData("null")]
    [InlineData("not an address")]
    public async Task SetCurrentTenantAsync_OriginIsNoAddress_PicksThePortalByHost(string origin)
    {
        var context = CreateContext("portal.example.com", origin);
        var tenantManager = CreateTenantManager(null, name => name == "portal.example.com" ? new Tenant(1, "portal") : null, "localhost", context);

        await tenantManager.SetCurrentTenantAsync();

        tenantManager.GetCurrentTenantId().Should().Be(1);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("not an address")]
    public async Task GetCurrentTenantAsync_OriginIsNoAddress_FindsNoPortal(string origin)
    {
        var context = CreateContext("unknown.example", origin);

        var tenant = await CreateTenantManager(null, _ => null).GetCurrentTenantAsync(false, context);

        tenant.Should().BeNull();
    }

    private static DefaultHttpContext CreateContext(string host, string origin)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Host = new HostString(host);
        context.Request.Headers.Origin = origin;

        return context;
    }

    [Fact]
    public async Task Invoke_AnotherSiteThatCorsAllowsWithoutCredentials_Refused()
    {
        var passed = await InvokeAsync("POST", true, AnotherSite, CreatePortalTenantManager(), "portal.example.com", [("Origin", AnotherSite)], corsCredentials: false);

        passed.Should().BeFalse();
    }

    private static Task<bool> InvokeAsync(string method, params (string Name, string Value)[] headers)
    {
        return InvokeAsync(method, signedIn: true, cors: "*", headers);
    }

    private static Task<bool> InvokeAsync(string method, TenantManager tenantManager, string host, params (string Name, string Value)[] headers)
    {
        return InvokeAsync(method, true, "*", tenantManager, host, headers);
    }

    private static Task<bool> InvokeAsync(string method, bool signedIn, string? cors, params (string Name, string Value)[] headers)
    {
        return InvokeAsync(method, signedIn, cors, CreatePortalTenantManager(), "portal.example.com", headers);
    }

    /// <summary>
    /// Whether the request reached the rest of the pipeline; <paramref name="cors"/> is the value of core:cors, of which
    /// the policy here takes the origin and the credentials; without a value there is no policy.
    /// </summary>
    private static async Task<bool> InvokeAsync(string method, bool signedIn, string? cors, TenantManager tenantManager, string host, (string Name, string Value)[] headers, bool corsCredentials = true)
    {
        await using var services = CreateServices(cors, corsCredentials);
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = method;
        context.Request.Host = HostString.FromUriComponent(host);

        foreach (var (name, value) in headers)
        {
            context.Request.Headers[name] = value;
        }

        var passed = false;
        var middleware = new CrossSiteRequestMiddleware(_ =>
        {
            passed = true;
            return Task.CompletedTask;
        });

        try
        {
            await middleware.Invoke(context, signedIn ? TestAccount.SignIn(Guid.NewGuid()) : new AuthContext(new HttpContextAccessor()), tenantManager);
        }
        catch (System.Security.SecurityException)
        {
            passed.Should().BeFalse();
        }

        return passed;
    }

    private static ServiceProvider CreateServices(string? cors, bool credentials)
    {
        var services = new ServiceCollection();

        if (cors is null)
        {
            services.AddControllers();

            return services.BuildServiceProvider();
        }

        services.AddCors(options =>
        {
            options.AddPolicy(CorsPoliciesEnums.DynamicCorsPolicyName, policy =>
            {
                policy.WithOrigins(cors).SetIsOriginAllowedToAllowWildcardSubdomains();

                if (credentials && cors != "*")
                {
                    policy.AllowCredentials();
                }
            });
        });

        return services.BuildServiceProvider();
    }

    private static TenantManager CreatePortalTenantManager()
    {
        var portal = new Tenant(1, "portal") { MappedDomain = "files.company.example" };

        return CreateTenantManager(portal, name => name switch
        {
            "portal" or "files.company.example" => portal,
            "other" => new Tenant(2, "other"),
            _ => null
        });
    }

    private static TenantManager CreateTenantManager(Tenant? current, Func<string, Tenant?> find, string baseDomain = "example.com", HttpContext? context = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["core:base-domain"] = baseDomain }).Build();
        var tenants = StubProxy<ITenantService>.Create(new()
        {
            [nameof(ITenantService.GetTenantAsync)] = args => Task.FromResult(find((string)args![0]!)),
            [nameof(ITenantService.GetTenantForStandaloneWithoutAliasAsync)] = _ => Task.FromResult<Tenant?>(null),
            [nameof(ITenantService.GetTenantSettings)] = _ => null
        });
        var coreBaseSettings = new CoreBaseSettings(configuration);
        var tenantManager = new TenantManager(tenants, null!, new HttpContextAccessor { HttpContext = context }, null!, coreBaseSettings, new CoreSettings(tenants, coreBaseSettings, configuration, null!), null!);
        tenantManager.SetCurrentTenant(current);

        return tenantManager;
    }
}
