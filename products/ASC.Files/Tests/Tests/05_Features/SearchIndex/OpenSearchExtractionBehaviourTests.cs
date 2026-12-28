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

namespace ASC.Files.Tests.Tests._05_Features.SearchIndex;

/// <summary>
/// How the OpenSearch of the stack behaves where the index of file contents takes the text extracted for one document
/// over to another (<c>BaseIndexer.IndexAsync</c>, <c>ExtractedContentMemo</c>): a read of a document names the write
/// that stored it, a later write of the document changes that name, an extraction sent in place of a content is
/// stored and found as the one the pipeline produced, and an index created in place of a deleted one numbers its
/// writes from the start. The requests go to OpenSearch itself, on an index of the test's own with the attachment
/// pipeline the services register: the behaviour is the engine's, and no API call shows it.
/// </summary>
[Trait("Category", "Search")]
[Trait("Feature", "Files")]
public class OpenSearchExtractionBehaviourTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const string Pipeline = "attachments";
    private const string ExtractionFields = "document.attachment,document.attachmentError";
    private const string Text = "Annual report of the autotest portal";

    [Fact]
    public async Task ReadOfADocument_NamesTheWriteThatStoredIt_AndGivesWhatThePipelineExtracted()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var engine = Fixture.CreateSearchEngineClient();
        var index = await StartAsync(engine);

        try
        {
            // Act
            var written = await WriteContentAsync(engine, index, "1", Text);
            var read = await GetJsonAsync(engine, $"{index}/_doc/1?_source_includes={Uri.EscapeDataString(ExtractionFields)}");
            var whole = await GetJsonAsync(engine, $"{index}/_doc/1");

            // Assert
            read["found"]!.GetValue<bool>().Should().BeTrue();
            read["_seq_no"]!.GetValue<long>().Should().Be(written.SequenceNumber);
            read["_primary_term"]!.GetValue<long>().Should().Be(written.PrimaryTerm);
            written.PrimaryTerm.Should().BePositive();

            var attachment = read["_source"]!["document"]!["attachment"]!;
            var content = attachment["content"]!.GetValue<string>();
            content.Should().Be(Text);
            // the length is that of the text as parsed; the text the document keeps can be shorter
            attachment["content_length"]!.GetValue<long>().Should().BeGreaterThanOrEqualTo(content.Length);
            read["_source"]!["document"]!.AsObject().ContainsKey("attachmentError").Should().BeFalse();
            whole["_source"]!["document"]!.AsObject().ContainsKey("data").Should().BeFalse("the pipeline removes the content it has parsed");
        }
        finally
        {
            await engine.DeleteAsync(index, ct);
        }
    }

    [Fact]
    public async Task DocumentWrittenAgain_IsReadWithALaterSequenceNumber_AndTheSameExtraction()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var engine = Fixture.CreateSearchEngineClient();
        var index = await StartAsync(engine);

        try
        {
            var written = await WriteContentAsync(engine, index, "1", Text);

            // Act: an update that leaves the extraction alone, as a rename of the file is
            using var update = await engine.PostAsync($"{index}/_update/1?refresh=true", Json("""{"doc":{"title":"Renamed.docx"}}"""), ct);
            update.StatusCode.Should().Be(HttpStatusCode.OK);
            var read = await GetJsonAsync(engine, $"{index}/_doc/1?_source_includes={Uri.EscapeDataString(ExtractionFields)}");

            // Assert
            read["_seq_no"]!.GetValue<long>().Should().BeGreaterThan(written.SequenceNumber);
            read["_source"]!["document"]!["attachment"]!["content"]!.GetValue<string>().Should().Be(Text);
        }
        finally
        {
            await engine.DeleteAsync(index, ct);
        }
    }

    [Fact]
    public async Task ExtractionSentInPlaceOfAContent_IsStoredAndFoundAsTheOneThePipelineProduced()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var engine = Fixture.CreateSearchEngineClient();
        var index = await StartAsync(engine);

        try
        {
            await WriteContentAsync(engine, index, "1", Text);
            var parsed = await GetJsonAsync(engine, $"{index}/_doc/1?_source_includes={Uri.EscapeDataString(ExtractionFields)}");
            var attachment = parsed["_source"]!["document"]!["attachment"]!;

            // Act: no pipeline, the extraction where the pipeline puts it
            using var sent = await engine.PutAsync($"{index}/_doc/2?refresh=true", Json("{\"document\":{\"attachment\":" + attachment.ToJsonString() + "}}"), ct);
            sent.StatusCode.Should().Be(HttpStatusCode.Created);

            var carried = await GetJsonAsync(engine, $"{index}/_doc/2?_source_includes={Uri.EscapeDataString(ExtractionFields)}");
            using var found = await engine.PostAsync($"{index}/_search", Json("""{"query":{"match":{"document.attachment.content":"annual"}}}"""), ct);
            var hits = JsonNode.Parse(await found.Content.ReadAsStringAsync(ct))!["hits"]!["hits"]!.AsArray();

            // Assert
            JsonNode.DeepEquals(carried["_source"]!["document"]!["attachment"], attachment).Should().BeTrue();
            hits.Select(h => h!["_id"]!.GetValue<string>()).Should().BeEquivalentTo("1", "2");
        }
        finally
        {
            await engine.DeleteAsync(index, ct);
        }
    }

    [Fact]
    public async Task IndexCreatedInPlaceOfADeletedOne_NumbersItsWritesFromTheStart()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var engine = Fixture.CreateSearchEngineClient();
        var index = await StartAsync(engine);

        try
        {
            var before = await WriteContentAsync(engine, index, "1", Text);

            // Act
            using var deleted = await engine.DeleteAsync(index, ct);
            deleted.StatusCode.Should().Be(HttpStatusCode.OK);
            var after = await WriteContentAsync(engine, index, "1", "Another text in the document with that id");

            // Assert: the write of another content has the name of the write before the index was deleted
            after.Should().Be(before);
        }
        finally
        {
            await engine.DeleteAsync(index, ct);
        }
    }

    /// <summary>
    /// Waits for the attachment pipeline the services register when they first reach the index, and gives the name of
    /// an index of this test's own.
    /// </summary>
    private async Task<string> StartAsync(HttpClient engine)
    {
        var ct = TestContext.Current.CancellationToken;

        await _filesClient.Authenticate(Owner);
        await CreateFileInMy("Autotest extraction behaviour.docx", Owner);

        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            using var pipeline = await engine.GetAsync($"_ingest/pipeline/{Pipeline}", ct);

            if (pipeline.StatusCode == HttpStatusCode.OK)
            {
                break;
            }

            if (DateTime.UtcNow >= deadline)
            {
                pipeline.StatusCode.Should().Be(HttpStatusCode.OK, "the services register the attachment pipeline");
            }

            await Task.Delay(500, ct);
        }

        return $"autotest-extraction-{Guid.NewGuid():N}";
    }

    private static async Task<Write> WriteContentAsync(HttpClient engine, string index, string id, string text)
    {
        var ct = TestContext.Current.CancellationToken;
        var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

        using var response = await engine.PutAsync($"{index}/_doc/{id}?pipeline={Pipeline}&refresh=true", Json("{\"document\":{\"data\":\"" + data + "\"}}"), ct);
        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;

        response.StatusCode.Should().Be(HttpStatusCode.Created, answer.ToJsonString());

        return new Write(answer["_seq_no"]!.GetValue<long>(), answer["_primary_term"]!.GetValue<long>());
    }

    private static async Task<JsonNode> GetJsonAsync(HttpClient engine, string path)
    {
        var ct = TestContext.Current.CancellationToken;

        using var response = await engine.GetAsync(path, ct);
        var answer = await response.Content.ReadAsStringAsync(ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, answer);

        return JsonNode.Parse(answer)!;
    }

    private static StringContent Json(string body)
    {
        return new StringContent(body, Encoding.UTF8, "application/json");
    }

    private sealed record Write(long SequenceNumber, long PrimaryTerm);
}
