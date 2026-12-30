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

namespace ASC.Core.Common.Tests;

/// <summary>
/// How a bulk write of the vector store reads an answer of OpenSearch that refused some of the items: the client, built
/// with <c>ThrowExceptions()</c> as <c>ASC.ElasticSearch.Client</c> builds it, calls a 200 answer with refused items
/// invalid but does not throw, so <see cref="VectorStoreCollection{TRecord}.UpsertAsync"/> checks the answer itself.
/// The answers come from <see cref="InMemoryConnection"/>.
/// </summary>
public class VectorStoreCollectionUpsertTests
{
    private const string Reason = "rejected execution of primary operation";

    private const string Stored =
        """{"took":1,"errors":false,"items":[{"index":{"_index":"knowledge_website_embeddings","_id":"1","_version":1,"result":"created","status":201}},{"index":{"_index":"knowledge_website_embeddings","_id":"2","_version":1,"result":"created","status":201}}]}""";

    private const string OneRefused =
        $$$$"""{"took":1,"errors":true,"items":[{"index":{"_index":"knowledge_website_embeddings","_id":"1","_version":1,"result":"created","status":201}},{"index":{"_index":"knowledge_website_embeddings","_id":"2","status":429,"error":{"type":"es_rejected_execution_exception","reason":"{{{{Reason}}}}"}}}]}""";

    [Fact]
    public async Task IndexMany_OkAnswerWithARefusedItem_ClientWithThrowExceptionsDoesNotThrowAndCallsItInvalid()
    {
        var response = await ClientAnswering(OneRefused).IndexManyAsync(Chunks(), KnowledgeWebsiteVectors.IndexName, TestContext.Current.CancellationToken);

        response.IsValid.Should().BeFalse();
        response.Errors.Should().BeTrue();
        response.ItemsWithErrors.Should().ContainSingle().Which.Error.Reason.Should().Be(Reason);
    }

    [Fact]
    public async Task UpsertAsync_EveryItemStored_DoesNotThrow()
    {
        var upsert = () => CollectionAnswering(Stored).UpsertAsync(Chunks(), TestContext.Current.CancellationToken);

        await upsert.Should().NotThrowAsync();
    }

    [Fact]
    public async Task UpsertAsync_OkAnswerWithARefusedItem_Throws()
    {
        var upsert = () => CollectionAnswering(OneRefused).UpsertAsync(Chunks(), TestContext.Current.CancellationToken);

        var exception = (await upsert.Should().ThrowAsync<VectorStoreException>()).Which;

        exception.OperationName.Should().Be("bulk_upsert");
        exception.CollectionName.Should().Be(KnowledgeWebsiteVectors.IndexName);
        exception.Message.Should().Be($"The bulk write refused 1 of 2 items, the first one because: {Reason}.");
    }

    private static List<WebsiteChunk> Chunks()
    {
        return [Chunk("first"), Chunk("second")];
    }

    private static WebsiteChunk Chunk(string text)
    {
        return new WebsiteChunk
        {
            Id = Guid.CreateVersion7(),
            TenantId = 1,
            RoomId = 1,
            WebsiteId = 1,
            Url = "https://example.com",
            Title = "Example",
            TextEmbedding = text,
            Embedding = [0.1f, 0.2f]
        };
    }

    private static VectorStoreCollection<WebsiteChunk> CollectionAnswering(string body)
    {
        return new VectorStoreCollection<WebsiteChunk>(ClientAnswering(body), new VectorCollectionOptions { ModelId = "test" }, KnowledgeWebsiteVectors.IndexName);
    }

    private static OpenSearchClient ClientAnswering(string body)
    {
        var settings = new ConnectionSettings(new SingleNodeConnectionPool(new Uri("http://localhost:9200")), new InMemoryConnection(Encoding.UTF8.GetBytes(body)))
            .ThrowExceptions();

        return new OpenSearchClient(settings);
    }
}
