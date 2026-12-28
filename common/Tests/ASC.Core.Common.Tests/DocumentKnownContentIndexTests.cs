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
/// A content OpenSearch has parsed for one document is not sent to the attachment pipeline again for another: the next
/// document with the same bytes carries the extraction of the first, read from the index while that document is still
/// the one that was written; a short extraction is then kept and needs no read.
/// </summary>
public class DocumentKnownContentIndexTests
{
    private const string Attachment = """{"content_type":"text/plain","content":"Годовой \"отчёт\"","content_length":15}""";

    [Fact]
    public async Task SecondDocumentWithTheSameContent_CarriesTheExtractionOfTheFirst_AndSkipsThePipeline()
    {
        using var index = new IndexStub();
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(1));

        index.Requests.Should().HaveCount(3);
        index.Requests[0].Should().StartWith("PUT /probe_document/_doc/5 pipeline=attachments&refresh=true ");
        index.Requests[1].Should().Be("GET /probe_document/_doc/5 _source_includes=document.attachment%2Cdocument.attachmentError ");
        index.Requests[2].Should().StartWith("PUT /probe_document/_doc/6 refresh=true ");

        var sent = JsonNode.Parse(index.Requests[2][index.Requests[2].IndexOf('{')..])!;
        sent["document"]!.ToJsonString().Should().Be(JsonNode.Parse($$"""{"attachment":{{Attachment}}}""")!.ToJsonString());
        sent["title"]!.GetValue<string>().Should().Be("Отчёт \"2026\".docx");
        sent["id"]!.GetValue<int>().Should().Be(6);
    }

    [Fact]
    public async Task ThirdDocumentWithTheSameContent_UsesTheKeptExtraction_WithoutARead()
    {
        using var index = new IndexStub();
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(1));
        await indexer.IndexAsync(7, Content(1));

        index.Requests.Should().HaveCount(4);
        index.Requests[3].Should().StartWith("PUT /probe_document/_doc/7 refresh=true ");
        JsonNode.Parse(index.Requests[3][index.Requests[3].IndexOf('{')..])!["document"]!["attachment"]!["content_length"]!.GetValue<int>().Should().Be(15);
    }

    [Fact]
    public async Task LongExtraction_IsReadFromTheFirstDocumentEachTime()
    {
        var text = new string('a', ASC.ElasticSearch.ExtractedContentMemo.MaxKeptExtraction);
        using var index = new IndexStub { Source = "{\"document\":{\"attachment\":{\"content\":\"" + text + "\"}}}" };
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(1));
        await indexer.IndexAsync(7, Content(1));

        index.Requests.Select(r => r[..r.IndexOf(' ', 4)]).Should().Equal(
            "PUT /probe_document/_doc/5", "GET /probe_document/_doc/5", "PUT /probe_document/_doc/6", "GET /probe_document/_doc/5", "PUT /probe_document/_doc/7");
        index.Requests[4].Should().StartWith("PUT /probe_document/_doc/7 refresh=true ");
    }

    [Fact]
    public async Task EveryDocumentIsWrittenAgainAfterItIsIndexed_TheSecondIsParsedAndReadAtOnce_TheRestAreNotParsed()
    {
        using var index = new IndexStub();
        var indexer = index.Indexer();

        // as an update of the title or of the folders does to a document that has just been indexed
        await indexer.IndexAsync(5, Content(1));
        index.WriteAgain("5");
        await indexer.IndexAsync(6, Content(1));
        index.WriteAgain("6");
        await indexer.IndexAsync(7, Content(1));
        index.WriteAgain("7");
        await indexer.IndexAsync(8, Content(1));

        index.Requests.Select(r => r[..r.IndexOf(' ', r.IndexOf(' ', 4) + 1)]).Should().Equal(
            "PUT /probe_document/_doc/5 pipeline=attachments&refresh=true",
            "GET /probe_document/_doc/5 _source_includes=document.attachment%2Cdocument.attachmentError",
            "PUT /probe_document/_doc/6 pipeline=attachments&refresh=true",
            "GET /probe_document/_doc/6 _source_includes=document.attachment%2Cdocument.attachmentError",
            "PUT /probe_document/_doc/7 refresh=true",
            "PUT /probe_document/_doc/8 refresh=true");
        JsonNode.Parse(index.Requests[5][index.Requests[5].IndexOf('{')..])!["document"]!["attachment"]!["content_length"]!.GetValue<int>().Should().Be(15);
    }

    [Fact]
    public async Task SecondDocumentIsWrittenAgainBeforeItsExtractionIsRead_TheThirdReadsIt()
    {
        using var index = new IndexStub { ReadSequenceNumber = _ => 99 };
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(1));

        index.Requests.Should().HaveCount(4);
        index.Requests[2].Should().StartWith("PUT /probe_document/_doc/6 pipeline=attachments&refresh=true ");
        index.Requests[3].Should().StartWith("GET /probe_document/_doc/6 ");

        index.ReadSequenceNumber = id => IndexStub.WrittenSequenceNumber(id);
        await indexer.IndexAsync(7, Content(1));

        index.Requests[4].Should().StartWith("GET /probe_document/_doc/6 ");
        index.Requests[5].Should().StartWith("PUT /probe_document/_doc/7 refresh=true ");
    }

    [Fact]
    public async Task LongExtractionOfDocumentsWrittenAgain_IsNotReadBackAfterEachParse()
    {
        var text = new string('a', ASC.ElasticSearch.ExtractedContentMemo.MaxKeptExtraction);
        using var index = new IndexStub { Source = "{\"document\":{\"attachment\":{\"content\":\"" + text + "\"}}}" };
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        index.WriteAgain("5");
        await indexer.IndexAsync(6, Content(1));
        index.WriteAgain("6");
        await indexer.IndexAsync(7, Content(1));
        index.WriteAgain("7");
        await indexer.IndexAsync(8, Content(1));

        // the extraction of the second document turns out too long to keep: the later ones ask the remembered document only
        index.Requests.Select(r => r[..r.IndexOf(' ', 4)]).Should().Equal(
            "PUT /probe_document/_doc/5", "GET /probe_document/_doc/5", "PUT /probe_document/_doc/6", "GET /probe_document/_doc/6",
            "GET /probe_document/_doc/6", "PUT /probe_document/_doc/7", "GET /probe_document/_doc/7", "PUT /probe_document/_doc/8");
    }

    [Theory]
    [InlineData("""{"document":{"attachmentError":"cannot parse"}}""")]
    [InlineData("""{"document":{"attachment":{"content":"x"},"attachmentError":"cannot parse"}}""")]
    [InlineData("""{"document":{}}""")]
    [InlineData("""{}""")]
    public async Task FirstDocumentHasNoUsableExtraction_TheSecondIsParsed(string source)
    {
        using var index = new IndexStub { Source = source };
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(1));

        // the content repeats, so the second document is asked for its own extraction once it is parsed
        index.Requests.Should().HaveCount(4);
        index.Requests[2].Should().StartWith("PUT /probe_document/_doc/6 pipeline=attachments&refresh=true ");
        index.Requests[3].Should().StartWith("GET /probe_document/_doc/6 ");

        await indexer.IndexAsync(7, Content(1));

        // and so is the third: a read that gave nothing says nothing about the next document
        index.Requests.Should().HaveCount(7);
        index.Requests[5].Should().StartWith("PUT /probe_document/_doc/7 pipeline=attachments&refresh=true ");
        index.Requests[6].Should().StartWith("GET /probe_document/_doc/7 ");
    }

    [Theory]
    [InlineData(404)]
    [InlineData(500)]
    public async Task ReadOfTheFirstDocumentFails_TheSecondIsParsed(int status)
    {
        using var index = new IndexStub { ReadStatus = status };
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(1));

        // neither the read of the first document nor the read of the second one after its parse stops the indexing
        index.Requests.Should().HaveCount(4);
        index.Requests[2].Should().StartWith("PUT /probe_document/_doc/6 pipeline=attachments&refresh=true ");
        index.Requests[3].Should().StartWith("GET /probe_document/_doc/6 ");
    }

    [Fact]
    public async Task AnotherContent_IsParsed_WithoutARead()
    {
        using var index = new IndexStub();
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(2));

        index.Requests.Should().HaveCount(2);
        index.Requests[1].Should().StartWith("PUT /probe_document/_doc/6 pipeline=attachments&refresh=true ");
    }

    [Fact]
    public async Task SameContentOfAnotherPortal_IsParsed_WithoutARead()
    {
        using var index = new IndexStub();
        var indexer = index.Indexer();

        await indexer.IndexAsync(5, Content(1), tenantId: 1);
        await indexer.IndexAsync(6, Content(1), tenantId: 2);

        index.Requests.Should().HaveCount(2);
        index.Requests[1].Should().StartWith("PUT /probe_document/_doc/6 pipeline=attachments&refresh=true ");
    }

    [Theory]
    [InlineData(ASC.ElasticSearch.ExtractedContentMemo.MaxContentLength, 3)]
    [InlineData(ASC.ElasticSearch.ExtractedContentMemo.MaxContentLength + 1, 2)]
    public async Task ContentIsRememberedUpToTheLimit(int length, int requests)
    {
        using var index = new IndexStub();
        var indexer = index.Indexer();
        var content = new byte[length];

        await indexer.IndexAsync(5, content);
        await indexer.IndexAsync(6, content);

        index.Requests.Should().HaveCount(requests);
        index.Requests.Last().StartsWith("PUT /probe_document/_doc/6 pipeline=attachments&refresh=true ", StringComparison.Ordinal).Should().Be(requests == 2);
    }

    [Fact]
    public async Task NoMemoRegistered_EveryDocumentIsParsed()
    {
        using var index = new IndexStub();
        var indexer = index.Indexer(withMemo: false);

        await indexer.IndexAsync(5, Content(1));
        await indexer.IndexAsync(6, Content(1));

        index.Requests.Should().HaveCount(2);
        index.Requests[1].Should().StartWith("PUT /probe_document/_doc/6 pipeline=attachments&refresh=true ");
    }

    private static byte[] Content(int seed)
    {
        var content = new byte[1000];
        new Random(seed).NextBytes(content);

        return content;
    }

    private sealed class IndexStub : IDisposable
    {
        private readonly HttpStub _openSearch;
        private readonly ConcurrentQueue<string> _requests = new();

        public string Source { get; init; } = """{"document":{"attachment":""" + Attachment + "}}";

        public int ReadStatus { get; init; } = 200;

        private readonly ConcurrentDictionary<string, bool> _writtenAgain = new();

        public Func<string, long>? ReadSequenceNumber { get; set; }

        public List<string> Requests => [.. _requests];

        public IndexStub()
        {
            _openSearch = HttpStub.AtRoot(request =>
            {
                if (request.Method == HttpMethod.Head || !request.Path.StartsWith("/probe_document/", StringComparison.Ordinal))
                {
                    return StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""");
                }

                var id = request.Path[(request.Path.LastIndexOf('/') + 1)..];
                var query = string.Join('&', request.Uri.Query.TrimStart('?').Split('&').Order());

                if (request.Method == HttpMethod.Get)
                {
                    _requests.Enqueue($"GET {request.Path} {query} ");

                    return ReadStatus == 200
                        ? StubResponse.Json(HttpStatusCode.OK, $$"""{"_index":"probe_document","_id":"{{id}}","_version":1,"_seq_no":{{(ReadSequenceNumber ?? CurrentSequenceNumber)(id)}},"_primary_term":1,"found":true,"_source":{{Source}}}""")
                        : StubResponse.Json((HttpStatusCode)ReadStatus, ReadStatus == 404 ? $$"""{"_index":"probe_document","_id":"{{id}}","found":false}""" : """{"error":{"type":"broken","reason":"down"},"status":500}""");
                }

                _requests.Enqueue($"{request.Method} {request.Path} {query} {(request.Body is { Length: > 2000 } body ? body[..2000] : request.Body)}");

                return StubResponse.Json(HttpStatusCode.OK,
                    $$"""{"_index":"probe_document","_id":"{{id}}","_version":1,"result":"created","_shards":{"total":1,"successful":1,"failed":0},"_seq_no":{{WrittenSequenceNumber(id)}},"_primary_term":1}""");
            });
        }

        public static long WrittenSequenceNumber(string id)
        {
            return 40 + int.Parse(id, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The document gets another write, one that leaves its extraction as it is: a read of it answers with a later
        /// sequence number from now on.
        /// </summary>
        public void WriteAgain(string id)
        {
            _writtenAgain[id] = true;
        }

        private long CurrentSequenceNumber(string id)
        {
            return _writtenAgain.ContainsKey(id) ? 1000 + WrittenSequenceNumber(id) : WrittenSequenceNumber(id);
        }

        public ProbeIndexer Indexer(bool withMemo = true)
        {
            var url = new Uri(_openSearch.Url);
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:0:name"] = "default",
                    ["elastic:Scheme"] = url.Scheme,
                    ["elastic:Host"] = url.Host,
                    ["elastic:Port"] = url.Port.ToString(CultureInfo.InvariantCulture)
                })
                .Build();
            var settings = new ElasticSettings(new ConfigurationExtension(configuration));
            var services = new ServiceCollection().AddTransient<DocumentContentIndexTests.ProbeDocument>();

            if (withMemo)
            {
                // the memory cache as AddMemoryCache registers it without Redis
                services.AddLogging();
                services.AddMemoryCache((IConnectionMultiplexer)null!);
                services.AddSingleton<ASC.ElasticSearch.ExtractedContentMemo>();
            }

            return new ProbeIndexer(new ElasticClient(NullLogger<ElasticClient>.Instance, settings),
                new ASC.ElasticSearch.BaseIndexerHelper(new MemoryCacheNotify<ASC.ElasticSearch.ClearIndexAction>()), settings, services.BuildServiceProvider());
        }

        public void Dispose()
        {
            _openSearch.Dispose();
        }
    }

    private sealed class ProbeIndexer(ElasticClient client, ASC.ElasticSearch.BaseIndexerHelper helper, ElasticSettings settings, IServiceProvider services)
        : ASC.ElasticSearch.BaseIndexer<DocumentContentIndexTests.ProbeDocument>(client, NullLogger<ProbeIndexer>.Instance, null!, null!, helper, settings, services)
    {
        private byte[] _content = [];

        public Task IndexAsync(int id, byte[] content, int tenantId = 1)
        {
            _content = content;

            return IndexAsync(new DocumentContentIndexTests.ProbeDocument { Id = id, TenantId = tenantId }, true,
                new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance, TimeProvider.System, _ => Task.CompletedTask));
        }

        protected override Task<Stream> OpenContentAsync(DocumentContentIndexTests.ProbeDocument data)
        {
            return Task.FromResult<Stream>(new MemoryStream(_content));
        }
    }
}
