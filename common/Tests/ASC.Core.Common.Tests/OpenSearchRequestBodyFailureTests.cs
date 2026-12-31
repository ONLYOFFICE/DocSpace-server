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
/// What the OpenSearch client of the services gives its caller when the body of a request fails while it is written, as
/// the content of a file does when its storage fails in the middle of a read. The client is the one
/// <c>ASC.ElasticSearch.Client</c> builds, over HTTP, with a stub in place of OpenSearch; the body is written by a
/// handler, as <c>BaseIndexer</c> writes a document with its content.
/// </summary>
public class OpenSearchRequestBodyFailureTests
{
    [Theory]
    [InlineData(typeof(IOException), typeof(OpenSearchClientException))]
    [InlineData(typeof(InvalidOperationException), typeof(OpenSearchClientException))]
    [InlineData(typeof(HttpRequestException), typeof(OpenSearchClientException))]
    [InlineData(typeof(UnauthorizedAccessException), typeof(OpenSearch.Net.UnexpectedOpenSearchClientException))]
    [InlineData(typeof(TimeoutException), typeof(OpenSearch.Net.UnexpectedOpenSearchClientException))]
    public async Task Client_BodyThatFailsWhileItIsWritten_ThrowsAFailedRequestWithoutAStatus_WithTheFailureInside(Type kind, Type reported)
    {
        using var openSearch = HttpStub.AtRoot(_ => StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}"""));
        var client = Client(openSearch);
        var failure = (Exception)Activator.CreateInstance(kind, "the content cannot be read")!;
        var body = OpenSearch.Net.PostData.StreamHandler(failure,
            (_, _) => throw new NotSupportedException("the services use the asynchronous calls"),
            async (f, target, token) =>
            {
                await target.WriteAsync("{\"title\":\""u8.ToArray(), token);

                throw f;
            });

        var send = () => client.LowLevel.IndexAsync<OpenSearch.Client.IndexResponse>("probe_document", "5", body, new OpenSearch.Net.IndexRequestParameters(), TestContext.Current.CancellationToken);

        // the two kinds the client reports are one for a catch of OpenSearchClientException: the second derives from it
        var thrown = (await send.Should().ThrowAsync<OpenSearchClientException>()).Which;
        thrown.Should().BeOfType(reported);
        (thrown.Response?.HttpStatusCode).Should().BeNull();
        InnerChain(thrown).Should().Contain(failure);
    }

    private static IEnumerable<Exception> InnerChain(Exception thrown)
    {
        for (var inner = thrown.InnerException; inner != null; inner = inner.InnerException)
        {
            yield return inner;
        }
    }

    private static OpenSearch.Client.OpenSearchClient Client(HttpStub openSearch)
    {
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

        return new ElasticClient(NullLogger<ElasticClient>.Instance, new ElasticSettings(new ConfigurationExtension(configuration))).Instance;
    }
}
