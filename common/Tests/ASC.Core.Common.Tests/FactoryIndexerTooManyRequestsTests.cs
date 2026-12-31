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

namespace ASC.Core.Common.Tests;

/// <summary>
/// How often the writes of <c>FactoryIndexer</c> ask an OpenSearch that answers 429, a stub behind the real client. A caller
/// may be a request of a user or hold a lock, so a write asks once unless its caller passes the retry. The index of a list
/// is not among them: it waits and asks again on its own.
/// </summary>
public class FactoryIndexerTooManyRequestsTests
{
    private const string TooManyRequests = """{"error":{"type":"cluster_block_exception","reason":"disk usage exceeded flood-stage watermark"},"status":429}""";

    private const string Written = """{"_index":"probe","_id":"5","_version":1,"result":"updated","_shards":{"total":1,"successful":1,"failed":0}}""";

    // The writes of FactoryIndexer except the one of a list, by the name the theories pass.
    private static readonly Dictionary<string, Func<FactoryIndexerProbe.ItemIndexer, Task>> _writes = new()
    {
        ["index"] = indexer => indexer.IndexAsync(new FactoryIndexerProbe.Item()),
        ["index with a result"] = indexer => indexer.Index(new FactoryIndexerProbe.Item()),
        ["update of fields"] = indexer => indexer.UpdateAsync(new FactoryIndexerProbe.Item(), true, item => item.Title),
        ["update of a list"] = indexer => indexer.UpdateAsync(new FactoryIndexerProbe.Item(), ASC.ElasticSearch.UpdateAction.Replace, item => item.Folders),
        ["update by a query"] = indexer => indexer.UpdateAsync(new FactoryIndexerProbe.Item(), selector => selector, true, item => item.Title),
        ["delete by a query"] = indexer => indexer.DeleteAsync(selector => selector),
        ["delete of a portal"] = indexer => indexer.DeleteAsync(tenantId: 1)
    };

    // The writes by id take the retry; the ones by a query have no parameter for it.
    private static readonly Dictionary<string, Func<FactoryIndexerProbe.ItemIndexer, ASC.ElasticSearch.TooManyRequestsRetry, Task>> _writesWithRetry = new()
    {
        ["index"] = (indexer, retry) => indexer.IndexAsync(new FactoryIndexerProbe.Item(), true, retry),
        ["update of fields"] = (indexer, retry) => indexer.UpdateAsync(new FactoryIndexerProbe.Item(), true, retry, item => item.Title),
        ["update of a list"] = (indexer, retry) => indexer.UpdateAsync(new FactoryIndexerProbe.Item(), ASC.ElasticSearch.UpdateAction.Replace, item => item.Folders, true, retry)
    };

    public static TheoryData<string> Writes => [.. _writes.Keys];

    public static TheoryData<string> WritesWithRetry => [.. _writesWithRetry.Keys];

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Write_WithoutTheRetry_AsksOnce(string write)
    {
        using var stand = new Stand(429, 200);

        await _writes[write](stand.Indexer);

        stand.Writes.Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(WritesWithRetry))]
    public async Task Write_WithTheRetry_AsksUntilItIsWritten(string write)
    {
        using var stand = new Stand(429, 429, 200);
        var waited = new List<TimeSpan>();

        await _writesWithRetry[write](stand.Indexer, Retry(waited));

        stand.Writes.Should().HaveCount(3);
        waited.Should().Equal(ASC.ElasticSearch.TooManyRequestsRetry.Pauses);
    }

    /// <summary>
    /// A list of entries goes out in one bulk. Refused every time, it is asked 11 times with 10 waits of 60 s between, and
    /// its caller gets the refusal with the entries still in the list.
    /// </summary>
    [Fact]
    public async Task ListIndex_RefusedEveryTime_AsksElevenTimes_AndGivesTheRefusalBack()
    {
        using var stand = new Stand(429);
        var entries = new List<FactoryIndexerProbe.Item> { new() { Id = 5 }, new() { Id = 6 } };

        var send = () => stand.Indexer.Index(entries);

        (await send.Should().ThrowAsync<OpenSearchClientException>()).Which.Response.HttpStatusCode.Should().Be(429);
        stand.Writes.Should().HaveCount(11).And.OnlyContain(path => path == "/_bulk");
        stand.ListWaits.Should().HaveCount(10).And.OnlyContain(wait => wait == TimeSpan.FromSeconds(60));
        entries.Select(entry => entry?.Id).Should().Equal(5, 6);
    }

    [Fact]
    public async Task ListIndex_RefusedOnce_IsWrittenAfterOneWait()
    {
        using var stand = new Stand(429, 200);
        List<FactoryIndexerProbe.Item> list = [new FactoryIndexerProbe.Item { Id = 5 }, new FactoryIndexerProbe.Item { Id = 6 }];

        await stand.Indexer.Index(list);

        stand.Writes.Should().Equal("/_bulk", "/_bulk");
        stand.ListWaits.Should().Equal(TimeSpan.FromSeconds(60));
        list.Select(r => r.Id).Should().Equal([5, 6], "a list of entries without a content is left as given");
    }

    /// <summary>After a 413 to the bulk the entries of the list are sent one by one, without a wait.</summary>
    [Fact]
    public async Task ListIndex_TooLarge_SendsTheEntriesOneByOne()
    {
        using var stand = new Stand(413, 200);

        await stand.Indexer.Index([new FactoryIndexerProbe.Item { Id = 5 }, new FactoryIndexerProbe.Item { Id = 6 }]);

        stand.Writes.Should().Equal("/_bulk", "/probe/_doc/5", "/probe/_doc/6");
        stand.ListWaits.Should().BeEmpty();
    }

    [Fact]
    public async Task Index_AskedAgain_PreparesTheEntryOnce()
    {
        // only the request is repeated, not the preparation of the entry
        using var stand = new Stand(429, 429, 200);

        await stand.Indexer.IndexAsync(new FactoryIndexerProbe.Item(), true, Retry([]));

        stand.Writes.Should().HaveCount(3);
        stand.Prepared.Should().Be(1);
    }

    private static ASC.ElasticSearch.TooManyRequestsRetry Retry(List<TimeSpan> waited)
    {
        return new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance, new StoppedClock(), pause =>
        {
            waited.Add(pause);

            return Task.CompletedTask;
        });
    }

    // The window of the pauses stays open, however long the run stalls between two requests.
    private sealed class StoppedClock : TimeProvider
    {
        public override long GetTimestamp() => 0;
    }

    private sealed class Stand : IDisposable
    {
        private readonly FactoryIndexerProbe _probe;
        private readonly ConcurrentQueue<string> _writes = new();
        private readonly ConcurrentQueue<TimeSpan> _listWaits = new();

        /// <param name="statuses">The answers to the writes in turn, the last one for the writes after it.</param>
        public Stand(params int[] statuses)
        {
            _probe = new FactoryIndexerProbe(request =>
            {
                _writes.Enqueue(request.Path);
                var status = statuses[Math.Min(_writes.Count, statuses.Length) - 1];

                return StubResponse.Json((HttpStatusCode)status, status == 200 ? Written : TooManyRequests);
            }, pause =>
            {
                _listWaits.Enqueue(pause);

                return Task.CompletedTask;
            });
        }

        public FactoryIndexerProbe.ItemIndexer Indexer => _probe.Indexer;

        /// <summary>The paths of the writes that arrived.</summary>
        public IReadOnlyCollection<string> Writes => _writes;

        /// <summary>The waits of a list before it was sent again, in order.</summary>
        public IReadOnlyCollection<TimeSpan> ListWaits => _listWaits;

        /// <summary>How many times an entry was prepared for the index.</summary>
        public int Prepared => _probe.Prepared;

        public void Dispose()
        {
            _probe.Dispose();
        }
    }
}
