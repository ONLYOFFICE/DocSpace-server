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

namespace ASC.Identity.Tests.Clients;

/// <summary>
/// What this region removes of a client that is gone (task 10.5): the grants a lookup finds without their client, once the
/// last of them is older than the grace, and a grant written while a delete ran, once the grace after the delete is over.
/// A lookup removes them only by a record of the removal, which the DynamoDB table keeps and the database does not: a
/// store that merely has no such client may be the wrong store.
/// </summary>
public partial class ClientsApiTests
{
    private static readonly TimeSpan _cleanupWait = TimeSpan.FromSeconds(60);

    /// <summary>Whether <see cref="RemoveBehindTheServiceAsync"/> leaves a record of the removal in the store.</summary>
    private protected virtual bool StoreKeepsRemovalRecords => false;

    [Fact]
    public async Task ConsentsList_OfAClientGone_RemovesItsGrantsOlderThanTheGrace_OnlyByARecordOfTheRemoval()
    {
        SkipWithoutStores();
        // Arrange
        var member = NewUser();
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(member, clientId, DateTime.UtcNow.AddHours(-1), _scope);
        var applicationId = await RemoveBehindTheServiceAsync(clientId);
        await AddTokenRowAsync(applicationId, DateTime.UtcNow.AddHours(-1));

        // Act
        using var response = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", member);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(response)).GetProperty("data").GetArrayLength().Should().Be(0);
        if (StoreKeepsRemovalRecords)
        {
            (await GrantsRemovedAsync(applicationId)).Should().BeTrue();

            return;
        }

        // The report did nothing, and the cleanup it would have started keeps the grants as well.
        await _apps[0].Services.GetRequiredService<RemovedClientCleaner>().CleanAsync(applicationId, removedHere: false);
        (await GrantCountAsync(applicationId)).Should().Be(2, "the store has neither the client nor a record of its removal");
    }

    /// <summary>The node that deleted the client needs no record: its own delete is one.</summary>
    [Fact]
    public async Task Cleanup_ByTheNodeThatDeletedTheClient_RemovesItsGrants_WithoutARecordInTheStore()
    {
        SkipWithoutStores();
        // Arrange
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), clientId, DateTime.UtcNow, _scope);
        var applicationId = await RemoveBehindTheServiceAsync(clientId);

        // Act
        await _apps[0].Services.GetRequiredService<RemovedClientCleaner>().CleanAsync(applicationId, removedHere: true);

        // Assert
        (await GrantCountAsync(applicationId)).Should().Be(0);
    }

    [Fact]
    public async Task Cleanup_KeepsTheGrantsOfAClientGone_WrittenWithinTheGrace()
    {
        SkipWithoutStores();
        // Arrange
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), clientId, DateTime.UtcNow, _scope);
        var applicationId = await RemoveBehindTheServiceAsync(clientId);

        // Act
        await _apps[0].Services.GetRequiredService<RemovedClientCleaner>().CleanAsync(applicationId, removedHere: false);

        // Assert
        (await GrantCountAsync(applicationId)).Should().Be(1);
    }

    [Fact]
    public async Task Cleanup_KeepsTheGrantsOfAClientGone_WhoseLastTokenIsWithinTheGrace()
    {
        SkipWithoutStores();
        // Arrange
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), clientId, DateTime.UtcNow.AddHours(-1), _scope);
        var applicationId = await RemoveBehindTheServiceAsync(clientId);
        await AddTokenRowAsync(applicationId, DateTime.UtcNow);

        // Act
        await _apps[0].Services.GetRequiredService<RemovedClientCleaner>().CleanAsync(applicationId, removedHere: false);

        // Assert
        (await GrantCountAsync(applicationId)).Should().Be(2);
    }

    [Fact]
    public async Task Cleanup_KeepsTheGrantsOfAClientThatIsFound()
    {
        SkipWithoutStores();
        // Arrange
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), clientId, DateTime.UtcNow.AddHours(-1), _scope);
        var applicationId = await ApplicationIdAsync(clientId);

        // Act
        await _apps[0].Services.GetRequiredService<RemovedClientCleaner>().CleanAsync(applicationId, removedHere: false);

        // Assert
        (await GrantCountAsync(applicationId)).Should().Be(1);
    }

    /// <summary>The DynamoDB table finds no client by an id in upper case; the grants of the client under that id stay.</summary>
    [Fact]
    public async Task Cleanup_OfTheClientIdInUpperCase_KeepsTheGrantsOfTheClient()
    {
        SkipWithoutStores();
        // Arrange
        var (clientId, _) = await CreateAsync(NewUser());
        await ConsentAsync(NewUser(), clientId, DateTime.UtcNow.AddHours(-1), _scope);
        var applicationId = await ApplicationIdAsync(clientId);

        // Act
        await _apps[0].Services.GetRequiredService<RemovedClientCleaner>().CleanAsync(applicationId.ToUpperInvariant(), removedHere: false);

        // Assert
        (await GrantCountAsync(applicationId)).Should().Be(1);
    }

    [Fact]
    public async Task Delete_RemovesTheConsentsGivenToTheClient_BeforeItAnswers()
    {
        SkipWithoutStores();
        // Arrange
        var owner = NewUser();
        var (clientId, _) = await CreateAsync(owner);
        var applicationId = await ApplicationIdAsync(clientId);
        _foreignClientIds.Add(applicationId);
        await AddConsentRowAsync(applicationId, NewUser(), DateTime.UtcNow);

        // Act
        using var deleted = await Send(HttpMethod.Delete, $"{Clients}/{clientId}", owner);

        // Assert
        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GrantCountAsync(applicationId)).Should().Be(0);
    }

    /// <summary>
    /// The node that deleted the client runs the cleanup again after its grace, 30 seconds here, the shortest the setting
    /// takes, with no age check: a grant written 5 seconds after the delete is still within the grace then, and goes too.
    /// </summary>
    [Fact]
    public async Task Delete_RemovesAGrantWrittenAfterIt_OnceTheGraceIsOver()
    {
        SkipWithoutStores();
        // Arrange
        using var node = await StartAsync(new() { ["identity:removedClientGrace"] = "0.00:00:30" });
        var owner = NewUser();
        var (clientId, _) = await CreateAsync(owner, node);
        var applicationId = await ApplicationIdAsync(clientId);
        _foreignClientIds.Add(applicationId);

        // Act
        using var deleted = await Send(HttpMethod.Delete, $"{Clients}/{clientId}", owner, client: node);
        await Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await AddConsentRowAsync(applicationId, NewUser(), DateTime.UtcNow);

        // Assert
        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GrantCountAsync(applicationId)).Should().Be(1);
        (await GrantsRemovedAsync(applicationId)).Should().BeTrue();
    }

    /// <summary>Deleting a member's clients at once runs the same cleanup after the grace for each of them.</summary>
    [Fact]
    public async Task DeleteUserClients_RemovesAGrantWrittenAfterIt_OnceTheGraceIsOver()
    {
        SkipWithoutStores();
        // Arrange
        using var node = await StartAsync(new() { ["identity:removedClientGrace"] = "0.00:00:30" });
        var owner = NewUser();
        var (clientId, _) = await CreateAsync(owner, node);
        var applicationId = await ApplicationIdAsync(clientId);
        _foreignClientIds.Add(applicationId);

        // Act
        using var deleted = await Send(HttpMethod.Delete, Clients, owner, client: node);
        await Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await AddConsentRowAsync(applicationId, NewUser(), DateTime.UtcNow);

        // Assert
        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GrantCountAsync(applicationId)).Should().Be(1);
        (await GrantsRemovedAsync(applicationId)).Should().BeTrue();
    }

    /// <summary>The cleanup a report starts, run here to its end.</summary>
    private protected Task CleanAsync(string applicationId, bool removedHere)
    {
        return _apps[0].Services.GetRequiredService<RemovedClientCleaner>().CleanAsync(applicationId, removedHere);
    }

    private protected async Task<string> ApplicationIdAsync(string clientId)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();

        return (await scope.ServiceProvider.GetRequiredService<IClientDirectory>().FindAsync(_tenantId, clientId))!.Id!;
    }

    /// <summary>A consent row of the application, written as a consent racing its delete would be.</summary>
    private async Task AddConsentRowAsync(string applicationId, Guid user, DateTime modifiedOn)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();
        context.Authorizations.Add(new OAuthAuthorization
        {
            Id = Guid.NewGuid().ToString(),
            ApplicationId = applicationId,
            TenantId = _tenantId,
            Subject = user.ToString(),
            Type = OpenIddictConstants.AuthorizationTypes.Permanent,
            Status = OpenIddictConstants.Statuses.Valid,
            CreationDate = modifiedOn,
            ModifiedOn = modifiedOn
        });
        await context.SaveChangesAsync();
    }

    /// <summary>A token of the application without an authorization, as a developer token is.</summary>
    private async Task AddTokenRowAsync(string applicationId, DateTime created)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();
        context.Tokens.Add(new OAuthToken
        {
            Id = Guid.NewGuid().ToString(),
            ApplicationId = applicationId,
            Subject = Guid.NewGuid().ToString(),
            Type = OpenIddictConstants.TokenTypeIdentifiers.AccessToken,
            Status = OpenIddictConstants.Statuses.Valid,
            CreationDate = created,
            ExpirationDate = created.AddHours(1)
        });
        await context.SaveChangesAsync();
    }

    private protected async Task<int> GrantCountAsync(string applicationId)
    {
        await using var scope = _apps[0].Services.CreateAsyncScope();
        await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();

        return await context.Authorizations.CountAsync(a => a.ApplicationId == applicationId)
            + await context.Tokens.CountAsync(t => t.ApplicationId == applicationId);
    }

    /// <summary>Whether the application's grants are gone within <see cref="_cleanupWait"/>: the cleanup runs off the request.</summary>
    private protected async Task<bool> GrantsRemovedAsync(string applicationId)
    {
        var until = DateTime.UtcNow + _cleanupWait;
        while (await GrantCountAsync(applicationId) > 0)
        {
            if (DateTime.UtcNow > until)
            {
                return false;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        return true;
    }
}
