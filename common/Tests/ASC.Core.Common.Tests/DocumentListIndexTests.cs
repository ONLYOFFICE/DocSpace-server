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
/// The index of a list of files, as the pass over the changed files hands them over: a file with a content goes out
/// alone, its content by blocks, as the index of one file sends it; the files without a content go in one bulk.
/// </summary>
public class DocumentListIndexTests
{
    private const long SmallMaxContentLength = 64;

    private const int PreparedLength = 40;

    [Fact]
    public async Task IndexList_DocumentsWithContent_GoOneByOneByBlocks()
    {
        var content = Content(300_000);
        using var one = new ListProbe(_ => content);
        await one.Indexer.IndexAsync(new ProbeDocument { Id = 5 }, false);

        using var list = new ListProbe(id => id == 6 ? null : content);
        var documents = Documents(5, 6, 7);

        await list.Indexer.IndexAsync(documents, true);

        list.Prepared.Should().Equal(6);
        list.Requests.Should().HaveCount(3);
        list.Requests[0].Should().StartWith("PUT /probe_document/_doc/5 pipeline=attachments {").And.Contain(Convert.ToBase64String(content)).And.Be(one.Requests.Single());
        list.Requests[1].Should().StartWith("PUT /probe_document/_doc/7 pipeline=attachments {");
        list.Requests[2].Should().StartWith("POST /_bulk ").And.Contain("\"_id\":6,").And.NotContain("\"_id\":5,").And.NotContain("\"_id\":7,");
        documents.Should().OnlyContain(d => d == null);
    }

    /// <summary>
    /// An answer that is not about the document ends the list at that document, which stays in the list with the ones
    /// after it, for the caller to decide as it does for a failed bulk.
    /// </summary>
    [Theory]
    [InlineData(429)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(403)]
    [InlineData(408)]
    [InlineData(0)]
    public async Task IndexList_AnswerThatIsNotAboutTheDocument_EndsTheListAndKeepsTheDocument(int status)
    {
        var content = Content(1000);
        using var list = new ListProbe(_ => content, request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200);
        var documents = Documents(5, 6, 7);

        var send = () => list.Indexer.IndexAsync(documents, true);

        var thrown = (await send.Should().ThrowAsync<OpenSearchClientException>()).Which;
        (thrown.Response?.HttpStatusCode).Should().Be(status == 0 ? null : status);
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6");
        documents.Select(d => d?.Id).Should().Equal(null, 6, 7);
        list.Errors.Should().Be(0);
    }

    /// <summary>
    /// The documents without a content collected before a document that fails go out before the failure leaves: the
    /// caller may end the list there.
    /// </summary>
    [Theory]
    [InlineData(503)]
    [InlineData(429)]
    [InlineData(0)]
    public async Task IndexList_DocumentWithContentFails_TheDocumentsWithoutContentBeforeItAreSent(int status)
    {
        var content = Content(1000);
        using var list = new ListProbe(id => id == 5 ? null : content, request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200);
        var documents = Documents(5, 6, 7);

        var send = () => list.Indexer.IndexAsync(documents, true);

        await send.Should().ThrowAsync<OpenSearchClientException>();
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/6", "POST /_bulk");
        list.Requests[1].Should().Contain("\"_id\":5,");
        documents.Select(d => d?.Id).Should().Equal(null, 6, 7);
    }

    /// <summary>When those documents cannot be sent either, the failure of the document is the one that leaves, and all stay in the list.</summary>
    [Fact]
    public async Task IndexList_DocumentWithContentFailsAndTheBulkToo_TheFirstFailureLeaves()
    {
        var content = Content(1000);
        using var list = new ListProbe(id => id == 5 ? null : content, request => request.Contains("/_doc/7 ", StringComparison.Ordinal) ? 200 : 503);
        var documents = Documents(5, 6, 7);

        var send = () => list.Indexer.IndexAsync(documents, true);

        (await send.Should().ThrowAsync<OpenSearchClientException>()).Which.Message.Should().Contain("/probe_document/_doc/6");
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/6", "POST /_bulk");
        documents.Select(d => d?.Id).Should().Equal(5, 6, 7);
        list.Errors.Should().Be(1);
    }

    /// <summary>
    /// A content that fails while it is read for the request leaves the list as that failure, not as the failed request
    /// without a status the client makes of it, and the document stays in the list. The kinds are the ones the client
    /// reports in its two ways (OpenSearchRequestBodyFailureTests).
    /// </summary>
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(HttpRequestException))]
    public async Task IndexList_ContentFailsWhileItIsRead_TheFailureOfTheContentLeaves_AndTheDocumentStays(Type kind)
    {
        using var list = new ListProbe(_ => Content(300_000), failContentOf: 6, contentFailure: kind);
        var documents = Documents(5, 6, 7);

        var send = () => list.Indexer.IndexAsync(documents, true);

        (await send.Should().ThrowAsync<Exception>()).Which.Should().BeOfType(kind);
        documents.Select(d => d?.Id).Should().Equal(null, 6, 7);
    }

    /// <summary>The factory does not take that failure for an answer of OpenSearch: its caller gets it, as it did when a file was read whole before its request.</summary>
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(HttpRequestException))]
    public async Task FactoryIndexList_ContentFailsWhileItIsRead_TheCallerGetsTheFailure(Type kind)
    {
        using var list = new ListProbe(_ => Content(300_000), failContentOf: 6, contentFailure: kind);

        var send = () => list.Factory.Index(Documents(5, 6, 7));

        (await send.Should().ThrowAsync<Exception>()).Which.Should().BeOfType(kind);
        list.Waits.Should().BeEmpty();
    }

    /// <summary>A document OpenSearch refuses for itself is logged and left out; the documents after it are sent.</summary>
    [Theory]
    [InlineData(400)]
    [InlineData(413)]
    public async Task IndexList_DocumentRefusedForItself_IsLeftOutAndTheListGoesOn(int status)
    {
        var content = Content(1000);
        using var list = new ListProbe(_ => content, request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200);
        var documents = Documents(5, 6, 7);

        await list.Indexer.IndexAsync(documents, true);

        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/7");
        list.Errors.Should().Be(1);
        documents.Should().OnlyContain(d => d == null);
    }

    /// <summary>
    /// A document whose content the indexer prepared whole goes out alone when the content is at least half of
    /// elastic:MaxContentLength long (32 of 64 here), and in the bulk with the others when it is shorter.
    /// </summary>
    [Theory]
    [InlineData(31, false)]
    [InlineData(32, true)]
    public async Task IndexList_PreparedDocument_GoesAloneFromHalfOfMaxContentLength(int length, bool alone)
    {
        using var list = new ListProbe(_ => null, preparedOf: id => id == 6 ? new string('a', length) : null, maxContentLength: SmallMaxContentLength);
        var documents = Documents(5, 6, 7);

        await list.Indexer.IndexAsync(documents, true);

        list.Requests.Select(Route).Should().Equal(alone ? ["PUT /probe_document/_doc/6", "POST /_bulk"] : ["POST /_bulk"]);
        list.Requests[^1].Contains("\"_id\":6,", StringComparison.Ordinal).Should().Be(!alone);
        documents.Should().OnlyContain(d => d == null);
    }

    /// <summary>
    /// A document whose content the indexer prepared whole, at least half of elastic:MaxContentLength long, goes out alone.
    /// An answer that is not about the document ends the list at that document, which stays in the list with the ones
    /// after it, as a document with a content stream does.
    /// </summary>
    [Theory]
    [InlineData(429)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(403)]
    [InlineData(408)]
    [InlineData(0)]
    public async Task IndexList_PreparedDocument_AnswerThatIsNotAboutTheDocument_EndsTheListAndKeepsTheDocument(int status)
    {
        using var list = PreparedProbe(request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200);
        var documents = Documents(5, 6, 7);

        var send = () => list.Indexer.IndexAsync(documents, true);

        var thrown = (await send.Should().ThrowAsync<OpenSearchClientException>()).Which;
        (thrown.Response?.HttpStatusCode).Should().Be(status == 0 ? null : status);
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6");
        list.Requests[0].Should().Contain("\"data\":\"" + new string('a', PreparedLength) + "\"");
        documents.Select(d => d?.Id).Should().Equal(null, 6, 7);
        list.Errors.Should().Be(0);
    }

    /// <summary>Such a document OpenSearch refuses for itself is logged and left out; the documents after it are sent.</summary>
    [Theory]
    [InlineData(400)]
    [InlineData(413)]
    public async Task IndexList_PreparedDocumentRefusedForItself_IsLeftOutAndTheListGoesOn(int status)
    {
        using var list = PreparedProbe(request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200);
        var documents = Documents(5, 6, 7);

        await list.Indexer.IndexAsync(documents, true);

        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/7");
        list.Errors.Should().Be(1);
        documents.Should().OnlyContain(d => d == null);
    }

    /// <summary>The documents without a content collected before such a document that fails go out before the failure leaves.</summary>
    [Theory]
    [InlineData(503)]
    [InlineData(429)]
    [InlineData(0)]
    public async Task IndexList_PreparedDocumentFails_TheDocumentsWithoutContentBeforeItAreSent(int status)
    {
        using var list = PreparedProbe(request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200, withoutContent: 5);
        var documents = Documents(5, 6, 7);

        var send = () => list.Indexer.IndexAsync(documents, true);

        await send.Should().ThrowAsync<OpenSearchClientException>();
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/6", "POST /_bulk");
        list.Requests[1].Should().Contain("\"_id\":5,");
        documents.Select(d => d?.Id).Should().Equal(null, 6, 7);
    }

    /// <summary>
    /// The documents without a content go in one bulk, each with an empty content, and the indexer asked for the content
    /// of each once (the probe counts the calls of OpenContentAsync, not the reads of a storage).
    /// </summary>
    [Fact]
    public async Task IndexList_DocumentsWithoutContent_GoInOneBulkWithAnEmptyContent()
    {
        using var list = new ListProbe(_ => null);
        var documents = Documents(5, 6, 7);

        await list.Indexer.IndexAsync(documents, true);

        list.Requests.Should().ContainSingle().Which.Should().StartWith("POST /_bulk ");
        var lines = list.Requests[0][list.Requests[0].IndexOf('{')..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Should().HaveCount(6);
        lines.Where((_, i) => i % 2 == 0).Select(l => JsonNode.Parse(l)!["index"]!["_id"]!.GetValue<int>()).Should().Equal(5, 6, 7);
        lines.Where((_, i) => i % 2 == 1).Select(l => JsonNode.Parse(l)!["document"]?.ToJsonString()).Should().AllBe("""{"data":""}""");
        list.Opened.Should().Equal(5, 6, 7);
        documents.Should().OnlyContain(d => d == null);
    }

    [Fact]
    public async Task Index_DocumentWithoutContent_IsSentWithAnEmptyContent_AndItsContentIsAskedForOnce()
    {
        using var one = new ListProbe(_ => null);

        await one.Indexer.IndexAsync(new ProbeDocument { Id = 5 }, false);

        one.Requests.Should().ContainSingle().Which.Should().StartWith("PUT /probe_document/_doc/5 pipeline=attachments {");
        (JsonNode.Parse(one.Requests[0][one.Requests[0].IndexOf('{')..])!["document"]?.ToJsonString()).Should().Be("""{"data":""}""");
        one.Opened.Should().Equal(5);
    }

    /// <summary>
    /// A 429 of one document sends the rest of the list after the wait of the list. The count of the refusals starts
    /// again when a document was sent since the last one, so refusals spread over a long list do not end it.
    /// </summary>
    [Fact]
    public async Task FactoryIndexList_EachDocumentRefusedOnce_IsSentAfterTheWaitOfTheList()
    {
        var ids = Enumerable.Range(5, 15).ToArray();
        var asked = new ConcurrentDictionary<string, int>();
        using var list = new ListProbe(_ => Content(1000), request => asked.AddOrUpdate(Route(request), 1, (_, n) => n + 1) == 1 ? 429 : 200);

        await list.Factory.Index(Documents(ids));

        list.Waits.Should().HaveCount(15).And.OnlyContain(w => w == TimeSpan.FromSeconds(60));
        asked.Should().HaveCount(15).And.OnlyContain(a => a.Value == 2);
    }

    /// <summary>A document refused every time ends the list after 10 waits: it is asked 11 times.</summary>
    [Fact]
    public async Task FactoryIndexList_DocumentRefusedEveryTime_EndsTheListAfterTheLimit()
    {
        using var list = new ListProbe(_ => Content(1000), request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? 429 : 200);

        var send = () => list.Factory.Index(Documents(5, 6, 7));

        (await send.Should().ThrowAsync<OpenSearchClientException>()).Which.Response.HttpStatusCode.Should().Be(429);
        list.Waits.Should().HaveCount(10);
        list.Requests.Select(Route).Should().Equal(new[] { "PUT /probe_document/_doc/5" }.Concat(Enumerable.Repeat("PUT /probe_document/_doc/6", 11)));
    }

    /// <summary>
    /// Documents the indexer prepared whole, each sent alone and refused every time: the first one is asked 11 times, the
    /// list ends after 10 waits with the refusal, and all of them are still in the list.
    /// </summary>
    [Theory]
    [InlineData(429)]
    [InlineData(502)]
    public async Task FactoryIndexList_PreparedDocumentsRefusedEveryTime_EndTheListAfterTheLimit_AndStayInTheList(int status)
    {
        using var list = PreparedProbe(_ => status);
        var documents = Documents(5, 6, 7);

        var send = () => list.Factory.Index(documents);

        (await send.Should().ThrowAsync<OpenSearchClientException>()).Which.Response.HttpStatusCode.Should().Be(status);
        list.Waits.Should().HaveCount(10);
        list.Requests.Select(Route).Should().Equal(Enumerable.Repeat("PUT /probe_document/_doc/5", 11));
        documents.Select(d => d?.Id).Should().Equal(5, 6, 7);
    }

    /// <summary>
    /// A list that is sent again is the list the caller gave, with the documents that are gone taken out of it: none of
    /// the documents the call wrote is left in it.
    /// </summary>
    [Fact]
    public async Task FactoryIndexList_SentAgain_LeavesNoWrittenDocumentInTheListOfTheCaller()
    {
        var asked = new ConcurrentDictionary<string, int>();
        using var list = new ListProbe(_ => Content(1000), request => asked.AddOrUpdate(Route(request), 1, (_, n) => n + 1) == 1 ? 429 : 200);
        var documents = Documents(5, 6, 7);

        await list.Factory.Index(documents);

        asked.Should().HaveCount(3).And.OnlyContain(a => a.Value == 2);
        documents.Where(d => d != null).Should().BeEmpty();
    }

    /// <summary>When the limit ends the list, the documents the call did not write are the ones left in the list of the caller.</summary>
    [Fact]
    public async Task FactoryIndexList_EndedAfterTheLimit_LeavesTheDocumentsItDidNotWriteInTheListOfTheCaller()
    {
        using var list = new ListProbe(_ => Content(1000), request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? 429 : 200);
        var documents = Documents(5, 6, 7);

        var send = () => list.Factory.Index(documents);

        await send.Should().ThrowAsync<OpenSearchClientException>();
        documents.Where(d => d != null).Select(d => d.Id).Should().Equal(6, 7);
    }

    /// <summary>With the retry of the background writes registered, a short 429 is asked again in place, without the wait of the list.</summary>
    [Fact]
    public async Task FactoryIndexList_ShortRefusalWithTheRetryOfBackgroundWrites_IsAskedAgainInPlace()
    {
        var asked = 0;
        using var list = new ListProbe(_ => Content(1000), request => request.Contains("/_doc/6 ", StringComparison.Ordinal) && Interlocked.Increment(ref asked) == 1 ? 429 : 200, withRetry: true);

        await list.Factory.Index(Documents(5, 6, 7));

        list.Waits.Should().BeEmpty();
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/7");
    }

    /// <summary>A 502 of one document, which the retry of the background writes does not take, sends the rest after the wait of the list.</summary>
    [Fact]
    public async Task FactoryIndexList_BadGatewayOnce_IsSentAfterTheWaitOfTheList()
    {
        var asked = 0;
        using var list = new ListProbe(_ => Content(1000), request => request.Contains("/_doc/6 ", StringComparison.Ordinal) && Interlocked.Increment(ref asked) == 1 ? 502 : 200, withRetry: true);

        await list.Factory.Index(Documents(5, 6, 7));

        list.Waits.Should().Equal(TimeSpan.FromSeconds(60));
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/7");
    }

    /// <summary>After a 403 or a 408 the factory sends what is left one by one, as it does after such an answer to a bulk.</summary>
    [Theory]
    [InlineData(403)]
    [InlineData(408)]
    public async Task FactoryIndexList_ForbiddenOrTimedOut_SendsWhatIsLeftOneByOne(int status)
    {
        using var list = new ListProbe(_ => Content(1000), request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200);

        await list.Factory.Index(Documents(5, 6, 7));

        list.Waits.Should().BeEmpty();
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/6", "PUT /probe_document/_doc/7");
    }

    /// <summary>
    /// Any other answer of OpenSearch, or none, ends the list without an exception, as it does for a bulk: the documents
    /// left are not sent by this call.
    /// </summary>
    [Theory]
    [InlineData(503)]
    [InlineData(0)]
    public async Task FactoryIndexList_FailureOfOpenSearchItself_EndsTheListWithoutAnException(int status)
    {
        using var list = new ListProbe(_ => Content(1000), request => request.Contains("/_doc/6 ", StringComparison.Ordinal) ? status : 200);

        await list.Factory.Index(Documents(5, 6, 7));

        list.Waits.Should().BeEmpty();
        list.Requests.Select(Route).Should().Equal("PUT /probe_document/_doc/5", "PUT /probe_document/_doc/6");
    }

    private static string Route(string request)
    {
        return request[..request.IndexOf(' ', 5)];
    }

    private static List<ProbeDocument> Documents(params int[] ids)
    {
        return [.. ids.Select(id => new ProbeDocument { Id = id })];
    }

    /// <summary>
    /// A probe whose indexer prepares the content of each document whole, <see cref="PreparedLength"/> characters, except
    /// for the ids in <paramref name="withoutContent"/>. With elastic:MaxContentLength of <see cref="SmallMaxContentLength"/>
    /// such a document is longer than a portion may be and goes out alone.
    /// </summary>
    private static ListProbe PreparedProbe(Func<string, int> statusOf, params int[] withoutContent)
    {
        return new ListProbe(_ => null, statusOf, preparedOf: id => withoutContent.Contains(id) ? null : new string('a', PreparedLength), maxContentLength: SmallMaxContentLength);
    }

    private static byte[] Content(int length)
    {
        var content = new byte[length];
        new Random(1).NextBytes(content);

        return content;
    }

    public sealed class ProbeDocument : ASC.ElasticSearch.ISearchItemDocument
    {
        public int Id { get; set; } = 5;

        public int TenantId { get; set; } = 1;

        public string Title { get; set; } = "Отчёт \"2026\".docx";

        public ASC.ElasticSearch.Document Document { get; set; } = null!;

        [OpenSearch.Client.Ignore]
        public string IndexName => "probe_document";

        public System.Linq.Expressions.Expression<Func<ASC.ElasticSearch.ISearchItem, object[]>> GetSearchContentFields(ASC.ElasticSearch.Core.SearchSettingsHelper searchSettings)
        {
            return item => new object[] { ((ProbeDocument)item).Title };
        }
    }

    /// <summary>
    /// An indexer of probe documents over the real OpenSearch client, with a stub in place of OpenSearch that records
    /// the requests that write documents and answers them as OpenSearch, or the proxy in front of it, does.
    /// </summary>
    private sealed class ListProbe : IDisposable
    {
        private readonly ConcurrentQueue<string> _requests = new();
        private readonly ConcurrentQueue<TimeSpan> _waits = new();
        private readonly HttpStub _openSearch;
        private readonly ServiceProvider _services;
        private readonly CountingLogger _log = new();

        /// <param name="contentOf">The content of the document with the id, or null for a document without one.</param>
        /// <param name="statusOf">The status a recorded request is answered with, 0 for a dropped connection; 200 for each by default.</param>
        /// <param name="withRetry">Whether the retry of the background writes is registered, with pauses that take no time.</param>
        /// <param name="failContentOf">The id of a document whose content fails after its first block is read.</param>
        /// <param name="contentFailure">The kind of that failure; an IOException when null.</param>
        /// <param name="preparedOf">The content the indexer puts whole into the document with the id when it prepares it, or null for none.</param>
        /// <param name="maxContentLength">elastic:MaxContentLength, in bytes; the default of the settings when null.</param>
        public ListProbe(Func<int, byte[]?> contentOf, Func<string, int>? statusOf = null, bool withRetry = false, int? failContentOf = null,
            Func<int, string?>? preparedOf = null, long? maxContentLength = null, Type? contentFailure = null)
        {
            _openSearch = HttpStub.AtRoot(request =>
            {
                var bulk = request.Path.EndsWith("/_bulk", StringComparison.Ordinal);

                if (request.Method == HttpMethod.Head || !(bulk || request.Path.StartsWith("/probe_document/", StringComparison.Ordinal)))
                {
                    return StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""");
                }

                var query = string.Join('&', request.Uri.Query.TrimStart('?').Split('&').Order());
                var recorded = $"{request.Method} {request.Path} {query} {request.Body}";
                _requests.Enqueue(recorded);

                return Answer(statusOf?.Invoke(recorded) ?? 200, bulk, request);
            });

            var url = new Uri(_openSearch.Url);
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:0:name"] = "default",
                    ["elastic:Scheme"] = url.Scheme,
                    ["elastic:Host"] = url.Host,
                    ["elastic:Port"] = url.Port.ToString(CultureInfo.InvariantCulture),
                    ["elastic:MaxContentLength"] = maxContentLength?.ToString(CultureInfo.InvariantCulture)
                })
                .Build();
            var settings = new ElasticSettings(new ConfigurationExtension(configuration));
            var services = new ServiceCollection().AddTransient<ProbeDocument>();
            services.AddFusionCache("memory");

            if (withRetry)
            {
                services.AddSingleton(new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance, TimeProvider.System, _ => Task.CompletedTask));
            }

            _services = services.BuildServiceProvider();
            var client = new ElasticClient(NullLogger<ElasticClient>.Instance, settings);
            Indexer = new ProbeIndexer(client, _log, new ASC.ElasticSearch.BaseIndexerHelper(new MemoryCacheNotify<ASC.ElasticSearch.ClearIndexAction>()), settings, _services, contentOf, failContentOf, preparedOf, contentFailure ?? typeof(IOException));

            var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
            tenantManager.SetCurrentTenant(new Tenant { Id = 1 });
            Factory = new ProbeFactory(tenantManager, new ASC.ElasticSearch.FactoryIndexer(client, NullLoggerFactory.Instance, _services.GetRequiredService<IFusionCacheProvider>()), Indexer, _services)
            {
                ListRetryDelay = pause =>
                {
                    _waits.Enqueue(pause);

                    return Task.CompletedTask;
                }
            };
        }

        public ProbeIndexer Indexer { get; }

        public ProbeFactory Factory { get; }

        /// <summary>The requests that wrote documents, in order: the method, the path, the query and the body.</summary>
        public IReadOnlyList<string> Requests => [.. _requests];

        /// <summary>The waits of the list before it was sent again, in order.</summary>
        public IReadOnlyList<TimeSpan> Waits => [.. _waits];

        /// <summary>The ids of the documents the indexer prepared as documents without a content stream, in order.</summary>
        public IReadOnlyList<int> Prepared => Indexer.Prepared;

        /// <summary>The ids of the documents whose content was asked for, in order.</summary>
        public IReadOnlyList<int> Opened => Indexer.Opened;

        public int Errors => _log.Errors;

        public void Dispose()
        {
            _openSearch.Dispose();
            _services.Dispose();
        }

        private static StubResponse Answer(int status, bool bulk, StubRequest request)
        {
            return status switch
            {
                0 => StubResponse.TransportFault(),
                200 when bulk => StubResponse.Json(HttpStatusCode.OK, BulkAnswer(request.Body ?? "")),
                200 => StubResponse.Json(HttpStatusCode.OK, """{"_index":"probe_document","_id":"5","_version":1,"result":"created","_shards":{"total":1,"successful":1,"failed":0},"_seq_no":0,"_primary_term":1}"""),
                400 => Error(status, "mapper_parsing_exception", "failed to parse field [title]"),
                403 => Error(status, "cluster_block_exception", "index [probe_document] blocked by: [FORBIDDEN/12/index read-only / allow delete (api)];"),
                429 => Error(status, "circuit_breaking_exception", "[parent] Data too large, data for [<http_request>] would be larger than the limit"),
                503 => Error(status, "unavailable_shards_exception", "[probe_document][0] primary shard is not active"),
                // 408 and 413 come from the HTTP layer and 502 from a proxy in front of OpenSearch: none has a JSON body
                502 => StubResponse.Of(HttpStatusCode.BadGateway, "<html><body><h1>502 Bad Gateway</h1></body></html>", "text/html"),
                _ => StubResponse.Of((HttpStatusCode)status, "", null)
            };
        }

        private static StubResponse Error(int status, string type, string reason)
        {
            var error = $$"""{"type":"{{type}}","reason":"{{reason}}"}""";

            return StubResponse.Json((HttpStatusCode)status, "{\"error\":{\"root_cause\":[" + error + "]," + error[1..] + ",\"status\":" + status.ToString(CultureInfo.InvariantCulture) + "}");
        }

        // one result per action of the request, as OpenSearch answers a bulk
        private static string BulkAnswer(string body)
        {
            var items = body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where((_, i) => i % 2 == 0)
                .Select(action => JsonNode.Parse(action)!["index"]!["_id"]!.ToJsonString().Trim('"'))
                .Select(id => $$$"""{"index":{"_index":"probe_document","_id":"{{{id}}}","_version":1,"result":"created","_shards":{"total":1,"successful":1,"failed":0},"_seq_no":0,"_primary_term":1,"status":201}}""");

            return "{\"took\":1,\"errors\":false,\"items\":[" + string.Join(',', items) + "]}";
        }
    }

    private sealed class ProbeIndexer(
        ElasticClient client,
        ILogger<ASC.ElasticSearch.BaseIndexer<ProbeDocument>> logger,
        ASC.ElasticSearch.BaseIndexerHelper helper,
        ElasticSettings settings,
        IServiceProvider services,
        Func<int, byte[]?> contentOf,
        int? failContentOf,
        Func<int, string?>? preparedOf,
        Type contentFailure)
        : ASC.ElasticSearch.BaseIndexer<ProbeDocument>(client, logger, null!, null!, helper, settings, services)
    {
        public List<int> Prepared { get; } = [];

        public List<int> Opened { get; } = [];

        protected override Task<Stream> OpenContentAsync(ProbeDocument data)
        {
            Opened.Add(data.Id);
            var content = contentOf(data.Id);

            return Task.FromResult<Stream>(content == null ? null! : data.Id == failContentOf ? new FailingStream(content, contentFailure) : new MemoryStream(content));
        }

        protected override Task<bool> BeforeIndexAsync(ProbeDocument data)
        {
            Prepared.Add(data.Id);

            if (preparedOf?.Invoke(data.Id) is { } prepared)
            {
                data.Document = new ASC.ElasticSearch.Document { Data = prepared };
            }

            return base.BeforeIndexAsync(data);
        }
    }

    /// <summary>A seekable content whose reads fail once the first 4096 bytes were given, as a file on a failing disk.</summary>
    private sealed class FailingStream(byte[] content, Type failure) : MemoryStream(content)
    {
        private Exception Failure => (Exception)Activator.CreateInstance(failure, "the content cannot be read")!;

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Position >= 4096 ? throw Failure : base.Read(buffer, offset, Math.Min(count, 4096));
        }

        public override int Read(Span<byte> buffer)
        {
            return Position >= 4096 ? throw Failure : base.Read(buffer[..Math.Min(buffer.Length, 4096)]);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return new ValueTask<int>(Read(buffer.Span));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return Task.FromResult(Read(buffer, offset, count));
        }
    }

    private sealed class ProbeFactory(
        TenantManager tenantManager,
        ASC.ElasticSearch.FactoryIndexer factoryIndexer,
        ProbeIndexer baseIndexer,
        IServiceProvider services)
        : ASC.ElasticSearch.FactoryIndexer<ProbeDocument>(NullLoggerFactory.Instance, tenantManager, null!, factoryIndexer, baseIndexer, services);

    private sealed class CountingLogger : ILogger<ASC.ElasticSearch.BaseIndexer<ProbeDocument>>
    {
        private int _errors;

        public int Errors => _errors;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel >= LogLevel.Error;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Interlocked.Increment(ref _errors);
            }
        }
    }
}
