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

namespace ASC.ElasticSearch;

public interface IFactoryIndexer
{
    string IndexName { get; }
    Task IndexAllAsync();
    Task ReIndexAsync();
    Task DeleteAsync(int tenantId, bool immediately = true);
}

public abstract class FactoryIndexer<T>(ILoggerFactory loggerFactory,
        TenantManager tenantManager,
        SearchSettingsHelper searchSettingsHelper,
        FactoryIndexer factoryIndexer,
        BaseIndexer<T> baseIndexer,
        IServiceProvider serviceProvider)
    : IFactoryIndexer
    where T : class, ISearchItem
{
    protected ILogger Logger { get; } = loggerFactory.CreateLogger("ASC.Indexer");
    public string IndexName => _indexer.IndexName;

    protected readonly BaseIndexer<T> _indexer = baseIndexer;

    /// <summary>The wait before a list OpenSearch answered 429 or 502 to is sent again.</summary>
    internal static readonly TimeSpan ListRetryPause = TimeSpan.FromSeconds(60);

    /// <summary>How many times in a row a list is sent again with none of its entries gone from it since the last time.</summary>
    internal const int ListRetryLimit = 10;

    internal Func<TimeSpan, Task> ListRetryDelay { get; init; } = Task.Delay;

    public async Task<(bool, IReadOnlyCollection<T>)> TrySelectAsync(Expression<Func<Selector<T>, Selector<T>>> expression)
    {
        IReadOnlyCollection<T> result;
        var t = serviceProvider.GetService<T>();
        if (!await SupportAsync() || !_indexer.CheckExist(t))
        {
            return (false, []);
        }

        try
        {
            result = await _indexer.SelectAsync(expression);
        }
        catch (Exception e)
        {
            Logger.ErrorSelect(e);

            return (false, []);
        }

        return (true, result);
    }

    public async Task<(bool Success, long Count)> TryCountAsync(Expression<Func<Selector<T>, Selector<T>>> expression)
    {
        var t = serviceProvider.GetService<T>();
        if (!await SupportAsync() || !_indexer.CheckExist(t))
        {
            return (false, 0);
        }

        try
        {
            var count = await _indexer.CountAsync(expression);

            return (true, count);
        }
        catch (Exception e)
        {
            Logger.ErrorSelect(e);

            return (false, 0);
        }
    }

    public async Task<(bool, List<int>)> TrySelectIdsAsync(Expression<Func<Selector<T>, Selector<T>>> expression)
    {
        List<int> result;
        var t = serviceProvider.GetService<T>();
        if (!await SupportAsync() || !_indexer.CheckExist(t))
        {
            result = [];

            return (false, result);
        }

        try
        {
            result = await _indexer.SelectIdsAsync(expression);
        }
        catch (Exception e)
        {
            Logger.ErrorSelect(e);
            result = [];

            return (false, result);
        }

        // An answer the ids cannot be read from: the indexer has logged it.
        if (result == null)
        {
            return (false, []);
        }

        return (true, result);
    }

    public virtual async Task<bool> CanIndexByContentAsync(T t)
    {
        return await SupportAsync() && await searchSettingsHelper.CanIndexByContentAsync<T>();
    }

    public async Task<bool> Index(T data, bool immediately = true)
    {
        if (!await SupportAsync())
        {
            return false;
        }

        try
        {
            await _indexer.IndexAsync(data, immediately);

            return true;
        }
        catch (Exception e)
        {
            Logger.ErrorIndex(e);
        }

        return false;
    }

    /// <summary>
    /// Indexes a list. When OpenSearch answers 429 or 502, the list is sent again after <see cref="ListRetryPause"/>, in
    /// a loop over the list of the caller: the entries the indexer has set to null in it, the documents written or
    /// refused for themselves and left out, are taken out of it, and the list is not copied and the call does not nest
    /// for a refusal. A list whose entries the indexer does not set to null is left as given. The refusals are
    /// counted in a row: an entry gone since the refusal before starts the count again, so refusals spread over a long
    /// list of single documents do not end it, and a list that loses no entry ends after <see cref="ListRetryLimit"/>
    /// waits with the refusal thrown to the caller; the waits of a whole list are bounded by that limit for each of its
    /// entries, not by a time. After a 413, a 403 or a 408 to a request what is left is sent one by one; any other
    /// answer of OpenSearch, or none, is logged and ends the list. A failure that arrives as an AggregateException is
    /// read by its first failed request, and there a 408 ends the list.
    /// </summary>
    public async Task Index(List<T> data, bool immediately = true)
    {
        // how many times in a row OpenSearch refused the list with no entry gone from it since the refusal before
        var refused = 0;

        while (await SupportAsync() && data.Count > 0)
        {
            try
            {
                await _indexer.IndexAsync(data, immediately);

                return;
            }
            catch (OpenSearchClientException e)
            {
                Logger.ErrorIndex(e);

                if (e.Response == null)
                {
                    return;
                }

                Logger.Error(e.Response.HttpStatusCode.ToString());

                if (e.Response.HttpStatusCode is 413 or 403 or 408)
                {
                    await IndexOneByOneAsync(data, immediately);

                    return;
                }

                if (e.Response.HttpStatusCode is not (429 or 502))
                {
                    return;
                }

                if (!CountListRefusal(data, ref refused))
                {
                    throw;
                }
            }
            catch (AggregateException e) //OpenSearchClientException
            {
                var inner = e.InnerExceptions.OfType<OpenSearchClientException>().FirstOrDefault();

                if (inner == null)
                {
                    throw;
                }

                Logger.ErrorInner(inner);

                if (inner.Response?.HttpStatusCode is 413 or 403)
                {
                    Logger.Error(inner.Response.HttpStatusCode.ToString());
                    await IndexOneByOneAsync(data, immediately);

                    return;
                }

                if (inner.Response?.HttpStatusCode is not (429 or 502))
                {
                    return;
                }

                if (!CountListRefusal(data, ref refused))
                {
                    throw;
                }
            }

            await ListRetryDelay(ListRetryPause);
        }
    }

    private async Task IndexOneByOneAsync(List<T> data, bool immediately)
    {
        foreach (var r in data.Where(r => r != null))
        {
            await Index(r, immediately);
        }
    }

    /// <summary>
    /// Counts a 429 or a 502 to a list and takes the entries that are gone out of it: an entry gone since the refusal
    /// before starts the count again. False when <see cref="ListRetryLimit"/> refusals in a row are counted already:
    /// the list is not sent again.
    /// </summary>
    private static bool CountListRefusal(List<T> data, ref int refused)
    {
        if (data.RemoveAll(r => r == null) > 0)
        {
            refused = 0;
        }

        if (refused >= ListRetryLimit)
        {
            return false;
        }

        refused++;

        return true;
    }

    public async Task<bool> UpdateAsync(T data, UpdateAction action, Expression<Func<T, IList>> field, bool immediately = true, TooManyRequestsRetry retry = null)
    {
        if (!await SupportAsync())
        {
            return false;
        }

        try
        {
            await WriteAsync(() => _indexer.UpdateAsync(data, action, field, immediately), retry);

            return true;
        }
        catch (Exception e)
        {
            Logger.ErrorUpdate(e);

            return false;
        }
    }


    public async Task UpdateAsync(T data, Expression<Func<Selector<T>, Selector<T>>> expression, bool immediately = true, params Expression<Func<T, object>>[] fields)
    {
        if (!await SupportAsync())
        {
            return;
        }

        try
        {
            var tenant = tenantManager.GetCurrentTenantId();
            await _indexer.UpdateAsync(data, expression, tenant, immediately, fields);
        }
        catch (Exception e)
        {
            Logger.ErrorUpdate(e);
        }
    }


    public async Task IndexAsync(T data, bool immediately = true, TooManyRequestsRetry retry = null)
    {
        if (!await SupportAsync())
        {
            return;
        }

        try
        {
            await _indexer.IndexAsync(data, immediately, retry);
        }
        catch (Exception e)
        {
            Logger.ErrorIndex(e);
        }
    }

    /// <summary>
    /// Updates the document of <paramref name="data"/>. The writes that take a retry ask OpenSearch again after a 429 only when
    /// their caller passes it, which is for background work that holds no lock (<see cref="TooManyRequestsRetry"/>).
    /// </summary>
    public Task<bool> UpdateAsync(T data, bool immediately = true, params Expression<Func<T, object>>[] fields)
    {
        return UpdateAsync(data, immediately, retry: null, fields);
    }

    public async Task<bool> UpdateAsync(T data, bool immediately, TooManyRequestsRetry retry, params Expression<Func<T, object>>[] fields)
    {
        if (!await SupportAsync())
        {
            return false;
        }

        try
        {
            await WriteAsync(() => _indexer.UpdateAsync(data, immediately, fields), retry);

            return true;
        }
        catch (Exception e)
        {
            Logger.ErrorUpdate(e);

            return false;
        }
    }

    public async Task<bool> DeleteAsync(Expression<Func<Selector<T>, Selector<T>>> expression, bool immediately = true)
    {
        if (!await SupportAsync())
        {
            return false;
        }

        var tenant = tenantManager.GetCurrentTenantId();

        try
        {
            await _indexer.DeleteAsync(expression, tenant, immediately);

            return true;
        }
        catch (Exception e)
        {
            Logger.ErrorDelete(e);

            return false;
        }
    }

    public async Task DeleteAsync(int tenantId, bool immediately = true)
    {
        if (!await SupportAsync())
        {
            return;
        }

        try
        {
            await _indexer.DeleteAsync(r => r, tenantId, immediately);
        }
        catch (Exception e)
        {
            Logger.ErrorDelete(e);
        }
    }


    private static Task WriteAsync(Func<Task> write, TooManyRequestsRetry retry)
    {
        return retry == null ? write() : retry.RunAsync(write);
    }

    public async Task RefreshAsync()
    {
        if (!await SupportAsync())
        {
            return;
        }

        await _indexer.RefreshAsync();
    }

    public virtual Task IndexAllAsync()
    {
        return Task.CompletedTask;
    }

    public async Task ReIndexAsync()
    {
        await _indexer.ReIndexAsync();
    }

    public async Task<bool> SupportAsync()
    {
        return await factoryIndexer.CheckStateAsync();
    }
}

[Scope]
public class FactoryIndexer
{
    public ILogger Log { get; }

    private static readonly TimeSpan _stateCacheDuration = TimeSpan.FromMinutes(15);

    private readonly IFusionCache _cache;
    private readonly Client _client;

    public FactoryIndexer(
        Client client,
        ILoggerFactory loggerFactory,
        IFusionCacheProvider cacheProvider)
    {
        _cache = cacheProvider.GetMemoryCache();
        _client = client;

        try
        {
            Log = loggerFactory.CreateLogger("ASC.Indexer");
        }
        catch (Exception e)
        {
            Log.CriticalFactoryIndexer(e);
        }
    }

    public async ValueTask<bool> CheckStateAsync(bool cacheState = true)
    {
        return cacheState
            ? await _cache.GetOrSetAsync(GetStateCacheKey(), async _ => await PingAsync(), _stateCacheDuration)
            : await PingAsync();
    }

    // Whether the search engine answers is a fact of the installation, not of a portal: the key carries no tenant id.
    private static string GetStateCacheKey()
    {
        return "elasticsearch";
    }

    private async Task<bool> PingAsync()
    {
        try
        {
            if (_client.Instance == null)
            {
                Log.DebugCheckStatePing("Client instance is null");

                return false;
            }

            var result = await _client.Instance.PingAsync(new PingRequest());

            Log.DebugCheckStatePing(result.DebugInformation);

            return result.IsValid;
        }
        catch (Exception e)
        {
            Log.ErrorPingFalse(e);

            return false;
        }
    }
}
