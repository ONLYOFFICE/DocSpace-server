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

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// What OpenIddict's application manager refuses of a client's addresses when it saves, with the service's own
/// registration. <see cref="ClientValidator.IsCallback"/> refuses the same addresses first, under their field, because
/// the manager's refusal names none. The manager looks the client id up before it refuses, so the tests need the
/// database (<see cref="IdentityDatabase"/>) and are skipped without it.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class ApplicationValidationCharacterizationTests
{
    [Theory]
    [InlineData("https://app.example.com/callback#state", true)]
    [InlineData("https://app.example.com/callback?iss=https://other.example.com", true)]
    [InlineData("https://app.example.com/callback#state", false)]
    [InlineData("https://app.example.com/callback?iss=https://other.example.com", false)]
    public async Task Create_WithACallbackThatHasAFragmentOrAnIssuerParameter_IsRefusedWithoutAFieldName(string address, bool redirect)
    {
        IdentityDatabase.SkipWithoutDatabase();
        ClientValidator.IsCallback(address).Should().BeFalse();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
                ["ConnectionStrings:default:providerName"] = IdentityDatabase.ProviderName
            })
            .Build();
        await using var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddIdentityServices(configuration)
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var descriptor = ClientService.NewDescriptor(Guid.NewGuid().ToString(), "ApplicationValidationCharacterizationTests");
        (redirect ? descriptor.RedirectUris : descriptor.PostLogoutRedirectUris).Add(new Uri(address));
        var application = new OAuthApplication { CreatedOn = DateTime.UtcNow, CreatedBy = Guid.NewGuid() };
        await manager.PopulateAsync(application, descriptor, TestContext.Current.CancellationToken);

        var create = () => manager.CreateAsync(application, "secret", TestContext.Current.CancellationToken).AsTask();

        var refusal = (await create.Should().ThrowAsync<OpenIddictExceptions.ValidationException>()).Which;
        refusal.Results.Should().ContainSingle().Which.MemberNames.Should().BeEmpty();
    }
}
