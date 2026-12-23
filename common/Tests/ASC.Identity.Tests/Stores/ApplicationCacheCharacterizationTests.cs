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
/// How long a node goes on accepting a client another node changed or deleted. Each provider is a node with the service's
/// registration and the same database. The OpenIddict entity cache lives in one scope, a request: a request that read the
/// client keeps it, the next one reads it again. The tests need the database in IDENTITY_TESTS_MYSQL and are skipped
/// without it.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class ApplicationCacheCharacterizationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OpenIddictEntityCache_KeepsAClientForOneRequestOnly_TheNextRequestSeesWhatAnotherNodeChanged()
    {
        IdentityDatabase.SkipWithoutDatabase();

        await using var nodeA = Node();
        await using var nodeB = Node();
        var clientId = Guid.NewGuid().ToString();
        try
        {
            await using (var scope = nodeA.CreateAsyncScope())
            {
                var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
                var tenantId = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Set<ASC.Core.Common.EF.Model.DbTenant>()
                    .OrderBy(t => t.Id).Select(t => t.Id).FirstAsync(Ct);
                var application = new OAuthApplication { TenantId = tenantId, CreatedOn = DateTime.UtcNow, CreatedBy = Guid.NewGuid() };
                await manager.PopulateAsync(application, ClientService.NewDescriptor(clientId, nameof(ApplicationCacheCharacterizationTests)), Ct);
                await manager.CreateAsync(application, "first", Ct);
            }

            await using var request = nodeB.CreateAsyncScope();
            (await ValidAsync(request, clientId, "first")).Should().BeTrue();

            await using (var scope = nodeA.CreateAsyncScope())
            {
                var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
                await manager.UpdateAsync((await manager.FindByClientIdAsync(clientId, Ct))!, "second", Ct);
            }

            (await ValidAsync(request, clientId, "first")).Should().BeTrue("the request read the client before the change");
            await using (var next = nodeB.CreateAsyncScope())
            {
                (await ValidAsync(next, clientId, "first")).Should().BeFalse();
                (await ValidAsync(next, clientId, "second")).Should().BeTrue();
            }

            await using (var scope = nodeA.CreateAsyncScope())
            {
                var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
                await manager.DeleteAsync((await manager.FindByClientIdAsync(clientId, Ct))!, Ct);
            }

            await using (var next = nodeB.CreateAsyncScope())
            {
                (await next.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().FindByClientIdAsync(clientId, Ct)).Should().BeNull();
            }
        }
        finally
        {
            await using var scope = nodeA.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Set<OAuthApplication>()
                .Where(a => a.ClientId == clientId).ExecuteDeleteAsync(Ct);
        }
    }

    private static async Task<bool> ValidAsync(AsyncServiceScope scope, string clientId, string secret)
    {
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var application = await manager.FindByClientIdAsync(clientId, Ct);

        return application is not null && await manager.ValidateClientSecretAsync(application, secret, Ct);
    }

    private static ServiceProvider Node()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
                ["ConnectionStrings:default:providerName"] = "MySql.Data.MySqlClient"
            })
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddIdentityServices(configuration)
            .BuildServiceProvider();
    }
}
