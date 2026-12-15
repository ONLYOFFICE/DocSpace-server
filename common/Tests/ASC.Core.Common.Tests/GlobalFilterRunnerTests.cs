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
    public async Task A_portal_opens_sockets_as_the_api_answered_the_node_service(TenantStatus status, bool anonymous, bool expected)
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal") { Status = status });

        var refusal = await RunAsync(
            [new TenantStatusFilter(NullLogger<TenantStatusFilter>.Instance, tenantManager)],
            anonymous ? SocketHandshakeAuthenticator.VisitorAction : SocketHandshakeAuthenticator.UserAction);

        (refusal is null).Should().Be(expected);
    }

    [Fact]
    public void Every_status_of_a_portal_is_decided_above()
    {
        // TenantStatusFilter passes a status it does not name: a new one gets its rows here.
        Enum.GetValues<TenantStatus>().Should().BeEquivalentTo(
            [TenantStatus.Active, TenantStatus.Suspended, TenantStatus.RemovePending, TenantStatus.Transfering,
                TenantStatus.Restoring, TenantStatus.Migrating, TenantStatus.Encryption, TenantStatus.Blocked]);
    }

    [Fact]
    public async Task A_filter_of_any_kind_added_to_the_api_refuses_the_handshake()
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
    public async Task Filters_run_in_their_order_and_stop_at_the_refusal()
    {
        var calls = new List<string>();

        await RunAsync(
            [new Recording("last", 2, calls), new AsyncResourceRefusal { Order = 1 }, new Recording("first", 0, calls)],
            SocketHandshakeAuthenticator.UserAction);

        calls.Should().Equal("first");
    }

    [Fact]
    public async Task The_authorization_filter_of_the_api_leaves_the_handshake_to_the_socket()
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
