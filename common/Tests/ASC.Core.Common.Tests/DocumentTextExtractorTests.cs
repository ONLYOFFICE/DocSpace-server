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
/// The plain-text path of <see cref="DocumentTextExtractor"/>: <c>.txt</c>, <c>.csv</c>, <c>.md</c> and <c>.json</c>
/// are read as UTF-8 and never reach the extractor, and a file whose first 8192 characters hold a C0 control character
/// that real text files do not carry is refused as binary. A plain-text file larger than the size limit is refused,
/// whatever size the storage reports for it, and a storage that does not send it within the read deadline, its opening
/// included, ends the call with a <see cref="TimeoutException"/>. No more plain-text files than the limit are read at once.
/// </summary>
public class DocumentTextExtractorTests
{
    private const string ExtractedByBackend = "extracted by the backend";

    private const int SizeLimit = 16384;

    private const int PlainTextReads = 2;

    private static readonly TimeSpan _readTimeout = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData(".txt")]
    [InlineData(".csv")]
    [InlineData(".md")]
    [InlineData(".json")]
    public async Task ExtractAsync_PlainTextFile_IsReadAsUtf8WithoutTheExtractor(string extension)
    {
        const string text = "{\"name\":\"значение\"}";

        var extracted = await ExtractAsync(Encoding.UTF8.GetBytes(text), extension);

        extracted.Should().Be(text);
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".pdf")]
    public async Task ExtractAsync_DocumentOfAnotherFormat_GoesToTheExtractor(string extension)
    {
        var extracted = await ExtractAsync("PK\u0003\u0004"u8.ToArray(), extension);

        extracted.Should().Be(ExtractedByBackend);
    }

    [Fact]
    public async Task ExtractAsync_ZipSignatureUnderATextName_ReturnsNoText()
    {
        var extracted = await ExtractAsync([0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00], ".txt");

        extracted.Should().BeNull();
    }

    [Theory]
    [InlineData(8191, true)]
    [InlineData(8192, false)]
    public async Task ExtractAsync_ControlCharacterAtTheEdgeOfTheCheckedPrefix_IsRefusedOnlyInsideIt(int index, bool refused)
    {
        var characters = new string('a', 9000).ToCharArray();
        characters[index] = '\u0001';
        var text = new string(characters);

        var extracted = await ExtractAsync(Encoding.UTF8.GetBytes(text), ".txt");

        if (refused)
        {
            extracted.Should().BeNull();
        }
        else
        {
            extracted.Should().Be(text);
        }
    }

    [Theory]
    [InlineData('\u0000')]
    [InlineData('\u0008')]
    [InlineData('\u000E')]
    [InlineData('\u0019')]
    [InlineData('\u001C')]
    [InlineData('\u001F')]
    public async Task ExtractAsync_RefusedControlCharacter_ReturnsNoText(char control)
    {
        var extracted = await ExtractAsync(Encoding.UTF8.GetBytes($"text{control}text"), ".md");

        extracted.Should().BeNull();
    }

    [Fact]
    public async Task ExtractAsync_AllowedControlCharacters_ReturnTheText()
    {
        const string text = "tab\tLF\nVT\u000BFF\u000CCR\rCtrl-Z\u001AESC\u001B[31m";

        var extracted = await ExtractAsync(Encoding.UTF8.GetBytes(text), ".txt");

        extracted.Should().Be(text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExtractAsync_Utf16WithByteOrderMark_IsDecoded(bool bigEndian)
    {
        const string text = "UTF-16 текст";
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark: true);

        var extracted = await ExtractAsync([.. encoding.GetPreamble(), .. encoding.GetBytes(text)], ".txt");

        extracted.Should().Be(text);
    }

    [Fact]
    public async Task ExtractAsync_Utf8WithByteOrderMark_IsDecodedWithoutTheMark()
    {
        const string text = "UTF-8 текст";

        var extracted = await ExtractAsync([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)], ".txt");

        extracted.Should().Be(text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExtractAsync_Utf32WithByteOrderMark_IsDecoded(bool bigEndian)
    {
        const string text = "UTF-32 текст";
        var encoding = new UTF32Encoding(bigEndian, byteOrderMark: true);

        var extracted = await ExtractAsync([.. encoding.GetPreamble(), .. encoding.GetBytes(text)], ".txt");

        extracted.Should().Be(text);
    }

    [Fact]
    public async Task ExtractAsync_Windows1251Bytes_ComeBackWithReplacementCharacters()
    {
        byte[] privet = [0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2];

        var extracted = await ExtractAsync([.. "a;"u8, .. privet], ".csv");

        extracted.Should().Be("a;" + new string('\uFFFD', privet.Length));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF }, "\uFFFD")]
    [InlineData(new byte[] { 0x80, 0x80 }, "\uFFFD\uFFFD")]
    [InlineData(new byte[] { 0xC0, 0xAF }, "\uFFFD\uFFFD")]
    [InlineData(new byte[] { 0xD0 }, "\uFFFD")]
    [InlineData(new byte[] { 0xE2, 0x82 }, "\uFFFD")]
    [InlineData(new byte[] { 0xF0, 0x9F, 0x98 }, "\uFFFD")]
    [InlineData(new byte[] { 0xED, 0xA0, 0x80 }, "\uFFFD\uFFFD\uFFFD")]
    public async Task ExtractAsync_InvalidUtf8_IsReplacedAsAStreamReaderReplacesIt(byte[] invalid, string replacement)
    {
        foreach (var prefixLength in new[] { 0, 1023, 8191, 9000 })
        {
            var prefix = new string('a', prefixLength);

            foreach (var suffix in new[] { "", "z" })
            {
                byte[] content = [.. Encoding.UTF8.GetBytes(prefix), .. invalid, .. Encoding.UTF8.GetBytes(suffix)];
                using var reader = new StreamReader(new MemoryStream(content), Encoding.UTF8);

                var extracted = await ExtractAsync(content, ".txt");

                extracted.Should().Be(prefix + replacement + suffix);
                extracted.Should().Be(await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
            }
        }
    }

    [Theory]
    [InlineData(".txt", SizeLimit)]
    [InlineData(".json", 0)]
    public async Task ExtractAsync_PlainTextFileOfExactlyTheSizeLimit_ReturnsItsText(string extension, long reportedLength)
    {
        var text = new string('a', SizeLimit);
        var logger = new RecordingLogger<DocumentTextExtractor>();

        var extracted = await ExtractAsync(Encoding.UTF8.GetBytes(text), extension, reportedLength, logger);

        extracted.Should().Be(text);
        logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtractAsync_PlainTextFileOneByteOverTheSizeLimit_ReturnsNoTextWithoutOpeningIt()
    {
        var logger = new RecordingLogger<DocumentTextExtractor>();
        var opened = 0;
        var extractor = new DocumentTextExtractor(new FixedTextExtractor(), SizeLimit, _readTimeout, PlainTextReads, logger);

        var extracted = await extractor.ExtractAsync(new DocumentContent(_ =>
        {
            opened++;

            return Task.FromResult<Stream>(new MemoryStream(new byte[SizeLimit + 1]));
        }, SizeLimit + 1, ".md"), TestContext.Current.CancellationToken);

        extracted.Should().BeNull();
        opened.Should().Be(0);
        logger.Warnings.Should().ContainSingle();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ExtractAsync_PlainTextFileOverTheSizeLimitOfUnknownOrStaleSize_ReturnsNoTextAfterReadingOneByteOverIt(long reportedLength)
    {
        var logger = new RecordingLogger<DocumentTextExtractor>();
        var stream = new CountingStream(Encoding.UTF8.GetBytes(new string('a', SizeLimit * 4)));
        var extractor = new DocumentTextExtractor(new FixedTextExtractor(), SizeLimit, _readTimeout, PlainTextReads, logger);

        var extracted = await extractor.ExtractAsync(new DocumentContent(_ => Task.FromResult<Stream>(stream), reportedLength, ".csv"), TestContext.Current.CancellationToken);

        extracted.Should().BeNull();
        stream.BytesRead.Should().Be(SizeLimit + 1);
        logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task ExtractAsync_PlainTextStorageSendsNothing_ThrowsTimeoutAfterTheReadTimeoutAndClosesTheStream()
    {
        var stalled = new StalledStream();
        var extractor = new DocumentTextExtractor(new FixedTextExtractor(), SizeLimit, TimeSpan.FromMilliseconds(200), PlainTextReads, NullLogger<DocumentTextExtractor>.Instance);

        var extract = () => extractor.ExtractAsync(new DocumentContent(_ => Task.FromResult<Stream>(stalled), 1024, ".txt"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        (await extract.Should().ThrowAsync<TimeoutException>()).WithMessage("The storage did not send the document within*");
        stalled.Closed.Should().BeTrue();
    }

    [Fact]
    public async Task ExtractAsync_PlainTextStorageIgnoringTheTokenNeverOpensTheFile_ThrowsTimeoutAfterTheReadTimeout()
    {
        var extractor = new DocumentTextExtractor(new FixedTextExtractor(), SizeLimit, TimeSpan.FromMilliseconds(200), PlainTextReads, NullLogger<DocumentTextExtractor>.Instance);

        var extract = () => extractor.ExtractAsync(new DocumentContent(_ => new TaskCompletionSource<Stream>().Task, 1024, ".md"), TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);

        (await extract.Should().ThrowAsync<TimeoutException>()).WithMessage("The storage did not send the document within*");
    }

    [Fact]
    public async Task ExtractAsync_MorePlainTextFilesThanReads_OpensTheNextOneWhenAReadEnds()
    {
        var extractor = CreateExtractor();
        var files = Enumerable.Range(0, PlainTextReads + 1).Select(_ => new PendingFile()).ToArray();

        var reads = files.Select(file => extractor.ExtractAsync(file.Content, TestContext.Current.CancellationToken)).ToArray();

        files.Select(file => file.Opened).Should().Equal(true, true, false);

        files[0].Send("first");
        (await reads[0].WaitAsync(_wait, TestContext.Current.CancellationToken)).Should().Be("first");
        await files[2].WhenOpened.WaitAsync(_wait, TestContext.Current.CancellationToken);

        files[1].Send("second");
        files[2].Send("third");
        (await Task.WhenAll(reads).WaitAsync(_wait, TestContext.Current.CancellationToken)).Should().Equal("first", "second", "third");
    }

    [Fact]
    public async Task ExtractAsync_PlainTextReadsThatFail_GiveTheirPlacesBack()
    {
        var extractor = CreateExtractor();

        for (var i = 0; i < PlainTextReads; i++)
        {
            var extract = () => extractor.ExtractAsync(new DocumentContent(_ => Task.FromException<Stream>(new IOException("storage")), 1, ".txt"), TestContext.Current.CancellationToken);

            await extract.Should().ThrowAsync<IOException>();
        }

        var file = new PendingFile();
        file.Send("text");

        (await extractor.ExtractAsync(file.Content, TestContext.Current.CancellationToken).WaitAsync(_wait, TestContext.Current.CancellationToken)).Should().Be("text");
    }

    [Fact]
    public async Task ExtractAsync_AllPlainTextReadsTaken_AWaitingFileIsCancelledUnopenedAndAnotherFormatDoesNotWait()
    {
        var extractor = CreateExtractor();
        var files = Enumerable.Range(0, PlainTextReads).Select(_ => new PendingFile()).ToArray();
        var reads = files.Select(file => extractor.ExtractAsync(file.Content, TestContext.Current.CancellationToken)).ToArray();
        var waiting = new PendingFile();
        using var cancellation = new CancellationTokenSource();

        var extract = extractor.ExtractAsync(waiting.Content, cancellation.Token);
        var document = await extractor.ExtractAsync(waiting.Content with { Extension = ".docx" }, TestContext.Current.CancellationToken)
            .WaitAsync(_wait, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();

        document.Should().Be(ExtractedByBackend);
        var cancelled = () => extract.WaitAsync(_wait, TestContext.Current.CancellationToken);
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        waiting.Opened.Should().BeFalse();

        foreach (var file in files)
        {
            file.Send("text");
        }

        await Task.WhenAll(reads).WaitAsync(_wait, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExtractAsync_DocumentOfAnotherFormatOverTheSizeLimit_GoesToTheExtractor()
    {
        var extracted = await ExtractAsync(new byte[SizeLimit + 1], ".docx");

        extracted.Should().Be(ExtractedByBackend);
    }

    private static async Task<string?> ExtractAsync(byte[] content, string extension, long? reportedLength = null, ILogger<DocumentTextExtractor>? logger = null)
    {
        var extractor = new DocumentTextExtractor(new FixedTextExtractor(), SizeLimit, _readTimeout, PlainTextReads, logger ?? NullLogger<DocumentTextExtractor>.Instance);
        await using var stream = new MemoryStream(content);

        return await extractor.ExtractAsync(new DocumentContent(_ => Task.FromResult<Stream>(stream), reportedLength ?? stream.Length, extension), TestContext.Current.CancellationToken);
    }

    private static DocumentTextExtractor CreateExtractor()
    {
        return new DocumentTextExtractor(new FixedTextExtractor(), SizeLimit, _readTimeout, PlainTextReads, NullLogger<DocumentTextExtractor>.Instance);
    }

    private sealed class CountingStream(byte[] data) : MemoryStream(data)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            BytesRead += read;

            return read;
        }
    }

    private sealed class FixedTextExtractor : ITextExtractor
    {
        public Task<string?> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
        {
            return Task.FromResult<string?>(ExtractedByBackend);
        }
    }
}
