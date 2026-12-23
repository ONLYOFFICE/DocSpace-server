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

namespace ASC.Identity.Authorization;

/// <summary>
/// Removes what nobody uses any more, as the Java service's hourly job did: tokens and authorizations no longer of
/// use (redeemed, revoked, expired, or ad-hoc with no token valid within <see cref="IdentitySettings.UnusedGrantLifetime"/>),
/// and consents unchanged for that time for which the user holds no token of the client valid within it.
/// </summary>
public sealed class GrantPruner(
    IDbContextFactory<IdentityDbContext> dbContextFactory,
    IdentitySettings settings,
    ILogger<GrantPruner> logger)
{
    /// <summary>Rows one statement of a pass reads and deletes.</summary>
    internal const int BatchSize = 1000;

    public Task PruneAsync(DateTime now, CancellationToken cancellationToken)
    {
        return PruneAsync(now, BatchSize, cancellationToken);
    }

    /// <summary>
    /// Deletes in batches, each committed on its own; the token is checked before every batch, and what the pass removed
    /// is logged however it ends.
    /// </summary>
    internal async Task PruneAsync(DateTime now, int batchSize, CancellationToken cancellationToken)
    {
        var cutoff = now - settings.UnusedGrantLifetime;
        var tokens = 0;
        var authorizations = 0;
        var consents = 0;
        var completed = false;

        try
        {
            await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);

            // Not the token manager's PruneAsync: its batched delete fails on MySQL.
            await DeleteInBatchesAsync(
                () => context.UnusedTokenIdsAsync(cutoff, now, batchSize),
                async ids => tokens += await context.DeleteUnusedTokenBatchAsync(ids, cutoff, now),
                batchSize, cancellationToken);
            await DeleteInBatchesAsync(
                () => context.UnusedAuthorizationIdsAsync(cutoff, batchSize),
                async ids => authorizations += await context.DeleteUnusedAuthorizationBatchAsync(ids, cutoff),
                batchSize, cancellationToken);
            await DeleteInBatchesAsync(
                () => context.UnusedConsentIdsAsync(cutoff, batchSize),
                async ids => consents += await context.DeleteUnusedConsentBatchAsync(ids, cutoff),
                batchSize, cancellationToken);

            completed = true;
        }
        finally
        {
            if (completed)
            {
                logger.InformationGrantsPruned(tokens, authorizations, consents, cutoff);
            }
            else
            {
                logger.WarningGrantsPrunedInPart(tokens, authorizations, consents, cutoff);
            }
        }
    }

    private static async Task DeleteInBatchesAsync(Func<IAsyncEnumerable<string>> read, Func<string[], Task<int>> delete, int batchSize, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ids = await read().ToArrayAsync(cancellationToken);
            if (ids.Length == 0)
            {
                return;
            }

            // A batch that is not full is the last one; one that removed nothing would be read again as it is.
            if (await delete(ids) == 0 || ids.Length < batchSize)
            {
                return;
            }
        }
    }
}

/// <summary>
/// Runs <see cref="GrantPruner"/> every <see cref="IdentitySettings.PrunePeriod"/> under a distributed lock. A node that
/// does not get the lock within its timeout skips the pass; a node that gets it after another finished repeats the
/// pass, which then finds little to remove.
/// </summary>
public sealed class GrantPruningService(
    IServiceScopeFactory scopeFactory,
    IDistributedLockProvider lockProvider,
    IdentitySettings settings,
    TimeProvider timeProvider,
    ILogger<GrantPruningService> logger) : BackgroundService
{
    internal const string LockName = "identity:oauth:prune";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(settings.PrunePeriod, timeProvider);

        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using (await lockProvider.TryAcquireLockAsync(LockName, ServerKeys.LockTimeout, cancellationToken: stoppingToken))
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<GrantPruner>().PruneAsync(timeProvider.GetUtcNow().UtcDateTime, stoppingToken);
            }
        }
        catch (DistributedLockException e)
        {
            logger.DebugPruneSkipped(e);
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.ErrorPrune(e);
        }
    }
}
