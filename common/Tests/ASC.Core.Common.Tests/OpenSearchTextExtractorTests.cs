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
/// What the text extractor makes of the answers of the "attachments" ingest pipeline. The bodies are the answers a
/// local OpenSearch 3.5 gave to <c>_simulate</c> for a truncated DOCX, an empty DOCX and a DOCX with one line of text.
/// </summary>
[Trait("Bug", "85603")]
public class OpenSearchTextExtractorTests
{
    private const string DamagedDocx =
        """{"docs":[{"doc":{"_index":"extract","_id":"_id","_source":{"document":{"attachmentError":"Invalid OOXML Package received - expected 1 core document, found 0"}},"_ingest":{"timestamp":"2026-12-03T12:05:26.456758182Z"}}}]}""";

    private const string EmptyDocx =
        """{"docs":[{"doc":{"_index":"extract","_id":"_id","_source":{"document":{"attachment":{"language":"","content_type":"application/vnd.openxmlformats-officedocument.wordprocessingml.document","content":"","content_length":1}}},"_ingest":{"timestamp":"2026-12-03T12:05:26.525174451Z"}}}]}""";

    private const string DocxWithText =
        """{"docs":[{"doc":{"_index":"extract","_id":"_id","_source":{"document":{"attachment":{"language":"en","content_type":"application/vnd.openxmlformats-officedocument.wordprocessingml.document","content":"Hello knowledge base","content_length":21}}},"_ingest":{"timestamp":"2026-12-03T12:08:23.209418029Z"}}}]}""";

    [Fact]
    public async Task ExtractAsync_FileThePipelineCannotParse_LogsThePipelinesReasonAndReturnsNoText()
    {
        var (text, warnings) = await ExtractAsync(DamagedDocx);

        text.Should().BeNull();
        warnings.Should().ContainSingle().Which.Should().Contain("Invalid OOXML Package received - expected 1 core document, found 0");
    }

    [Theory]
    [InlineData(EmptyDocx, "")]
    [InlineData(DocxWithText, "Hello knowledge base")]
    public async Task ExtractAsync_FileThePipelineParsed_ReturnsItsTextWithoutAWarning(string answer, string expected)
    {
        var (text, warnings) = await ExtractAsync(answer);

        text.Should().Be(expected);
        warnings.Should().BeEmpty();
    }

    private static async Task<(string? Text, List<string> Warnings)> ExtractAsync(string simulateAnswer)
    {
        using var openSearch = HttpStub.AtRoot(request => request.Path.EndsWith("/_simulate", StringComparison.Ordinal)
            ? StubResponse.Json(HttpStatusCode.OK, simulateAnswer)
            : StubResponse.Json(HttpStatusCode.OK, """{"acknowledged":true}"""));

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

        var logger = new RecordingLogger<OpenSearchTextExtractor>();
        var extractor = new OpenSearchTextExtractor(new ElasticClient(NullLogger<ElasticClient>.Instance, settings), logger);

        await using var content = new MemoryStream([1, 2, 3]);
        var text = await extractor.ExtractAsync(content, content.Length);

        return (text, logger.Warnings);
    }
}
