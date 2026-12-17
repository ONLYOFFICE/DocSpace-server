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
/// <see cref="BuiltinTextExtractor"/> over the real anydoc package and its corpus (<c>thirdparty/anydoc/testdata</c>):
/// the contract of <see cref="ITextExtractor"/> that <c>OpenSearchTextExtractorTests</c> pins for the OpenSearch
/// extractor (no text and one warning for a document it cannot parse, an empty text for a blank one), every format of
/// <c>ai:vectorization:supportedFormats</c> that is not plain text, and the limits of
/// <see cref="TextExtractionSettings"/>.
/// </summary>
public sealed class BuiltinTextExtractorTests : IDisposable
{
    private const string Docx = "Text editors";
    private const string Xlsx = "SALES REPORT";
    private const string Pptx = "Presentation Editor";
    private const string Ppt = "Test Presentation";
    private const string Pdf = "Willingness to relocate";

    private static readonly Lazy<byte[]> _slowDocument = new(() => LargeDocx(32 * 1024 * 1024));

    private readonly TextExtractionPool _pool = new(2);
    private readonly RecordingLogger<BuiltinTextExtractor> _logger = new();

    public void Dispose()
    {
        _pool.Dispose();
    }

    public static TheoryData<string, string, string> Samples => new()
    {
        { "sample.docx", ".docx", Docx },
        { "sample.docm", ".docm", Docx },
        { "sample.dotx", ".dotx", Docx },
        { "sample.dotm", ".dotm", Docx },
        { "sample.xlsx", ".xlsx", Xlsx },
        { "sample.xlsm", ".xlsm", Xlsx },
        { "sample.xltx", ".xltx", Xlsx },
        { "sample.xltm", ".xltm", Xlsx },
        { "sample.xlam", ".xlam", Xlsx },
        { "sample.ppt", ".ppt", Ppt },
        { "sample.ppt", ".pps", Ppt },
        { "sample.ppt", ".pot", Ppt },
        { "sample.pptx", ".pptx", Pptx },
        { "sample.pptm", ".pptm", Pptx },
        { "sample.ppsx", ".ppsx", Pptx },
        { "sample.ppsm", ".ppsm", Pptx },
        { "sample.pdf", ".pdf", Pdf }
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task ExtractAsync_SupportedFormat_ReturnsItsTextWithoutAWarning(string file, string extension, string expected)
    {
        var text = await ExtractAsync(Sample(file), extension);

        text.Should().Contain(expected);
        _logger.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("damaged.docx", ".docx", nameof(AnyDocErrorCode.Malformed))]
    [InlineData("damaged.pdf", ".pdf", nameof(AnyDocErrorCode.Malformed))]
    [InlineData("encrypted.docx", ".docx", nameof(AnyDocErrorCode.Encrypted))]
    [InlineData("bomb.docx", ".docx", nameof(AnyDocErrorCode.MemoryLimit))]
    public async Task ExtractAsync_DocumentItCannotParse_ReturnsNoTextAndOneWarningWithTheCode(string file, string extension, string code)
    {
        var text = await ExtractAsync(Sample(file), extension);

        text.Should().BeNull();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(code);
    }

    [Theory]
    [InlineData("blank.docx", ".docx")]
    [InlineData("blank.pdf", ".pdf")]
    public async Task ExtractAsync_BlankDocument_ReturnsAnEmptyText(string file, string extension)
    {
        var text = await ExtractAsync(Sample(file), extension);

        text.Should().BeEmpty();
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_ParsingLongerThanTheTimeout_ReturnsNoTextAndOneWarning()
    {
        var settings = Settings(timeout: TimeSpan.FromMilliseconds(100));

        var text = await ExtractAsync(_slowDocument.Value, ".docx", settings);

        text.Should().BeNull();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(nameof(AnyDocErrorCode.Timeout));
    }

    [Fact]
    public async Task ExtractAsync_DocumentOfExactlyTheSizeLimit_ReturnsItsText()
    {
        var document = Sample("sample.docx");
        var settings = Settings(maxInputBytes: document.Length);

        var text = await ExtractAsync(document, ".docx", settings);

        text.Should().Contain(Docx);
    }

    [Fact]
    public async Task ExtractAsync_DocumentOneByteOverTheSizeLimit_ReturnsNoTextWithoutReadingIt()
    {
        var document = Sample("sample.docx");
        var settings = Settings(maxInputBytes: document.Length - 1);
        await using var content = new MemoryStream(document);

        var text = await Extractor(settings).ExtractAsync(new DocumentContent(content, content.Length, ".docx"), TestContext.Current.CancellationToken);

        text.Should().BeNull();
        content.Position.Should().Be(0);
        _logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task ExtractAsync_StreamOfAnotherLengthThanDeclared_ReturnsNoText(int difference)
    {
        var document = Sample("sample.docx");
        await using var content = new MemoryStream(document);

        var text = await Extractor(Settings()).ExtractAsync(new DocumentContent(content, document.Length + difference, ".docx"), TestContext.Current.CancellationToken);

        text.Should().BeNull();
        _logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData("sample.docx", ".docx", Docx)]
    [InlineData("sample.pdf", ".pdf", Pdf)]
    public async Task ExtractAsync_DocumentOfUnknownSize_ReturnsItsText(string file, string extension, string expected)
    {
        await using var content = new MemoryStream(Sample(file));

        var text = await Extractor(Settings()).ExtractAsync(new DocumentContent(content, 0, extension), TestContext.Current.CancellationToken);

        text.Should().Contain(expected);
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_DocumentOfUnknownSizeAndExactlyTheSizeLimit_ReturnsItsText()
    {
        var document = Sample("sample.docx");
        await using var content = new MemoryStream(document);

        var text = await Extractor(Settings(maxInputBytes: document.Length)).ExtractAsync(new DocumentContent(content, 0, ".docx"), TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);
    }

    [Fact]
    public async Task ExtractAsync_DocumentOfUnknownSizeOverTheSizeLimit_ReturnsNoTextAfterReadingOneByteOverIt()
    {
        var document = Sample("sample.docx");
        var limit = document.Length - 10;
        await using var content = new MemoryStream(document);

        var text = await Extractor(Settings(maxInputBytes: limit)).ExtractAsync(new DocumentContent(content, 0, ".docx"), TestContext.Current.CancellationToken);

        text.Should().BeNull();
        content.Position.Should().Be(limit + 1);
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task ExtractAsync_CancelledWhileParsing_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        await using var content = new MemoryStream(_slowDocument.Value);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));

        var extract = () => Extractor(Settings()).ExtractAsync(new DocumentContent(content, content.Length, ".docx"), cancellation.Token);

        await extract.Should().ThrowAsync<OperationCanceledException>();
        _logger.Warnings.Should().BeEmpty();
    }

    private async Task<string?> ExtractAsync(byte[] document, string extension, TextExtractionSettings? settings = null)
    {
        await using var content = new MemoryStream(document);

        return await Extractor(settings ?? Settings()).ExtractAsync(new DocumentContent(content, content.Length, extension), TestContext.Current.CancellationToken);
    }

    private BuiltinTextExtractor Extractor(TextExtractionSettings settings)
    {
        return new BuiltinTextExtractor(_pool, settings, _logger, ExtractionPriority.Interactive);
    }

    private static TextExtractionSettings Settings(TimeSpan? timeout = null, long? maxInputBytes = null)
    {
        var defaults = new TextExtractionSettings(TextExtractionSettingsTests.Configuration(null, null), new RecordingLogger<TextExtractionSettings>());

        return new TextExtractionSettings(TextExtractionSettingsTests.Configuration(null, null), new RecordingLogger<TextExtractionSettings>())
        {
            Timeout = timeout ?? defaults.Timeout,
            MaxInputBytes = maxInputBytes ?? defaults.MaxInputBytes
        };
    }

    private static byte[] Sample(string name)
    {
        return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "anydoc-testdata", name));
    }

    private static byte[] LargeDocx(int minimumBytes)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>""");
            WriteEntry(archive, "_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");

            using var document = new StreamWriter(archive.CreateEntry("word/document.xml", CompressionLevel.NoCompression).Open(), new UTF8Encoding(false));
            document.Write("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>""");

            var written = 0;
            for (var paragraph = 0; written < minimumBytes; paragraph++)
            {
                var xml = $"<w:p><w:r><w:t>Paragraph {paragraph} of a generated document that is large enough to take a while.</w:t></w:r></w:p>";
                document.Write(xml);
                written += xml.Length;
            }

            document.Write("</w:body></w:document>");
        }

        return stream.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string text)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(text);
    }
}
