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
/// What a search for ids asks OpenSearch for and how its answer is read: the ids come from the doc values of the index,
/// with no <c>_source</c> and no stored field asked for. An answer whose hits carry no id is no answer, as a refused
/// search is none: the indexer reports that the index did not answer.
/// </summary>
public class FactoryIndexerSelectIdsTests
{
    private const string NothingFound = """
        {"took":1,"timed_out":false,"_shards":{"total":1,"successful":1,"skipped":0,"failed":0},
         "hits":{"total":{"value":0,"relation":"eq"},"max_score":null,"hits":[]}}
        """;

    private const string Refused = """{"error":{"type":"search_phase_execution_exception","reason":"all shards failed"},"status":503}""";

    [Fact]
    public async Task SelectIds_ReadsTheIdsFromTheIndex_NotFromTheStoredDocuments()
    {
        using var stand = new Stand(HttpStatusCode.OK, Found("""{"fields":{"id":[7]}}""", """{"fields":{"id":[5]}}"""));

        var (success, ids) = await stand.Indexer.TrySelectIdsAsync(selector => selector.Limit(0, 10));

        success.Should().BeTrue();
        ids.Should().Equal(7, 5);

        var request = JsonDocument.Parse(stand.Searches.Should().ContainSingle().Which).RootElement;
        request.GetProperty("_source").GetRawText().Should().Be("false");
        request.GetProperty("stored_fields").GetRawText().Should().Be("""["_none_"]""");
        request.GetProperty("docvalue_fields").GetRawText().Should().Be("""["id"]""");
        request.GetProperty("query").GetRawText().Should().Contain("\"tenantId\":{\"value\":1}", "the search stays inside the portal");
        stand.Log.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectIds_NothingFound_IsAnAnswer()
    {
        using var stand = new Stand(HttpStatusCode.OK, NothingFound);

        var (success, ids) = await stand.Indexer.TrySelectIdsAsync(selector => selector);

        success.Should().BeTrue();
        ids.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectIds_ARefusedSearch_IsNotAnAnswer()
    {
        using var stand = new Stand(HttpStatusCode.ServiceUnavailable, Refused);

        var (success, ids) = await stand.Indexer.TrySelectIdsAsync(selector => selector);

        success.Should().BeFalse();
        ids.Should().BeEmpty();
    }

    /// <summary>
    /// A hit that carries no <c>fields</c>: the found ids cannot be told, so the search is not answered. The repeat of
    /// the search logs nothing more: one warning, not an error with a stack for each search.
    /// </summary>
    [Fact]
    public async Task SelectIds_AHitWithoutFields_IsNotAnAnswer_WithOneWarningForTheIndex()
    {
        using var stand = new Stand(HttpStatusCode.OK, Found("""{"fields":{"id":[7]}}""", "{}"));

        var first = await stand.Indexer.TrySelectIdsAsync(selector => selector);
        var second = await stand.Indexer.TrySelectIdsAsync(selector => selector);

        first.Item1.Should().BeFalse();
        first.Item2.Should().BeEmpty();
        second.Item1.Should().BeFalse();
        second.Item2.Should().BeEmpty();
        stand.Searches.Should().HaveCount(2);

        var entry = stand.Log.Should().ContainSingle().Which;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Be("Select ids from probe: 1 of 2 hits carry no id in the doc values, the ids are not returned");
        entry.Exception.Should().BeNull();
    }

    [Fact]
    public async Task SelectIds_AHitWithFieldsButNoId_IsNotAnAnswer()
    {
        using var stand = new Stand(HttpStatusCode.OK, Found("""{"fields":{"id":[7]}}""", """{"fields":{"tenantId":[1]}}"""));

        var (success, ids) = await stand.Indexer.TrySelectIdsAsync(selector => selector);

        success.Should().BeFalse();
        ids.Should().BeEmpty();
    }

    private static string Found(params string[] hits)
    {
        return """{"took":1,"timed_out":false,"_shards":{"total":1,"successful":1,"skipped":0,"failed":0},"hits":{"total":{"value":"""
            + hits.Length.ToString(CultureInfo.InvariantCulture)
            + ""","relation":"eq"},"max_score":null,"hits":["""
            + string.Join(",", hits)
            + "]}}";
    }

    private sealed class Stand : IDisposable
    {
        private readonly FactoryIndexerProbe _probe;
        private readonly ConcurrentQueue<string> _searches = new();

        public Stand(HttpStatusCode status, string answer)
        {
            _probe = new FactoryIndexerProbe(request =>
            {
                if (!request.Path.StartsWith("/probe/_search", StringComparison.Ordinal))
                {
                    return StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""");
                }

                _searches.Enqueue(request.Body!);

                return StubResponse.Json(status, answer);
            });
        }

        public FactoryIndexerProbe.ItemIndexer Indexer => _probe.Indexer;

        /// <summary>The bodies of the searches that arrived.</summary>
        public IReadOnlyCollection<string> Searches => _searches;

        /// <summary>What the indexer logged as a warning or an error.</summary>
        public IReadOnlyCollection<FactoryIndexerProbe.LogEntry> Log => _probe.Log;

        public void Dispose()
        {
            _probe.Dispose();
        }
    }
}
