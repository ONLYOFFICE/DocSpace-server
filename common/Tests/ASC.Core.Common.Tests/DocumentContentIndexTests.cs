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
/// The index of a file with its content: the content goes to OpenSearch by blocks, and the request is the one the client
/// makes from an item that holds the whole content.
/// </summary>
public class DocumentContentIndexTests
{
    private const string Written = """{"_index":"probe_document","_id":"5","_version":1,"result":"created","_shards":{"total":1,"successful":1,"failed":0}}""";

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(48 * 1024)]
    [InlineData(48 * 1024 + 1)]
    [InlineData(300_000)]
    public async Task Index_StreamedContent_SendsTheRequestOfTheWholeItem(int length)
    {
        var content = Content(length);

        var whole = await SendAsync(content, streamed: false, 200);
        var streamed = await SendAsync(content, streamed: true, 200);

        streamed.Should().ContainSingle().Which.Should().Be(whole.Single());
    }

    [Fact]
    public async Task Index_RefusedRequest_SendsTheWholeContentAgain()
    {
        var requests = await SendAsync(Content(200_000), streamed: true, 429, 200);

        requests.Should().HaveCount(2);
        requests[1].Should().Be(requests[0]);
    }

    [Fact]
    public async Task Index_NoIndex_DoesNotOpenTheContent()
    {
        var opened = 0;

        var requests = await SendAsync(Content(10), streamed: true, indexExists: false, () => opened++, 200);

        requests.Should().BeEmpty();
        opened.Should().Be(0);
    }

    private static byte[] Content(int length)
    {
        var content = new byte[length];
        new Random(1).NextBytes(content);

        return content;
    }

    private static Task<List<string>> SendAsync(byte[] content, bool streamed, params int[] statuses)
    {
        return SendAsync(content, streamed, indexExists: true, () => { }, statuses);
    }

    private static async Task<List<string>> SendAsync(byte[] content, bool streamed, bool indexExists, Action onOpen, params int[] statuses)
    {
        var requests = new ConcurrentQueue<string>();
        using var openSearch = HttpStub.AtRoot(request =>
        {
            if (request.Method == HttpMethod.Head && request.Path.StartsWith("/probe_document", StringComparison.Ordinal) && !indexExists)
            {
                return StubResponse.Json(HttpStatusCode.NotFound, "{}");
            }

            if (request.Method == HttpMethod.Head || !request.Path.StartsWith("/probe_document/", StringComparison.Ordinal))
            {
                return StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}""");
            }

            var query = string.Join('&', request.Uri.Query.TrimStart('?').Split('&').Order());
            requests.Enqueue($"{request.Method} {request.Path} {query} {request.Body}");
            var status = statuses[Math.Min(requests.Count, statuses.Length) - 1];

            return StubResponse.Json((HttpStatusCode)status, status == 200 ? Written : """{"error":{"type":"rejected","reason":"busy"},"status":429}""");
        });

        var url = new Uri(openSearch.Url);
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
        await using var services = new ServiceCollection().AddTransient<ProbeDocument>().BuildServiceProvider();
        var indexer = new ProbeBaseIndexer(new ElasticClient(NullLogger<ElasticClient>.Instance, settings),
            new ASC.ElasticSearch.BaseIndexerHelper(new MemoryCacheNotify<ASC.ElasticSearch.ClearIndexAction>()), settings, services, content, streamed, onOpen);
        var retry = new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance, TimeProvider.System, _ => Task.CompletedTask);

        await indexer.IndexAsync(new ProbeDocument(), true, retry);

        return [.. requests];
    }

    public sealed class ProbeDocument : ASC.ElasticSearch.ISearchItemDocument
    {
        public int Id { get; set; } = 5;

        public int TenantId { get; set; } = 1;

        public string Title { get; set; } = "Отчёт \"2026\".docx";

        public ASC.ElasticSearch.Document Document { get; set; } = null!;

        public DateTime ModifiedOn { get; set; } = new(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);

        [OpenSearch.Client.Ignore]
        public string IndexName => "probe_document";

        public System.Linq.Expressions.Expression<Func<ASC.ElasticSearch.ISearchItem, object[]>> GetSearchContentFields(ASC.ElasticSearch.Core.SearchSettingsHelper searchSettings)
        {
            return item => new object[] { ((ProbeDocument)item).Title };
        }
    }

    private sealed class ProbeBaseIndexer(
        ElasticClient client,
        ASC.ElasticSearch.BaseIndexerHelper helper,
        ElasticSettings settings,
        IServiceProvider services,
        byte[] content,
        bool streamed,
        Action onOpen)
        : ASC.ElasticSearch.BaseIndexer<ProbeDocument>(client, NullLogger<ProbeBaseIndexer>.Instance, null!, null!, helper, settings, services)
    {
        protected override Task<Stream> OpenContentAsync(ProbeDocument data)
        {
            onOpen();

            return Task.FromResult<Stream>(streamed ? new MemoryStream(content) : null!);
        }

        protected override Task<bool> BeforeIndexAsync(ProbeDocument data)
        {
            data.Document = new ASC.ElasticSearch.Document { Data = Convert.ToBase64String(content) };

            return base.BeforeIndexAsync(data);
        }
    }
}
