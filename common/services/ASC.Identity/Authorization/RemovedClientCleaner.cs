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
/// Removes from this region's database the tokens and authorizations of a client that is gone, as the Java service's
/// RemovedClientReporter and its delayed cleanup did. No message reaches the other regions: each region cleans itself
/// when one of its lookups finds no client. The cleanup runs off the caller's thread, only for grants last written at
/// least <see cref="IdentitySettings.RemovedClientGrace"/> ago; a node runs at most <see cref="MaxConcurrent"/> at once,
/// drops a report beyond them and takes a client again only after the grace.
/// Deleting a client runs the cleanup once more after the grace, without the age check, for a grant written while the
/// delete ran or soon after; that run waits for a slot, and a restart in between loses it.
/// <para>
/// A store without the client is no reason to delete (<see cref="MayClean"/>): a wrong identity:clients:store, table or
/// region has none of the clients either. A report cleans only by the record of removal the DynamoDB store keeps; what
/// has no record, the grants of a client the database store lost among them, is left to <see cref="GrantPruner"/>.
/// </para>
/// </summary>
public sealed class RemovedClientCleaner(
    IServiceScopeFactory scopeFactory,
    IFusionCacheProvider cacheProvider,
    IdentitySettings settings,
    TimeProvider timeProvider,
    ILogger<RemovedClientCleaner> logger) : IDisposable
{
    internal const int MaxConcurrent = 4;

    private readonly IFusionCache _reported = cacheProvider.GetMemoryCache();
    private readonly SemaphoreSlim _slots = new(MaxConcurrent);
    private readonly CancellationTokenSource _stopping = new();

    // A store that is not the one the grants were written for gives the same answer for every client.
    private readonly WarningThrottle _withoutRecord = new();

    /// <summary>
    /// A lookup by client id found no client. Only the DynamoDB store keeps a client's grants under its client id. A
    /// client id in another form than the one the service writes is not reported: the store does not look it up.
    /// </summary>
    public void ReportClientId(string clientId)
    {
        if (ClientService.IsCanonicalClientId(clientId))
        {
            Report(clientId, lastWrite: null);
        }
    }

    /// <summary>
    /// A lookup found no application for a grant, last written at <paramref name="lastWrite"/> when known. Nothing with
    /// the database store, which keeps no record of a removal for the cleanup to go by.
    /// </summary>
    public void Report(string applicationId, DateTime? lastWrite)
    {
        if (settings.ClientStore != ClientStoreKind.DynamoDb
            || string.IsNullOrEmpty(applicationId)
            || (lastWrite.HasValue && IsYoung(lastWrite.Value))
            || !_slots.Wait(0))
        {
            return;
        }

        // Best effort: the lookup that reports goes on whatever happens here.
        try
        {
            var key = ReportedKey(applicationId);
            if (_reported.TryGet<bool>(key).HasValue)
            {
                _slots.Release();

                return;
            }

            // A plain Set on the memory cache stays on this node, as the Java reporter's own cache did.
            _reported.Set(key, true, settings.RemovedClientGrace);
        }
        catch (Exception e)
        {
            _slots.Release();
            logger.WarningRemovedClientCleanup(applicationId, e);

            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await CleanAsync(applicationId, removedHere: false);
            }
            finally
            {
                _slots.Release();
            }
        });
    }

    /// <summary>Runs the cleanup of a client just deleted once more after the grace.</summary>
    public void CleanLater(string applicationId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(settings.RemovedClientGrace, timeProvider, _stopping.Token);
                // A portal's delete schedules a run per client: they share the slots of the reports.
                await _slots.WaitAsync(_stopping.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await CleanAsync(applicationId, removedHere: true);
            }
            finally
            {
                _slots.Release();
            }
        });
    }

    /// <summary>
    /// Whether the grants of an application may be deleted. <paramref name="removedHere"/>: this node deleted the client
    /// itself, which stands for the record where the store keeps none.
    /// </summary>
    internal static bool MayClean(ClientRecord record, bool removedHere)
    {
        return record switch
        {
            ClientRecord.Present => false,
            ClientRecord.Removed => true,
            _ => removedHere
        };
    }

    /// <summary>
    /// Deletes the application's tokens and authorizations when <see cref="MayClean"/> allows it by what the store holds,
    /// read past its cache; without <paramref name="removedHere"/>, only when the last of them was written at least the
    /// grace ago. Never throws: a failure is logged.
    /// </summary>
    internal async Task CleanAsync(string applicationId, bool removedHere)
    {
        var token = _stopping.Token;

        // The delete compares the id without case; the DynamoDB store finds only the id it wrote.
        if (!ClientService.IsCanonicalClientId(applicationId))
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            await using var context = await services.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(token);

            if (!removedHere)
            {
                var lastWrite = Latest(await context.LastApplicationAuthorizationWriteAsync(applicationId), await context.LastApplicationTokenWriteAsync(applicationId));
                if (lastWrite == null || IsYoung(lastWrite.Value))
                {
                    return;
                }
            }

            var record = await services.GetRequiredService<IClientDirectory>().RecordAsync(applicationId, token);
            if (!MayClean(record, removedHere))
            {
                if (record == ClientRecord.None && _withoutRecord.ShouldLog())
                {
                    logger.WarningRemovedClientWithoutRecord(applicationId);
                }

                return;
            }

            var strategy = context.Database.CreateExecutionStrategy();
            var (tokens, authorizations) = await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(token);
                string[] ids = [applicationId];

                var deletedTokens = await context.DeleteApplicationTokensAsync(ids);
                var deletedAuthorizations = await context.DeleteApplicationAuthorizationsAsync(ids);
                await transaction.CommitAsync(token);

                return (deletedTokens, deletedAuthorizations);
            });

            if (tokens + authorizations > 0)
            {
                logger.InformationRemovedClientCleaned(applicationId, tokens, authorizations);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The host is stopping.
        }
        catch (Exception e)
        {
            logger.WarningRemovedClientCleanup(applicationId, e);
        }
    }

    public void Dispose()
    {
        _stopping.Cancel();
    }

    private bool IsYoung(DateTime written)
    {
        return written > timeProvider.GetUtcNow().UtcDateTime - settings.RemovedClientGrace;
    }

    private static DateTime? Latest(DateTime? first, DateTime? second)
    {
        return first == null || (second != null && second > first) ? second : first;
    }

    private static string ReportedKey(string applicationId)
    {
        return "-1identityremovedclient" + applicationId;
    }
}
