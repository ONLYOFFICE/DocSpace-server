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

public enum UpdateAction
{
    Add,
    Replace,
    Remove
}

[Singleton]
public class BaseIndexerHelper
{
    public ConcurrentDictionary<string, bool> IsExist { get; set; }

    // How many times this process has seen each index cleared. What was learnt about the documents of an index
    // (ExtractedContentMemo) is not used for the index created in its place.
    private readonly ConcurrentDictionary<string, int> _cleared = new();

    private readonly ICacheNotify<ClearIndexAction> _notify;
    private readonly ConcurrentDictionary<string, WarningThrottle> _hitsWithoutId = new();

    public BaseIndexerHelper(ICacheNotify<ClearIndexAction> cacheNotify)
    {
        IsExist = new ConcurrentDictionary<string, bool>();
        _notify = cacheNotify;
        _notify.Subscribe(a =>
        {
            IsExist.AddOrUpdate(a.Id, false, (_, _) => false);
            MarkCleared(a.Id);
        }, CacheNotifyAction.Any);
    }

    internal int ClearedCount(string indexName)
    {
        return _cleared.GetValueOrDefault(indexName);
    }

    internal void MarkCleared(string indexName)
    {
        _cleared.AddOrUpdate(indexName, 1, (_, count) => count + 1);
    }

    public async Task ClearAsync<T>(T t) where T : class, ISearchItem
    {
        await _notify.PublishAsync(new ClearIndexAction { Id = t.IndexName }, CacheNotifyAction.Any);
    }

    /// <summary>
    /// Whether a warning about hits of the index that carry no id is to be logged now: the repeats within
    /// <see cref="WarningThrottle.DefaultInterval"/> are not logged, per index and per process.
    /// </summary>
    internal bool ShouldWarnOfHitsWithoutId(string indexName)
    {
        return _hitsWithoutId.GetOrAdd(indexName, _ => new WarningThrottle()).ShouldLog();
    }
}

public abstract class BaseIndexer<T>(Client client,
        ILogger<BaseIndexer<T>> logger,
        IDbContextFactory<WebstudioDbContext> dbContextFactory,
        TenantManager tenantManager,
        BaseIndexerHelper baseIndexerHelper,
        Settings settings,
        IServiceProvider serviceProvider)
    where T : class, ISearchItem
{
    public const int QueryLimit = 10000;

    protected internal T Wrapper => serviceProvider.GetService<T>();
    internal string IndexName => Wrapper.IndexName;

    private readonly ILogger _logger = logger;
    protected readonly TenantManager _tenantManager = tenantManager;
    private static readonly Lock _locker = new();
    private static readonly BoundedBytesResponseBuilder _boundedRead = new(ExtractedContentMemo.MaxReadExtraction);

    public IAsyncEnumerable<List<T>> IndexAllAsync(
        Func<DateTime, (int, int, int)> getCount,
        Func<DateTime, List<int>> getIds,
        Func<long, long, DateTime, List<T>> getData)
    {
        return IndexAllAsync(getCount, getIds, (start, stop, lastIndexed) => Task.FromResult(getData(start, stop, lastIndexed)));
    }

    public async IAsyncEnumerable<List<T>> IndexAllAsync(
        Func<DateTime, (int, int, int)> getCount,
        Func<DateTime, List<int>> getIds,
        Func<long, long, DateTime, Task<List<T>>> getData)
    {
        DateTime lastIndexed;

        await using (var webStudioDbContext = await dbContextFactory.CreateDbContextAsync())
        {
            lastIndexed = await Queries.LastIndexedAsync(webStudioDbContext, Wrapper.IndexName);
        }

        if (lastIndexed.Equals(DateTime.MinValue))
        {
            CreateIfNotExist(serviceProvider.GetService<T>());
        }

        var (count, max, min) = getCount(lastIndexed);
        _logger.DebugIndex(IndexName, count, max, min);

        var ids = new List<int> { min };
        ids.AddRange(getIds(lastIndexed));
        ids.Add(max);

        for (var i = 0; i < ids.Count - 1; i++)
        {
            yield return await getData(ids[i], ids[i + 1], lastIndexed);
        }
    }

    public async Task OnComplete(DateTime lastModified)
    {
        await using (var webStudioDbContext = await dbContextFactory.CreateDbContextAsync())
        {
            await webStudioDbContext.AddOrUpdateAsync(q => q.WebstudioIndex, new DbWebstudioIndex
            {
                IndexName = Wrapper.IndexName,
                LastModified = lastModified
            });

            await webStudioDbContext.SaveChangesAsync();
        }

        _logger.DebugIndexCompleted(Wrapper.IndexName);
    }

    public async Task ReIndexAsync()
    {
        await ClearAsync();
    }

    public void CreateIfNotExist(T data)
    {
        try
        {
            if (CheckExist(data))
            {
                return;
            }

            lock (_locker)
            {
                // another thread may have created it while this one was waiting for the lock
                if (client.Instance.Indices.Exists(data.IndexName).Exists)
                {
                    baseIndexerHelper.IsExist[data.IndexName] = true;

                    return;
                }

                var response = CreateIndex(data);
                if (!response.IsValid)
                {
                    _logger.ErrorCreateIndex(data.IndexName, response.ServerError?.Error?.Reason ?? response.DebugInformation);
                }
            }
        }
        catch (Exception e)
        {
            _logger.ErrorCreateIfNotExist(e);
        }
    }

    /// <summary>
    /// Recreates the index right after it was deleted, without asking the "exists" cache.
    /// The cache of every node still says "exists" until the clear notification reaches it, and a document write behind
    /// that stale flag makes OpenSearch auto-create the index with a dynamic mapping: the standard analyzer instead of the
    /// declared ones, so a title like "QA-R-Custom" is split on the hyphens and no wildcard with a hyphen matches it again.
    /// Such an index is never fixed by itself, since from then on it "exists". So it is created here at once, and one that a
    /// racing write managed to auto-create in between is dropped and created again. A transient failure is retried the
    /// same way: no answer at all (a timeout, a broken connection), 429 (an overloaded node: circuit breaker, rejected
    /// execution) or any 5xx; any other 4xx is a problem with the request itself (mapping, settings) and is not retried.
    /// Never throws, so the caller goes on to notify the other nodes. If it gives up, for whatever reason, the error log
    /// says which of two states the index is left in:
    /// - absent: safe - reads fall back to SQL, writes are skipped while it is missing, the next IndexAll creates it;
    /// - auto-created by a write: broken - CheckExist sees it as existing, so writes and searches go to it with the
    ///   dynamic mapping until it is reindexed.
    /// </summary>
    private void RecreateIndex(T data)
    {
        const int attempts = 3;

        lock (_locker)
        {
            for (var attempt = 1; attempt <= attempts; attempt++)
            {
                try
                {
                    if (attempt > 1 && client.Instance.Indices.Exists(data.IndexName).Exists)
                    {
                        client.Instance.Indices.Delete(data.IndexName);
                    }

                    var response = CreateIndex(data);
                    if (response.IsValid)
                    {
                        return;
                    }

                    _logger.ErrorCreateIndex(data.IndexName, response.ServerError?.Error?.Reason ?? response.DebugInformation);

                    if (!IsRetryable(response))
                    {
                        break;
                    }
                }
                catch (Exception e)
                {
                    _logger.ErrorRecreateIndex(data.IndexName, e);
                }
            }

            try
            {
                _logger.ErrorCreateIndex(data.IndexName, client.Instance.Indices.Exists(data.IndexName).Exists
                    ? "gave up; the index was auto-created by a write, it has a dynamic mapping and must be reindexed"
                    : "gave up; the index is absent until the next IndexAll creates it");
            }
            catch (Exception e)
            {
                _logger.ErrorRecreateIndex(data.IndexName, e);
            }
        }
    }

    private async Task<bool> PingAsync()
    {
        try
        {
            var instance = client.Instance;
            if (instance == null)
            {
                return false;
            }

            // a short deadline of its own: the client-wide request timeout is 5 minutes
            var response = await instance.PingAsync(p => p.RequestConfiguration(r => r.RequestTimeout(TimeSpan.FromSeconds(10)).ThrowExceptions(false)));

            return response.IsValid;
        }
        catch (Exception e)
        {
            _logger.ErrorPing(IndexName, e);

            return false;
        }
    }

    private static bool IsRetryable(CreateIndexResponse response)
    {
        if (response.ServerError?.Error?.Type == "resource_already_exists_exception")
        {
            return true;
        }

        // no status: the request got no answer at all
        return response.ApiCall?.HttpStatusCode is null or 429 or >= 500;
    }

    private CreateIndexResponse CreateIndex(T data)
    {
        IPromise<IAnalyzers> analyzers(AnalyzersDescriptor b)
        {
            foreach (var c in AnalyzerExtensions.GetNames())
            {
                var c1 = c;
                b.Custom(c1 + "custom", ca => ca.Tokenizer(c1).Filters(nameof(Filter.lowercase)).CharFilters(nameof(CharFilter.io)));
            }

            foreach (var c in CharFilterExtensions.GetNames())
            {
                if (c == nameof(CharFilter.io))
                {
                    continue;
                }

                var charFilters = new List<string> { nameof(CharFilter.io), c };
                b.Custom(c + "custom", ca => ca.Tokenizer(nameof(Analyzer.whitespace)).Filters(nameof(Filter.lowercase)).CharFilters(charFilters));
            }

            if (data is ISearchItemDocument)
            {
                b.Custom("document", ca => ca.Tokenizer(Analyzer.whitespace.ToStringFast()).Filters(nameof(Filter.lowercase)).CharFilters(nameof(CharFilter.io)));
            }

            return b;
        }

        // the client is built with ThrowExceptions(): without this override a refused create ("already exists" included)
        // would throw instead of returning a response the callers can read
        var response = client.Instance.Indices.Create(data.IndexName,
            c =>
            c.RequestConfiguration(r => r.ThrowExceptions(false))
            .Map<T>(m => m.AutoMap())
            .Settings(r => r.Analysis(a =>
                            a.Analyzers(analyzers)
                            .CharFilters(d => d.HtmlStrip(CharFilter.html.ToStringFast())
                            .Mapping(CharFilter.io.ToStringFast(), m => m.Mappings("ё => е", "Ё => Е"))))));

        if (response.IsValid)
        {
            baseIndexerHelper.IsExist[data.IndexName] = true;
        }

        return response;
    }

    public async Task RefreshAsync()
    {
        await client.Instance.Indices.RefreshAsync(new RefreshRequest(IndexName));
    }

    internal async Task IndexAsync(T data, bool immediately = true, TooManyRequestsRetry retry = null)
    {
        if (!CheckExist(data))
        {
            return;
        }

        await using var content = await OpenContentAsync(data);

        if (content != null && data is ISearchItemDocument item)
        {
            // a content the pipeline has parsed for another document is not parsed again
            var memo = serviceProvider.GetService<ExtractedContentMemo>();
            var hash = memo == null ? null : await ExtractedContentMemo.HashAsync(content);
            var cleared = baseIndexerHelper.ClearedCount(data.IndexName);
            var known = hash == null ? null : await memo.FindAsync(data.TenantId, data.IndexName, cleared, hash);

            if (known is { TooLongToRead: false })
            {
                (var extraction, known) = await KnownExtractionAsync(memo, data, cleared, hash, known);

                if (extraction != null)
                {
                    var body = ExtractedContentMemo.WithExtraction(DocumentContentWriter.SerializeMarked(item, Serialize, out var mark), mark, extraction);

                    await RunAsync(() => SendExtractedAsync(data, body, immediately));

                    return;
                }
            }

            var writer = DocumentContentWriter.Create(item, content, Serialize);
            IndexResponse written = null;

            await RunAsync(async () => written = await SendContentAsync(data, writer, immediately));

            // a write that names no primary term cannot be told from a later write of the document
            if (hash != null && written is { PrimaryTerm: > 0 })
            {
                var parsed = new KnownContent(data.Id.ToString(CultureInfo.InvariantCulture), written.SequenceNumber, written.PrimaryTerm, null,
                    known is { TooLongToKeep: true }, known is { TooLongToRead: true });

                // The content repeats, and the document remembered for it could not give the extraction: it was
                // written since, as a document usually is soon after it is indexed. This document is asked at once,
                // before its own next write. A content seen for the first time is not asked: most contents never repeat.
                if (known is { TooLongToKeep: false })
                {
                    var own = await ReadExtractionAsync(data.IndexName, parsed);

                    parsed = own.TooLong ? parsed with { TooLongToKeep = true, TooLongToRead = true }
                        : own.Extraction == null ? parsed
                        : own.Extraction.Length <= ExtractedContentMemo.MaxKeptExtraction ? parsed with { Attachment = own.Extraction }
                        : parsed with { TooLongToKeep = true };
                }

                await memo.RememberAsync(data.TenantId, data.IndexName, cleared, hash, parsed);
            }

            return;
        }

        // the preparation reads a file from the storage and encodes it: only the request is repeated
        if (!await BeforeIndexAsync(data))
        {
            return;
        }

        await RunAsync(() => client.Instance.IndexAsync(data, idx => GetMeta(idx, data, immediately)));

        return;

        Task RunAsync(Func<Task> sendAsync)
        {
            return retry == null ? sendAsync() : retry.RunAsync(sendAsync);
        }

        byte[] Serialize(ISearchItemDocument i)
        {
            return client.Instance.SourceSerializer.SerializeToBytes((T)i);
        }
    }

    /// <summary>
    /// The extraction of a content the pipeline has parsed before, as JSON, or null when the content has to be parsed:
    /// the document it was parsed for cannot give the extraction (it is gone, it was written since, its content could
    /// not be parsed, the answer with the extraction is longer than <see cref="ExtractedContentMemo.MaxReadExtraction"/>,
    /// or OpenSearch did not answer). With it, what is known about the content after the read.
    /// </summary>
    private async Task<(byte[] Extraction, KnownContent Known)> KnownExtractionAsync(ExtractedContentMemo memo, T data, int cleared, string hash, KnownContent known)
    {
        if (known.Attachment != null)
        {
            return (known.Attachment, known);
        }

        var read = await ReadExtractionAsync(data.IndexName, known);

        if (read.TooLong)
        {
            // The answer was not read, so it is not known whether the document still holds this content. Taken as
            // this content's: at worst a content with a short extraction is parsed for each document while it is remembered.
            known = known with { TooLongToKeep = true, TooLongToRead = true };
            await memo.RememberAsync(data.TenantId, data.IndexName, cleared, hash, known);
        }
        else if (read.Extraction is { Length: <= ExtractedContentMemo.MaxKeptExtraction })
        {
            known = known with { Attachment = read.Extraction };
            await memo.RememberAsync(data.TenantId, data.IndexName, cleared, hash, known);
        }

        return (read.Extraction, known);
    }

    /// <summary>
    /// What the pipeline extracted for the document <paramref name="known"/> names, read from that document. No
    /// extraction when the document cannot give it: a failed read is logged and costs one more parse; a cancelled
    /// one ends the call that indexes. The read of the answer stops one byte past <see cref="ExtractedContentMemo.MaxReadExtraction"/>.
    /// </summary>
    private async Task<ExtractionRead> ReadExtractionAsync(string indexName, KnownContent known)
    {
        try
        {
            var answer = await client.Instance.LowLevel.GetAsync<BoundedBytesResponse>(indexName, known.Id,
                new GetRequestParameters { SourceIncludes = ExtractedContentMemo.ExtractionFields, CustomResponseBuilder = _boundedRead });

            return answer.TooLong ? new ExtractionRead(null, true)
                : new ExtractionRead(answer.Body == null ? null : ExtractedContentMemo.ReadExtraction(answer.Body, known.SequenceNumber, known.PrimaryTerm), false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.DebugReadExtraction(indexName, known.Id, e);

            return default;
        }
    }

    // The request of SendContentAsync without the pipeline: the body holds what the pipeline extracts from the content.
    private Task<IndexResponse> SendExtractedAsync(T data, byte[] body, bool immediately)
    {
        var parameters = new IndexRequestParameters();

        if (immediately)
        {
            parameters.Refresh = OpenSearch.Net.Refresh.True;
        }

        return client.Instance.LowLevel.IndexAsync<IndexResponse>(data.IndexName, data.Id.ToString(CultureInfo.InvariantCulture), PostData.Bytes(body), parameters);
    }

    // The same request as IndexAsync of the client with GetMeta, with the body written straight to the connection.
    private Task<IndexResponse> SendContentAsync(T data, DocumentContentWriter writer, bool immediately)
    {
        var parameters = new IndexRequestParameters { Pipeline = AttachmentPipeline.Name };

        if (immediately)
        {
            parameters.Refresh = OpenSearch.Net.Refresh.True;
        }

        var body = PostData.StreamHandler(writer,
            (_, _) => throw new NotSupportedException("The content is written by an asynchronous request only."),
            (w, target, token) => w.WriteAsync(target, token));

        return client.Instance.LowLevel.IndexAsync<IndexResponse>(data.IndexName, data.Id.ToString(CultureInfo.InvariantCulture), body, parameters);
    }

    internal async Task IndexAsync(List<T> data, bool immediately = true)
    {
        if (data.Count == 0)
        {
            return;
        }

        if (!CheckExist(data[0]))
        {
            return;
        }

        if (data[0] is ISearchItemDocument)
        {
            // A portion goes out once its content reaches half of MaxContentLength, which mirrors OpenSearch's
            // http.max_content_length (100 MB by default). Filling it up to the full limit let the JSON around the
            // base64 content push the request over it: the bulk came back 413, and the fallback re-read every file
            // of the portion one by one - a copy load test (2026-10-21) saw the process grow by 3.8 GB in a minute.
            var portionLimit = settings.MaxContentLength.GetValueOrDefault() / 2;
            var portion = new List<int>();
            var portionLength = 0L;

            for (var i = 0; i < data.Count; i++)
            {
                var t = data[i];

                await BeforeIndexAsync(t);

                var length = t is ISearchItemDocument { Document.Data: { } content } ? content.Length : 0;

                if (length >= portionLimit)
                {
                    try
                    {
                        // the content is already prepared: IndexAsync(t) would read and encode the file once more
                        await client.Instance.IndexAsync(t, idx => GetMeta(idx, t, immediately));
                    }
                    catch (OpenSearchClientException e)
                    {
                        if (e.Response.HttpStatusCode is 429 or 502)
                        {
                            throw;
                        }

                        _logger.ErrorIndex(e);
                    }
                    catch (Exception e)
                    {
                        _logger.ErrorIndex(e);
                    }
                    finally
                    {
                        Release(data, i);
                    }

                    continue;
                }

                // the document that does not fit starts the next portion: it is prepared once, not again
                if (portion.Count > 0 && portionLength + length > portionLimit)
                {
                    await BulkIndexAsync(data, portion);
                    portion = [];
                    portionLength = 0L;
                }

                portion.Add(i);
                portionLength += length;
            }

            if (portion.Count > 0)
            {
                await BulkIndexAsync(data, portion);
            }
        }
        else
        {
            foreach (var item in data)
            {
                await BeforeIndexAsync(item);
            }

            LogBulkErrors(await client.Instance.BulkAsync(r => r.IndexMany(data, GetMeta)));
        }
    }

    /// <summary>
    /// Sends the documents at <paramref name="indexes"/> in one bulk. A 413 halves the portion and sends both halves
    /// with the content already prepared, instead of letting the caller re-read every file one by one; a document
    /// refused even alone is logged and skipped. The references are dropped as soon as a document is sent, no forced
    /// collection: a blocking full GC per portion stopped every thread of the process (gen2 313 vs gen0 27 in 90 s).
    /// </summary>
    private async Task BulkIndexAsync(List<T> data, List<int> indexes)
    {
        var items = indexes.Select(i => data[i]).ToList();

        try
        {
            LogBulkErrors(await client.Instance.BulkAsync(r => r.IndexMany(items, GetMeta).SourceExcludes("attachments")));
        }
        catch (OpenSearchClientException e) when (e.Response?.HttpStatusCode == 413)
        {
            if (indexes.Count > 1)
            {
                var half = indexes.Count / 2;
                await BulkIndexAsync(data, indexes.GetRange(0, half));
                await BulkIndexAsync(data, indexes.GetRange(half, indexes.Count - half));

                return;
            }

            _logger.ErrorIndex(e);
        }

        foreach (var i in indexes)
        {
            Release(data, i);
        }
    }

    private static void Release(List<T> data, int index)
    {
        if (data[index] is ISearchItemDocument { Document: not null } doc)
        {
            doc.Document.Data = null;
            doc.Document = null;
        }

        data[index] = null;
    }

    /// <summary>
    /// A bulk request answers 200 even when some of its documents were refused (a keyword term over the 32766 byte
    /// limit, a mapping conflict): the refusal is per item, in the body. It used to be dropped unread, so a document
    /// that never made it into the index left no trace anywhere.
    /// </summary>
    private void LogBulkErrors(BulkResponse response)
    {
        if (!response.Errors)
        {
            return;
        }

        foreach (var item in response.ItemsWithErrors)
        {
            _logger.ErrorBulkItem(IndexName, item.Id, item.Error?.Reason);
        }
    }

    internal async Task UpdateAsync(T data, bool immediately = true, params Expression<Func<T, object>>[] fields)
    {
        if (!CheckExist(data))
        {
            return;
        }

        await client.Instance.UpdateAsync(DocumentPath<T>.Id(data), r => GetMetaForUpdate(r, data, immediately, fields));
    }

    internal async Task UpdateAsync(T data, UpdateAction action, Expression<Func<T, IList>> fields, bool immediately = true)
    {
        if (!CheckExist(data))
        {
            return;
        }

        await client.Instance.UpdateAsync(DocumentPath<T>.Id(data), r => GetMetaForUpdate(r, data, action, fields, immediately));
    }

    internal async Task UpdateAsync(T data, Expression<Func<Selector<T>, Selector<T>>> expression, int tenantId, bool immediately = true, params Expression<Func<T, object>>[] fields)
    {
        if (!CheckExist(data))
        {
            return;
        }

        await client.Instance.UpdateByQueryAsync(GetDescriptorForUpdate(data, expression, tenantId, immediately, fields));
    }


    internal async Task DeleteAsync(Expression<Func<Selector<T>, Selector<T>>> expression, int tenantId, bool immediately = true)
    {
        await client.Instance.DeleteByQueryAsync(GetDescriptorForDelete(expression, tenantId, immediately));
    }

    internal bool CheckExist(T data)
    {
        try
        {
            if (baseIndexerHelper.IsExist.TryGetValue(data.IndexName, out var isExist) && isExist)
            {
                return true;
            }

            lock (_locker)
            {
                isExist = client.Instance.Indices.Exists(data.IndexName).Exists;

                // only "exists" is cached: a missing index is asked about again, so it is picked up as soon as it is created
                if (isExist)
                {
                    baseIndexerHelper.IsExist[data.IndexName] = true;

                    return true;
                }
            }
        }
        catch (Exception e)
        {
            _logger.ErrorCheckExist(data.IndexName, e);
        }

        return false;
    }

    internal async Task<IReadOnlyCollection<T>> SelectAsync(Expression<Func<Selector<T>, Selector<T>>> expression)
    {
        return (await SearchAsync(expression, onlyId: false)).Documents;
    }

    /// <summary>
    /// The ids of the found documents, in the order of the answer. The documents themselves are not read. Null when a
    /// hit carries no id in its doc values: the found ids cannot be told then.
    /// </summary>
    internal async Task<List<int>> SelectIdsAsync(Expression<Func<Selector<T>, Selector<T>>> expression)
    {
        var response = await SearchAsync(expression, onlyId: true);

        // The name of the field is resolved once, not from the expression again for each hit.
        Expression<Func<T, object>> id = r => r.Id;
        Field idField = client.Instance.Infer.Field(id);

        var ids = new List<int>(response.Hits.Count);
        var withoutId = 0;

        foreach (var hit in response.Hits)
        {
            // A hit can come with no fields, or with fields that hold no id.
            var values = hit.Fields?.ValuesOf<int>(idField);

            if (values is { Length: > 0 })
            {
                ids.Add(values[0]);
            }
            else
            {
                withoutId++;
            }
        }

        if (withoutId == 0)
        {
            return ids;
        }

        var indexName = IndexName;

        if (baseIndexerHelper.ShouldWarnOfHitsWithoutId(indexName))
        {
            _logger.WarningHitsWithoutId(indexName, withoutId, response.Hits.Count);
        }

        return null;
    }

    private Task<ISearchResponse<T>> SearchAsync(Expression<Func<Selector<T>, Selector<T>>> expression, bool onlyId)
    {
        var func = expression.Compile();
        var selector = new Selector<T>(serviceProvider);
        var tenant = _tenantManager.GetCurrentTenant();
        var descriptor = func(selector).Where(r => r.TenantId, tenant.Id);

        return client.Instance.SearchAsync(descriptor.GetDescriptor(this, onlyId));
    }

    internal async Task<long> CountAsync(Expression<Func<Selector<T>, Selector<T>>> expression)
    {
        var func = expression.Compile();
        var selector = new Selector<T>(serviceProvider);
        var tenant = _tenantManager.GetCurrentTenant();
        var descriptor = func(selector).Where(r => r.TenantId, tenant.Id);

        var response = await client.Instance.CountAsync(descriptor.GetCountDescriptor(this));

        if (!response.IsValid)
        {
            throw response.OriginalException
                ?? new InvalidOperationException(response.DebugInformation ?? "Count request returned invalid response");
        }

        return response.Count;
    }

    /// <summary>
    /// Opens the content of the file to index with the item, a seekable stream the caller disposes, or gives null when
    /// the item is indexed without a content.
    /// </summary>
    protected virtual Task<Stream> OpenContentAsync(T data)
    {
        return Task.FromResult<Stream>(null);
    }

    protected virtual Task<bool> BeforeIndexAsync(T data)
    {
        return Task.FromResult(CheckExist(data));
    }

    private async Task ClearAsync()
    {
        // With OpenSearch down nothing below can succeed, and against an unreachable host every request waits for the
        // client's 5-minute timeout while RecreateIndex holds the lock CheckExist needs - up to half an hour of blocked
        // writes. So the reindex is refused up front, before the stored "last indexed" mark or the index is touched.
        if (!await PingAsync())
        {
            _logger.WarningReindexSkipped(Wrapper.IndexName);

            return;
        }

        await using var webstudioDbContext = await dbContextFactory.CreateDbContextAsync();
        var index = await Queries.IndexAsync(webstudioDbContext, Wrapper.IndexName);

        if (index != null)
        {
            webstudioDbContext.WebstudioIndex.Remove(index);
            await webstudioDbContext.SaveChangesAsync();
        }

        _logger.DebugIndexDeleted(Wrapper.IndexName);

        // writes of this process stop trusting the flag before the index goes away, not when the notification comes back,
        // and stop taking extractions from the documents of the index that goes away
        baseIndexerHelper.IsExist[Wrapper.IndexName] = false;
        baseIndexerHelper.MarkCleared(Wrapper.IndexName);

        // a failed delete does not stop the reindex: it may have gone through on the server anyway (a timeout), and if it
        // did not, the first create in RecreateIndex finds the old index and the retry drops it
        try
        {
            await client.Instance.Indices.DeleteAsync(Wrapper.IndexName);
        }
        catch (Exception e)
        {
            _logger.ErrorRecreateIndex(Wrapper.IndexName, e);
        }

        RecreateIndex(Wrapper);

        // the other nodes drop their cached flag and ask OpenSearch again; RecreateIndex never throws, so this always runs
        await baseIndexerHelper.ClearAsync(Wrapper);
    }

    private IIndexRequest<T> GetMeta(IndexDescriptor<T> request, T data, bool immediately = true)
    {
        var result = request.Index(data.IndexName).Id(data.Id);

        if (immediately)
        {
            result.Refresh(OpenSearch.Net.Refresh.True);
        }

        if (data is ISearchItemDocument)
        {
            result.Pipeline(AttachmentPipeline.Name);
        }

        return result;
    }
    private IBulkIndexOperation<T> GetMeta(BulkIndexDescriptor<T> desc, T data)
    {
        var result = desc.Index(IndexName).Id(data.Id);

        if (data is ISearchItemDocument { Document: not null })
        {
            result.Pipeline(AttachmentPipeline.Name);
        }

        return result;
    }

    private IUpdateRequest<T, T> GetMetaForUpdate(UpdateDescriptor<T, T> request, T data, bool immediately = true, params Expression<Func<T, object>>[] fields)
    {
        var result = request.Index(IndexName);

        if (fields.Length > 0)
        {
            result.Script(GetScriptUpdateByQuery(data, fields));
        }
        else
        {
            result.Doc(data);
        }

        if (immediately)
        {
            result.Refresh(OpenSearch.Net.Refresh.True);
        }

        return result;
    }

    private Func<ScriptDescriptor, IScript> GetScriptUpdateByQuery(T data, params Expression<Func<T, object>>[] fields)
    {
        var source = new StringBuilder();
        var parameters = new Dictionary<string, object>();

        foreach (var field in fields)
        {
            var func = field.Compile();
            var newValue = func(data);
            string name;

            var expression = field.Body;
            var isList = expression.Type.IsGenericType && expression.Type.GetGenericTypeDefinition() == typeof(List<>);


            var sourceExprText = "";

            while (!string.IsNullOrEmpty(name = TryGetName(expression, out var member)))
            {
                sourceExprText = "." + name + sourceExprText;
                expression = member.Expression;
            }

            if (isList)
            {
                UpdateByAction(UpdateAction.Add, (IList)newValue, sourceExprText, parameters, source);
            }
            else
            {
                if (newValue == null)
                {
                    source.Append($"ctx._source.remove('{sourceExprText[1..]}');");
                }
                else
                {
                    var pkey = "p" + sourceExprText.Replace(".", "");
                    source.Append($"ctx._source{sourceExprText} = params.{pkey};");
                    parameters.Add(pkey, newValue);
                }
            }
        }

        var sourceData = source.ToString();

        return r => r.Source(sourceData).Params(parameters);
    }

    private IUpdateRequest<T, T> GetMetaForUpdate(UpdateDescriptor<T, T> request, T data, UpdateAction action, Expression<Func<T, IList>> fields, bool immediately = true)
    {
        var result = request.Index(IndexName).Script(GetScriptForUpdate(data, action, fields));

        if (immediately)
        {
            result.Refresh(OpenSearch.Net.Refresh.True);
        }

        return result;
    }

    private Func<ScriptDescriptor, IScript> GetScriptForUpdate(T data, UpdateAction action, Expression<Func<T, IList>> fields)
    {
        var source = new StringBuilder();

        var func = fields.Compile();
        var newValue = func(data);
        string name;

        var expression = fields.Body;

        var sourceExprText = "";

        while (!string.IsNullOrEmpty(name = TryGetName(expression, out var member)))
        {
            sourceExprText = "." + name + sourceExprText;
            expression = member.Expression;
        }

        var parameters = new Dictionary<string, object>();

        UpdateByAction(action, newValue, sourceExprText, parameters, source);

        return r => r.Source(source.ToString()).Params(parameters);
    }

    private void UpdateByAction(UpdateAction action, IList newValue, string key, Dictionary<string, object> parameters, StringBuilder source)
    {
        var paramKey = "p" + key.Replace(".", "");
        switch (action)
        {
            case UpdateAction.Add:
                for (var i = 0; i < newValue.Count; i++)
                {
                    parameters.Add(paramKey + i, newValue[i]);
                    source.Append($"if (!ctx._source{key}.contains(params.{paramKey + i})){{ctx._source{key}.add(params.{paramKey + i})}}");
                }
                break;
            case UpdateAction.Replace:
                parameters.Add(paramKey, newValue);
                source.Append($"ctx._source{key} = params.{paramKey};");
                break;
            case UpdateAction.Remove:
                for (var i = 0; i < newValue.Count; i++)
                {
                    parameters.Add(paramKey + i, newValue[i]);
                    source.Append($"ctx._source{key}.removeIf(item -> item.id == params.{paramKey + i}.id)");
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, null);
        }
    }

    private string TryGetName(Expression expr, out MemberExpression member)
    {
        member = expr as MemberExpression;
        if (member == null && expr is UnaryExpression unary)
        {
            member = unary.Operand as MemberExpression;
        }

        return member == null ? "" : member.Member.Name.ToLowerCamelCase();
    }

    private Func<DeleteByQueryDescriptor<T>, IDeleteByQueryRequest> GetDescriptorForDelete(Expression<Func<Selector<T>, Selector<T>>> expression, int tenantId, bool immediately = true)
    {
        var func = expression.Compile();
        var selector = new Selector<T>(serviceProvider);
        var descriptor = func(selector).Where(r => r.TenantId, tenantId);

        return descriptor.GetDescriptorForDelete(this, immediately);
    }

    private Func<UpdateByQueryDescriptor<T>, IUpdateByQueryRequest> GetDescriptorForUpdate(T data, Expression<Func<Selector<T>, Selector<T>>> expression, int tenantId, bool immediately = true, params Expression<Func<T, object>>[] fields)
    {
        var func = expression.Compile();
        var selector = new Selector<T>(serviceProvider);
        var descriptor = func(selector).Where(r => r.TenantId, tenantId);

        return descriptor.GetDescriptorForUpdate(this, GetScriptUpdateByQuery(data, fields), immediately);
    }
}

internal static class CamelCaseExtension
{
    internal static string ToLowerCamelCase(this string str)
    {
        return str.ToLowerInvariant()[0] + str[1..];
    }
}


static file class Queries
{
    public static readonly Func<WebstudioDbContext, string, Task<DateTime>> LastIndexedAsync =
        EF.CompileAsyncQuery(
            (WebstudioDbContext ctx, string indexName) =>
                ctx.WebstudioIndex
                    .Where(r => r.IndexName == indexName)
                    .Select(r => r.LastModified)
                    .FirstOrDefault());

    public static readonly Func<WebstudioDbContext, string, Task<DbWebstudioIndex>> IndexAsync =
        EF.CompileAsyncQuery(
            (WebstudioDbContext ctx, string indexName) =>
                ctx.WebstudioIndex
                    .FirstOrDefault(r => r.IndexName == indexName));
}
