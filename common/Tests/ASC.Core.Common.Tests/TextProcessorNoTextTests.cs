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
/// A damaged knowledge file used to be marked as indexed: the text processor returned no chunks, and the
/// vectorization task set the Completed status after its loop whatever the loop had stored. The processor now throws
/// for a document the extractor could not parse, so the task's failure path marks the file Failed. A file the
/// extractor parsed and found no text in, such as a blank document, yields no chunk and is not an error.
/// </summary>
[Trait("Bug", "85603")]
public class TextProcessorNoTextTests
{
    [Theory]
    [InlineData(".docx")]
    [InlineData(".pdf")]
    public async Task ProcessAsync_DocumentTheExtractorCannotParse_Throws(string extension)
    {
        var processor = CreateProcessor(null);

        var act = () => ReadAllAsync(processor, "binary content", extension);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    [Theory]
    [InlineData(".docx", "")]
    [InlineData(".pdf", "")]
    [InlineData(".docx", " \n\t\n ")]
    public async Task ProcessAsync_BlankDocument_ReturnsNoChunk(string extension, string extracted)
    {
        var processor = CreateProcessor(extracted);

        var chunks = await ReadAllAsync(processor, "binary content", extension);

        chunks.Should().BeEmpty();
    }

    [Theory]
    [InlineData(".csv", ",,\r\n\r\n ,\r\n")]
    [InlineData(".json", "{}")]
    [InlineData(".json", "[]")]
    [InlineData(".json", "  \n ")]
    [InlineData(".md", "\n\n  \n")]
    [InlineData(".txt", "")]
    public async Task ProcessAsync_PlainTextFileWithoutText_ReturnsNoChunk(string extension, string content)
    {
        // The extractor would answer "could not parse": a plain text file never reaches it.
        var processor = CreateProcessor(null);

        var chunks = await ReadAllAsync(processor, content, extension);

        chunks.Should().BeEmpty();
    }

    [Theory]
    [InlineData(".docx", "Hello knowledge base")]
    [InlineData(".pdf", "\n Hello knowledge base \n")]
    public async Task ProcessAsync_DocumentWithText_ReturnsItsChunks(string extension, string extracted)
    {
        var processor = CreateProcessor(extracted);

        var chunks = await ReadAllAsync(processor, "binary content", extension);

        chunks.Should().ContainSingle().Which.Should().Contain("Hello knowledge base");
    }

    [Theory]
    [InlineData(".csv", "first,second\r\n")]
    [InlineData(".json", "{\"name\":\"value\"}")]
    [InlineData(".md", "# Title\nbody")]
    [InlineData(".txt", "plain text")]
    public async Task ProcessAsync_PlainTextFileWithText_ReturnsItsChunks(string extension, string content)
    {
        var processor = CreateProcessor(null);

        var chunks = await ReadAllAsync(processor, content, extension);

        chunks.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(".txt")]
    [InlineData(".md")]
    public async Task ProcessAsync_BinaryBytesUnderATextName_Throws(string extension)
    {
        // The extractor would answer with text: the plain-text path refuses the file before it.
        var processor = CreateProcessor("Hello knowledge base");

        var act = () => ReadAllAsync(processor, "PK\u0003\u0004 binary content", extension);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    [Theory]
    [InlineData(".csv")]
    [InlineData(".json")]
    public async Task ProcessAsync_BinaryBytesUnderACsvOrJsonName_DoNotReachTheBinaryCheck(string extension)
    {
        var processor = CreateProcessor(null);

        var chunks = await ReadAllAsync(processor, "PK\u0003\u0004 binary content", extension);

        chunks.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(".txt")]
    [InlineData(".md")]
    public async Task ProcessAsync_TextFileOverTheSizeLimit_Throws(string extension)
    {
        var processor = CreateProcessor("Hello knowledge base", maxInputBytes: 8);

        var act = () => ReadAllAsync(processor, "plain text", extension);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    private static TextProcessor CreateProcessor(string? extracted, long maxInputBytes = 1024 * 1024)
    {
        var services = new ServiceCollection()
            .AddKeyedSingleton(ExtractionPriority.Background, new DocumentTextExtractor(new FixedTextExtractor(extracted), maxInputBytes, TimeSpan.FromMinutes(5), 3, NullLogger<DocumentTextExtractor>.Instance))
            .AddSingleton<GenericDocumentProcessingStrategy>()
            .AddSingleton<CsvDocumentProcessingStrategy>()
            .AddSingleton<JsonDocumentProcessingStrategy>()
            .AddSingleton<MarkdownDocumentProcessingStrategy>()
            .AddSingleton<TextProcessor>()
            .BuildServiceProvider();

        return services.GetRequiredService<TextProcessor>();
    }

    private static async Task<List<string>> ReadAllAsync(TextProcessor processor, string content, string extension)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var settings = new ChunkerSettings
        {
            MaxTokensPerChunk = 32,
            ChunkOverlap = 0.1f,
            TokenCounter = text => text.Split([' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Length
        };

        var chunks = new List<string>();
        await foreach (var chunk in processor.ProcessAsync(new DocumentContent(_ => Task.FromResult<Stream>(stream), stream.Length, extension), settings, TestContext.Current.CancellationToken))
        {
            chunks.Add(chunk);
        }

        return chunks;
    }

    private sealed class FixedTextExtractor(string? text) : ITextExtractor
    {
        public Task<string?> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
        {
            return Task.FromResult(text);
        }
    }
}
