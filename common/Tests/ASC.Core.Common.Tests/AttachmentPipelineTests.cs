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
/// The request that puts the attachment pipeline (<c>ASC.ElasticSearch.Engine.Pipelines.AttachmentPipeline</c>), sent by the
/// OpenSearch client of the services to a connection that records it instead of a server.
/// </summary>
public class AttachmentPipelineTests
{
    [Fact]
    public void Pipeline_ListsEveryPropertyButTheLanguage()
    {
        var processor = PutPipeline().GetProperty("processors")[0].GetProperty("attachment");

        processor.GetProperty("properties").EnumerateArray().Select(p => p.GetString())
            .Should().Equal("content", "title", "author", "keywords", "date", "content_type", "content_length");
    }

    [Fact]
    public void Pipeline_KeepsTheFieldsTheIndexReads()
    {
        var processors = PutPipeline().GetProperty("processors");
        var attachment = processors[0].GetProperty("attachment");

        attachment.GetProperty("field").GetString().Should().Be("document.data");
        attachment.GetProperty("target_field").GetString().Should().Be("document.attachment");
        attachment.GetProperty("indexed_chars").GetInt64().Should().Be(-1);
        processors[1].GetProperty("remove").GetProperty("field").EnumerateArray().Select(f => f.GetString()).Should().Equal("document.data");
    }

    private static System.Text.Json.JsonElement PutPipeline()
    {
        var connection = new RecordingConnection();
        var settings = new OpenSearch.Client.ConnectionSettings(new OpenSearch.Net.SingleNodeConnectionPool(new Uri("http://opensearch.test:9200")), connection);

        ASC.ElasticSearch.Engine.Pipelines.AttachmentPipeline.AddAttachmentPipeline(new OpenSearch.Client.OpenSearchClient(settings));

        connection.Path.Should().Be("_ingest/pipeline/attachments");

        return System.Text.Json.JsonDocument.Parse(connection.Body!).RootElement;
    }

    private sealed class RecordingConnection : OpenSearch.Net.InMemoryConnection
    {
        public string? Path { get; private set; }

        public byte[]? Body { get; private set; }

        public override TResponse Request<TResponse>(OpenSearch.Net.RequestData requestData)
        {
            using var stream = new MemoryStream();
            requestData.PostData.Write(stream, requestData.ConnectionSettings);
            Body = stream.ToArray();
            Path = requestData.PathAndQuery;

            return ReturnConnectionStatus<TResponse>(requestData, "{\"acknowledged\":true}"u8.ToArray(), 200, "application/json");
        }
    }
}
