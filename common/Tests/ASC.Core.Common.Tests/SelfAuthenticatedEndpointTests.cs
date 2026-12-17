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
/// Why <see cref="SelfAuthenticatedEndpoint"/> is served by a scheme of its own: the behaviour of WebApplication the choice
/// rests on, and the scheme in the same pipeline.
/// </summary>
[Trait("Category", "Socket")]
public class SelfAuthenticatedEndpointTests
{
    private static readonly HttpClient _http = new();

    private const string Default = "default";

    [Fact]
    public async Task WebApplication_adds_its_own_authentication_first_when_the_main_pipeline_has_none()
    {
        var calls = await RequestAsync("/api", app => app.UseWhen(_ => true, branch => branch.UseAuthentication()));

        calls.Should().Equal("authentication", "tenant");
    }

    [Fact]
    public async Task An_endpoint_of_the_api_is_authenticated_after_the_tenant_is_known()
    {
        var calls = await RequestAsync("/api", app => app.UseAuthentication());

        calls.Should().Equal("tenant", "authentication");
    }

    [Fact]
    public async Task A_self_authenticated_endpoint_is_reached_without_the_default_authentication()
    {
        var calls = await RequestAsync("/self", app => app.UseAuthentication());

        calls.Should().Equal("tenant");
    }

    /// <summary>Requests <paramref name="path"/> from a host built as BaseStartup builds it and returns what ran, in order.</summary>
    private static async Task<List<string>> RequestAsync(string path, Action<IApplicationBuilder> useAuthentication)
    {
        var calls = new List<string>();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(calls);
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication("multi")
            .AddScheme<AuthenticationSchemeOptions, RecordingHandler>(Default, _ => { })
            .AddScheme<AuthenticationSchemeOptions, SelfAuthenticatedHandler>(SelfAuthenticatedHandler.SchemeName, _ => { })
            .AddPolicyScheme("multi", "multi", options => options.ForwardDefaultSelector = context =>
                context.GetEndpoint()?.Metadata.GetMetadata<SelfAuthenticatedEndpoint>() is not null ? SelfAuthenticatedHandler.SchemeName : Default);

        await using var app = builder.Build();
        app.UseRouting();
        app.Use(next => context =>
        {
            calls.Add("tenant");
            return next(context);
        });
        useAuthentication(app);
        app.UseAuthorization();
        app.MapGet("/api", () => "");
        app.MapGet("/self", () => "").WithMetadata(new SelfAuthenticatedEndpoint());
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var response = await _http.GetAsync(app.Urls.Single() + path, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return calls;
    }

    private sealed class RecordingHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, List<string> calls)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            calls.Add("authentication");
            return Task.FromResult(AuthenticateResult.NoResult());
        }
    }
}
