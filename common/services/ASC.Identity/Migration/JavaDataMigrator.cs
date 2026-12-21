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
/// refused for a reason that cannot change is recorded in the same transaction, so a client deleted or a consent
/// revoked here stays gone and a recorded row is not read again. A row that fails, or waits for what may change (the
/// Java secret, its user on a portal here), is not recorded and the next run reads it again, until
/// <see cref="WaitLimit"/> has passed since the first run that found Java rows of its portal: then a client waiting for
/// its creator moves with the portal's owner, and any other row is refused for good. A row that fails for a reason that may pass (a timeout, a lost connection, an unknown error) is read again at every
/// run, also after the wait; one that fails on an error of its data is refused once the wait has ended. The Java service is stopped before this one first starts: a change it makes to a row
/// already moved is not carried over. With the clients in the DynamoDB table (decision 25) they are already where this
/// service reads them: only the consents are moved.
/// </summary>
public sealed class JavaDataMigrator(
    IJavaDataSource source,
    IServiceScopeFactory scopeFactory,
    IdentitySettings settings,
    TimeProvider timeProvider,
    ILogger<JavaDataMigrator> logger)
{
    private const string NoneMethod = "none";

    /// <summary>How long a waiting or failing row is read again, counted from the first run that found Java rows of its portal.</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromDays(30);

    /// <summary>
    /// Moves what waits. <paramref name="encryption"/> is how the Java service encrypted the client secrets; null when its
    /// secret is not set, and then no client is moved in this run.
    /// </summary>
    public async Task<JavaMigrationResult> MigrateAsync(JavaEncryption encryption, CancellationToken cancellationToken)
    {
        var clients = settings.ClientStore == ClientStoreKind.DynamoDb ? [] : await source.ReadClientsAsync(cancellationToken);
        var consents = await source.ReadConsentsAsync(cancellationToken);
        var nothing = new JavaMigrationResult(0, 0, 0, 0, 0, 0, 0, 0);
        if (clients.Count == 0 && consents.Count == 0)
        {
            // A new installation has the empty Java tables the migration created: nothing to say above Debug.
            logger.DebugJavaNothingToMigrate();

            return nothing;
        }

        if (encryption == null && clients.Count > 0)
        {
            // The consents wait with their clients: the next start, with the secret, moves both.
            logger.ErrorJavaMigrationSecretMissing(clients.Count);

            return nothing;
        }

        encryption ??= JavaEncryption.None;

        // A secret under which no Java client decrypts is not the installation's: nothing is recorded and no wait starts,
        // so the clients move once it is corrected. One client that does not decrypt among others that do is a damaged
        // value or a client of another installation's archive, and waits as any other.
        if (encryption.Aes && clients.Count > 0 && !await SecretFitsAsync(encryption, clients, cancellationToken))
        {
            logger.ErrorJavaMigrationSecretWrong(clients.Count);

            return nothing;
        }

        var catalogue = new HashSet<string>(StringComparer.Ordinal);
        var portalOf = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        Dictionary<long, DateTime> waitEnds;
        // Decided once for the run, so a client and its consents are not split by the limit passing during it.
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var scopeManager = scope.ServiceProvider.GetRequiredService<OpenIddictScopeManager<OAuthScope>>();
            await foreach (var item in scopeManager.ListAsync(cancellationToken: cancellationToken))
            {
                catalogue.Add(await scopeManager.GetNameAsync(item, cancellationToken));
            }

            foreach (var client in clients)
            {
                portalOf[client.Row.ClientId] = client.Row.TenantId;
            }

            // A consent waits from the start of its client's portal; a consent whose client is nowhere is refused, not kept.
            // One lookup per client of a consent left, through the manager, which finds a client by its client id in
            // either store; once per start of the service.
            var applicationManager = scope.ServiceProvider.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
            foreach (var clientId in consents.Select(c => c.ClientId).Distinct(StringComparer.OrdinalIgnoreCase).Where(id => !portalOf.ContainsKey(id)))
            {
                if (await applicationManager.FindByClientIdAsync(clientId, cancellationToken) is { } application)
                {
                    portalOf[clientId] = application.TenantId;
                }
            }

            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            waitEnds = (await context.JavaMigrationStartedAsync([.. portalOf.Values.Distinct()], now, cancellationToken))
                .ToDictionary(p => p.Key, p => p.Value + WaitLimit);
        }

        DateTime? WaitEndOf(string clientId)
        {
            return portalOf.TryGetValue(clientId, out var tenantId) && waitEnds.TryGetValue(tenantId, out var end) ? end : null;
        }

        int clientsCreated = 0, clientsPresent = 0, clientsRefused = 0, failed = 0, waiting = 0;

        // A consent of a client that failed or waits in this run shares its outcome; any other consent of a missing client is refused.
        var pendingClients = new Dictionary<string, Outcome>(StringComparer.OrdinalIgnoreCase);
        foreach (var client in clients)
        {
            var row = client.Row;
            var waitEnd = WaitEndOf(row.ClientId) ?? now;
            var move = new RowMove(row.ClientId, OAuthJavaMove.Client, waitEnd, now >= waitEnd, $"client {row.ClientId} ({row.Name}) of portal {row.TenantId}");
            switch (await MoveOnceAsync(move, s => MigrateClientAsync(s, client, encryption, catalogue, move, cancellationToken), cancellationToken))
            {
                case Outcome.Created: clientsCreated++; break;
                case Outcome.Present: clientsPresent++; break;
                case Outcome.Refused: clientsRefused++; break;
                case Outcome.Waiting: waiting++; pendingClients[row.ClientId] = Outcome.Waiting; break;
                default: failed++; pendingClients[row.ClientId] = Outcome.Failed; break;
            }
        }

        int consentsCreated = 0, consentsPresent = 0, consentsRefused = 0;
        var refusedConsents = new Dictionary<(string ClientId, string Reason), int>();
        foreach (var consent in consents)
        {
            var waitEnd = WaitEndOf(consent.ClientId);
            var move = new RowMove(consent.ClientId, consent.PrincipalId, waitEnd ?? now, waitEnd is { } end && now >= end, $"consent of {consent.PrincipalId} to client {consent.ClientId}");
            switch (await MoveOnceAsync(move, s => MigrateConsentAsync(s, consent, catalogue, pendingClients, move, cancellationToken), cancellationToken))
            {
                case Outcome.Created: consentsCreated++; break;
                case Outcome.Present: consentsPresent++; break;
                case Outcome.Refused:
                    consentsRefused++;
                    var key = (consent.ClientId, move.RefusedFor);
                    refusedConsents[key] = refusedConsents.GetValueOrDefault(key) + 1;
                    break;
                case Outcome.Waiting: waiting++; break;
                default: failed++; break;
            }
        }

        // Once per client and reason: a portal's consents to one application are refused together.
        foreach (var ((clientId, reason), count) in refusedConsents)
        {
            logger.WarningJavaConsentsRefused(count, clientId, reason);
        }

        var result = new JavaMigrationResult(clientsCreated, clientsPresent, clientsRefused, consentsCreated, consentsPresent, consentsRefused, failed, waiting);
        if (waiting > 0)
        {
            logger.WarningJavaDataWaits(waitEnds.Values.Where(e => e > now).DefaultIfEmpty(now).Min(), result.ToString());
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
    /// not at all (CODE-ONLY). A failure rolls both back and leaves the row to the next run. Once its wait has ended, a
    /// failure of the row's data (<see cref="IsLasting"/>) is recorded as a refusal, in a transaction of its own, so it does
    /// not repeat at every start; any other failure leaves the row to the next run.
    /// </summary>
    private async Task<Outcome> MoveOnceAsync(RowMove row, Func<IServiceProvider, Task<Outcome>> move, CancellationToken cancellationToken)
    {
        try
        {
            await using var strategyScope = scopeFactory.CreateAsyncScope();
            var strategy = strategyScope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async () =>
            {
                // Each attempt in a scope of its own: the scope's context tracks what the attempt found or created, and an
                // attempt rolled back must not find it there.
                await using var scope = scopeFactory.CreateAsyncScope();
                var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

                var outcome = await move(scope.ServiceProvider);
                if (outcome is Outcome.Failed or Outcome.Waiting)
                {
                    return outcome;
                }

                context.JavaMoves.Add(new OAuthJavaMove { ClientId = row.ClientId, PrincipalId = row.PrincipalId, MovedOn = timeProvider.GetUtcNow().UtcDateTime });
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return outcome;
            });
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.WarningJavaRowFailed(row.ClientId, row.PrincipalId, e);
            if (!row.WaitEnded || !IsLasting(e))
            {
                return Outcome.Failed;
            }

            return await RefuseFailedAsync(row, e, cancellationToken);
        }
    }

    /// <summary>
    /// Whether a failure comes from the row's data and repeats at every run: a value the row holds, or a database error of
    /// the SQL classes 22 (data exception) and 23 (integrity constraint violation). Any other failure, a timeout or a lost
    /// connection included, is unknown, never a refusal.
    /// </summary>
    internal static bool IsLasting(Exception failure) => failure switch
    {
        FormatException or JsonException or ArgumentException or CryptographicException or InvalidCastException or OverflowException
            or OpenIddictExceptions.ValidationException => true,
        DbException { SqlState: { Length: 5 } state } => state.StartsWith("22", StringComparison.Ordinal) || state.StartsWith("23", StringComparison.Ordinal),
        { InnerException: { } inner } => IsLasting(inner),
        _ => false
    };

    private async Task<Outcome> RefuseFailedAsync(RowMove row, Exception failure, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            context.JavaMoves.Add(new OAuthJavaMove { ClientId = row.ClientId, PrincipalId = row.PrincipalId, MovedOn = timeProvider.GetUtcNow().UtcDateTime });
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.WarningJavaRowFailed(row.ClientId, row.PrincipalId, e);

            return Outcome.Failed;
        }

        row.Refuse(failure.GetType().Name);
        if (row.PrincipalId == OAuthJavaMove.Client)
        {
            logger.WarningJavaRowRefusedAfterFailures(row.Description, row.WaitEnd);
        }

        return Outcome.Refused;
    }

    private async Task<Outcome> MigrateClientAsync(IServiceProvider services, JavaClient client, JavaEncryption encryption, HashSet<string> catalogue, RowMove move, CancellationToken cancellationToken)
    {
        var applicationManager = services.GetRequiredService<OpenIddictApplicationManager<OAuthApplication>>();
        var row = client.Row;

        if (await applicationManager.FindByClientIdAsync(row.ClientId, cancellationToken) != null)
        {
            return Outcome.Present;
        }

        // The creator decides who reaches the client. One who never becomes a user of its portal here (no user id, removed
        // from the portal) is replaced by the portal's owner at once; one who may still come (a restore, a portal move) is
        // waited for, and replaced once the wait has ended. A portal without an owner here waits, then is refused.
        var named = Guid.TryParse(row.CreatedBy, out var creator);
        Guid? replaced = null;
        if (!named || await UserTenantAsync(services, creator, cancellationToken) != row.TenantId)
        {
            var context = services.GetRequiredService<IdentityDbContext>();
            var gone = !named || await context.RemovedUserOfTenant(creator.ToString(), row.TenantId).SingleAsync(cancellationToken) > 0;
            if (!gone && !move.WaitEnded)
            {
                return Wait(row, move, "its creator is not a user of its portal here", null);
            }

            var owners = await context.ActivePortalOwner(row.TenantId).ToListAsync(cancellationToken);
            if (owners.Count != 1 || !Guid.TryParse(owners[0], out var owner))
            {
                return Wait(row, move, "its creator is not a user of its portal here, and the portal has no owner here to take it", null);
            }

            replaced = owner;
        }

        var createdBy = replaced ?? creator;

        string secret;
        try
        {
            secret = encryption.Decrypt(row.ClientSecret);
        }
        catch (CryptographicException e)
        {
            // Other clients decrypt (SecretFitsAsync): a damaged value, or a client encrypted by another installation.
            return Wait(row, move, "its secret cannot be decrypted with the Java service's secret", e);
        }

        var scopes = client.Scopes.Where(catalogue.Contains).ToHashSet(StringComparer.Ordinal);
        var dropped = client.Scopes.Where(s => !catalogue.Contains(s)).ToList();
        if (dropped.Count > 0)
        {
            logger.WarningJavaClientScopesDropped(row.ClientId, string.Join(" ", dropped));
        }

        // OpenIddict stores no redirect address with a fragment or an iss parameter, which the Java service took: such an
        // address is left out with a warning, and the client keeps the others.
        var redirectUris = new HashSet<string>(StringComparer.Ordinal);
        foreach (var address in client.RedirectUris)
        {
            if (ClientValidator.IsCallback(address))
            {
                redirectUris.Add(address);
            }
            else
            {
                logger.WarningJavaClientAddressDropped(row.ClientId, row.Name, row.TenantId, "redirect", address, UnstorableAddress);
            }
        }

        if (redirectUris.Count == 0)
        {
            logger.WarningJavaClientRefused(row.ClientId, row.Name, row.TenantId, "none of its redirect addresses can be stored", null);

            return Outcome.Refused;
        }

        var logoutRedirectUri = row.LogoutRedirectUri;
        if (!string.IsNullOrEmpty(logoutRedirectUri) && !ClientValidator.IsCallback(logoutRedirectUri))
        {
            logger.WarningJavaClientAddressDropped(row.ClientId, row.Name, row.TenantId, "logout", logoutRedirectUri, UnstorableAddress);
            logoutRedirectUri = null;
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
            if (!string.IsNullOrEmpty(logoutRedirectUri))
            {
                descriptor.PostLogoutRedirectUris.Add(new Uri(logoutRedirectUri));
            }

            ClientService.SetAddressesAndScopes(descriptor, redirectUris, scopes);

            await applicationManager.PopulateAsync(application, descriptor, cancellationToken);
            await applicationManager.CreateAsync(application, secret, cancellationToken);
        }
        catch (Exception e) when (e is UriFormatException or OpenIddictExceptions.ValidationException)
        {
            // A value the model does not take is the same at every run.
            logger.WarningJavaClientRefused(row.ClientId, row.Name, row.TenantId, e.Message, e);

            return Outcome.Refused;
        }

        if (replaced is { } newCreator)
        {
            logger.WarningJavaClientCreatorReplaced(row.ClientId, row.Name, row.TenantId, row.CreatedBy, newCreator);
        }

        return Outcome.Created;
    }

    /// <summary>A client that waits for what may change, until its portal's wait has ended; then it is refused for good.</summary>
    private Outcome Wait(JavaClientRow row, RowMove move, string reason, Exception exception)
    {
        if (move.WaitEnded)
        {
            logger.WarningJavaClientWaitEnded(row.ClientId, row.Name, row.TenantId, move.WaitEnd, reason);

            return Outcome.Refused;
        }

        logger.WarningJavaClientWaits(row.ClientId, row.Name, row.TenantId, move.WaitEnd, reason, exception);

        return Outcome.Waiting;
    }

    private async Task<Outcome> MigrateConsentAsync(IServiceProvider services, JavaConsent consent, HashSet<string> catalogue, Dictionary<string, Outcome> pendingClients, RowMove move, CancellationToken cancellationToken)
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
            move.Refuse("its client is not here");

            return Outcome.Refused;
        }

        if (!Guid.TryParse(consent.PrincipalId, out var userId))
        {
            logger.DebugJavaConsentRefused(consent.PrincipalId, consent.ClientId, "its user is not a user id", null);
            move.Refuse("its user is not a user id");

            return Outcome.Refused;
        }

        // The Java consent does not name the user's portal; their user row does.
        var tenantId = await UserTenantAsync(services, userId, cancellationToken);
        if (tenantId == null)
        {
            if (move.WaitEnded)
            {
                move.Refuse("its user did not become a user here before the wait ended");

                return Outcome.Refused;
            }

            logger.DebugJavaConsentWaits(consent.PrincipalId, consent.ClientId, "its user is not a user here");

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

    /// <summary>
    /// Whether a Java client decrypts under <paramref name="encryption"/>: one of those read now, or one already decided
    /// on. The clients a run reads are only those not decided yet, so after a part has moved the rest alone says nothing
    /// about the secret.
    /// </summary>
    private async Task<bool> SecretFitsAsync(JavaEncryption encryption, IReadOnlyList<JavaClient> clients, CancellationToken cancellationToken)
    {
        if (clients.Any(c => Decrypts(encryption, c.Row.ClientSecret)))
        {
            return true;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var decided = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().DecidedJavaClientSecrets().ToListAsync(cancellationToken);

        return decided.Any(secret => Decrypts(encryption, secret));
    }

    private static bool Decrypts(JavaEncryption encryption, string value)
    {
        if (value == null)
        {
            return false;
        }

        try
        {
            encryption.Decrypt(value);

            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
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
        Waiting
    }

    private const string UnstorableAddress = "OpenIddict stores no redirect address with a fragment or an iss parameter";

    /// <summary>One Java row in this run: the record it gets, when its wait ends and why it was refused.</summary>
    private sealed class RowMove(string clientId, string principalId, DateTime waitEnd, bool waitEnded, string description)
    {
        public string ClientId { get; } = clientId;

        public string PrincipalId { get; } = principalId;

        public DateTime WaitEnd { get; } = waitEnd;

        public bool WaitEnded { get; } = waitEnded;

        public string Description { get; } = description;

        public string RefusedFor { get; private set; }

        public void Refuse(string reason)
        {
            RefusedFor = reason;
        }
    }
}
