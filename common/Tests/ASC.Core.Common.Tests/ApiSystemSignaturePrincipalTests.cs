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
/// The caller the ApiSystem signature schemes (<c>auth:allowskip:*</c>, <see cref="AuthHandler"/>) sign in, against the
/// default policy of a host built on <c>BaseStartup</c> (<see cref="AuthorizationPolicyProvider"/>): the Monolith serves
/// the ApiSystem actions under that policy, the ApiSystem service of its own under the framework's.
/// </summary>
public sealed class ApiSystemSignaturePrincipalTests
{
    private const string Scheme = "auth:allowskip:registerportal";

    [Fact]
    public async Task SkippedSignature_CallerOfTheScheme_PassesTheDefaultPolicyOfABaseStartupHost()
    {
        await using var provider = Build();
        var result = await Authenticate(provider, skip: true);

        result.Succeeded.Should().BeTrue();
        (await Authorize(provider, result.Principal!)).Should().BeTrue();
    }

    [Fact]
    public async Task NoSkipAndNoSignature_CallerOfTheScheme_IsNotSignedIn()
    {
        await using var provider = Build();
        var result = await Authenticate(provider, skip: false);

        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task DefaultPolicyOfABaseStartupHost_SignedInCallerWithoutTheScope_IsRefused()
    {
        await using var provider = Build();

        (await Authorize(provider, new ClaimsPrincipal(new ClaimsIdentity("test")))).Should().BeFalse();
    }

    private static async Task<bool> Authorize(ServiceProvider provider, ClaimsPrincipal principal)
    {
        var policy = await provider.GetRequiredService<IAuthorizationPolicyProvider>().GetDefaultPolicyAsync();

        return (await provider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(principal, null, policy.Requirements)).Succeeded;
    }

    private static async Task<AuthenticateResult> Authenticate(ServiceProvider provider, bool skip)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [Scheme] = skip ? "true" : "false", ["core:machinekey"] = "unit-test-key" })
            .Build();
        var context = new DefaultHttpContext { RequestServices = provider };
        var handler = new AuthHandler(
            provider.GetRequiredService<IOptionsMonitor<AuthenticationSchemeOptions>>(),
            NullLoggerFactory.Instance,
            UrlEncoder.Default,
            configuration,
            NullLogger<AuthHandler>.Instance,
            null!,
            new MachinePseudoKeys(configuration),
            new HttpContextAccessor { HttpContext = context });

        await handler.InitializeAsync(new AuthenticationScheme(Scheme, null, typeof(AuthHandler)), context);

        return await handler.AuthenticateAsync();
    }

    /// <summary>The policy provider and the scope handler as the hosts register them (ASC.Api.Core AuthorizationExtension).</summary>
    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddAuthorizationCore();
        services.AddSingleton<IAuthorizationHandler, ScopesAuthorizationHandler>();
        services.AddSingleton<IAuthorizationPolicyProvider, AuthorizationPolicyProvider>();

        return services.BuildServiceProvider();
    }
}
