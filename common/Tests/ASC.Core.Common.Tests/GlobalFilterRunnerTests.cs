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

/// <summary>The global filters of the API guard the handshake of a socket too.</summary>
[Trait("Category", "Socket")]
public class GlobalFilterRunnerTests
{
    [Theory]
    [InlineData(TenantStatus.Active, false, true)]
    [InlineData(TenantStatus.Active, true, true)]
    [InlineData(TenantStatus.Suspended, false, false)]
    [InlineData(TenantStatus.Suspended, true, false)]
    [InlineData(TenantStatus.RemovePending, false, false)]
    [InlineData(TenantStatus.RemovePending, true, false)]
    [InlineData(TenantStatus.Transfering, false, true)]
    [InlineData(TenantStatus.Transfering, true, false)]
    [InlineData(TenantStatus.Restoring, false, true)]
    [InlineData(TenantStatus.Restoring, true, false)]
    [InlineData(TenantStatus.Encryption, false, true)]
    [InlineData(TenantStatus.Encryption, true, false)]
    [InlineData(TenantStatus.Migrating, false, true)]
    [InlineData(TenantStatus.Migrating, true, true)]
    [InlineData(TenantStatus.Blocked, false, false)]
    [InlineData(TenantStatus.Blocked, true, false)]
    public async Task RunAsync_PortalStatus_DecidesAsTheApiAnsweredTheNodeService(TenantStatus status, bool anonymous, bool expected)
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal") { Status = status });

        var refusal = await RunAsync(
            [new TenantStatusFilter(NullLogger<TenantStatusFilter>.Instance, tenantManager)],
            anonymous ? SocketHandshakeAuthenticator.VisitorAction : SocketHandshakeAuthenticator.UserAction);

        (refusal is null).Should().Be(expected);
    }

    [Fact]
    public void TenantStatus_EveryValue_IsCoveredByTheStatusTest()
    {
        // TenantStatusFilter passes a status it does not name: a new one gets its rows here.
        Enum.GetValues<TenantStatus>().Should().BeEquivalentTo(
            [TenantStatus.Active, TenantStatus.Suspended, TenantStatus.RemovePending, TenantStatus.Transfering,
                TenantStatus.Restoring, TenantStatus.Migrating, TenantStatus.Encryption, TenantStatus.Blocked]);
    }

    /// <summary>A user opens a socket on an unpaid portal, as the client has to show what to pay; a visitor of a link does not.</summary>
    [Theory]
    [InlineData(TariffState.NotPaid, false, true)]
    [InlineData(TariffState.NotPaid, true, false)]
    [InlineData(TariffState.Paid, true, true)]
    public async Task RunAsync_UnpaidPortal_AllowsOnlyItsUsers(TariffState state, bool anonymous, bool expected)
    {
        await using var services = CreateServices();
        var (tenantManager, settings) = await CreatePortalAsync(services, new ASC.Web.Core.Utility.Settings.TenantAccessSettings());
        var configuration = new ConfigurationBuilder().Build();
        var coreBaseSettings = new CoreBaseSettings(configuration);
        var license = new LicenseReaderConfig(configuration);
        var tenantExtra = new ASC.Web.Studio.Utility.TenantExtra(tenantManager, Stub<ITariffService>.Create(new Tariff { State = state, DueDate = DateTime.MaxValue, Quotas = [] }), coreBaseSettings,
            new LicenseReader(tenantManager, null!, null!, license, null!, NullLogger<LicenseReader>.Instance), new ASC.Web.Studio.Core.SetupInfo(configuration), settings,
            new TenantExtraConfig(coreBaseSettings, license), null!, null!);

        var refusal = await RunAsync(
            [new PaymentFilter(NullLogger<PaymentFilter>.Instance, tenantExtra)],
            anonymous ? SocketHandshakeAuthenticator.VisitorAction : SocketHandshakeAuthenticator.UserAction);

        (refusal is null).Should().Be(expected);
        if (!expected)
        {
            refusal.Should().BeOfType<StatusCodeResult>().Which.StatusCode.Should().Be(StatusCodes.Status402PaymentRequired);
        }
    }

    [Theory]
    [InlineData("198.51.100.7", true)]
    [InlineData("203.0.113.5", false)]
    public async Task RunAsync_AddressOutsideTheAllowedOnes_Refuses(string address, bool expected)
    {
        await using var services = CreateServices();
        var (tenantManager, settings) = await CreatePortalAsync(services, new ASC.IPSecurity.IPRestrictionsSettings { Enable = true });
        var cache = services.GetRequiredService<IFusionCache>();
        await cache.SetAsync<List<ASC.IPSecurity.IPRestriction>>("iprestrictions1", [new() { TenantId = 1, Ip = "198.51.100.7" }], token: TestContext.Current.CancellationToken);
        var user = new Account(Guid.NewGuid(), "user", true);
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new CustomClaimsPrincipal(new ClaimsIdentity(user), user),
                Connection = { RemoteIpAddress = IPAddress.Parse(address) }
            }
        };
        accessor.HttpContext.Request.Host = new HostString("portal.example.com");
        var authContext = new AuthContext(accessor);
        var configuration = new ConfigurationBuilder().Build();
        var users = new UserManager(Stub<IUserService>.Create(new Dictionary<string, UserGroupRef>()), tenantManager, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, new ASC.Core.Users.Constants(configuration), null!, null!, null!, null!, null!, null!, null!);
        var ipSecurity = new ASC.IPSecurity.IPSecurity(configuration, accessor, authContext, tenantManager,
            new ASC.IPSecurity.IPRestrictionsService(null!, cache), users, settings, NullLogger<ASC.IPSecurity.IPSecurity>.Instance);

        var refusal = await RunAsync([new IpSecurityFilter(NullLogger<IpSecurityFilter>.Instance, authContext, ipSecurity)], SocketHandshakeAuthenticator.UserAction);

        (refusal is null).Should().Be(expected);
        if (!expected)
        {
            refusal.Should().BeOfType<Microsoft.AspNetCore.Mvc.ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        }
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddHybridCache((IConnectionMultiplexer)null!);
        return services.BuildServiceProvider();
    }

    /// <summary>Portal 1 with the given settings in the cache, where the settings manager finds them without a database.</summary>
    private static async Task<(TenantManager, SettingsManager)> CreatePortalAsync<T>(ServiceProvider services, T portalSettings) where T : class, ASC.Core.Common.Settings.ISettings<T>
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal") { OwnerId = Guid.NewGuid() });
        var cache = services.GetRequiredService<IFusionCache>();
        await cache.SetAsync($"{T.ID}1{Guid.Empty}", portalSettings, token: TestContext.Current.CancellationToken);
        return (tenantManager, new SettingsManager(services, NullLogger<SettingsManager>.Instance, null!, tenantManager, null!, cache));
    }

    /// <summary>Answers every call that returns a task of the answer's type with it, and fails any other.</summary>
    public class Stub<T> : DispatchProxy where T : class
    {
        private object _answer = null!;

        public static T Create(object answer)
        {
            var stub = Create<T, Stub<T>>();
            ((Stub<T>)(object)stub)._answer = answer;
            return stub;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var result = targetMethod!.ReturnType.GetGenericArguments().SingleOrDefault();
            return result?.IsInstanceOfType(_answer) == true
                ? typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [_answer])
                : throw new NotSupportedException(targetMethod.Name);
        }
    }

    [Fact]
    public async Task RunAsync_FilterOfAnyKindRefuses_RefusesTheHandshake()
    {
        IFilterMetadata[] added = [new AuthorizationRefusal(), new AsyncResourceRefusal(), new ResourceRefusal()];
        foreach (var filter in added)
        {
            var refusal = await RunAsync([new Passing(), filter], SocketHandshakeAuthenticator.UserAction);

            refusal.Should().BeOfType<StatusCodeResult>().Which.StatusCode.Should().Be(418, filter.GetType().Name);
        }

        (await RunAsync([new Silent()], SocketHandshakeAuthenticator.UserAction)).Should().NotBeNull();
        (await RunAsync([new Passing()], SocketHandshakeAuthenticator.UserAction)).Should().BeNull();
    }

    [Fact]
    public async Task RunAsync_SeveralFilters_RunInOrderAndStopAtTheRefusal()
    {
        var calls = new List<string>();

        await RunAsync(
            [new Recording("last", 2, calls), new AsyncResourceRefusal { Order = 1 }, new Recording("first", 0, calls)],
            SocketHandshakeAuthenticator.UserAction);

        calls.Should().Equal("first");
    }

    [Fact]
    public async Task RunAsync_ApiAuthorizationFilter_LeavesTheHandshakeToTheSocket()
    {
        // The endpoint allows anonymous callers: who they are is decided by the handshake itself.
        var policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();

        (await RunAsync([new AuthorizeFilter(policy)], SocketHandshakeAuthenticator.VisitorAction)).Should().BeNull();
    }

    private static async Task<IActionResult?> RunAsync(IEnumerable<IFilterMetadata> filters, ActionDescriptor action)
    {
        var options = new MvcOptions();
        foreach (var filter in filters)
        {
            options.Filters.Add(filter);
        }

        await using var services = new ServiceCollection().AddLogging().AddAuthorization().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("portal.example.com");
        context.Request.Path = "/socket.io/";
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new AllowAnonymousAttribute()), "Socket.IO"));
        return await new GlobalFilterRunner(Options.Create(options)).RunAsync(context, action);
    }

    private sealed class AuthorizationRefusal : IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context) => context.Result = new StatusCodeResult(418);
    }

    private sealed class AsyncResourceRefusal : IAsyncResourceFilter, IOrderedFilter
    {
        public int Order { get; init; }

        public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            context.Result = new StatusCodeResult(418);
            return Task.CompletedTask;
        }
    }

    private sealed class ResourceRefusal : IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context) => context.Result = new StatusCodeResult(418);

        public void OnResourceExecuted(ResourceExecutedContext context)
        {
        }
    }

    private sealed class Silent : IAsyncResourceFilter
    {
        public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next) => Task.CompletedTask;
    }

    private sealed class Passing : IAsyncResourceFilter
    {
        public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next) => await next();
    }

    private sealed class Recording(string name, int order, List<string> calls) : IAsyncResourceFilter, IOrderedFilter
    {
        public int Order => order;

        public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            calls.Add(name);
            await next();
        }
    }
}
