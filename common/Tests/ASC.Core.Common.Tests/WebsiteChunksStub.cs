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
/// An OpenSearch for the chunks of websites: it holds the index, answers every delete by query with "all deleted", and
/// keeps the deletes it was asked for.
/// </summary>
internal sealed class WebsiteChunksStub : IDisposable
{
    private const string Deleted =
        """{"took":1,"timed_out":false,"total":2,"deleted":2,"batches":1,"version_conflicts":0,"noops":0,"retries":{"bulk":0,"search":0},"throttled_millis":0,"requests_per_second":-1.0,"throttled_until_millis":0,"failures":[]}""";

    private readonly HttpStub _stub;

    /// <param name="indexCheck">The status of the answer to "is there an index".</param>
    public WebsiteChunksStub(HttpStatusCode indexCheck = HttpStatusCode.OK)
    {
        _stub = HttpStub.AtRoot(request =>
        {
            if (request.Method == HttpMethod.Head && request.Path == $"/{KnowledgeWebsiteVectors.IndexName}")
            {
                return new StubResponse(indexCheck);
            }

            return StubResponse.Json(HttpStatusCode.OK, IsDelete(request) ? Deleted : """{"acknowledged":true}""");
        });

        Vectors = VectorsAt(_stub.Url);
    }

    public KnowledgeWebsiteVectors Vectors { get; }

    public int Deletes => _stub.Requests.Count(IsDelete);

    public static KnowledgeWebsiteVectors NotConfigured()
    {
        return Create([]);
    }

    public static KnowledgeWebsiteVectors Unreachable()
    {
        return VectorsAt(HttpStub.Unreachable().Url);
    }

    public void Dispose()
    {
        _stub.Dispose();
    }

    private static bool IsDelete(StubRequest request)
    {
        return request.Path.EndsWith("/_delete_by_query", StringComparison.Ordinal);
    }

    private static KnowledgeWebsiteVectors VectorsAt(string address)
    {
        var url = new Uri(address);

        return Create(new Dictionary<string, string?>
        {
            ["elastic:Scheme"] = url.Scheme,
            ["elastic:Host"] = url.Host,
            ["elastic:Port"] = url.Port.ToString(CultureInfo.InvariantCulture)
        });
    }

    private static KnowledgeWebsiteVectors Create(Dictionary<string, string?> settings)
    {
        settings["ConnectionStrings:0:name"] = "default";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var client = new ElasticClient(NullLogger<ElasticClient>.Instance, new ElasticSettings(new ConfigurationExtension(configuration)));

        return new KnowledgeWebsiteVectors(new VectorStore(client));
    }
}
