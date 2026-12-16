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
/// What a run did with the rows no earlier run decided on: the clients and consents it created, found already here, refused
/// for good, the rows that failed and the rows that wait for something that may change; the next run reads those two again.
/// </summary>
public sealed record JavaMigrationResult(
    int ClientsCreated,
    int ClientsPresent,
    int ClientsRefused,
    int ConsentsCreated,
    int ConsentsPresent,
    int ConsentsRefused,
    int Failed,
    int Waiting);

/// <summary>
/// Moves the clients and consents of the Java service into the tables of this one. A row created, found already here or
/// refused for a reason that cannot change is recorded in the same transaction, so a client deleted or a consent revoked here
/// stays gone and a recorded row is not read again. A row that fails, or waits for what may change (the Java secret, its user
/// on a portal here), is not recorded and the next run reads it again; a row still waiting <see cref="WaitLimit"/> after the
/// first run that found Java rows is refused for good. The
/// Java service is stopped before this one first starts: a change it makes to a row already moved is not carried over. With
/// the clients in the DynamoDB table (decision 25) they are already where this service reads them: only the consents are
/// moved.
/// </summary>
public sealed class JavaDataMigrator(
    IJavaDataSource source,
    IServiceScopeFactory scopeFactory,
    IdentitySettings settings,
    TimeProvider timeProvider,
    ILogger<JavaDataMigrator> logger)
{
    private const string NoneMethod = "none";

    /// <summary>How long a waiting row is read again, counted from the first run that found Java rows.</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromDays(30);

    public async Task<JavaMigrationResult> MigrateAsync(JavaEncryption encryption, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encryption);

        var clients = settings.ClientStore == ClientStoreKind.DynamoDb ? [] : await source.ReadClientsAsync(cancellationToken);
        var consents = await source.ReadConsentsAsync(cancellationToken);
        if (clients.Count == 0 && consents.Count == 0)
        {
            var nothing = new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 0);
            logger.InformationJavaDataMigrated(nothing.ToString());

            return nothing;
        }

        var catalogue = new HashSet<string>(StringComparer.Ordinal);
        DateTime waitEnds;
        bool waitEnded;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var scopeManager = scope.ServiceProvider.GetRequiredService<OpenIddictScopeManager<OAuthScope>>();
            await foreach (var item in scopeManager.ListAsync(cancellationToken: cancellationToken))
            {
                catalogue.Add(await scopeManager.GetNameAsync(item, cancellationToken));
            }

            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            // Decided once for the run, so a client and its consents are not split by the limit passing during it.
            var now = timeProvider.GetUtcNow().UtcDateTime;
            waitEnds = await context.JavaMigrationStartedAsync(now, cancellationToken) + WaitLimit;
            waitEnded = now >= waitEnds;
        }

        int clientsCreated = 0, clientsPresent = 0, clientsRefused = 0, failed = 0, waiting = 0, waitEndedRows = 0;

        // A consent of a client that failed or waits in this run shares its outcome; any other consent of a missing client is refused.
        var pendingClients = new Dictionary<string, Outcome>(StringComparer.OrdinalIgnoreCase);
        foreach (var client in clients)
        {
            switch (await MoveOnceAsync(client.Row.ClientId, OAuthJavaMove.Client, waitEnded, s => MigrateClientAsync(s, client, encryption, catalogue, cancellationToken), cancellationToken))
            {
                case Outcome.Created: clientsCreated++; break;
                case Outcome.Present: clientsPresent++; break;
                case Outcome.Refused: clientsRefused++; break;
                case Outcome.WaitEnded: clientsRefused++; waitEndedRows++; break;
                case Outcome.Waiting: waiting++; pendingClients[client.Row.ClientId] = Outcome.Waiting; break;
                default: failed++; pendingClients[client.Row.ClientId] = Outcome.Failed; break;
            }
        }

        int consentsCreated = 0, consentsPresent = 0, consentsRefused = 0;
        foreach (var consent in consents)
        {
            switch (await MoveOnceAsync(consent.ClientId, consent.PrincipalId, waitEnded, s => MigrateConsentAsync(s, consent, catalogue, pendingClients, cancellationToken), cancellationToken))
            {
                case Outcome.Created: consentsCreated++; break;
                case Outcome.Present: consentsPresent++; break;
                case Outcome.Refused: consentsRefused++; break;
                case Outcome.WaitEnded: consentsRefused++; waitEndedRows++; break;
                case Outcome.Waiting: waiting++; break;
                default: failed++; break;
            }
        }

        var result = new JavaMigrationResult(clientsCreated, clientsPresent, clientsRefused, consentsCreated, consentsPresent, consentsRefused, failed, waiting);
        if (waitEndedRows > 0)
        {
            logger.WarningJavaWaitEnded(waitEndedRows, waitEnds);
        }

        if (waiting > 0)
        {
            logger.WarningJavaDataWaits(waitEnds, result.ToString());
        }
        else if (failed > 0)
        {
            logger.WarningJavaDataFailed(result.ToString());
        }
        else
        {
            logger.InformationJavaDataMigrated(result.ToString());
        }

        return result;
    }

    /// <summary>
    /// Decides one row in a transaction of its own: what it creates and the record of the decision are written together or
    /// not at all (CODE-ONLY). A failure rolls both back and leaves the row to the next run; so does a wait before
    /// the limit, and a wait once <paramref name="waitEnded"/> is recorded as a refusal.
    /// </summary>
    private async Task<Outcome> MoveOnceAsync(string clientId, string principalId, bool waitEnded, Func<IServiceProvider, Task<Outcome>> move, CancellationToken cancellationToken)
    {
        try
        {
            await using var strategyScope = scopeFactory.CreateAsyncScope();
            var strategy = strategyScope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async () =>
            {
                // Each attempt in a scope of its own: the OpenIddict managers keep what they found or created in the scope,
                // and an attempt rolled back must not find it there.
                await using var scope = scopeFactory.CreateAsyncScope();
                var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

                var outcome = await move(scope.ServiceProvider);
                if (outcome == Outcome.Waiting && waitEnded)
                {
                    logger.DebugJavaRowWaitEnded(clientId, principalId);
                    outcome = Outcome.WaitEnded;
                }

                if (outcome is Outcome.Failed or Outcome.Waiting)
                {
                    return outcome;
                }

                context.JavaMoves.Add(new OAuthJavaMove { ClientId = clientId, PrincipalId = principalId, MovedOn = timeProvider.GetUtcNow().UtcDateTime });
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return outcome;
            });
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.DebugJavaRowFailed(clientId, principalId, e);

            return Outcome.Failed;
        }
    }

    private async Task<Outcome> MigrateClientAsync(IServiceProvider services, JavaClient client, JavaEncryption encryption, HashSet<string> catalogue, CancellationToken cancellationToken)
    {
        var applicationManager = services.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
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

        // The owner decides who reaches the client. The portal or the user may come later (a restore, a portal move).
        if (await UserTenantAsync(services, createdBy, cancellationToken) != row.TenantId)
        {
            logger.DebugJavaClientWaits(row.ClientId, "its creator is not an active user of its portal here", null);

            return Outcome.Waiting;
        }

        string secret;
        try
        {
            secret = encryption.Decrypt(row.ClientSecret);
        }
        catch (CryptographicException e)
        {
            // A wrong identity:javaMigration secret is corrected and the service started again.
            logger.DebugJavaClientWaits(row.ClientId, "its secret cannot be decrypted with the Java service's secret", e);

            return Outcome.Waiting;
        }

        var scopes = client.Scopes.Where(catalogue.Contains).ToHashSet(StringComparer.Ordinal);
        var dropped = client.Scopes.Where(s => !catalogue.Contains(s)).ToList();
        if (dropped.Count > 0)
        {
            logger.WarningJavaClientScopesDropped(row.ClientId, string.Join(" ", dropped));
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var application = new OAuthApplication
        {
            TenantId = checked((int)row.TenantId),
            Description = row.Description,
            Logo = row.Logo,
            WebsiteUrl = row.WebsiteUrl,
            TermsUrl = row.TermsUrl,
            PolicyUrl = row.PolicyUrl,
            AllowedOrigins = ClientDtoHelper.WriteOrigins(client.AllowedOrigins),
            EncryptedSecret = services.GetRequiredService<InstanceCrypto>().Encrypt(secret),
            AllowPkce = client.AuthenticationMethods.Contains(NoneMethod, StringComparer.Ordinal),
            IsPublic = row.IsPublic ?? false,
            Enabled = row.IsEnabled ?? true,
            CreatedOn = row.CreatedOn ?? now,
            CreatedBy = createdBy,
            ModifiedOn = row.ModifiedOn,
            ModifiedBy = Guid.TryParse(row.ModifiedBy, out var modifiedBy) ? modifiedBy : null
        };

        try
        {
            var descriptor = ClientService.NewDescriptor(row.ClientId, row.Name);
            if (!string.IsNullOrEmpty(row.LogoutRedirectUri))
            {
                descriptor.PostLogoutRedirectUris.Add(new Uri(row.LogoutRedirectUri));
            }

            ClientService.SetAddressesAndScopes(descriptor, [.. client.RedirectUris], scopes);

            await applicationManager.PopulateAsync(application, descriptor, cancellationToken);
            await applicationManager.CreateAsync(application, secret, cancellationToken);
        }
        catch (Exception e) when (e is UriFormatException or OpenIddictExceptions.ValidationException)
        {
            // A value the model does not take is the same at every run.
            logger.DebugJavaClientRefused(row.ClientId, e.GetType().Name, e);

            return Outcome.Refused;
        }

        return Outcome.Created;
    }

    private async Task<Outcome> MigrateConsentAsync(IServiceProvider services, JavaConsent consent, HashSet<string> catalogue, Dictionary<string, Outcome> pendingClients, CancellationToken cancellationToken)
    {
        var applicationManager = services.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var application = await applicationManager.FindByClientIdAsync(consent.ClientId, cancellationToken);
        if (application == null)
        {
            if (pendingClients.TryGetValue(consent.ClientId, out var pending))
            {
                return pending;
            }

            // A client refused, deleted here after it was moved, or gone from the Java tables: the consent has nothing to point at.
            logger.DebugJavaConsentRefused(consent.PrincipalId, consent.ClientId, "its client is not here", null);

            return Outcome.Refused;
        }

        if (!Guid.TryParse(consent.PrincipalId, out var userId))
        {
            logger.DebugJavaConsentRefused(consent.PrincipalId, consent.ClientId, "its user is not a user id", null);

            return Outcome.Refused;
        }

        // The Java consent does not name the user's portal; their user row does.
        var tenantId = await UserTenantAsync(services, userId, cancellationToken);
        if (tenantId == null)
        {
            logger.DebugJavaConsentWaits(consent.PrincipalId, consent.ClientId, "its user is not an active user here");

            return Outcome.Waiting;
        }

        var authorizationManager = services.GetRequiredService<OpenIddictAuthorizationManager<OAuthAuthorization>>();
        var applicationId = await applicationManager.GetIdAsync(application, cancellationToken);
        var subject = userId.ToString();

        await foreach (var existing in authorizationManager.FindAsync(subject, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, scopes: null, cancellationToken))
        {
            if (existing.TenantId == tenantId)
            {
                return Outcome.Present;
            }
        }

        // The pruning of unused consents reads the last change: a consent moved now counts as changed now, so its user has
        // the pruning's whole period to use the client again, as the Java service kept a consent while it was used.
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = subject,
            Type = AuthorizationTypes.Permanent,
            Status = Statuses.Valid,
            CreationDate = DateTime.SpecifyKind(consent.ModifiedAt ?? now, DateTimeKind.Utc)
        };
        descriptor.Scopes.UnionWith(consent.Scopes.Where(catalogue.Contains));

        var authorization = new OAuthAuthorization { TenantId = tenantId.Value, ModifiedOn = now };
        await authorizationManager.PopulateAsync(authorization, descriptor, cancellationToken);
        await authorizationManager.CreateAsync(authorization, cancellationToken);

        return Outcome.Created;
    }

    private static async Task<int?> UserTenantAsync(IServiceProvider services, Guid userId, CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<IdentityDbContext>();

        var tenants = await context.ActiveUserTenant(userId.ToString()).ToListAsync(cancellationToken);

        return tenants.Count == 1 ? tenants[0] : null;
    }

    private enum Outcome
    {
        Created,
        Present,
        Refused,
        Failed,
        Waiting,

        /// <summary>Refused for good: it waited past the limit.</summary>
        WaitEnded
    }
}
