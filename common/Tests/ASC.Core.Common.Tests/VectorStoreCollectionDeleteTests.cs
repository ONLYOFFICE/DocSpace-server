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

using ASC.ElasticSearch.VectorData;
using ASC.Files.Core.Vectorization;

using OpenSearch.Client;
using OpenSearch.Net;

namespace ASC.Core.Common.Tests;

/// <summary>
/// How a delete by query of the vector store reads an answer of OpenSearch that stopped before it deleted every match:
/// the client, built with <c>ThrowExceptions()</c> as <c>ASC.ElasticSearch.Client</c> builds it, takes a 200 answer with
/// failures or a timeout as valid and does not throw, so <see cref="VectorStoreCollection{TRecord}.DeleteAsync"/> checks
/// the answer itself. The answers come from <see cref="InMemoryConnection"/>, which gives the same body to the refresh
/// that precedes the delete.
/// </summary>
public class VectorStoreCollectionDeleteTests
{
    private const string Deleted =
        """{"took":1,"timed_out":false,"total":2,"deleted":2,"batches":1,"version_conflicts":0,"noops":0,"retries":{"bulk":0,"search":0},"throttled_millis":0,"requests_per_second":-1.0,"throttled_until_millis":0,"failures":[]}""";

    private const string StoppedByAFailure =
        """{"took":1,"timed_out":false,"total":2,"deleted":1,"batches":1,"version_conflicts":0,"noops":0,"retries":{"bulk":0,"search":0},"throttled_millis":0,"requests_per_second":-1.0,"throttled_until_millis":0,"failures":[{"index":"knowledge_website_embeddings","id":"1","cause":{"type":"es_rejected_execution_exception","reason":"rejected"},"status":429}]}""";

    private const string TimedOut =
        """{"took":1,"timed_out":true,"total":2,"deleted":1,"batches":1,"version_conflicts":0,"noops":0,"retries":{"bulk":0,"search":0},"throttled_millis":0,"requests_per_second":-1.0,"throttled_until_millis":0,"failures":[]}""";

    [Fact]
    public async Task DeleteByQuery_OkAnswerWithAFailure_ClientWithThrowExceptionsDoesNotThrowAndCallsItValid()
    {
        var client = ClientAnswering(StoppedByAFailure);

        var response = await client.DeleteByQueryAsync(new DeleteByQueryRequest("knowledge_website_embeddings"), TestContext.Current.CancellationToken);

        response.IsValid.Should().BeTrue();
        response.Failures.Should().HaveCount(1);
    }

    [Fact]
    public async Task DeleteAsync_EveryMatchDeleted_DoesNotThrow()
    {
        var delete = () => CollectionAnswering(Deleted).DeleteAsync(cancellationToken: TestContext.Current.CancellationToken);

        await delete.Should().NotThrowAsync();
    }

    [Fact]
    public async Task DeleteAsync_OkAnswerWithAFailure_Throws()
    {
        var delete = () => CollectionAnswering(StoppedByAFailure).DeleteAsync(cancellationToken: TestContext.Current.CancellationToken);

        (await delete.Should().ThrowAsync<VectorStoreException>())
            .Which.OperationName.Should().Be("bulk_delete");
    }

    [Fact]
    public async Task DeleteAsync_OkAnswerTimedOut_Throws()
    {
        var delete = () => CollectionAnswering(TimedOut).DeleteAsync(cancellationToken: TestContext.Current.CancellationToken);

        (await delete.Should().ThrowAsync<VectorStoreException>())
            .Which.OperationName.Should().Be("bulk_delete");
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
