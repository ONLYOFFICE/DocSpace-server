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

namespace ASC.Identity.Migration;

/// <summary>How the Java service encrypted its values: <c>spring.application.encryption.type</c> and its secret.</summary>
public sealed record JavaEncryption(bool Aes, string Secret)
{
    public static JavaEncryption WithAes(string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);

        return new JavaEncryption(true, secret);
    }

    /// <summary>The <c>noop</c> type: values were stored as they are.</summary>
    public static JavaEncryption None { get; } = new(false, null);

    public string Decrypt(string value)
    {
        return Aes ? JavaCiphertext.Decrypt(value, Secret) : value;
    }

    public string Encrypt(string value)
    {
        return Aes ? JavaCiphertext.Encrypt(value, Secret) : value;
    }

    /// <summary>Names the type only: the secret is never printed.</summary>
    public override string ToString()
    {
        return $"JavaEncryption {{ Aes = {Aes} }}";
    }
}

/// <summary>
/// What a run did: the clients and consents it created, found already there or moved by an earlier run (a consent of a
/// client moved and then deleted here counts so), and refused.
/// </summary>
public sealed record JavaMigrationResult(
    int ClientsCreated,
    int ClientsPresent,
    int ClientsRefused,
    int ConsentsCreated,
    int ConsentsPresent,
    int ConsentsRefused);

/// <summary>
/// Moves the clients and consents of the Java service into the tables of this one. A moved row is recorded and not moved
/// again, so a client deleted or a consent revoked here stays gone; a row the Java service adds later is moved by the
/// next run. What it cannot move is logged and counted, and the run goes on. With the clients in the DynamoDB table
/// (decision 25) they are already where this service reads them: only the consents are moved.
/// </summary>
public sealed class JavaDataMigrator(
    IJavaDataSource source,
    IDbContextFactory<IdentityDbContext> dbContextFactory,
    OpenIddictApplicationManager<OAuthApplication> applicationManager,
    OpenIddictAuthorizationManager<OAuthAuthorization> authorizationManager,
    OpenIddictScopeManager<OAuthScope> scopeManager,
    InstanceCrypto instanceCrypto,
    IdentitySettings settings,
    ILogger<JavaDataMigrator> logger)
{
    private const string NoneMethod = "none";

    public async Task<JavaMigrationResult> MigrateAsync(JavaEncryption encryption, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encryption);

        var catalogue = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var scope in scopeManager.ListAsync(cancellationToken: cancellationToken))
        {
            catalogue.Add(await scopeManager.GetNameAsync(scope, cancellationToken));
        }

        var moved = new HashSet<(string, string)>();
        await using (var context = await dbContextFactory.CreateDbContextAsync(cancellationToken))
        {
            await foreach (var move in context.JavaMovesAsync().WithCancellation(cancellationToken))
            {
                moved.Add(Key(move.ClientId, move.PrincipalId));
            }
        }

        int clientsCreated = 0, clientsPresent = 0, clientsRefused = 0;
        var clients = settings.ClientStore == ClientStoreKind.DynamoDb ? [] : await source.ReadClientsAsync(cancellationToken);
        foreach (var client in clients)
        {
            switch (await MoveOnceAsync(moved, client.Row.ClientId, OAuthJavaMove.Client, () => MigrateClientAsync(client, encryption, catalogue, cancellationToken), cancellationToken))
            {
                case Outcome.Created: clientsCreated++; break;
                case Outcome.Present: clientsPresent++; break;
                default: clientsRefused++; break;
            }
        }

        int consentsCreated = 0, consentsPresent = 0, consentsRefused = 0;
        foreach (var consent in await source.ReadConsentsAsync(cancellationToken))
        {
            switch (await MoveOnceAsync(moved, consent.ClientId, consent.PrincipalId, () => MigrateConsentAsync(consent, catalogue, moved, cancellationToken), cancellationToken))
            {
                case Outcome.Created: consentsCreated++; break;
                case Outcome.Present: consentsPresent++; break;
                default: consentsRefused++; break;
            }
        }

        var result = new JavaMigrationResult(clientsCreated, clientsPresent, clientsRefused, consentsCreated, consentsPresent, consentsRefused);
        if (clientsRefused + consentsRefused > 0)
        {
            logger.WarningJavaDataRefused(result.ToString());
        }
        else
        {
            logger.InformationJavaDataMigrated(result.ToString());
        }

        return result;
    }

    // The record is written after the row is created or found here: a run stopped in between finds the row and
    // records it then.
    private async Task<Outcome> MoveOnceAsync(HashSet<(string, string)> moved, string clientId, string principalId, Func<Task<Outcome>> move, CancellationToken cancellationToken)
    {
        if (moved.Contains(Key(clientId, principalId)))
        {
            return Outcome.Present;
        }

        var outcome = await move();
        if (outcome != Outcome.Refused)
        {
            await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            context.JavaMoves.Add(new OAuthJavaMove { ClientId = clientId, PrincipalId = principalId, MovedOn = DateTime.UtcNow });
            await context.SaveChangesAsync(cancellationToken);
        }

        return outcome;
    }

    // The columns compare without case, as the Java keys did.
    private static (string, string) Key(string clientId, string principalId)
    {
        return (clientId.ToLowerInvariant(), principalId.ToLowerInvariant());
    }

    private async Task<Outcome> MigrateClientAsync(JavaClient client, JavaEncryption encryption, HashSet<string> catalogue, CancellationToken cancellationToken)
    {
        var row = client.Row;

        if (await applicationManager.FindByClientIdAsync(row.ClientId, cancellationToken) != null)
        {
            return Outcome.Present;
        }

        if (!Guid.TryParse(row.CreatedBy, out var createdBy))
        {
            logger.DebugJavaClientRefused(row.ClientId, "its creator is not a user id", null);

            return Outcome.Refused;
        }

        // The owner decides who reaches the client; a client of a removed member was deleted with them in the Java service.
        if (await UserTenantAsync(createdBy, cancellationToken) != row.TenantId)
        {
            logger.DebugJavaClientRefused(row.ClientId, "its creator is not an active user of its portal here", null);

            return Outcome.Refused;
        }

        try
        {
            var secret = encryption.Decrypt(row.ClientSecret);
            var scopes = client.Scopes.Where(catalogue.Contains).ToHashSet(StringComparer.Ordinal);
            var dropped = client.Scopes.Where(s => !catalogue.Contains(s)).ToList();
            if (dropped.Count > 0)
            {
                logger.WarningJavaClientScopesDropped(row.ClientId, string.Join(" ", dropped));
            }

            var now = DateTime.UtcNow;
            var application = new OAuthApplication
            {
                TenantId = checked((int)row.TenantId),
                Description = row.Description,
                Logo = row.Logo,
                WebsiteUrl = row.WebsiteUrl,
                TermsUrl = row.TermsUrl,
                PolicyUrl = row.PolicyUrl,
                AllowedOrigins = ClientDtoHelper.WriteOrigins(client.AllowedOrigins),
                EncryptedSecret = instanceCrypto.Encrypt(secret),
                AllowPkce = client.AuthenticationMethods.Contains(NoneMethod, StringComparer.Ordinal),
                IsPublic = row.IsPublic ?? false,
                Enabled = row.IsEnabled ?? true,
                CreatedOn = row.CreatedOn ?? now,
                CreatedBy = createdBy,
                ModifiedOn = row.ModifiedOn,
                ModifiedBy = Guid.TryParse(row.ModifiedBy, out var modifiedBy) ? modifiedBy : null
            };

            var descriptor = ClientService.NewDescriptor(row.ClientId, row.Name);
            if (!string.IsNullOrEmpty(row.LogoutRedirectUri))
            {
                descriptor.PostLogoutRedirectUris.Add(new Uri(row.LogoutRedirectUri));
            }

            ClientService.SetAddressesAndScopes(descriptor, [.. client.RedirectUris], scopes);

            await applicationManager.PopulateAsync(application, descriptor, cancellationToken);
            await applicationManager.CreateAsync(application, secret, cancellationToken);

            return Outcome.Created;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.DebugJavaClientRefused(row.ClientId, e.GetType().Name, e);

            return Outcome.Refused;
        }
    }

    private async Task<Outcome> MigrateConsentAsync(JavaConsent consent, HashSet<string> catalogue, HashSet<(string, string)> moved, CancellationToken cancellationToken)
    {
        var application = await applicationManager.FindByClientIdAsync(consent.ClientId, cancellationToken);
        if (application == null)
        {
            // A client this service moved and then deleted: its consents are recorded, not refused at every start.
            if (moved.Contains(Key(consent.ClientId, OAuthJavaMove.Client)))
            {
                return Outcome.Present;
            }

            logger.DebugJavaConsentRefused(consent.PrincipalId, consent.ClientId, "its client is not here", null);

            return Outcome.Refused;
        }

        if (!Guid.TryParse(consent.PrincipalId, out var userId))
        {
            logger.DebugJavaConsentRefused(consent.PrincipalId, consent.ClientId, "its user is not a user id", null);

            return Outcome.Refused;
        }

        // The Java consent does not name the user's portal; their user row does.
        var tenantId = await UserTenantAsync(userId, cancellationToken);
        if (tenantId == null)
        {
            logger.DebugJavaConsentRefused(consent.PrincipalId, consent.ClientId, "its user is not an active user here", null);

            return Outcome.Refused;
        }

        try
        {
            return await CreateConsentAsync(consent, application, userId, tenantId.Value, catalogue, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.DebugJavaConsentRefused(consent.PrincipalId, consent.ClientId, e.GetType().Name, e);

            return Outcome.Refused;
        }
    }

    private async Task<Outcome> CreateConsentAsync(JavaConsent consent, OAuthApplication application, Guid userId, int tenantId, HashSet<string> catalogue, CancellationToken cancellationToken)
    {
        var applicationId = await applicationManager.GetIdAsync(application, cancellationToken);
        var subject = userId.ToString();

        await foreach (var existing in authorizationManager.FindAsync(subject, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, scopes: null, cancellationToken))
        {
            if (existing.TenantId == tenantId)
            {
                return Outcome.Present;
            }
        }

        // The Java consent keeps only its last change; the pruning of unused consents reads the same moment.
        var changed = DateTime.SpecifyKind(consent.ModifiedAt ?? DateTime.UtcNow, DateTimeKind.Utc);
        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = subject,
            Type = AuthorizationTypes.Permanent,
            Status = Statuses.Valid,
            CreationDate = changed
        };
        descriptor.Scopes.UnionWith(consent.Scopes.Where(catalogue.Contains));

        var authorization = new OAuthAuthorization { TenantId = tenantId, ModifiedOn = changed };
        await authorizationManager.PopulateAsync(authorization, descriptor, cancellationToken);
        await authorizationManager.CreateAsync(authorization, cancellationToken);

        return Outcome.Created;
    }

    private async Task<int?> UserTenantAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var tenants = await context.ActiveUserTenant(userId.ToString()).ToListAsync(cancellationToken);

        return tenants.Count == 1 ? tenants[0] : null;
    }

    private enum Outcome
    {
        Created,
        Present,
        Refused
    }
}
