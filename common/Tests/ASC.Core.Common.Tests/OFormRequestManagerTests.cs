﻿// Copyright (C) Ascensio System SIA, 2009-2026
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
/// How a template file is downloaded from the template gallery when a file is created from it, and how the portal
/// checks whether the gallery answers (bug 78009: in a closed network the editor page waited for the gallery and opened
/// blank).
/// </summary>
/// <remarks>
/// The gallery is a WireMock stub that answers its catalog page and its files under the stub's own path, so the request
/// manager runs with its real HTTP client, its address check and its error mapping, over a real FusionCache in memory
/// with the default entry options the services register (common/ASC.Api.Core ServiceCollectionExtension: a 5-second
/// lock timeout and factory hard timeout), without the distributed level and the backplane of the services; the test of
/// two nodes shares a distributed cache in memory between two of them. Each manager trusts the files under the
/// <c>/files/</c> path of its host and checks the <c>/catalog</c> page there. The deadlines of the download and of the
/// check come from the pipelines the manager registers (AddTemplateGalleryPipelines), which the tests register with
/// shorter values and the HTTP client without its timeout: a test of a deadline fails when the manager stops using its
/// pipeline. No test waits for the 30-second download deadline. The 10-second deadline of the check is waited for once,
/// by the test of a host that registers no pipeline (IsAvailableAsync_DeadlineOfTheCheck_IsNotLoggedAsAnErrorByPolly):
/// it pins only that this deadline ends the check before the 11-second hard timeout of its entry, not its exact value.
/// The tests of the circuit breaker fail requests on the host that answers the other ones, which only a raw server of
/// the test can do (<see cref="ScriptedServer"/>).
/// </remarks>
[Trait("Bug", "78009")]
public sealed class OFormRequestManagerTests : IDisposable
{
    private const string Pdf = "%PDF-1.7\n%form\n";
    private const string Page = "<html>catalog</html>";
    private const string CatalogPath = "/catalog";
    private const string FilesPath = "/files/";
    private const string TrustedUrlKey = "files:oform:trustedUrl";
    private const string DomainKey = "files:oform:domain";

    private readonly List<ServiceProvider> _services = [];
    private readonly List<HttpStub> _stubs = [];
    private readonly List<RawServer> _rawServers = [];
    private readonly FusionCache _cache = new(new FusionCacheOptions
    {
        DefaultEntryOptions = new FusionCacheEntryOptions
        {
            Duration = TimeSpan.MaxValue,
            LockTimeout = TimeSpan.FromSeconds(5),
            FactoryHardTimeout = TimeSpan.FromSeconds(5)
        }
    });

    public void Dispose()
    {
        foreach (var stub in _stubs)
        {
            stub.Dispose();
        }

        foreach (var server in _rawServers)
        {
            server.Dispose();
        }

        foreach (var services in _services)
        {
            services.Dispose();
        }

        _cache.Dispose();
    }

    [Fact]
    public async Task Get_GalleryAnswersWithThePdf_ReturnsIt()
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));

        await using var stream = await CreateManager(gallery.Url).Get(FileAt(gallery.Url), ".pdf");

        using var reader = new StreamReader(stream);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(Pdf);
        gallery.Requests.Select(request => request.Path).Should().Equal("/files/en/pdf/1.pdf");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("files/")]
    public async Task Get_NoTrustedAddress_Returns404WithoutAskingTheFile(string? trustedUrl)
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, settings: new() { [TrustedUrlKey] = trustedUrl });

        await Assert.ThrowsAsync<ItemNotFoundException>(() => manager.Get(FileAt(gallery.Url), ".pdf"));

        gallery.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task TrustedAddressCannotBeRequested_IsLoggedOnceWithoutItsUserInfo()
    {
        // A bad trusted address in the configuration is logged when the manager is created, not on every creation and
        // check, and without the password written into it
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs,
            settings: new() { [TrustedUrlKey] = "ftp://user:secret@gallery.example/files?token=secret" });

        await Assert.ThrowsAsync<ItemNotFoundException>(() => manager.Get(FileAt(gallery.Url), ".pdf"));
        await Assert.ThrowsAsync<ItemNotFoundException>(() => manager.Get(FileAt(gallery.Url), ".pdf"));
        (await manager.IsAvailableAsync()).Should().BeFalse();

        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("ftp://gallery.example/files", StringComparison.Ordinal)).Should().Be(1);
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("secret", StringComparison.Ordinal));
        gallery.CallCount.Should().Be(0);
    }

    [Theory]
    [InlineData("user info")]
    [InlineData("another scheme")]
    [InlineData("another host")]
    [InlineData("another port")]
    [InlineData("a sibling path")]
    [InlineData("a dot segment")]
    [InlineData("an escaped dot segment")]
    [InlineData("a dot segment before an escaped slash")]
    [InlineData("a relative address")]
    [InlineData("another extension")]
    public async Task Get_AddressOutsideTheTrustedAddress_Returns400WithoutAskingIt(string outside)
    {
        // The address comes from the caller: every way out of the trusted address is refused before a request. The
        // stub answers every path under its own, so a request that left the trusted folder would still reach it
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var host = new Uri(gallery.Url);
        var formUrl = outside switch
        {
            "user info" => $"http://user:secret@{host.Authority}{host.AbsolutePath}/files/1.pdf",
            "another scheme" => $"https://{host.Authority}{host.AbsolutePath}/files/1.pdf",
            "another host" => $"http://{(host.Host == "localhost" ? "127.0.0.1" : "localhost")}:{host.Port}{host.AbsolutePath}/files/1.pdf",
            "another port" => $"http://{host.Host}:{host.Port + 1}{host.AbsolutePath}/files/1.pdf",
            "a sibling path" => gallery.Url + "/filesX/1.pdf",
            "a dot segment" => gallery.Url + "/files/../other/1.pdf",
            "an escaped dot segment" => gallery.Url + "/files/%2e%2e/other/1.pdf",
            // The parser keeps an escaped slash, so its path stays inside the folder; a host that unescapes it climbs out
            "a dot segment before an escaped slash" => gallery.Url + "/files/..%2fother/1.pdf",
            "a relative address" => "files/1.pdf",
            _ => gallery.Url + "/files/1.docx"
        };
        var manager = CreateManager(gallery.Url);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => manager.Get(formUrl, ".pdf"));

        exception.ParamName.Should().Be("formUrl");
        gallery.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Get_TrustedHostSpelledWithOtherLetters_Returns400WithoutAskingIt()
    {
        // Fullwidth letters name the same host once the address is in its IDN form; the check compares the host as the
        // parser keeps it, where they are another host
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var stub = new Uri(gallery.Url);
        var manager = CreateManager(gallery.Url, settings: new() { [TrustedUrlKey] = $"http://localhost:{stub.Port}{stub.AbsolutePath}{FilesPath}" });

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => manager.Get($"http://ｌｏｃａｌｈｏｓｔ:{stub.Port}{stub.AbsolutePath}{FilesPath}1.pdf", ".pdf"));

        exception.ParamName.Should().Be("formUrl");
        gallery.CallCount.Should().Be(0);
    }

    [Theory]
    [InlineData("HTTP://GALLERY.EXAMPLE/files/en/pdf/1.pdf")]
    [InlineData("http://gallery.example:80/files/en/pdf/1.pdf")]
    public async Task Get_TrustedAddressInCapitalsOrWithItsDefaultPort_ReachesIt(string formUrl)
    {
        // The parser lowercases the scheme and the ASCII letters of the host and drops a default port: those spellings
        // are the trusted address itself
        var requested = new ConcurrentQueue<Uri>();
        var manager = CreateManager("http://gallery.example", primaryHandler: () => new AnsweringHandler(request =>
        {
            requested.Enqueue(request.RequestUri!);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Pdf) };
        }));

        await using var stream = await manager.Get(formUrl, ".pdf");

        requested.Should().ContainSingle().Which.AbsoluteUri.Should().Be("http://gallery.example/files/en/pdf/1.pdf");
    }

    [Fact]
    public async Task Get_RootedPath_IsLoggedAsNotAnAddress()
    {
        // On Linux a rooted path parses as an absolute file address: it is refused like any other, and the log does not
        // name a local file the server never asked for
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);

        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get("/files/en/pdf/1.pdf", ".pdf"));

        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.EndsWith("was refused: (not an absolute address)", StringComparison.Ordinal)).Should().Be(1);
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("file://", StringComparison.Ordinal));
        gallery.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Get_FileInAnotherFormatThanTheTitle_IsLoggedApartFromAnAddressOffTheTrustedOne()
    {
        // A file under the trusted address in another format than the title's is the caller's mismatch, logged below a
        // warning and not as an address off the trusted one; it does not hide such an address in the same interval
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);

        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get(FileAt(gallery.Url, ".docx"), ".pdf"));
        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get(gallery.Url + "/moved/1.pdf", ".pdf"));

        logs.Entries.Count(entry => entry.Level == LogLevel.Information && entry.Message.Contains("extension of the title", StringComparison.Ordinal)
            && entry.Message.EndsWith("/1.docx", StringComparison.Ordinal)).Should().Be(1);
        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.EndsWith("was refused: " + gallery.Url + "/moved/1.pdf", StringComparison.Ordinal))
            .Should().Be(1);
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("outside the trusted address", StringComparison.Ordinal) && entry.Message.EndsWith("1.docx", StringComparison.Ordinal));
        gallery.CallCount.Should().Be(0);
    }

    [Fact]
    public void Uri_ResolvesEscapedDotSegmentsButKeepsAnEscapedSlash()
    {
        // What the check of the trusted address relies on: an escaped dot segment is resolved by the parser, so the
        // path it compares is the one sent, while a dot segment before an escaped slash stays in it
        new Uri("http://gallery.example/files/%2e%2e/other/1.pdf").AbsolutePath.Should().Be("/other/1.pdf");
        new Uri("http://gallery.example/files/..%2fother/1.pdf").AbsolutePath.Should().Be("/files/..%2fother/1.pdf");
    }

    [Fact]
    public void NoTrustedAddressWithAGalleryDomain_IsLoggedOnce()
    {
        // A configuration that keeps the domain of the gallery and has no trusted address switches the gallery off;
        // the administrator finds the reason in the log
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));

        CreateManager(gallery.Url, loggerProvider: logs, settings: new() { [TrustedUrlKey] = null });

        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("without a trusted address", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task Get_RefusedTextWithLineBreaks_IsLoggedWithoutIt()
    {
        // The refused address comes from the caller: its text must not reach the log, where a line break would forge
        // a line of its own
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);

        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get("x\r\n2026-12-17 00:00:00|ERROR|forged", ".pdf"));

        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.EndsWith("was refused: (not an absolute address)", StringComparison.Ordinal)).Should().Be(1);
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("forged", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Get_TitleExtensionWithLineBreaks_IsLoggedWithoutIt()
    {
        // The extension of the title comes from the caller too: a file under the trusted address in another format is
        // logged without it, so a line break in it cannot forge a line of the log
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);

        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get(FileAt(gallery.Url), ".x\r\n2026-12-21 00:00:00|ERROR|forged"));

        logs.Entries.Count(entry => entry.Level == LogLevel.Information && entry.Message.EndsWith("extension of the title: " + FileAt(gallery.Url), StringComparison.Ordinal))
            .Should().Be(1);
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("forged", StringComparison.Ordinal));
        gallery.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Get_RefusedAddressesOfOtherHosts_DoNotHideOneOfTheTrustedHost()
    {
        // Any caller can send addresses of other hosts; a refused address on the trusted host, which shows that the
        // templates moved, is logged in the same interval all the same
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);

        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get("http://elsewhere.example/files/1.pdf", ".pdf"));
        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get(gallery.Url + "/moved/1.pdf", ".pdf"));

        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("was refused", StringComparison.Ordinal)).Should().Be(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Get_AddressUnderTheTrustedAddress_ReachesItWithItsQuery(bool trailingSlash)
    {
        // The catalog names its files with a version in the query; the trusted address counts as a folder with or
        // without its last slash
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, settings: new() { [TrustedUrlKey] = gallery.Url + (trailingSlash ? "/files/" : "/files") });

        await using var stream = await manager.Get(gallery.Url + "/files/en/pdf/83312.pdf?v=4.pdf", ".pdf");

        gallery.LastUri!.PathAndQuery.Should().Be("/files/en/pdf/83312.pdf?v=4.pdf");
    }

    [Fact]
    public async Task Get_RefusedAddress_IsLoggedOnceWithoutItsQueryAndUserInfo()
    {
        // A refused address is what shows that the templates moved: it is logged, once per interval like a failure of
        // the gallery, and without what the caller put into its user info and query
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);
        const string refused = "http://user:secret@templates.example/files/1.pdf?token=secret";

        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get(refused, ".pdf"));
        await Assert.ThrowsAsync<ArgumentException>(() => manager.Get(refused, ".pdf"));

        logs.Entries.Count(entry => entry.Level == LogLevel.Warning
            && entry.Message.EndsWith("was refused: http://templates.example/files/1.pdf", StringComparison.Ordinal)).Should().Be(1);
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Get_FileHostRedirects_Returns502WithoutFollowing()
    {
        // A host under the trusted address that redirects would lead the download to a host nobody checked: the
        // redirect is an error status of the file, and the file it points to, a valid PDF, is never asked for
        var elsewhere = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var host = Redirect(FileAt(elsewhere.Url));

        await AssertGalleryUnavailableAsync(CreateManager(host.Url), FileAt(host.Url));

        host.CallCount.Should().Be(1);
        elsewhere.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Get_FileIsAPageOfAProxy_Returns502()
    {
        // The file host is cut off by a proxy: a page saved as the form opened as a blank editor
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, "<html>Access denied</html>"));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url), FileAt(gallery.Url));
    }

    // The gallery holds document, spreadsheet and presentation templates besides the PDF forms
    [Theory]
    [InlineData(".docx")]
    [InlineData(".xlsx")]
    [InlineData(".pptx")]
    public async Task Get_OfficeFileIsAPageOfAProxy_Returns502(string ext)
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, "<html>Access denied</html>"));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url), FileAt(gallery.Url, ext), ext);
    }

    [Theory]
    [InlineData(".docx", "word/document.xml")]
    [InlineData(".xlsx", "xl/workbook.xml")]
    [InlineData(".pptx", "ppt/presentation.xml")]
    public async Task Get_GalleryAnswersWithTheOfficeFile_ReturnsIt(string ext, string part)
    {
        var file = "PK\u0003\u0004" + part;
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, file));

        await using var stream = await CreateManager(gallery.Url).Get(FileAt(gallery.Url, ext), ext);

        using var reader = new StreamReader(stream);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(file);
    }

    [Fact]
    public async Task Get_FileAnswersWithAnError_Returns502()
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.Forbidden));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url), FileAt(gallery.Url));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task Get_FileIsNotOnItsHost_Returns404(HttpStatusCode status)
    {
        // The caller named a template the host does not have: a 502 would ask to try again, which never helps; nor is it
        // a failure of this code
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(status));

        await Assert.ThrowsAsync<ItemNotFoundException>(() => CreateManager(gallery.Url, loggerProvider: logs).Get(FileAt(gallery.Url), ".pdf"));

        logs.Entries.Should().NotContain(entry => entry.Level >= LogLevel.Error);
        logs.Entries.Should().NotContain(entry => entry.Level == LogLevel.Warning && entry.Category == typeof(OFormRequestManager).FullName);
    }

    [Fact]
    public async Task Get_MissingFileThenAFailureOfTheHost_BothAreLogged()
    {
        // Any caller can ask for a file the host does not have: that must not hide a failure of the host itself in the
        // same interval
        var logs = new RecordingLoggerProvider();
        var forbidden = false;
        var gallery = Gallery(_ => new StubResponse(Volatile.Read(ref forbidden) ? HttpStatusCode.Forbidden : HttpStatusCode.NotFound));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);

        await Assert.ThrowsAsync<ItemNotFoundException>(() => manager.Get(FileAt(gallery.Url), ".pdf"));
        Volatile.Write(ref forbidden, true);
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));

        logs.Entries.Count(entry => entry.Level == LogLevel.Information && Regex.IsMatch(entry.Message, @"^The template gallery has no file http\S+: it answered 404$")).Should().Be(1);
        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && Regex.IsMatch(entry.Message, @"^The template gallery answered 403 for the file http\S+$")).Should().Be(1);
    }

    [Fact]
    public async Task Get_ClientWithoutThePolicyFollowsARedirect_Returns502()
    {
        // A host that does not register the gallery's client follows a redirect: the answer of the other address is not
        // the file that was checked
        var elsewhere = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var host = Redirect(FileAt(elsewhere.Url));

        await AssertGalleryUnavailableAsync(CreateManager(host.Url, registerPipelines: false), FileAt(host.Url));
    }

    [Fact]
    public async Task Get_GalleryDoesNotAnswerInTime_Returns502()
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf).After(TimeSpan.FromSeconds(5)));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url, clientTimeout: TimeSpan.FromMilliseconds(500)), FileAt(gallery.Url));
    }

    [Fact]
    public async Task Get_FileDoesNotAnswerBeforeTheDownloadDeadline_Returns502()
    {
        // The client waits forever: only the download deadline ends the request, before the stub answers with a file
        // that would make the download succeed
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf).After(TimeSpan.FromSeconds(5)));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url, clientTimeout: Timeout.InfiniteTimeSpan,
            downloadTimeout: TimeSpan.FromMilliseconds(500)), FileAt(gallery.Url));
    }

    [Fact]
    public async Task Get_FileBodyStallsPastTheDownloadDeadline_Returns502()
    {
        // The headers of the file come at once and the body never ends: the client's own timeout does not cover the body
        // of a response read by its headers, so only the download deadline ends the copy
        var file = Truncating(stall: true);
        var manager = CreateManager(file.Url, clientTimeout: Timeout.InfiniteTimeSpan, downloadTimeout: TimeSpan.FromMilliseconds(500));

        var exception = await Assert.ThrowsAsync<CustomHttpException>(
            () => manager.Get(FileAt(file.Url), ".pdf").WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        exception.StatusCode.Should().Be((int)HttpStatusCode.BadGateway);
        file.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Get_FileAnnouncedLargerThanTheLimit_Returns502WithoutReadingIt()
    {
        // The headers announce a file over the limit and the body never comes: the download refuses it by the headers
        // instead of waiting for the body until the deadline
        var file = RawFile(head: "", contentLength: OFormRequestManager.MaxTemplateSize + 1, padding: 0, stall: true);
        var manager = CreateManager(file.Url, clientTimeout: Timeout.InfiniteTimeSpan, downloadTimeout: TimeSpan.FromSeconds(10));

        var watch = Stopwatch.StartNew();
        await AssertGalleryUnavailableAsync(manager, FileAt(file.Url));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
        file.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Get_FileLargerThanTheLimitWithoutItsLength_Returns502()
    {
        // A PDF with no Content-Length that goes past the limit: the copy stops at the limit
        var file = RawFile(head: Pdf, contentLength: null, padding: OFormRequestManager.MaxTemplateSize, stall: false);

        await AssertGalleryUnavailableAsync(CreateManager(file.Url, downloadTimeout: TimeSpan.FromSeconds(20)), FileAt(file.Url));

        file.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Get_FileIsAnEndlessPageOfAProxy_Returns502WithoutWaitingForItsEnd()
    {
        // The start of the file is not a PDF and the rest never comes: the signature is checked before the rest is read
        var file = RawFile(head: "<html>" + new string(' ', 2048), contentLength: null, padding: 0, stall: true);
        var manager = CreateManager(file.Url, clientTimeout: Timeout.InfiniteTimeSpan, downloadTimeout: TimeSpan.FromSeconds(10));

        var watch = Stopwatch.StartNew();
        await AssertGalleryUnavailableAsync(manager, FileAt(file.Url));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task Get_PdfHeaderAfterOtherBytes_ReturnsIt()
    {
        // Readers look for the header in the first 1024 bytes, not only at the start
        var pdf = new string(' ', 1000) + Pdf;
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, pdf));

        await using var stream = await CreateManager(gallery.Url).Get(FileAt(gallery.Url), ".pdf");

        using var reader = new StreamReader(stream);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(pdf);
    }

    [Fact]
    public async Task Get_PdfHeaderPastTheFirst1024Bytes_Returns502()
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, new string(' ', 1024) + Pdf));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url), FileAt(gallery.Url));
    }

    [Fact]
    public async Task Get_GalleryIsUnreachable_Returns502()
    {
        var host = Unreachable().Url;

        await AssertGalleryUnavailableAsync(CreateManager(host), FileAt(host));
    }

    [Theory]
    [InlineData(".pdf")]
    [InlineData(".docx")]
    public async Task Get_FileConnectionDropsMidBody_Returns502(string ext)
    {
        var file = Truncating();

        await AssertGalleryUnavailableAsync(CreateManager(file.Url), FileAt(file.Url, ext), ext);

        file.CallCount.Should().BeGreaterThan(0);
    }

    [Theory]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ObjectDisposedException))]
    public async Task Get_FailureOfThisCode_IsNotCalledAnUnavailableGallery(Type exceptionType)
    {
        // A disposed handler or a broken change of this code is a fault of the portal: it must reach the error log, not
        // answer every creation from a template with "the gallery is temporarily unavailable"
        var exception = (Exception)Activator.CreateInstance(exceptionType, "fault")!;
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, primaryHandler: () => new ThrowingHandler(exception));

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => manager.Get(FileAt(gallery.Url), ".pdf"));

        thrown.Should().BeSameAs(exception);
    }

    [Fact]
    public async Task Get_GalleryAnswers5xx_IsAskedAgainBeforeA502()
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.ServiceUnavailable));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url), FileAt(gallery.Url));

        gallery.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task Get_GalleryAnswers5xxOnce_ReturnsTheFile()
    {
        var failedOnce = 0;
        var gallery = Gallery(_ => Interlocked.Exchange(ref failedOnce, 1) == 0
            ? new StubResponse(HttpStatusCode.BadGateway)
            : new StubResponse(HttpStatusCode.OK, Pdf));

        await using var stream = await CreateManager(gallery.Url).Get(FileAt(gallery.Url), ".pdf");

        using var reader = new StreamReader(stream);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(Pdf);
    }

    [Fact]
    public async Task Get_GalleryKeepsFailing_OpensTheCircuitAndAnswers502WithoutAskingIt()
    {
        // While every request to the file host fails, a creation from a template answers 502 at once instead of
        // waiting for it
        var host = Scripted(() => null);
        var manager = CreateManager(host.Url);

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        var asked = host.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        host.CallCount.Should().Be(asked);
    }

    [Fact]
    public async Task Get_FewerThanFiveFailedRequests_LeaveTheCircuitClosed()
    {
        // One failed creation makes 3 requests, fewer than the 5 the breaker needs: the next creation asks again
        var host = Scripted(() => null);
        var manager = CreateManager(host.Url);

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        var asked = host.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        asked.Should().Be(3);
        host.CallCount.Should().BeGreaterThan(asked);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(4, false)]
    public async Task Get_AtLeastHalfOfFiveRequestsFailed_OpensTheCircuit(int creations, bool opens)
    {
        // Each creation asks the host once for its file; then one creation fails with 3 failed requests. After two
        // creations 3 of 5 requests failed and the circuit opens; after four, 3 of 7, and it stays closed
        var failing = false;
        var host = Scripted(() => Volatile.Read(ref failing) ? null : HttpStatusCode.OK);
        var manager = CreateManager(host.Url);

        for (var i = 0; i < creations; i++)
        {
            await using var stream = await manager.Get(FileAt(host.Url), ".pdf");
        }

        Volatile.Write(ref failing, true);
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        var asked = host.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        if (opens)
        {
            host.CallCount.Should().Be(asked);
        }
        else
        {
            host.CallCount.Should().BeGreaterThan(asked);
        }
    }

    [Fact]
    public async Task Get_FourFailedRequests_LeaveTheCircuitClosed()
    {
        // The breaker needs 5 requests: after 4 failed ones the next attempt still reaches the host and the creation
        // gets its file. Then 4 of 5 requests have failed, yet the circuit stays closed: it opens only on a failed
        // request, so the next creation asks the host and gets its file too
        var failures = 0;
        var host = Scripted(() => Interlocked.Increment(ref failures) <= 4 ? null : HttpStatusCode.OK);
        var manager = CreateManager(host.Url);

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        await using (var stream = await manager.Get(FileAt(host.Url), ".pdf"))
        {
            stream.Length.Should().BeGreaterThan(0);
        }

        var asked = host.CallCount;
        await using (var again = await manager.Get(FileAt(host.Url), ".pdf"))
        {
            again.Length.Should().BeGreaterThan(0);
        }

        host.CallCount.Should().Be(asked + 1);
    }

    [Fact]
    public async Task Get_ExactlyHalfOfSixRequestsFailed_OpensTheCircuit()
    {
        // 3 answered requests (two creations with their files, a file answering 403), then a creation whose 3 requests
        // fail: 3 of 6 is half, the circuit opens, and the next creation answers 502 without asking
        var phase = 0;
        var host = Scripted(() => Volatile.Read(ref phase) switch
        {
            0 => HttpStatusCode.OK,
            1 => HttpStatusCode.Forbidden,
            _ => null
        });
        var manager = CreateManager(host.Url);

        for (var i = 0; i < 2; i++)
        {
            await using (await manager.Get(FileAt(host.Url), ".pdf"))
            {
            }
        }

        Volatile.Write(ref phase, 1);
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        Volatile.Write(ref phase, 2);
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        var asked = host.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        asked.Should().Be(6);
        host.CallCount.Should().Be(asked);
    }

    [Fact]
    public async Task Get_JustUnderHalfOfThirteenRequestsFailed_LeavesTheCircuitClosed()
    {
        // 7 answered requests (six creations with their files, a file answering 403), then two creations whose 3
        // requests each fail: the last failure makes 6 of 13, just under half, and the next creation still asks the
        // host. With a lower ratio (6 of 13 is about 0.46) the circuit would open there
        var phase = 0;
        var host = Scripted(() => Volatile.Read(ref phase) switch
        {
            0 => HttpStatusCode.OK,
            1 => HttpStatusCode.Forbidden,
            _ => null
        });
        var manager = CreateManager(host.Url);

        for (var i = 0; i < 6; i++)
        {
            await using (await manager.Get(FileAt(host.Url), ".pdf"))
            {
            }
        }

        Volatile.Write(ref phase, 1);
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        Volatile.Write(ref phase, 2);
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        var asked = host.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        asked.Should().Be(13);
        host.CallCount.Should().BeGreaterThan(asked);
    }

    [Fact]
    public async Task Get_JustUnderHalfOfNinetySevenRequestsFailed_LeavesTheCircuitClosed()
    {
        // 49 answered requests (48 creations with their files, a file answering 403), then 16 creations whose 3
        // requests each fail: the last failure makes 48 of 97, about 0.495, so a failure ratio of exactly one half
        // leaves the circuit closed and the next creation still asks the host; a ratio of 0.49 would open it there
        var phase = 0;
        var host = Scripted(() => Volatile.Read(ref phase) switch
        {
            0 => HttpStatusCode.OK,
            1 => HttpStatusCode.Forbidden,
            _ => null
        });
        var manager = CreateManager(host.Url);

        for (var i = 0; i < 48; i++)
        {
            await using (await manager.Get(FileAt(host.Url), ".pdf"))
            {
            }
        }

        Volatile.Write(ref phase, 1);
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        Volatile.Write(ref phase, 2);
        for (var i = 0; i < 16; i++)
        {
            await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        }

        var asked = host.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        asked.Should().Be(97);
        host.CallCount.Should().BeGreaterThan(asked);
    }

    [Fact]
    public async Task Get_ErrorStatusesOfATemplateFile_CountAsAnsweredRequests()
    {
        // Two creations of a broken template file make 6 requests, each answered 503 and retried. Counted as failures,
        // the fifth would open the circuit and the sixth would never be sent; counted as answered, a creation whose 3
        // requests fail after them makes 3 of 9 and leaves the circuit closed
        var phase = 0;
        var host = Scripted(() => Volatile.Read(ref phase) == 0 ? HttpStatusCode.ServiceUnavailable : null);
        var manager = CreateManager(host.Url);

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        host.CallCount.Should().Be(6);

        Volatile.Write(ref phase, 1);
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));
        var asked = host.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        asked.Should().Be(9);
        host.CallCount.Should().BeGreaterThan(asked);
    }

    [Fact]
    public async Task Get_RetriesOfTheClient_EndWithTheDownloadDeadline()
    {
        // The deadline of the download is the outer strategy: a retry that would wait past it never starts
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.ServiceUnavailable));
        // A delay far past the deadline: the jitter never brings the first retry under it
        var manager = CreateManager(gallery.Url, downloadTimeout: TimeSpan.FromMilliseconds(500), retryDelay: TimeSpan.FromHours(1));

        var watch = Stopwatch.StartNew();
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
        gallery.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Get_GalleryAsksToRetryAfterAMinute_Answers502WithoutWaiting()
    {
        // A proxy of a closed network or the rate limiter of the file host answers 503 with Retry-After: 60. The retries
        // keep their own short waits instead of holding the editor until the download deadline
        var host = RetryAfter(seconds: 60);
        var manager = CreateManager(host.Url, downloadTimeout: TimeSpan.FromSeconds(10));

        var watch = Stopwatch.StartNew();
        await AssertGalleryUnavailableAsync(manager, FileAt(host.Url));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
        host.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task Get_FailedAttempts_AreNotLoggedAsWarningsByPolly()
    {
        // The manager logs a gallery that fails as a warning of its own: each failed attempt goes to the Debug level,
        // not one warning of Polly per attempt
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.ServiceUnavailable));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url, loggerProvider: logs), FileAt(gallery.Url));

        var attempts = logs.Entries.Where(entry => entry.Message.Contains("Execution attempt", StringComparison.Ordinal)).ToList();
        attempts.Should().NotBeEmpty();
        attempts.Should().OnlyContain(entry => entry.Level == LogLevel.Debug);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.OK, "<html>Access denied</html>")]
    public async Task Get_FileAtASignedAddressFails_LogsTheAddressWithoutItsSignature(HttpStatusCode status, string body)
    {
        // A file kept in a private bucket is named by a signed address: the warning names the file, not a working link
        // to it. The cases: an error status, a file without its signature
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(status, body));

        await AssertGalleryUnavailableAsync(CreateManager(gallery.Url, loggerProvider: logs), FileAt(gallery.Url) + "?X-Amz-Signature=secret");

        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("/files/en/pdf/1.pdf", StringComparison.Ordinal));
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Get_FileOverTheLimitAtASignedAddress_LogsTheAddressWithoutItsSignature(bool announced)
    {
        // Both checks of the size name the file in their warning: by the announced length and while the file is copied
        var logs = new RecordingLoggerProvider();
        var file = announced
            ? RawFile(head: "", contentLength: OFormRequestManager.MaxTemplateSize + 1, padding: 0, stall: true)
            : RawFile(head: Pdf, contentLength: null, padding: OFormRequestManager.MaxTemplateSize, stall: false);

        await AssertGalleryUnavailableAsync(CreateManager(file.Url, clientTimeout: Timeout.InfiniteTimeSpan,
            downloadTimeout: TimeSpan.FromSeconds(20), loggerProvider: logs), FileAt(file.Url) + "?X-Amz-Signature=secret");

        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning
            && entry.Message.Contains("larger than", StringComparison.Ordinal) && entry.Message.Contains("/files/en/pdf/1.pdf", StringComparison.Ordinal));
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GalleryAddressCannotBeRequested_IsLoggedOnce()
    {
        // A bad domain in the configuration is logged when the manager is created, not on every check; the download
        // does not need the domain and still gets its file
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, loggerProvider: logs, settings: new() { [DomainKey] = "ftp://gallery.example" });

        (await manager.IsAvailableAsync()).Should().BeFalse();
        (await manager.IsAvailableAsync()).Should().BeFalse();
        await using (await manager.Get(FileAt(gallery.Url), ".pdf"))
        {
        }

        logs.Entries.Count(entry => entry.Message.Contains("ftp://gallery.example", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task GalleryAddressCannotBeRequested_IsLoggedWithoutItsUserInfo()
    {
        // An address of the configuration with a password in it: the warning names the address, not the password
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url, loggerProvider: logs, settings: new() { [DomainKey] = "ftp://user:secret@gallery.example/cms?token=secret" });

        (await manager.IsAvailableAsync()).Should().BeFalse();

        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("ftp://gallery.example/cms", StringComparison.Ordinal));
        logs.Entries.Should().NotContain(entry => entry.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Get_GalleryKeepsFailing_LogsTheFailureOncePerKind()
    {
        // A file host that keeps refusing is logged on the first creation from a template, not on every one; when it
        // starts failing another way, that is logged at once. A 403 is not retried and does not open the circuit, so
        // each creation reaches the host and meets the same failure again
        var logs = new RecordingLoggerProvider();
        var page = false;
        var gallery = Gallery(_ => Volatile.Read(ref page)
            ? new StubResponse(HttpStatusCode.OK, "<html>Access denied</html>")
            : new StubResponse(HttpStatusCode.Forbidden));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);

        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));

        Volatile.Write(ref page, true);
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));

        gallery.CallCount.Should().Be(5);
        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && Regex.IsMatch(entry.Message, @"^The template gallery answered 403 for the file http\S+$")).Should().Be(1);
        logs.Entries.Count(entry => entry.Level == LogLevel.Warning && Regex.IsMatch(entry.Message, @"^The file from the template gallery lacks the expected format signature: http\S+$")).Should().Be(1);
    }

    [Fact]
    public async Task Get_FileOfOneTemplateKeepsFailing_DoesNotOpenTheCircuitOfItsHost()
    {
        // The breaker of a host is shared by every portal of the process: one template whose file answers 5xx must not
        // make every template of that host answer 502 for 30 seconds
        var fileFails = true;
        var gallery = Gallery(_ => Volatile.Read(ref fileFails)
            ? new StubResponse(HttpStatusCode.ServiceUnavailable)
            : new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url);

        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));

        Volatile.Write(ref fileFails, false);
        await using var stream = await manager.Get(FileAt(gallery.Url), ".pdf");

        using var reader = new StreamReader(stream);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(Pdf);
    }

    [Fact]
    public async Task Get_AttemptOutlastsItsTimeout_IsAskedAgain()
    {
        // The first answer of the file comes after the attempt timeout: that attempt is given up and the next one gets
        // the file, well inside the download deadline
        var answered = 0;
        var gallery = Gallery(_ => Interlocked.Exchange(ref answered, 1) == 0
            ? new StubResponse(HttpStatusCode.OK, Pdf).After(TimeSpan.FromSeconds(5))
            : new StubResponse(HttpStatusCode.OK, Pdf));
        var manager = CreateManager(gallery.Url, clientTimeout: Timeout.InfiniteTimeSpan, downloadTimeout: TimeSpan.FromSeconds(10),
            attemptTimeout: TimeSpan.FromMilliseconds(300));

        await using var stream = await manager.Get(FileAt(gallery.Url), ".pdf");

        using var reader = new StreamReader(stream);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(Pdf);

        // At least the timed-out attempt and the one that got the file; a busy runner may give up one more
        gallery.CallCount.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Get_AttemptsKeepTimingOut_OpenTheCircuit()
    {
        // An attempt past its timeout is a failure for the breaker: two creations from a host that holds every answer
        // make 6 such attempts, and the third creation answers 502 without asking it
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Pdf).After(TimeSpan.FromSeconds(5)));
        var manager = CreateManager(gallery.Url, clientTimeout: Timeout.InfiniteTimeSpan, downloadTimeout: TimeSpan.FromSeconds(10),
            attemptTimeout: TimeSpan.FromMilliseconds(200));

        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));
        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));
        var asked = gallery.CallCount;

        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));

        gallery.CallCount.Should().Be(asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Get_FileOfExactlyTheLimit_ReturnsIt(bool announced)
    {
        // "Of at most 50 MB": a file of the limit itself is accepted, by its announced length and by the copy
        var file = RawFile(head: Pdf, contentLength: announced ? OFormRequestManager.MaxTemplateSize : null,
            padding: OFormRequestManager.MaxTemplateSize - Pdf.Length, stall: false);

        await using var stream = await CreateManager(file.Url, downloadTimeout: TimeSpan.FromSeconds(20)).Get(FileAt(file.Url), ".pdf");

        stream.Length.Should().Be(OFormRequestManager.MaxTemplateSize);
    }

    [Fact]
    public async Task Get_FormatWithoutASignatureCheck_ReturnsTheFileAsSent()
    {
        // Only a PDF and the Office formats have their signature checked: a file of another format is returned as sent
        const string file = "<html>not checked</html>";
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, file));

        await using var stream = await CreateManager(gallery.Url).Get(FileAt(gallery.Url, ".oform"), ".oform");

        using var reader = new StreamReader(stream);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Should().Be(file);
    }

    [Fact]
    public async Task IsAvailableAsync_CatalogPageAnswers_IsTrueAndAskedOnce()
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url);

        (await manager.IsAvailableAsync()).Should().BeTrue();
        (await manager.IsAvailableAsync()).Should().BeTrue();

        gallery.Requests.Select(request => request.Path).Should().Equal(CatalogPath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("files/")]
    public async Task IsAvailableAsync_NoTrustedAddress_IsFalseWithoutAskingThePage(string? trustedUrl)
    {
        // The frame would open, and no template picked in it could be created
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url, settings: new() { [TrustedUrlKey] = trustedUrl });

        (await manager.IsAvailableAsync()).Should().BeFalse();

        gallery.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task IsAvailableAsync_CatalogPageRedirectsToASuccess_IsTrue()
    {
        // The domain is the administrator's: the check follows its redirect, unlike the download of a file
        var page = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));
        var host = Redirect(page.Url + CatalogPath);

        (await CreateManager(host.Url).IsAvailableAsync()).Should().BeTrue();

        page.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task IsAvailableAsync_CatalogPageWhoseBodyNeverEnds_IsTrueWithoutReadingIt()
    {
        // The check reads the headers of the page only: a body that never ends does not hold it until its deadline
        var host = Truncating(stall: true);
        var manager = CreateManager(host.Url, clientTimeout: Timeout.InfiniteTimeSpan, probeTimeout: TimeSpan.FromSeconds(10));

        var watch = Stopwatch.StartNew();
        (await manager.IsAvailableAsync()).Should().BeTrue();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task IsAvailableAsync_AsksWithTheClientWithoutCookies()
    {
        // The default client and the other standard ones keep the cookies the gallery sets for every caller of the
        // process. The check asks with customHttpClientNoCookie, whose handler keeps none
        // (StandardHttpClientsTests.NoCookieClient_KeepsNoCookies): every other client of this test fails, the gallery's
        // own too, since no pipeline of the gallery is registered here
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url, registerPipelines: false, onlyWorkingClient: "customHttpClientNoCookie");

        (await manager.IsAvailableAsync()).Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task IsAvailableAsync_CatalogPageAnswersWithAnError_IsFalse(HttpStatusCode status)
    {
        var gallery = Gallery(_ => new StubResponse(status, "<html>Access denied</html>"));

        (await CreateManager(gallery.Url).IsAvailableAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task IsAvailableAsync_GalleryDoesNotAnswerInTime_IsFalse()
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page).After(TimeSpan.FromSeconds(5)));

        (await CreateManager(gallery.Url, clientTimeout: TimeSpan.FromMilliseconds(500)).IsAvailableAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task IsAvailableAsync_GalleryDoesNotAnswerBeforeTheProbeDeadline_KeepsFalse()
    {
        // The stub answers after the 11-second hard timeout of the entry. With the probe deadline the check answers
        // `false` and the cache keeps it; without it the first call would wait for the hard timeout, and the second would
        // wait for the check still running. The time tells the registered deadline from the manager's own 10 seconds
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page).After(TimeSpan.FromSeconds(15)));
        var manager = CreateManager(gallery.Url, clientTimeout: Timeout.InfiniteTimeSpan, probeTimeout: TimeSpan.FromMilliseconds(500));

        var watch = Stopwatch.StartNew();
        (await manager.IsAvailableAsync()).Should().BeFalse();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
        (await manager.IsAvailableAsync()).Should().BeFalse();

        gallery.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task IsAvailableAsync_CheckOutlastsTheHardTimeoutOfTheCacheWithNothingKnown_IsFalse()
    {
        // The deadline of the check is longer than the 11-second hard timeout of the entry: the cache gives up first, and
        // the reader still gets "unavailable", not an exception that the endpoint would turn into a 500
        var answer = new TaskCompletionSource<StubResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gallery = new HttpStub(_ => answer.Task);
        _stubs.Add(gallery);
        var manager = CreateManager(gallery.Url, clientTimeout: Timeout.InfiniteTimeSpan, probeTimeout: TimeSpan.FromSeconds(30));
        var checkEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _cache.Events.BackgroundFactorySuccess += (_, _) => checkEnded.TrySetResult();
        _cache.Events.BackgroundFactoryError += (_, _) => checkEnded.TrySetResult();

        var watch = Stopwatch.StartNew();
        (await manager.IsAvailableAsync()).Should().BeFalse();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(14));

        // The check goes on in the background: the test ends after it, not under it with the cache disposed
        answer.SetResult(new StubResponse(HttpStatusCode.OK, Page));
        await checkEnded.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsAvailableAsync_DeadlineOfTheCheck_IsNotLoggedAsAnErrorByPolly(bool registered)
    {
        // The manager logs a gallery that does not answer as a warning of its own; the timeout event of Polly goes to the
        // Debug level, both through the registered pipeline and through the one the manager adds in a host without it.
        // That one has the manager's own 10-second deadline: the test pins that it ends the check before the 11-second
        // hard timeout of the entry, which would answer without a timeout of Polly
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page).After(TimeSpan.FromSeconds(15)));
        var manager = CreateManager(gallery.Url, clientTimeout: Timeout.InfiniteTimeSpan,
            probeTimeout: registered ? TimeSpan.FromMilliseconds(500) : null, loggerProvider: logs, registerPipelines: registered);

        (await manager.IsAvailableAsync()).Should().BeFalse();

        var timeouts = logs.Entries.Where(entry => entry.Message.Contains("OnTimeout", StringComparison.Ordinal)).ToList();
        timeouts.Should().NotBeEmpty();
        timeouts.Should().OnlyContain(entry => entry.Level == LogLevel.Debug);
    }

    [Fact]
    public async Task IsAvailableAsync_GalleryAnswers5xx_IsFalseWithoutAskingAgain()
    {
        // The check is not retried: its answer is cached, and retries would only push it past the hard timeout
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.ServiceUnavailable));

        (await CreateManager(gallery.Url).IsAvailableAsync()).Should().BeFalse();

        gallery.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task IsAvailableAsync_GalleryIsUnreachable_IsFalse()
    {
        (await CreateManager(Unreachable().Url).IsAvailableAsync()).Should().BeFalse();
    }

    [Theory]
    [InlineData("http://exa mple:x")]
    [InlineData("ftp://gallery.example")]
    public async Task IsAvailableAsync_GalleryAddressCannotBeRequested_IsFalse(string domain)
    {
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));

        (await CreateManager(gallery.Url, settings: new() { [DomainKey] = domain }).IsAvailableAsync()).Should().BeFalse();

        gallery.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task IsAvailableAsync_CheckThrowsForAReasonOtherThanTheGallery_IsFalse()
    {
        // An exception that is not a failure of the gallery, with nothing known: the endpoint answers false, not 500
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url, primaryHandler: () => new ThrowingHandler(new ObjectDisposedException("handler")));

        (await manager.IsAvailableAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task IsAvailableAsync_NoGalleryConfigured_IsFalse()
    {
        (await CreateManager(null).IsAvailableAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task IsAvailableAsync_SharedCacheChecksAChangedGalleryUrl()
    {
        var original = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page));
        var replacement = Gallery(_ => new StubResponse(HttpStatusCode.BadGateway));

        (await CreateManager(original.Url).IsAvailableAsync()).Should().BeTrue();
        (await CreateManager(replacement.Url).IsAvailableAsync()).Should().BeFalse();

        original.CallCount.Should().Be(1);
        replacement.CallCount.Should().Be(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, "")]
    [InlineData(HttpStatusCode.Forbidden, "<html>Access denied</html>")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "<html>Maintenance</html>")]
    public async Task IsAvailableAsync_CheckFailsWithAvailableKnown_StaysTrue(HttpStatusCode status, string body)
    {
        // A failed check of any kind, the maintenance page of a CDN included, must not hide a gallery that answered:
        // no false "unavailable" in SaaS
        var failing = false;
        var gallery = Gallery(_ => failing ? new StubResponse(status, body) : new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url);

        (await manager.IsAvailableAsync()).Should().BeTrue();

        failing = true;
        var refreshFailed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _cache.Events.FactorySuccess += (_, _) => refreshFailed.TrySetResult();
        _cache.Events.FactoryError += (_, _) => refreshFailed.TrySetResult();
        _cache.Events.BackgroundFactorySuccess += (_, _) => refreshFailed.TrySetResult();
        _cache.Events.BackgroundFactoryError += (_, _) => refreshFailed.TrySetResult();
        await _cache.ExpireAsync(AvailabilityCacheKey(gallery), token: TestContext.Current.CancellationToken);

        (await manager.IsAvailableAsync()).Should().BeTrue();
        await refreshFailed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        gallery.CallCount.Should().Be(2);

        // The failed check is kept for a minute: the next call does not ask the gallery again
        (await manager.IsAvailableAsync()).Should().BeTrue();
        gallery.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task IsAvailableAsync_ChecksKeepFailing_KeepTheKnownTrueForADayAfterTheLastAnswer()
    {
        // Every failed check stores the entry again, so the fail-safe of the cache alone would keep a known true for as
        // long as the checks keep failing: a gallery cut off for good would stay "available". The time of the last
        // answer ends it a day after the gallery last answered, however many checks fail meanwhile
        var time = new ManualTimeProvider();
        var failing = false;
        var gallery = Gallery(_ => Volatile.Read(ref failing)
            ? new StubResponse(HttpStatusCode.ServiceUnavailable)
            : new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url, timeProvider: time);
        var token = TestContext.Current.CancellationToken;

        (await manager.IsAvailableAsync()).Should().BeTrue();

        Volatile.Write(ref failing, true);
        for (var hour = 1; hour < 24; hour++)
        {
            time.Advance(TimeSpan.FromHours(1));
            await _cache.ExpireAsync(AvailabilityCacheKey(gallery), token: token);

            (await manager.IsAvailableAsync()).Should().BeTrue($"the gallery answered {hour} hours ago");
        }

        time.Advance(TimeSpan.FromHours(1));
        await _cache.ExpireAsync(AvailabilityCacheKey(gallery), token: token);

        (await manager.IsAvailableAsync()).Should().BeFalse();

        // The check itself stops keeping the "available", not only the answer to the reader: the cache then holds
        // "unavailable". Waiting for it also lets a check that ended in the background finish before the test does
        await WaitForCachedAnswerAsync(_cache, AvailabilityCacheKey(gallery), expected: false);
    }

    [Fact]
    public async Task IsAvailableAsync_SlowCheckADayAfterTheLastAnswer_IsFalseWithinTheWait()
    {
        // In a closed network the check hangs until its deadline, and the cache answers its stale value while the check
        // runs on. An "available" a day after the gallery last answered is not given out on that path either
        var time = new ManualTimeProvider();
        var slow = false;
        var gallery = Gallery(_ => Volatile.Read(ref slow)
            ? new StubResponse(HttpStatusCode.ServiceUnavailable).After(TimeSpan.FromSeconds(3))
            : new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url, timeProvider: time);
        var token = TestContext.Current.CancellationToken;

        (await manager.IsAvailableAsync()).Should().BeTrue();

        Volatile.Write(ref slow, true);
        time.Advance(TimeSpan.FromDays(1));
        await _cache.ExpireAsync(AvailabilityCacheKey(gallery), token: token);
        var checkEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _cache.Events.BackgroundFactorySuccess += (_, _) => checkEnded.TrySetResult();
        _cache.Events.BackgroundFactoryError += (_, _) => checkEnded.TrySetResult();

        var watch = Stopwatch.StartNew();
        (await manager.IsAvailableAsync()).Should().BeFalse();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));

        // The check goes on in the background: the test ends after it, not under it with the cache disposed
        await checkEnded.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
        (await manager.IsAvailableAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task IsAvailableAsync_SlowFailedCheckWithAvailableKnown_IsThrottledToo()
    {
        // A failed check slower than the 200 ms the reader waits for ends in the background: the throttle of the
        // fail-safe has to hold there as well, or every reader starts a new check while the gallery hangs
        var failing = false;
        var gallery = Gallery(_ => failing
            ? new StubResponse(HttpStatusCode.BadGateway).After(TimeSpan.FromSeconds(1))
            : new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url);

        (await manager.IsAvailableAsync()).Should().BeTrue();

        failing = true;
        var refreshFailed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _cache.Events.BackgroundFactorySuccess += (_, _) => refreshFailed.TrySetResult();
        _cache.Events.BackgroundFactoryError += (_, _) => refreshFailed.TrySetResult();
        await _cache.ExpireAsync(AvailabilityCacheKey(gallery), token: TestContext.Current.CancellationToken);

        (await manager.IsAvailableAsync()).Should().BeTrue();
        await refreshFailed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        gallery.CallCount.Should().Be(2);

        (await manager.IsAvailableAsync()).Should().BeTrue();
        gallery.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task IsAvailableAsync_GalleryAnswersWithUnavailableKnown_BecomesTrue()
    {
        var failing = true;
        var gallery = Gallery(_ => failing
            ? new StubResponse(HttpStatusCode.BadGateway)
            : new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url);

        (await manager.IsAvailableAsync()).Should().BeFalse();

        failing = false;
        await _cache.ExpireAsync(AvailabilityCacheKey(gallery), token: TestContext.Current.CancellationToken);

        // The check may outlast the 200 ms the reader waits for it: the answer then comes with a later call
        var deadline = DateTime.UtcNow.AddSeconds(10);
        bool available;
        do
        {
            available = await manager.IsAvailableAsync();
            if (!available)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
        }
        while (!available && DateTime.UtcNow < deadline);

        available.Should().BeTrue();
    }

    [Fact]
    public async Task IsAvailableAsync_ExpiredAnswerAndSlowCheck_ReturnsTheAnswerWithinTheWait()
    {
        var slow = false;
        var gallery = Gallery(_ => slow
            ? new StubResponse(HttpStatusCode.OK, Page).After(TimeSpan.FromSeconds(3))
            : new StubResponse(HttpStatusCode.OK, Page));
        var manager = CreateManager(gallery.Url);

        (await manager.IsAvailableAsync()).Should().BeTrue();

        slow = true;
        await _cache.ExpireAsync(AvailabilityCacheKey(gallery), token: TestContext.Current.CancellationToken);
        var checkEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _cache.Events.BackgroundFactorySuccess += (_, _) => checkEnded.TrySetResult();
        _cache.Events.BackgroundFactoryError += (_, _) => checkEnded.TrySetResult();

        // The check holds the lock of the entry until it ends; a second reader must not wait for that
        var watch = Stopwatch.StartNew();
        (await Task.WhenAll(manager.IsAvailableAsync(), manager.IsAvailableAsync())).Should().AllBeEquivalentTo(true);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));

        // The check goes on in the background: the test ends after it, not under it with the cache disposed
        await checkEnded.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task IsAvailableAsync_FailedChecksWithNothingKnown_StayOnTheNodeThatChecked()
    {
        // In SaaS one process that cannot reach the gallery must not show it as unavailable on every node, also after
        // its second failed check: the other node, sharing the distributed cache, asks the gallery itself
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var first = CreateNodeCache(distributed);
        using var second = CreateNodeCache(distributed);
        var failing = true;
        var gallery = Gallery(_ => failing
            ? new StubResponse(HttpStatusCode.BadGateway)
            : new StubResponse(HttpStatusCode.OK, Page));
        var firstManager = CreateManager(gallery.Url, cache: first);

        (await firstManager.IsAvailableAsync()).Should().BeFalse();

        var key = AvailabilityCacheKey(gallery);
        await first.ExpireAsync(key, token: TestContext.Current.CancellationToken);
        (await firstManager.IsAvailableAsync()).Should().BeFalse();
        await WaitForCachedAnswerAsync(first, key, expected: false);
        gallery.CallCount.Should().Be(2);

        failing = false;
        (await CreateManager(gallery.Url, cache: second).IsAvailableAsync()).Should().BeTrue();
        gallery.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task IsAvailableAsync_LocalFalseAndATrueOfAnotherNode_FailedCheckKeepsTheTrue()
    {
        // A node that failed with nothing known keeps its "unavailable" to itself; another node has since put an
        // "available" into the distributed cache, which has expired there but is kept by its fail-safe. When the node's
        // own "unavailable" has expired too and its check fails, the "available" of the last day wins
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var first = CreateNodeCache(distributed);
        using var second = CreateNodeCache(distributed);
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.BadGateway));
        var firstManager = CreateManager(gallery.Url, cache: first);
        var key = AvailabilityCacheKey(gallery);
        var token = TestContext.Current.CancellationToken;

        (await firstManager.IsAvailableAsync()).Should().BeFalse();

        // The other node's answer, already past its duration in the distributed cache, and the node's own minute over
        await second.SetAsync(key, new OFormRequestManager.AvailabilityAnswer(true, DateTimeOffset.UtcNow), options => options
            .SetDuration(TimeSpan.FromMilliseconds(1))
            .SetFailSafe(true, TimeSpan.FromDays(1)), token);
        await first.ExpireAsync(key, options => options.SkipDistributedCacheWrite = true, token);
        await Task.Delay(TimeSpan.FromMilliseconds(50), token);

        // The failed check keeps the "available", whether it ends within the 200 ms wait or in the background: what
        // holds is the answer the node caches after it, not which path the first reader took
        await firstManager.IsAvailableAsync();
        await WaitForCachedAnswerAsync(first, key, expected: true);
        (await firstManager.IsAvailableAsync()).Should().BeTrue();
        gallery.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task IsAvailableAsync_SlowCheckWithLocalFalseAndATrueOfAnotherNode_ReaderGetsTheLocalFalse()
    {
        // The window the remarks name: a node holds its own expired "unavailable", another node's "available" of the
        // last day is in the distributed cache, and the check outlasts the 200 ms wait. The reader of that wait gets
        // the node's own "unavailable"; the check then keeps the other node's "available"
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var first = CreateNodeCache(distributed);
        using var second = CreateNodeCache(distributed);
        var slow = false;
        var gallery = Gallery(_ => Volatile.Read(ref slow)
            ? new StubResponse(HttpStatusCode.BadGateway).After(TimeSpan.FromSeconds(3))
            : new StubResponse(HttpStatusCode.BadGateway));
        var firstManager = CreateManager(gallery.Url, cache: first);
        var key = AvailabilityCacheKey(gallery);
        var token = TestContext.Current.CancellationToken;

        (await firstManager.IsAvailableAsync()).Should().BeFalse();

        await second.SetAsync(key, new OFormRequestManager.AvailabilityAnswer(true, DateTimeOffset.UtcNow), options => options
            .SetDuration(TimeSpan.FromMilliseconds(1))
            .SetFailSafe(true, TimeSpan.FromDays(1)), token);
        await first.ExpireAsync(key, options => options.SkipDistributedCacheWrite = true, token);
        await Task.Delay(TimeSpan.FromMilliseconds(50), token);
        Volatile.Write(ref slow, true);
        var checkEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Events.BackgroundFactorySuccess += (_, _) => checkEnded.TrySetResult();
        first.Events.BackgroundFactoryError += (_, _) => checkEnded.TrySetResult();

        var watch = Stopwatch.StartNew();
        (await firstManager.IsAvailableAsync()).Should().BeFalse();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));

        await checkEnded.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
        await WaitForCachedAnswerAsync(first, key, expected: true);
    }

    [Theory]
    [InlineData(23, false, true)]
    [InlineData(24, false, false)]
    [InlineData(23, true, true)]
    [InlineData(24, true, false)]
    public async Task IsAvailableAsync_RestartedNodeAndATrueInTheDistributedCache_KeepsItForTheDay(int hours, bool slowCheck, bool expected)
    {
        // A node that starts with an empty memory (a restart, a new pod) while the distributed cache holds an expired
        // "available" of another node: a failed check, fast or slower than the 200 ms wait, keeps that answer for a
        // day after the gallery last answered, and not after it
        var time = new ManualTimeProvider();
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var writer = CreateNodeCache(distributed);
        using var restarted = CreateNodeCache(distributed);
        var gallery = Gallery(_ => slowCheck
            ? new StubResponse(HttpStatusCode.BadGateway).After(TimeSpan.FromSeconds(3))
            : new StubResponse(HttpStatusCode.BadGateway));
        var key = AvailabilityCacheKey(gallery);
        var token = TestContext.Current.CancellationToken;

        await writer.SetAsync(key, new OFormRequestManager.AvailabilityAnswer(true, time.GetUtcNow()), options => options
            .SetDuration(TimeSpan.FromMilliseconds(1))
            .SetFailSafe(true, TimeSpan.FromDays(1)), token);
        await Task.Delay(TimeSpan.FromMilliseconds(50), token);
        time.Advance(TimeSpan.FromHours(hours));
        var checkEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        restarted.Events.FactorySuccess += (_, _) => checkEnded.TrySetResult();
        restarted.Events.BackgroundFactorySuccess += (_, _) => checkEnded.TrySetResult();
        restarted.Events.BackgroundFactoryError += (_, _) => checkEnded.TrySetResult();

        var watch = Stopwatch.StartNew();
        (await CreateManager(gallery.Url, cache: restarted, timeProvider: time).IsAvailableAsync()).Should().Be(expected);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));

        // The check ends before the test does, not under it with the cache disposed. For a fast check the cache then
        // holds what the day allows; a slow one is pinned by the answer within the wait only
        await checkEnded.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
        await WaitForCachedAnswerAsync(restarted, key, expected);
    }

    [Fact]
    public async Task IsAvailableAsync_TwoReadersOnARestartedNodeDuringASlowCheck_BothKeepTheTrue()
    {
        // The expired "available" is only in the distributed cache: the second reader waits for the check of the first one
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var writer = CreateNodeCache(distributed);
        using var restarted = CreateNodeCache(distributed);
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.BadGateway).After(TimeSpan.FromSeconds(3)));
        var token = TestContext.Current.CancellationToken;
        await writer.SetAsync(AvailabilityCacheKey(gallery), new OFormRequestManager.AvailabilityAnswer(true, DateTimeOffset.UtcNow), options => options
            .SetDuration(TimeSpan.FromMilliseconds(1))
            .SetFailSafe(true, TimeSpan.FromDays(1)), token);
        await Task.Delay(TimeSpan.FromMilliseconds(50), token);
        var manager = CreateManager(gallery.Url, cache: restarted);

        var watch = Stopwatch.StartNew();
        var answers = await Task.WhenAll(manager.IsAvailableAsync(), manager.IsAvailableAsync());

        watch.Elapsed.Should().BeGreaterThan(TimeSpan.FromSeconds(2));
        answers.Should().AllBeEquivalentTo(true);
        gallery.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task IsAvailableAsync_TrueOfAnotherNode_EndsTheLocalFalseBeforeItsMinute()
    {
        // A process that failed its check keeps "unavailable" to itself for a minute. When another process gets an
        // answer of the catalog page, its "available" goes into the distributed cache and its notification through the backplane ends that
        // minute: the first process answers "available" at once, without asking the gallery again
        var hub = new HeldBackplaneHub();
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var first = CreateNodeCache(distributed, hub);
        using var second = CreateNodeCache(distributed, hub);
        var answering = false;
        var gallery = Gallery(_ => Volatile.Read(ref answering)
            ? new StubResponse(HttpStatusCode.OK, Page)
            : new StubResponse(HttpStatusCode.BadGateway));
        var firstManager = CreateManager(gallery.Url, cache: first);

        (await firstManager.IsAvailableAsync()).Should().BeFalse();

        Volatile.Write(ref answering, true);
        (await CreateManager(gallery.Url, cache: second).IsAvailableAsync()).Should().BeTrue();

        (await firstManager.IsAvailableAsync()).Should().BeTrue();
        gallery.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task IsAvailableAsync_TrueOfAnotherNodeDuringTheLocalCheck_EndsItsFalseWhenItArrives()
    {
        // Two processes check at almost the same moment: the second gets an answer of the page and writes "available" while the
        // first is still waiting for the gallery, which then fails it. Until the notification of the "available"
        // arrives, the first process answers its own "unavailable"; when it arrives, after that "unavailable" was
        // stored, it still ends it, and the first process answers "available" without asking the gallery again
        var hub = new HeldBackplaneHub();
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var first = CreateNodeCache(distributed, hub);
        using var second = CreateNodeCache(distributed, hub);
        var requests = 0;
        var gallery = Gallery(_ => Interlocked.Increment(ref requests) == 1
            ? new StubResponse(HttpStatusCode.BadGateway).After(TimeSpan.FromSeconds(2))
            : new StubResponse(HttpStatusCode.OK, Page));
        var firstManager = CreateManager(gallery.Url, cache: first);
        var token = TestContext.Current.CancellationToken;

        hub.Hold = true;
        var firstCheck = firstManager.IsAvailableAsync();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (Volatile.Read(ref requests) == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, token);
        }

        (await CreateManager(gallery.Url, cache: second).IsAvailableAsync()).Should().BeTrue();
        (await firstCheck.WaitAsync(TimeSpan.FromSeconds(10), token)).Should().BeFalse();
        (await firstManager.IsAvailableAsync()).Should().BeFalse();

        hub.Hold = false;
        await hub.DeliverHeldAsync();

        (await firstManager.IsAvailableAsync()).Should().BeTrue();
        gallery.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task IsAvailableAsync_SlowFailedCheckWithUnavailableKnown_StaysOnTheNodeThatChecked()
    {
        // The same as above when the failed check outlasts the 200 ms the reader waits for and ends in the background:
        // the options the check sets for "unavailable" must hold on that path too
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var first = CreateNodeCache(distributed);
        using var second = CreateNodeCache(distributed);
        var mode = "fail";
        var gallery = Gallery(_ => mode switch
        {
            "fail" => new StubResponse(HttpStatusCode.BadGateway),
            "slow" => new StubResponse(HttpStatusCode.BadGateway).After(TimeSpan.FromSeconds(3)),
            _ => new StubResponse(HttpStatusCode.OK, Page)
        });
        var firstManager = CreateManager(gallery.Url, cache: first);

        (await firstManager.IsAvailableAsync()).Should().BeFalse();

        mode = "slow";
        var checkEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Events.BackgroundFactorySuccess += (_, _) => checkEnded.TrySetResult();
        await first.ExpireAsync(AvailabilityCacheKey(gallery), token: TestContext.Current.CancellationToken);

        // The expired `false` comes within the wait, well before the slow check could give a new one
        var watch = Stopwatch.StartNew();
        (await firstManager.IsAvailableAsync()).Should().BeFalse();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
        await checkEnded.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        gallery.CallCount.Should().Be(2);

        mode = "answer";
        (await CreateManager(gallery.Url, cache: second).IsAvailableAsync()).Should().BeTrue();
        gallery.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task IsAvailableAsync_GalleryAddressWithUserInfo_LogsTheAddressWithoutIt()
    {
        // A configured address with a password in it reaches the catalog page; the warning of the manager about the
        // page names the address without that password
        var logs = new RecordingLoggerProvider();
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.Forbidden));
        var manager = CreateManager(gallery.Url, loggerProvider: logs,
            settings: new() { [DomainKey] = gallery.Url.Replace("http://", "http://user:secret@", StringComparison.Ordinal) + CatalogPath });

        (await manager.IsAvailableAsync()).Should().BeFalse();

        var managerWarnings = logs.Entries.Where(entry => entry.Category == typeof(OFormRequestManager).FullName && entry.Level == LogLevel.Warning).ToList();
        managerWarnings.Should().ContainSingle(entry => Regex.IsMatch(entry.Message, @"^The check of the template gallery got 403 from http\S+$"));
        managerWarnings.Should().NotContain(entry => entry.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task IsAvailableAsync_CheckKeepsFailing_LogsTheFailureOncePerKind()
    {
        // The check of a gallery that keeps refusing runs again every minute in every process: its warning is logged
        // on the first failed check, not on each, and a failure of another kind is logged at once
        var logs = new RecordingLoggerProvider();
        var dropped = false;
        var gallery = Gallery(_ => Volatile.Read(ref dropped)
            ? StubResponse.TransportFault()
            : new StubResponse(HttpStatusCode.Forbidden));
        var manager = CreateManager(gallery.Url, loggerProvider: logs);
        var key = AvailabilityCacheKey(gallery);
        var token = TestContext.Current.CancellationToken;

        (await manager.IsAvailableAsync()).Should().BeFalse();
        await _cache.ExpireAsync(key, token: token);
        (await manager.IsAvailableAsync()).Should().BeFalse();

        Volatile.Write(ref dropped, true);
        await _cache.ExpireAsync(key, token: token);
        (await manager.IsAvailableAsync()).Should().BeFalse();
        await _cache.ExpireAsync(key, token: token);
        (await manager.IsAvailableAsync()).Should().BeFalse();

        gallery.CallCount.Should().Be(4);
        var managerWarnings = logs.Entries.Where(entry => entry.Category == typeof(OFormRequestManager).FullName && entry.Level == LogLevel.Warning).ToList();
        managerWarnings.Count(entry => Regex.IsMatch(entry.Message, @"^The check of the template gallery got 403 from http\S+$")).Should().Be(1);
        managerWarnings.Count(entry => entry.Message == "The check of the template gallery could not reach it or read its answer").Should().Be(1);
    }

    [Fact]
    public async Task IsAvailableAsync_ReadersDuringACheck_WaitForItAndShareItsAnswer()
    {
        // Readers that arrive while a check runs, with nothing known, wait for that check under the lock of the cache
        // instead of starting their own. Two dead DNS servers in front of a working one cost 8 seconds in Docker
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.OK, Page).After(TimeSpan.FromSeconds(8.5)));
        var manager = CreateManager(gallery.Url);

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => manager.IsAvailableAsync()));

        answers.Should().AllBeEquivalentTo(true);
        gallery.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task IsAvailableAsync_SlowCheckWithLocalFalseAndAFreshTrueOfAnotherNode_ReaderGetsTheTrue()
    {
        // A node holds its own expired "unavailable", and another node's "available" is still fresh in the distributed
        // cache, within its 10 minutes. The reader does not wait for a check: the cache answers the distributed
        // "available"
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var first = CreateNodeCache(distributed);
        using var second = CreateNodeCache(distributed);
        var slow = false;
        var gallery = Gallery(_ => Volatile.Read(ref slow)
            ? new StubResponse(HttpStatusCode.BadGateway).After(TimeSpan.FromSeconds(3))
            : new StubResponse(HttpStatusCode.BadGateway));
        var firstManager = CreateManager(gallery.Url, cache: first);
        var key = AvailabilityCacheKey(gallery);
        var token = TestContext.Current.CancellationToken;

        (await firstManager.IsAvailableAsync()).Should().BeFalse();

        await second.SetAsync(key, new OFormRequestManager.AvailabilityAnswer(true, DateTimeOffset.UtcNow), options => options
            .SetDuration(TimeSpan.FromMinutes(10))
            .SetFailSafe(true, TimeSpan.FromDays(1)), token);
        await first.ExpireAsync(key, options => options.SkipDistributedCacheWrite = true, token);
        Volatile.Write(ref slow, true);

        var watch = Stopwatch.StartNew();
        (await firstManager.IsAvailableAsync()).Should().BeTrue();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
        gallery.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task FailureLogMark_CacheThatThrows_LeavesTheGalleryFailureAndLogsIt()
    {
        // A distributed cache that throws, with a cache set to rethrow its exceptions: the mark that throttles the log
        // cannot be read or written, and the gallery failure is still answered with 502 and false, and logged
        var logs = new RecordingLoggerProvider();
        using var cache = CreateNodeCache(new ThrowingDistributedCache());
        cache.DefaultEntryOptions.ReThrowDistributedCacheExceptions = true;
        var gallery = Gallery(_ => new StubResponse(HttpStatusCode.Forbidden));
        var manager = CreateManager(gallery.Url, cache: cache, loggerProvider: logs);

        await AssertGalleryUnavailableAsync(manager, FileAt(gallery.Url));

        var managerWarnings = logs.Entries.Where(entry => entry.Category == typeof(OFormRequestManager).FullName && entry.Level == LogLevel.Warning).ToList();
        managerWarnings.Should().ContainSingle(entry => Regex.IsMatch(entry.Message, @"^The template gallery answered 403 for the file http\S+$"));
    }

    [Fact]
    public async Task FusionCache_DistributedCacheThatThrows_IsNotRethrownWithTheOptionsOfTheServices()
    {
        // The options AddHybridCache registers leave ReThrowDistributedCacheExceptions at its default: a Redis that is
        // down does not reach the caller of TryGetAsync and SetAsync, and the value stays in the memory level
        using var cache = CreateNodeCache(new ThrowingDistributedCache());
        var token = TestContext.Current.CancellationToken;

        await cache.SetAsync("mark", true, options => options.SetDuration(TimeSpan.FromMinutes(5)), token);
        var mark = await cache.TryGetAsync<bool>("mark", token: token);

        mark.HasValue.Should().BeTrue();
    }

    private static string AvailabilityCacheKey(HttpStub gallery)
    {
        return OFormRequestManager.GetAvailabilityCacheKey(gallery.Url + CatalogPath);
    }

    /// <summary>
    /// The address of a template file under the trusted address of <paramref name="host"/>, as the catalog names one.
    /// </summary>
    private static string FileAt(string host, string ext = ".pdf")
    {
        return $"{host}{FilesPath}en/{ext.TrimStart('.')}/1{ext}";
    }

    private static async Task WaitForCachedAnswerAsync(IFusionCache cache, string key, bool expected)
    {
        var token = TestContext.Current.CancellationToken;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        MaybeValue<OFormRequestManager.AvailabilityAnswer> answer;

        do
        {
            answer = await cache.TryGetAsync<OFormRequestManager.AvailabilityAnswer>(key, options => options.AllowStaleOnReadOnly = false, token);
            if (answer.HasValue && answer.Value.Available == expected)
            {
                return;
            }

            await Task.Delay(100, token);
        }
        while (DateTime.UtcNow < deadline);

        var seen = answer.HasValue ? answer.Value.Available.ToString() : "nothing";
        throw new TimeoutException($"The gallery availability cache did not store {expected}; the last read gave {seen}.");
    }

    private static FusionCache CreateNodeCache(IDistributedCache distributed, HeldBackplaneHub? backplane = null)
    {
        var cache = new FusionCache(new FusionCacheOptions
        {
            DistributedCacheKeyModifierMode = CacheKeyModifierMode.None,
            DefaultEntryOptions = new FusionCacheEntryOptions
            {
                Duration = TimeSpan.MaxValue,
                LockTimeout = TimeSpan.FromSeconds(5),
                FactoryHardTimeout = TimeSpan.FromSeconds(5)
            }
        });
        cache.SetupDistributedCache(distributed, new FusionCacheSystemTextJsonSerializer());
        if (backplane is not null)
        {
            cache.SetupBackplane(backplane.CreateBackplane());
        }

        return cache;
    }

    private HttpStub Gallery(Func<StubRequest, StubResponse> respond)
    {
        var stub = new HttpStub(respond);
        _stubs.Add(stub);

        return stub;
    }

    private TruncatingServer Truncating(bool stall = false)
    {
        var server = new TruncatingServer(stall);
        _rawServers.Add(server);

        return server;
    }

    private RawFileServer RawFile(string head, long? contentLength, long padding, bool stall, byte paddingByte = 0)
    {
        var server = new RawFileServer(head, contentLength, padding, stall, paddingByte);
        _rawServers.Add(server);

        return server;
    }

    private RetryAfterServer RetryAfter(int seconds)
    {
        var server = new RetryAfterServer(seconds);
        _rawServers.Add(server);

        return server;
    }

    private ScriptedServer Scripted(Func<HttpStatusCode?> answer)
    {
        var server = new ScriptedServer(answer);
        _rawServers.Add(server);

        return server;
    }

    private RedirectServer Redirect(string location)
    {
        var server = new RedirectServer(location);
        _rawServers.Add(server);

        return server;
    }

    private HttpStub Unreachable()
    {
        var stub = HttpStub.Unreachable();
        _stubs.Add(stub);

        return stub;
    }

    /// <param name="host">
    /// The host of the gallery: the manager checks its <c>/catalog</c> page and trusts the files under its <c>/files/</c>
    /// path; <c>null</c> configures no gallery.
    /// </param>
    /// <param name="clientTimeout">The timeout of the HTTP client, shorter than the manager's own to test it quickly.</param>
    /// <param name="primaryHandler">A handler in place of the network, for a fault the stubs cannot produce.</param>
    /// <param name="downloadTimeout">The download deadline in place of the manager's 30 seconds.</param>
    /// <param name="probeTimeout">The deadline of the availability check in place of the manager's 10 seconds.</param>
    /// <param name="loggerProvider">Where the logs of the services (Polly's among them) go; none by default.</param>
    /// <param name="registerPipelines">
    /// <c>false</c> registers the registry without the pipelines of the gallery, as a host that does not call
    /// AddTemplateGalleryPipelines has it: the deadlines are then the manager's own, and the download client has no
    /// retries and no breaker.
    /// </param>
    /// <param name="retryDelay">The first wait before a retry of the download; 50 ms by default, so retries stay quick.</param>
    /// <param name="attemptTimeout">The timeout of one request of the download in place of the manager's 10 seconds.</param>
    /// <param name="timeProvider">The clock of the availability check in place of the system's.</param>
    /// <param name="onlyWorkingClient">
    /// The only client name that reaches the network; every other client of the factory fails, except the gallery's own
    /// when <paramref name="registerPipelines"/> is <c>true</c>, which keeps the handler AddTemplateGalleryPipelines gives it.
    /// </param>
    /// <param name="settings">Configuration values in place of the ones <paramref name="host"/> gives; a <c>null</c> value removes one.</param>
    private OFormRequestManager CreateManager(string? host, TimeSpan? clientTimeout = null, IFusionCache? cache = null,
        Func<HttpMessageHandler>? primaryHandler = null, TimeSpan? downloadTimeout = null, TimeSpan? probeTimeout = null,
        ILoggerProvider? loggerProvider = null, bool registerPipelines = true, TimeSpan? retryDelay = null, TimeSpan? attemptTimeout = null,
        string? onlyWorkingClient = null, TimeProvider? timeProvider = null, Dictionary<string, string?>? settings = null)
    {
        var services = new ServiceCollection();

        if (registerPipelines)
        {
            services.AddTemplateGalleryPipelines(downloadTimeout, probeTimeout, retryDelay ?? TimeSpan.FromMilliseconds(50), attemptTimeout);
        }
        else
        {
            services.AddResiliencePipelineRegistry<string>();
        }

        if (loggerProvider is not null)
        {
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(loggerProvider));
        }

        if (onlyWorkingClient is not null)
        {
            services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() =>
                new ThrowingHandler(new HttpRequestException("not the client the test allows"))));
        }

        // The check asks with the standard client without cookies, the download with the gallery's own
        foreach (var name in new[] { Options.DefaultName, OFormRequestManager.NoCookieHttpClientName, OFormRequestManager.HttpClientName })
        {
            var builder = services.AddHttpClient(name, client =>
            {
                if (clientTimeout is { } timeout)
                {
                    client.Timeout = timeout;
                }
            });

            if (primaryHandler is not null)
            {
                builder.ConfigurePrimaryHttpMessageHandler(primaryHandler);
            }
            else if (name == onlyWorkingClient)
            {
                builder.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler());
            }
        }

        var provider = services.BuildServiceProvider();
        _services.Add(provider);

        var values = new Dictionary<string, string?>
        {
            [DomainKey] = host is null ? null : host + CatalogPath,
            [TrustedUrlKey] = host is null ? null : host + FilesPath
        };

        if (settings is not null)
        {
            foreach (var (key, value) in settings)
            {
                values[key] = value;
            }
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var logger = loggerProvider is null ? NullLogger<OFormRequestManager>.Instance : provider.GetRequiredService<ILogger<OFormRequestManager>>();

        return new OFormRequestManager(logger, configuration, provider.GetRequiredService<IHttpClientFactory>(), cache ?? _cache,
            provider.GetRequiredService<ResiliencePipelineRegistry<string>>(), provider.GetRequiredService<IOptions<TelemetryOptions>>(), timeProvider);
    }

    private static async Task AssertGalleryUnavailableAsync(OFormRequestManager manager, string formUrl, string ext = ".pdf")
    {
        var exception = await Assert.ThrowsAsync<CustomHttpException>(() => manager.Get(formUrl, ext));

        exception.StatusCode.Should().Be((int)HttpStatusCode.BadGateway);
    }

    /// <summary>
    /// A backplane in memory shared by the node caches of a test. While <see cref="Hold"/> is set it keeps the
    /// messages until <see cref="DeliverHeldAsync"/>, so a test can let a notification arrive after a later write.
    /// </summary>
    private sealed class ThrowingDistributedCache : IDistributedCache
    {
        public byte[]? Get(string key) => throw Down();

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw Down();

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw Down();

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => throw Down();

        public void Refresh(string key) => throw Down();

        public Task RefreshAsync(string key, CancellationToken token = default) => throw Down();

        public void Remove(string key) => throw Down();

        public Task RemoveAsync(string key, CancellationToken token = default) => throw Down();

        private static InvalidOperationException Down() => new("The distributed cache is down");
    }

    private sealed class HeldBackplaneHub
    {
        private readonly List<BackplaneSubscriptionOptions> _subscribers = [];
        private readonly ConcurrentQueue<BackplaneMessage> _held = new();

        public bool Hold { get; set; }

        public IFusionCacheBackplane CreateBackplane()
        {
            return new Backplane(this);
        }

        public async Task DeliverHeldAsync()
        {
            while (_held.TryDequeue(out var message))
            {
                await SendAsync(message);
            }
        }

        private async ValueTask SendAsync(BackplaneMessage message)
        {
            BackplaneSubscriptionOptions[] subscribers;
            lock (_subscribers)
            {
                subscribers = [.. _subscribers];
            }

            foreach (var subscriber in subscribers.Where(subscriber => subscriber.CacheInstanceId != message.SourceId))
            {
                if (subscriber.IncomingMessageHandlerAsync is { } handleAsync)
                {
                    await handleAsync(message);
                }
                else
                {
                    subscriber.IncomingMessageHandler?.Invoke(message);
                }
            }
        }

        private sealed class Backplane(HeldBackplaneHub hub) : IFusionCacheBackplane
        {
            private BackplaneSubscriptionOptions? _options;

            public void Subscribe(BackplaneSubscriptionOptions options)
            {
                _options = options;
                lock (hub._subscribers)
                {
                    hub._subscribers.Add(options);
                }

                options.ConnectHandler?.Invoke(new BackplaneConnectionInfo(false));
            }

            public ValueTask SubscribeAsync(BackplaneSubscriptionOptions options)
            {
                Subscribe(options);

                return ValueTask.CompletedTask;
            }

            public void Unsubscribe()
            {
                lock (hub._subscribers)
                {
                    hub._subscribers.Remove(_options!);
                }
            }

            public ValueTask UnsubscribeAsync()
            {
                Unsubscribe();

                return ValueTask.CompletedTask;
            }

            public void Publish(BackplaneMessage message, FusionCacheEntryOptions options, CancellationToken token = default)
            {
                PublishAsync(message, options, token).AsTask().GetAwaiter().GetResult();
            }

            public ValueTask PublishAsync(BackplaneMessage message, FusionCacheEntryOptions options, CancellationToken token = default)
            {
                if (hub.Hold)
                {
                    hub._held.Enqueue(message);

                    return ValueTask.CompletedTask;
                }

                return hub.SendAsync(message);
            }
        }
    }

    /// <summary>
    /// A clock the test moves by hand.
    /// </summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            return _now;
        }

        public void Advance(TimeSpan delta)
        {
            _now += delta;
        }
    }

    /// <summary>
    /// A logger provider that keeps every entry of every category with its level.
    /// </summary>
    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<(LogLevel Level, string Message, string Category)> _entries = new();

        public IReadOnlyCollection<(LogLevel Level, string Message, string Category)> Entries => _entries.ToArray();

        public ILogger CreateLogger(string categoryName)
        {
            return new Logger(_entries, categoryName);
        }

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<(LogLevel Level, string Message, string Category)> entries, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                entries.Enqueue((logLevel, formatter(state, exception), category));
            }
        }
    }

    /// <summary>
    /// A handler that throws the given exception on every request.
    /// </summary>
    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromException<HttpResponseMessage>(exception);
        }
    }

    /// <summary>
    /// A handler in place of the network that answers each request with <paramref name="answer"/>, for an address no
    /// stub can listen on, such as one on the default port.
    /// </summary>
    private sealed class AnsweringHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = answer(request);
            response.RequestMessage = request;

            return Task.FromResult(response);
        }
    }

    /// <summary>
    /// A server that writes its answers to the socket itself, for answers WireMock cannot give: its faults either answer
    /// in full or fail before the headers, and it always sends the length of the body.
    /// </summary>
    private abstract class RawServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stopped = new();
        private readonly CancellationToken _stoppedToken;
        private int _callCount;

        protected RawServer()
        {
            // The token is taken before the source can be disposed: a connection may still be served after that
            _stoppedToken = _stopped.Token;
            _listener.Start();
            _ = Task.Run(AcceptAsync);
        }

        public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public int CallCount => Volatile.Read(ref _callCount);

        public void Dispose()
        {
            _stopped.Cancel();
            _listener.Stop();
            _stopped.Dispose();
        }

        /// <summary>
        /// Writes the answer to a request whose headers have been read; <paramref name="stopped"/> ends with the test.
        /// </summary>
        protected abstract Task AnswerAsync(System.Net.Sockets.Socket connection, CancellationToken stopped);

        private async Task AcceptAsync()
        {
            while (true)
            {
                System.Net.Sockets.Socket connection;

                try
                {
                    connection = await _listener.AcceptSocketAsync();
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException)
                {
                    // The listener is stopped at the end of the test
                    return;
                }

                _ = Task.Run(() => ServeAsync(connection));
            }
        }

        private async Task ServeAsync(System.Net.Sockets.Socket connection)
        {
            using (connection)
            {
                try
                {
                    var request = new StringBuilder();
                    var buffer = new byte[4096];

                    while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                    {
                        var read = await connection.ReceiveAsync(buffer);
                        if (read == 0)
                        {
                            return;
                        }

                        request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                    }

                    Interlocked.Increment(ref _callCount);

                    await AnswerAsync(connection, _stoppedToken);

                    connection.Shutdown(SocketShutdown.Both);
                }
                catch (SocketException)
                {
                    // The client gave up first; the connection is gone either way
                }
                catch (OperationCanceledException)
                {
                    // The test is over: the stalled connection closes with the server
                }
            }
        }
    }

    /// <summary>
    /// A server that answers 200 with a Content-Length longer than the body it writes, then closes the connection: the
    /// gallery, or a proxy of a closed network, dropping the connection while the body is read. With <c>stall</c> it
    /// keeps the connection open instead and writes nothing more, a body that never ends.
    /// </summary>
    private sealed class TruncatingServer(bool stall) : RawServer
    {
        protected override async Task AnswerAsync(System.Net.Sockets.Socket connection, CancellationToken stopped)
        {
            await connection.SendAsync(Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 4096\r\n\r\n{\"data\":[{\"id\":1"));

            if (stall)
            {
                await Task.Delay(Timeout.Infinite, stopped);
            }
        }
    }

    /// <summary>
    /// A server that answers every request with 503 and a <c>Retry-After</c> of <paramref name="seconds"/>, a header
    /// the stubs of WireMock cannot send.
    /// </summary>
    private sealed class RetryAfterServer(int seconds) : RawServer
    {
        protected override async Task AnswerAsync(System.Net.Sockets.Socket connection, CancellationToken stopped)
        {
            await connection.SendAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 503 Service Unavailable\r\nRetry-After: {seconds}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
        }
    }

    /// <summary>
    /// A server that answers 200 with <paramref name="head"/> and then <paramref name="padding"/> bytes of
    /// <paramref name="paddingByte"/>, zero by default; a space keeps a JSON head valid JSON. With a
    /// <paramref name="contentLength"/> it announces that length whatever it writes; without one the body ends when the
    /// connection closes. With <paramref name="stall"/> it keeps the connection open after that and writes nothing more.
    /// </summary>
    private sealed class RawFileServer(string head, long? contentLength, long padding, bool stall, byte paddingByte = 0) : RawServer
    {
        protected override async Task AnswerAsync(System.Net.Sockets.Socket connection, CancellationToken stopped)
        {
            var length = contentLength is { } value ? $"Content-Length: {value}\r\n" : "Connection: close\r\n";
            await connection.SendAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\n{length}\r\n{head}"));

            var zeros = new byte[64 * 1024];
            Array.Fill(zeros, paddingByte);
            for (var left = padding; left > 0; left -= zeros.Length)
            {
                await connection.SendAsync(zeros.AsMemory(0, (int)Math.Min(left, zeros.Length)), stopped);
            }

            if (stall)
            {
                await Task.Delay(Timeout.Infinite, stopped);
            }
        }
    }

    /// <summary>
    /// A server whose every answer <paramref name="answer"/> decides: a status, with <see cref="Pdf"/> as the body of a
    /// 200, or <c>null</c>, which answers with bytes that are not HTTP: the client fails the request with an
    /// HttpRequestException, a failed request for the circuit breaker. It answers every request it reads, so the
    /// requests it counts are the attempts of the client, and it closes the connection after each answer, so no request
    /// meets a pooled one that is already closed.
    /// </summary>
    private sealed class ScriptedServer(Func<HttpStatusCode?> answer) : RawServer
    {
        protected override async Task AnswerAsync(System.Net.Sockets.Socket connection, CancellationToken stopped)
        {
            var text = answer() is { } status
                ? $"HTTP/1.1 {(int)status} {status}\r\nContent-Length: {(status == HttpStatusCode.OK ? Pdf.Length : 0)}\r\nConnection: close\r\n\r\n{(status == HttpStatusCode.OK ? Pdf : "")}"
                : "not an answer of HTTP\r\n\r\n";

            await connection.SendAsync(Encoding.ASCII.GetBytes(text));
        }
    }

    /// <summary>
    /// A server that answers every request with a 302 to <paramref name="location"/>, a header the stubs of WireMock
    /// cannot send.
    /// </summary>
    private sealed class RedirectServer(string location) : RawServer
    {
        protected override async Task AnswerAsync(System.Net.Sockets.Socket connection, CancellationToken stopped)
        {
            await connection.SendAsync(Encoding.ASCII.GetBytes(
                $"HTTP/1.1 302 Found\r\nLocation: {location}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
        }
    }
}
