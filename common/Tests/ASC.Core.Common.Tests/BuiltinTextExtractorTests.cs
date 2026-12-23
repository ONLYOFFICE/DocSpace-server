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
/// <c>ai:vectorization:supportedFormats</c> that is not plain text, the limits of
/// <see cref="TextExtractionSettings"/>, and how a document is read: opened only with its turn, asynchronously, under
/// the caller's token and the read deadline, without taking a parsing thread, and closed afterwards, also when the
/// storage ignores the token. A sandbox that cannot be created makes every document fail as
/// <see cref="TextExtractionUnavailableException"/>, its cause logged once within the interval of the throttle.
/// </summary>
public sealed class BuiltinTextExtractorTests : IDisposable
{
    private const string Docx = "Text editors";
    private const string Xlsx = "SALES REPORT";
    private const string Pptx = "Presentation Editor";
    private const string Ppt = "Test Presentation";
    private const string Pdf = "Willingness to relocate";

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(30);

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

    [Fact]
    public async Task ExtractAsync_PdfWhoseCrossReferenceStreamEndsBeforeItsRows_ReturnsNoTextAndOneWarningWithIo()
    {
        var text = await ExtractAsync(PdfWithCrossReferenceStreamCutShort(), ".pdf");

        text.Should().BeNull();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(nameof(AnyDocErrorCode.Io));
    }

    [Fact]
    public async Task ExtractAsync_ExtensionLongerThanTheSandboxTakes_IsLeftOutAndTheDocumentIsStillParsed()
    {
        var extension = "." + new string('я', AnyDocSession.MaxExtensionBytes / 2);
        var document = Sample("sample.docx");

        var text = await ExtractAsync(document, extension);

        Encoding.UTF8.GetByteCount(extension).Should().Be(AnyDocSession.MaxExtensionBytes + 1);
        text.Should().Contain(Docx);
        _logger.Warnings.Should().BeEmpty();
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
    public async Task ExtractAsync_SandboxThatCannotBeCreated_ThrowsUnavailableForEveryDocumentAndLogsTheCauseOnce()
    {
        var extractor = Extractor(Settings(maxMemoryBytes: 1024 * 1024));
        var document = Sample("sample.docx");

        var first = () => extractor.ExtractAsync(Content(new MemoryStream(document), document.Length, ".docx"), TestContext.Current.CancellationToken);
        var second = () => extractor.ExtractAsync(Content(new MemoryStream(document), document.Length, ".docx"), TestContext.Current.CancellationToken);

        (await first.Should().ThrowAsync<TextExtractionUnavailableException>()).WithInnerException<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.MemoryLimit);
        (await second.Should().ThrowAsync<TextExtractionUnavailableException>()).WithInnerException<AnyDocException>().Which.Code.Should().Be(AnyDocErrorCode.MemoryLimit);
        _logger.Errors.Should().ContainSingle().Which.Should().Contain(nameof(ExtractionPriority.Interactive));
        _logger.Warnings.Should().BeEmpty();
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
    public async Task ExtractAsync_DocumentOneByteOverTheSizeLimit_ReturnsNoTextWithoutOpeningIt()
    {
        var document = Sample("sample.docx");
        var settings = Settings(maxInputBytes: document.Length - 1);
        var opened = 0;

        var text = await Extractor(settings).ExtractAsync(new DocumentContent(_ =>
        {
            opened++;

            return Task.FromResult<Stream>(new MemoryStream(document));
        }, document.Length, ".docx"), TestContext.Current.CancellationToken);

        text.Should().BeNull();
        opened.Should().Be(0);
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task ExtractAsync_MarkdownOfExactlyTheOutputLimit_ReturnsItsText()
    {
        var document = Sample("sample.docx");
        var markdown = await ExtractAsync(document, ".docx");
        var length = Encoding.UTF8.GetByteCount(markdown!);

        var text = await ExtractAsync(document, ".docx", Settings(maxOutputBytes: length));

        text.Should().Be(markdown);
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_MarkdownOneByteOverTheOutputLimit_ReturnsNoTextAndOneWarningWithItsLength()
    {
        var document = Sample("sample.docx");
        var length = Encoding.UTF8.GetByteCount((await ExtractAsync(document, ".docx"))!);

        var text = await ExtractAsync(document, ".docx", Settings(maxOutputBytes: length - 1));

        text.Should().BeNull();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain($"its Markdown is {length} bytes, the limit is {length - 1} bytes");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task ExtractAsync_StreamOfAnotherLengthThanDeclared_ReturnsNoText(int difference)
    {
        var document = Sample("sample.docx");

        var text = await Extractor(Settings()).ExtractAsync(Content(new MemoryStream(document), document.Length + difference, ".docx"), TestContext.Current.CancellationToken);

        text.Should().BeNull();
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task ExtractAsync_StreamThatGivesAFewBytesPerRead_ReturnsItsText()
    {
        var document = Sample("sample.docx");
        var content = new RecordingStream(document, bytesPerRead: 1000);

        var text = await Extractor(Settings()).ExtractAsync(Content(content, document.Length, ".docx"), TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);
        content.BytesRead.Should().Be(document.Length);
    }

    [Fact]
    public async Task ExtractAsync_DocumentLargerThanOneRead_AsksTheStreamFor81920BytesAtMost()
    {
        var document = Sample("sample.docx");
        document.Length.Should().BeGreaterThan(81920);
        var content = new RecordingStream(document);

        var text = await Extractor(Settings()).ExtractAsync(Content(content, document.Length, ".docx"), TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);
        content.LargestReadAsked.Should().Be(81920);
    }

    [Fact]
    public async Task ExtractAsync_ExtractedDocument_ClosesTheStreamItOpened()
    {
        var document = Sample("sample.docx");
        var content = new RecordingStream(document);

        await Extractor(Settings()).ExtractAsync(Content(content, document.Length, ".docx"), TestContext.Current.CancellationToken);

        content.Closed.Should().BeTrue();
    }

    [Theory]
    [InlineData("sample.docx", ".docx", Docx)]
    [InlineData("sample.pdf", ".pdf", Pdf)]
    public async Task ExtractAsync_DocumentOfUnknownSize_ReturnsItsText(string file, string extension, string expected)
    {
        var text = await Extractor(Settings()).ExtractAsync(Content(new MemoryStream(Sample(file)), 0, extension), TestContext.Current.CancellationToken);

        text.Should().Contain(expected);
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_DocumentOfUnknownSizeAndExactlyTheSizeLimit_ReturnsItsText()
    {
        var document = Sample("sample.docx");

        var text = await Extractor(Settings(maxInputBytes: document.Length)).ExtractAsync(Content(new MemoryStream(document), 0, ".docx"), TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);
    }

    [Fact]
    public async Task ExtractAsync_DocumentOfUnknownSizeOverTheSizeLimit_ReturnsNoTextAfterReadingOneByteOverIt()
    {
        var document = Sample("sample.docx");
        var limit = document.Length - 10;
        var content = new RecordingStream(document);

        var text = await Extractor(Settings(maxInputBytes: limit)).ExtractAsync(Content(content, 0, ".docx"), TestContext.Current.CancellationToken);

        text.Should().BeNull();
        content.BytesRead.Should().Be(limit + 1);
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task ExtractAsync_CancelledWhileParsing_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var content = new MemoryStream(_slowDocument.Value);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));

        var extract = () => Extractor(Settings()).ExtractAsync(Content(content, content.Length, ".docx"), cancellation.Token);

        await extract.Should().ThrowAsync<OperationCanceledException>();
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_CancelledWhileTheStorageSendsNothing_ThrowsOperationCanceledAndClosesTheStream()
    {
        using var cancellation = new CancellationTokenSource();
        var content = new StalledStream();

        var extraction = Extractor(Settings()).ExtractAsync(Content(content, 1024, ".docx"), cancellation.Token);
        await content.ReadStarted.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        var wait = () => extraction.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();
        content.Closed.Should().BeTrue();
    }

    [Fact]
    public async Task ExtractAsync_StorageOfABackgroundDocumentSendsNothing_AnInteractiveOneIsExtractedOnTheOnlyThread()
    {
        using var pool = new TextExtractionPool(1);
        using var cancellation = new CancellationTokenSource();
        var stalled = new StalledStream();
        var document = Sample("sample.docx");

        var background = Extractor(Settings(), pool, ExtractionPriority.Background).ExtractAsync(Content(stalled, 1024, ".docx"), cancellation.Token);
        await stalled.ReadStarted.WaitAsync(_wait, TestContext.Current.CancellationToken);

        var text = await Extractor(Settings(), pool).ExtractAsync(Content(new MemoryStream(document), document.Length, ".docx"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);

        await cancellation.CancelAsync();
        var wait = () => background.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ExtractAsync_DocumentWaitingForItsTurn_IsOpenedOnlyWhenTheOneBeforeItIsDone()
    {
        using var pool = new TextExtractionPool(1);
        var extractor = Extractor(Settings(), pool);
        var damaged = Sample("damaged.docx");
        var document = Sample("sample.docx");
        var firstContent = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
        var warningsWhenSecondOpened = new ConcurrentQueue<int>();

        var first = extractor.ExtractAsync(new DocumentContent(_ => firstContent.Task, damaged.Length, ".docx"), TestContext.Current.CancellationToken);
        var second = extractor.ExtractAsync(new DocumentContent(_ =>
        {
            warningsWhenSecondOpened.Enqueue(_logger.Warnings.Count);

            return Task.FromResult<Stream>(new MemoryStream(document));
        }, document.Length, ".docx"), TestContext.Current.CancellationToken);

        firstContent.SetResult(new MemoryStream(damaged));
        var texts = await Task.WhenAll(first, second).WaitAsync(_wait, TestContext.Current.CancellationToken);

        texts[0].Should().BeNull();
        texts[1].Should().Contain(Docx);
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(nameof(AnyDocErrorCode.Malformed));
        warningsWhenSecondOpened.Should().Equal([1], "the parse of the first document logs its warning before its turn ends, and the second is opened once, after that");
    }

    [Fact]
    public async Task ExtractAsync_StorageFailsToOpenTheDocument_ThrowsAndLeavesTheTurnToTheNext()
    {
        using var pool = new TextExtractionPool(1);
        var extractor = Extractor(Settings(), pool);
        var document = Sample("sample.docx");

        var failed = () => extractor.ExtractAsync(new DocumentContent(_ => Task.FromException<Stream>(new IOException("the storage is down")), document.Length, ".docx"), TestContext.Current.CancellationToken);
        await failed.Should().ThrowAsync<IOException>();

        var text = await extractor.ExtractAsync(Content(new MemoryStream(document), document.Length, ".docx"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);
    }

    [Fact]
    public async Task ExtractAsync_StorageIgnoringTheTokenNeverOpensTheDocument_CancelledCallerGivesTheTurnToTheNext()
    {
        using var pool = new TextExtractionPool(1);
        using var cancellation = new CancellationTokenSource();
        var extractor = Extractor(Settings(), pool);
        var document = Sample("sample.docx");
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var hung = extractor.ExtractAsync(Opening(new TaskCompletionSource<Stream>().Task, document.Length, opened), cancellation.Token);
        await opened.Task.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        var wait = () => hung.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();

        var text = await extractor.ExtractAsync(Content(new MemoryStream(document), document.Length, ".docx"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);
    }

    [Fact]
    public async Task ExtractAsync_StorageIgnoringTheTokenNeverOpensTheDocument_ThrowsTimeoutAfterTheReadTimeoutAndGivesTheTurnToTheNext()
    {
        using var pool = new TextExtractionPool(1);
        var extractor = Extractor(Settings(readTimeout: TimeSpan.FromMilliseconds(200)), pool);
        var document = Sample("sample.docx");

        var hung = () => extractor.ExtractAsync(new DocumentContent(_ => new TaskCompletionSource<Stream>().Task, document.Length, ".docx"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        (await hung.Should().ThrowAsync<TimeoutException>()).WithMessage("The storage did not send the document within*");

        var text = await extractor.ExtractAsync(Content(new MemoryStream(document), document.Length, ".docx"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        text.Should().Contain(Docx);
    }

    [Fact]
    public async Task ExtractAsync_StorageSendsAByteAtATime_ThrowsTimeoutAfterTheReadTimeoutAndClosesTheStream()
    {
        var document = Sample("sample.docx");
        var content = new TrickleStream(document, TimeSpan.FromMilliseconds(20));

        var extract = () => Extractor(Settings(readTimeout: TimeSpan.FromMilliseconds(500))).ExtractAsync(Content(content, document.Length, ".docx"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        (await extract.Should().ThrowAsync<TimeoutException>()).WithMessage("The storage did not send the document within*");
        content.BytesRead.Should().BeInRange(1, document.Length - 1);
        content.Closed.Should().BeTrue();
    }

    [Fact]
    public async Task ExtractAsync_StorageOpensTheDocumentAfterTheExtractionEnded_ClosesTheStream()
    {
        using var cancellation = new CancellationTokenSource();
        var document = Sample("sample.docx");
        var opening = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var content = new RecordingStream(document);

        var extraction = Extractor(Settings()).ExtractAsync(Opening(opening.Task, document.Length, opened), cancellation.Token);
        await opened.Task.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        var wait = () => extraction.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await wait.Should().ThrowAsync<OperationCanceledException>();

        opening.SetResult(content);

        (await PollAsync(() => content.Closed)).Should().BeTrue();
    }

    private Task<string?> ExtractAsync(byte[] document, string extension, TextExtractionSettings? settings = null)
    {
        return Extractor(settings ?? Settings()).ExtractAsync(Content(new MemoryStream(document), document.Length, extension), TestContext.Current.CancellationToken);
    }

    private BuiltinTextExtractor Extractor(TextExtractionSettings settings, TextExtractionPool? pool = null, ExtractionPriority priority = ExtractionPriority.Interactive)
    {
        return new BuiltinTextExtractor(pool ?? _pool, settings, _logger, priority);
    }

    private static DocumentContent Content(Stream stream, long length, string extension)
    {
        return new DocumentContent(_ => Task.FromResult(stream), length, extension);
    }

    private static TextExtractionSettings Settings(TimeSpan? timeout = null, long? maxInputBytes = null, long? maxMemoryBytes = null, TimeSpan? readTimeout = null, long? maxOutputBytes = null)
    {
        var defaults = new TextExtractionSettings(TextExtractionSettingsTests.Configuration(null, null), new RecordingLogger<TextExtractionSettings>());

        return new TextExtractionSettings(TextExtractionSettingsTests.Configuration(null, null), new RecordingLogger<TextExtractionSettings>())
        {
            Timeout = timeout ?? defaults.Timeout,
            MaxInputBytes = maxInputBytes ?? defaults.MaxInputBytes,
            MaxMemoryBytes = maxMemoryBytes ?? defaults.MaxMemoryBytes,
            ReadTimeout = readTimeout ?? defaults.ReadTimeout,
            MaxOutputBytes = maxOutputBytes ?? defaults.MaxOutputBytes
        };
    }

    private static DocumentContent Opening(Task<Stream> stream, long length, TaskCompletionSource opened)
    {
        return new DocumentContent(_ =>
        {
            opened.TrySetResult();

            return stream;
        }, length, ".docx");
    }

    private static async Task<bool> PollAsync(Func<bool> until)
    {
        var deadline = DateTime.UtcNow + _wait;

        while (!until() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return until();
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

    private static byte[] PdfWithCrossReferenceStreamCutShort()
    {
        var pdf = new MemoryStream();
        var offsets = new List<int>();

        Write("%PDF-1.5\n");
        foreach (var body in new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            "<< /Length 46 >>\nstream\nBT /F1 12 Tf 72 720 Td (Hello predictor) Tj ET\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        })
        {
            offsets.Add((int)pdf.Length);
            Write($"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }

        var crossReference = (int)pdf.Length;
        offsets.Insert(0, 0);
        offsets.Add(crossReference);

        var rows = new MemoryStream();
        var previous = new byte[5];
        for (var i = 0; i < offsets.Count; i++)
        {
            byte[] row = [i == 0 ? (byte)0 : (byte)1, (byte)(offsets[i] >> 16), (byte)(offsets[i] >> 8), (byte)offsets[i], i == 0 ? (byte)0xFF : (byte)0];
            rows.WriteByte(2);
            for (var column = 0; column < row.Length; column++)
            {
                rows.WriteByte((byte)(row[column] - previous[column]));
            }

            previous = row;
        }

        var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(rows.GetBuffer(), 0, (int)rows.Length - 3);
        }

        Write($"{offsets.Count - 1} 0 obj\n<< /Type /XRef /Size {offsets.Count} /W [1 3 1] /Root 1 0 R /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 5 >> /Length {compressed.Length} >>\nstream\n");
        compressed.WriteTo(pdf);
        Write($"\nendstream\nendobj\nstartxref\n{crossReference}\n%%EOF\n");

        return pdf.ToArray();

        void Write(string text)
        {
            pdf.Write(Encoding.Latin1.GetBytes(text));
        }
    }

    private static void WriteEntry(ZipArchive archive, string name, string text)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(text);
    }

    private sealed class TrickleStream(byte[] data, TimeSpan interval) : Stream
    {
        public long BytesRead { get; private set; }

        public bool Closed { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(interval, cancellationToken);

            if (BytesRead == data.Length || buffer.Length == 0)
            {
                return 0;
            }

            buffer.Span[0] = data[BytesRead++];

            return 1;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("The document is read asynchronously");
        }

        public override void Flush()
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            Closed = true;

            base.Dispose(disposing);
        }
    }

    private sealed class RecordingStream(byte[] data, int bytesPerRead = int.MaxValue) : MemoryStream(data)
    {
        public long BytesRead { get; private set; }

        public int LargestReadAsked { get; private set; }

        public bool Closed { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            LargestReadAsked = Math.Max(LargestReadAsked, count);

            var read = base.Read(buffer, offset, Math.Min(count, bytesPerRead));
            BytesRead += read;

            return read;
        }

        protected override void Dispose(bool disposing)
        {
            Closed = true;

            base.Dispose(disposing);
        }
    }
}
