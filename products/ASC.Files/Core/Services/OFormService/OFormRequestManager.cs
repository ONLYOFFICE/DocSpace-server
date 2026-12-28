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

namespace ASC.Files.Core.Services.OFormService;

[Singleton]
public class OFormRequestManager(
    ILogger<OFormRequestManager> logger,
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    IFusionCache cache,
    ResiliencePipelineRegistry<string> resiliencePipelineRegistry,
    TelemetryOptionsAccessor telemetryOptions,
    TimeProvider timeProvider = null)
{
    public const string DownloadPipelineName = "oform-gallery-download";
    public const string ProbePipelineName = "oform-gallery-probe";

    /// <summary>
    /// The client the download asks the host of the template files with: every request of it gets an attempt timeout,
    /// retries and a circuit breaker per host (<see cref="ConfigureHttpClientPipeline"/>), all inside the download
    /// deadline. It is a named client of its own for that policy of failures, which no standard client has; like
    /// customHttpClientNoCookie it keeps no cookies, so no tenant gets the cookies another tenant's download was given,
    /// and like customHttpClient it follows no redirect, so a host under the trusted address cannot send the server to
    /// another one. The availability check uses customHttpClientNoCookie: it is not retried, its answer is cached.
    /// </summary>
    /// <remarks>
    /// The breaker of a host is shared by every portal of the process. It opens on a failed request when at least 5
    /// requests to the host were made within 30 seconds and at least half of them failed: timed out, or failed before
    /// a valid answer (could not connect, lost the connection, got an answer that is not HTTP). While it is open (30 seconds), every creation from a template on that host answers 502 at once, while the
    /// availability check, which does not go through the breaker, may still answer a cached <c>true</c>. An error
    /// status of a template file, a 5xx included, is not a failure for the breaker, which counts it as an answered
    /// request: one broken template file must not fail the others on its host.
    /// </remarks>
    public const string HttpClientName = "templateGallery";

    public const string HttpClientPipelineName = "oform-gallery-http";

    /// <summary>
    /// The standard client the availability check asks with (AddStandardHttpClients): no retries, no cookies.
    /// </summary>
    public const string NoCookieHttpClientName = "customHttpClientNoCookie";

    /// <summary>
    /// How long one request of the download waits for the headers of its answer before it is retried.
    /// </summary>
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The first wait before a retry of the download; the next waits grow from it.
    /// </summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    private const int MaxRetryAttempts = 2;

    /// <summary>
    /// How long a gallery template is downloaded, its retries included: the editor page waits for the request that
    /// creates the file, so a gallery that does not answer must fail it rather than hold it for the 100 seconds of the
    /// client.
    /// </summary>
    public static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the availability check waits for the gallery: Docker's DNS asks up to 3 servers in turn, 4 seconds each
    /// (<c>maxExtDNS</c> and <c>extIOTimeout</c> in <c>resolver.go</c> of moby, CODE-ONLY), so two dead ones in front of a
    /// working one take 8 seconds.
    /// </summary>
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The largest template file the download accepts: the file is held in memory, so a proxy that answers with a large
    /// or endless body fails the download instead of filling the memory for the whole deadline.
    /// </summary>
    public const long MaxTemplateSize = 50L * 1024 * 1024;

    // The buffer of the file grows from at most this size, whatever length the gallery announces
    private const int MaxInitialBufferSize = 1024 * 1024;

    // A PDF reader looks for the PDF header in the first 1024 bytes of the file
    private const int SignatureLength = 1024;

    // What the log says for a refused address that does not parse, in place of the caller's text
    private const string NotAnAddress = "(not an absolute address)";

    // The events of Polly whose level the gallery's pipelines set: the manager logs a failure of the gallery itself
    private const string TimeoutEventName = "OnTimeout";
    private const string RetryEventName = "OnRetry";
    private const string CircuitOpenedEventName = "OnCircuitOpened";
    private const string ExecutionAttemptEventName = "ExecutionAttempt";

    // Marks the request for a template file: the breaker takes its error status as an answered request, not a failure
    private static readonly HttpRequestOptionsKey<bool> _fileRequestKey = new("ASC.Files.TemplateGallery.FileRequest");

    /// <summary>
    /// How often a failure of the gallery of one kind is logged while it lasts.
    /// </summary>
    public static readonly TimeSpan FailureLogInterval = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan _availableDuration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long "unavailable" is kept, and how long a known "available" is kept after a failed check before the gallery
    /// is asked again.
    /// </summary>
    private static readonly TimeSpan _unavailableDuration = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan _availabilityFailSafe = TimeSpan.FromDays(1);

    /// <summary>
    /// How long the cache waits for the check with nothing known: above <see cref="ProbeTimeout"/>, so the check ends by
    /// its own deadline, not by the 5 seconds of the cache's default.
    /// </summary>
    private static readonly TimeSpan _availabilityHardTimeout = ProbeTimeout + TimeSpan.FromSeconds(1);

    private static readonly byte[] _pdfSignature = "%PDF-"u8.ToArray();

    // DOCX, XLSX and PPTX are ZIP packages
    private static readonly byte[] _zipSignature = [0x50, 0x4B, 0x03, 0x04];

    // The clock of the availability check; a test passes its own
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    // Checked once: a bad address is logged when the manager is created, not on every request
    private readonly Uri _domain = ParseAddress(configuration["files:oform:domain"], logger.WarningOFormGalleryAddress);

    // Empty, it switches the gallery off; with a domain configured, that is logged once as well
    private readonly Uri _trustedUrl = ParseTrustedAddress(configuration["files:oform:domain"], configuration["files:oform:trustedUrl"], logger);

    /// <summary>
    /// Downloads the gallery template file at <paramref name="formUrl"/> in the format <paramref name="ext"/>.
    /// </summary>
    /// <exception cref="ItemNotFoundException">
    /// No trusted address of the template files is configured, or the host of the file answered 404 or 410.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="formUrl"/> does not lie under the trusted address of the template files or does not name a file
    /// of the format <paramref name="ext"/> (<see cref="TryGetTrustedFile"/>); no request is made.
    /// </exception>
    /// <exception cref="CustomHttpException">
    /// 502: the host of the file cannot be reached, dropped the connection, did not answer in time, answered with
    /// another error status or with a redirect, which is not followed, has an open circuit (<see cref="HttpClientName"/>), or
    /// returned a file larger than <see cref="MaxTemplateSize"/>, a PDF without a PDF header in its first 1024 bytes or a
    /// DOCX, XLSX or PPTX file without a ZIP signature.
    /// </exception>
    /// <remarks>
    /// The download deadline (<see cref="DownloadTimeout"/>) is the outermost strategy: the retries of the client
    /// (<see cref="HttpClientName"/>) run inside it, so they never hold the editor longer than that.
    /// </remarks>
    public async Task<Stream> Get(string formUrl, string ext)
    {
        if (_trustedUrl is null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
        }

        if (!TryGetTrustedFile(formUrl, ext, out var fileUri))
        {
            // The templates team may move its files: a refused address on the trusted host is what shows that the
            // trusted address of the configuration has to follow. Any caller can send any other address, so those are
            // throttled apart and do not hide it. A file under the trusted address in another format than the title's
            // is the caller's own mismatch, which says nothing of the trusted address: it has a mark of its own too
            var refused = Uri.TryCreate(formUrl, UriKind.Absolute, out var address) && IsHttp(address) ? address : null;
            if (TryGetTrustedFile(formUrl, Path.GetExtension(refused?.AbsolutePath), out _))
            {
                // Without the extension of the title, which is the caller's text as well
                if (await IsFirstFailureOfIntervalAsync("refused-extension"))
                {
                    logger.InformationOFormGalleryOtherExtension(WithoutQuery(refused));
                }
            }
            else if (await IsFirstFailureOfIntervalAsync(IsOnTrustedHost(refused) ? "refused-trusted-host" : "refused-address"))
            {
                // The parts of the parsed address only: the text comes from the caller and could forge a line of the
                // log. A rooted path parses as a file address on Linux: that is not an address the server would ask
                logger.WarningOFormGalleryRefusedAddress(WithoutQuery(refused) ?? NotAnAddress);
            }

            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(formUrl));
        }

        try
        {
            return await GetPipeline(DownloadPipelineName, DownloadTimeout).ExecuteAsync(token => DownloadAsync(fileUri, ext, token));
        }
        catch (Exception e) when (IsGalleryFailure(e))
        {
            if (await IsFirstFailureOfIntervalAsync("unreachable"))
            {
                logger.WarningOFormGalleryUnreachable(e);
            }

            throw GalleryUnavailable();
        }
        catch (Exception e) when (e is not CustomHttpException and not ItemNotFoundException)
        {
            logger.ErrorOFormGalleryDownloadFailed(e);

            throw;
        }
    }

    /// <summary>
    /// Whether <paramref name="formUrl"/> is a file under the trusted address of the template files, in the format
    /// <paramref name="ext"/>: an absolute address without user info, with the scheme, host and port of the trusted
    /// address, a path inside the trusted address's path, which counts as a folder, with no <c>..</c> segment once its
    /// escaped slashes are unescaped, and ending with the extension. The query is not compared and is kept.
    /// </summary>
    private bool TryGetTrustedFile(string formUrl, string ext, out Uri fileUri)
    {
        fileUri = null;

        if (string.IsNullOrEmpty(ext) || !Uri.TryCreate(formUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        // The parser has already resolved the dot segments, escaped ones too, but it keeps an escaped slash: in
        // "..%2f" the dot segment stays in the path it sends, and a host that unescapes the slash climbs out of the folder
        var path = uri.AbsolutePath;
        var segments = Uri.UnescapeDataString(path).Split('/', '\\');

        // The host as the parser keeps it, compared ordinally, not its IDN form: the parser lowercases ASCII letters and
        // drops a default port, so those spellings are the trusted address, while other letters (fullwidth) or a
        // trailing dot are another host here, whatever host their IDN form names
        var trusted = string.IsNullOrEmpty(uri.UserInfo)
                      && uri.Scheme == _trustedUrl.Scheme
                      && string.Equals(uri.Host, _trustedUrl.Host, StringComparison.Ordinal)
                      && uri.Port == _trustedUrl.Port
                      && path.StartsWith(TrustedFolder, StringComparison.Ordinal)
                      && !segments.Contains("..")
                      && path.EndsWith(ext, StringComparison.OrdinalIgnoreCase);

        if (trusted)
        {
            fileUri = uri;
        }

        return trusted;
    }

    /// <summary>
    /// The path of the trusted address as a folder: <c>/files</c> trusts <c>/files/form.pdf</c>, not <c>/filesX/form.pdf</c>.
    /// </summary>
    private string TrustedFolder => _trustedUrl.AbsolutePath.EndsWith('/') ? _trustedUrl.AbsolutePath : _trustedUrl.AbsolutePath + "/";

    /// <summary>
    /// Whether a refused address names the host of the trusted address, in whatever spelling.
    /// </summary>
    private bool IsOnTrustedHost(Uri address)
    {
        return address is not null && string.Equals(address.IdnHost, _trustedUrl.IdnHost, StringComparison.OrdinalIgnoreCase);
    }

    private async ValueTask<Stream> DownloadAsync(Uri fileUri, string ext, CancellationToken cancellationToken)
    {
        var httpClient = httpClientFactory.CreateClient(HttpClientName);

        using var fileRequest = new HttpRequestMessage(HttpMethod.Get, fileUri);
        fileRequest.Options.Set(_fileRequestKey, true);

        using var streamResponse = await httpClient.SendAsync(fileRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        // The client of a host that does not register the gallery's policy follows a redirect: the answer of another
        // address is not the file that was checked, though the request to that address has already been made
        if (streamResponse.RequestMessage?.RequestUri != fileUri)
        {
            if (await IsFirstFailureOfIntervalAsync("redirected"))
            {
                logger.WarningOFormGalleryRedirected(WithoutQuery(streamResponse.RequestMessage?.RequestUri));
            }

            throw GalleryUnavailable();
        }

        if (!streamResponse.IsSuccessStatusCode)
        {
            // The host says the file is not there: the address names no template, and a later call changes nothing.
            // The caller chose the address, so it is logged apart and below a warning: asking for a missing file must
            // not hide the host's own failures of the interval
            if (streamResponse.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                if (await IsFirstFailureOfIntervalAsync("file-missing"))
                {
                    logger.InformationOFormGalleryFileMissing(WithoutQuery(fileUri), (int)streamResponse.StatusCode);
                }

                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
            }

            if (await IsFirstFailureOfIntervalAsync("file-status"))
            {
                logger.WarningOFormGalleryFileStatus(WithoutQuery(streamResponse.RequestMessage?.RequestUri), (int)streamResponse.StatusCode);
            }

            throw GalleryUnavailable();
        }

        var length = streamResponse.Content.Headers.ContentLength;
        if (length > MaxTemplateSize)
        {
            throw await FileTooLargeAsync(fileUri);
        }

        await using var body = await streamResponse.Content.ReadAsStreamAsync(cancellationToken);
        var head = new byte[SignatureLength];
        var read = await body.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);

        // A proxy of a closed network answers 200 with a page of its own: such a page saved as the template opens as
        // a blank editor. The rest of the file is not read when its start is not the format's
        if (!HasFormatSignature(head.AsSpan(0, read), ext))
        {
            if (await IsFirstFailureOfIntervalAsync("not-form"))
            {
                logger.WarningOFormGalleryNotForm(WithoutQuery(fileUri));
            }

            throw GalleryUnavailable();
        }

        // The announced length only sizes the start of the buffer: a gallery that announces almost the limit and sends
        // a short body must not take that much memory for each request
        var stream = new MemoryStream(Math.Max(read, (int)Math.Min(length ?? read, MaxInitialBufferSize)));

        try
        {
            stream.Write(head, 0, read);

            if (!await CopyAtMostAsync(body, stream, MaxTemplateSize - read, cancellationToken))
            {
                throw await FileTooLargeAsync(fileUri);
            }

            stream.Position = 0;
        }
        catch
        {
            await stream.DisposeAsync();

            throw;
        }

        return stream;
    }

    /// <summary>
    /// Copies the rest of <paramref name="source"/> unless it is longer than <paramref name="limit"/> bytes.
    /// </summary>
    /// <returns><c>false</c> when the source has more bytes than the limit; the copy then stops.</returns>
    private static async Task<bool> CopyAtMostAsync(Stream source, Stream destination, long limit, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        var copied = 0L;
        int read;

        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            copied += read;
            if (copied > limit)
            {
                return false;
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Whether the gallery is configured, with its domain and the trusted address of its files, and its catalog page,
    /// the domain, answers with a success status. "Available" is cached per domain, kept in the distributed cache for
    /// 10 minutes. A failed check of any kind keeps a known "available" in this process
    /// for a minute and then asks again, so a short failure of the gallery or the network never hides a gallery that
    /// answered before: for a day after the gallery last answered, then a failed check means "unavailable". The time of
    /// that answer is kept in the cached value, since every failed check stores the entry again and would otherwise
    /// keep it for as long as the checks keep failing. The known "available" may be another process's, read from the
    /// distributed cache, also when this process holds an expired "unavailable" of its own. Within its 10 minutes the
    /// reader gets that "available" at once; past them, kept by the fail-safe, the reader of a check slower than the
    /// 200 ms wait gets the local "unavailable" until the check ends. Without a distributed cache
    /// (Redis off), a restart forgets it. With nothing known, a failed check means "unavailable" for up to 1 minute,
    /// kept by this process only, so one process that cannot reach the gallery never hides it from the others. A "true"
    /// another process writes ends it earlier, when its notification arrives through the backplane, also one that
    /// arrives after this process stored its "unavailable". When the next check takes
    /// longer than 200 ms, a reader with an expired answer of the last day gets that answer while the check continues
    /// in the background, except an "available" a day after the gallery last answered, which that reader gets as
    /// "unavailable"; the check then caches what it gets, or, when it fails with "available" known for less than a day,
    /// keeps that answer. A second reader that arrives during the check waits for its end when the memory of this process
    /// holds no answer, also with an expired one in the distributed cache.
    /// A check past the hard timeout of the entry with nothing known answers "unavailable" after
    /// that timeout, and its late answer still goes into the cache. The probe of the page times out after <see
    /// cref="ProbeTimeout"/>. Distributed cache access and waiting for its local lock can add to the time. The check
    /// does not go through the circuit breaker of the download client (<see cref="HttpClientName"/>), so it may answer
    /// a cached "available" while the downloads fail at once on an open circuit.
    /// </summary>
    public async Task<bool> IsAvailableAsync()
    {
        if (_domain is null || _trustedUrl is null)
        {
            return false;
        }

        try
        {
            var answer = await cache.GetOrSetAsync<AvailabilityAnswer>(GetAvailabilityCacheKey(_domain.AbsoluteUri), async (context, cancellationToken) =>
            {
                var answered = await ProbeAsync(cancellationToken);
                var now = _timeProvider.GetUtcNow();
                if (answered)
                {
                    return new AvailabilityAnswer(true, now);
                }

                // A failed check is no answer. A known "available" is kept, until a day has passed since the gallery last
                // answered. It is returned here, not by context.Fail: with an expired "unavailable" of this process in
                // memory and an "available" of another process in the distributed cache, the stale value the check sees
                // is the "available", but the fail-safe of the cache gives back the "unavailable"
                var known = context.HasStaleValue ? context.StaleValue.Value : null;

                // What the failed check answers stays in this process for a minute: it never replaces the answer other
                // processes got, and the gallery is asked again after it
                context.Options.Duration = _unavailableDuration;
                context.Options.SkipDistributedCacheWrite = true;
                context.Options.SkipBackplaneNotifications = true;

                return known is { Available: true } && !IsOlderThanTheFailSafe(known, now) ? known : new AvailabilityAnswer(false, now);
            }, entry =>
            {
                entry.SetDuration(_availableDuration)
                    .SetFailSafe(true, _availabilityFailSafe, _unavailableDuration)
                    .SetFactoryTimeouts(TimeSpan.FromMilliseconds(200), _availabilityHardTimeout);

                // Without a limit, a reader of a running check waits 200 ms with an expired answer in memory, else until it ends
                entry.LockTimeout = Timeout.InfiniteTimeSpan;
            });

            // The cache answers a stale value itself, past the check above, while a slow check runs on: an "available"
            // a day after the gallery last answered is not one on any path
            return answer.Available && !IsOlderThanTheFailSafe(answer, _timeProvider.GetUtcNow());
        }
        catch (SyntheticTimeoutException)
        {
            // The check ran past the entry's hard timeout with no answer known: no answer is "unavailable" for this
            // reader, while the check completes in the background and caches what it gets
            return false;
        }
    }

    /// <summary>
    /// Whether a day has passed since the check got <paramref name="answer"/>: a known "available" is not kept longer.
    /// </summary>
    private static bool IsOlderThanTheFailSafe(AvailabilityAnswer answer, DateTimeOffset now)
    {
        return now - answer.AnsweredAt >= _availabilityFailSafe;
    }

    /// <summary>
    /// The key of the availability answer for the domain of the gallery, scoped to the installation.
    /// </summary>
    public static string GetAvailabilityCacheKey(string domain)
    {
        return Tenant.DefaultTenant + "oformgalleryanswer" + HashOf(domain);
    }

    /// <summary>
    /// The key of the mark that a failure of the gallery of one <paramref name="kind"/> was logged, for the domain of
    /// the gallery, scoped to the installation.
    /// </summary>
    public static string GetFailureLogCacheKey(string domain, string kind)
    {
        return Tenant.DefaultTenant + "oformgallerylogged" + kind + HashOf(domain);
    }

    private static string HashOf(string url)
    {
        var normalizedUrl = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : url ?? string.Empty;

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedUrl)));
    }

    /// <summary>
    /// Whether a failure of the gallery of this <paramref name="kind"/> is to be logged now: the first one, and then at
    /// most once per <see cref="FailureLogInterval"/> for the installation, so a gallery that stays down does not log on
    /// every creation from a template. Another kind of failure is logged at once. The mark lives in the cache shared by
    /// the processes; two that fail at the same moment may both log, which costs one more warning. A cache that throws
    /// does not replace the failure of the gallery: the failure is then logged.
    /// </summary>
    private async ValueTask<bool> IsFirstFailureOfIntervalAsync(string kind)
    {
        // The download needs no domain: without one its marks share the key of an empty domain
        var key = GetFailureLogCacheKey(_domain?.AbsoluteUri, kind);

        try
        {
            if ((await cache.TryGetAsync<bool>(key)).HasValue)
            {
                return false;
            }

            await cache.SetAsync(key, true, options => options.SetDuration(FailureLogInterval));
        }
        catch (Exception)
        {
            // The mark only throttles the log: without it the failure is logged, and the caller still answers with
            // the failure of the gallery, not with the exception of the cache
        }

        return true;
    }

    private async Task<CustomHttpException> FileTooLargeAsync(Uri fileUri)
    {
        if (await IsFirstFailureOfIntervalAsync("file-too-large"))
        {
            logger.WarningOFormGalleryFileTooLarge(WithoutQuery(fileUri), MaxTemplateSize);
        }

        return GalleryUnavailable();
    }

    /// <summary>
    /// The cached answer of the availability check: whether the catalog page answered with a success status, and when
    /// the check got this answer, after the request to the gallery.
    /// </summary>
    public sealed record AvailabilityAnswer(bool Available, DateTimeOffset AnsweredAt);

    /// <summary>
    /// Asks for the catalog page. Never throws: a page that does not answer in time or answers with an error status
    /// fails the check, and so does an exception that is not a failure of the gallery, logged as an error.
    /// </summary>
    private async Task<bool> ProbeAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await GetPipeline(ProbePipelineName, ProbeTimeout).ExecuteAsync(AskForPageAsync, cancellationToken);
        }
        catch (Exception e) when (IsGalleryFailure(e))
        {
            if (await IsFirstFailureOfIntervalAsync("probe-failed"))
            {
                logger.WarningOFormGalleryProbeFailed(e);
            }

            return false;
        }
        catch (Exception e)
        {
            // Not a failure of the gallery, yet the check has to answer: with nothing known, a 500 of the endpoint would
            // replace "unavailable", and a known "available" is kept by the check either way
            // A failure of this code, not of the gallery: logged each time, like a failure of a download. The check runs
            // at most once a minute per process, while its answer is cached
            logger.ErrorOFormGalleryProbeError(e);

            return false;
        }
    }

    private async ValueTask<bool> AskForPageAsync(CancellationToken cancellationToken)
    {
        // Not the download client: the check is not retried, its deadline is short and its answer is cached. Without
        // cookies, as the download: the default client would keep the gallery's cookies for every caller of the process.
        // It follows redirects: the domain is the administrator's, and the answer only says whether the page is up. The
        // body is not read
        var httpClient = httpClientFactory.CreateClient(NoCookieHttpClientName);
        using var response = await httpClient.GetAsync(_domain, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            if (await IsFirstFailureOfIntervalAsync("probe-status"))
            {
                logger.WarningOFormGalleryProbeStatus(WithoutQuery(response.RequestMessage?.RequestUri), (int)response.StatusCode);
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// The trusted address of the template files (<see cref="ParseAddress"/>). An empty one switches the gallery off;
    /// with a <paramref name="domain"/> configured, that is logged once for the manager.
    /// </summary>
    private static Uri ParseTrustedAddress(string domain, string trustedUrl, ILogger<OFormRequestManager> logger)
    {
        if (string.IsNullOrEmpty(trustedUrl))
        {
            if (!string.IsNullOrEmpty(domain))
            {
                logger.WarningOFormGalleryNoTrustedAddress();
            }

            return null;
        }

        return ParseAddress(trustedUrl, logger.WarningOFormGalleryTrustedAddress);
    }

    /// <summary>
    /// A configured address as an absolute http or https address; otherwise logs it with <paramref name="warn"/>, once
    /// for the manager.
    /// </summary>
    /// <returns><c>null</c> when no address is configured or it is not such an address.</returns>
    private static Uri ParseAddress(string value, Action<string> warn)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var address) && IsHttp(address))
        {
            return address;
        }

        // Without its user info: a password written into the address must not stay in the log
        warn(WithoutQuery(value));

        return null;
    }

    /// <summary>
    /// The address of a gallery file without its query, fragment and user info, for the log: a file kept in a private
    /// bucket is named by a signed address whose signature must not stay in the log.
    /// </summary>
    private static string WithoutQuery(Uri uri)
    {
        return uri?.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
    }

    /// <summary>
    /// A configured address that is not an http or https address, for the log, without its query, fragment and user
    /// info. It may not parse as a URI, so the parts are cut from the text.
    /// </summary>
    private static string WithoutQuery(string url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url;
        }

        var end = url.IndexOfAny(['?', '#']);
        if (end >= 0)
        {
            url = url[..end];
        }

        var scheme = url.IndexOf("://", StringComparison.Ordinal);
        var start = scheme < 0 ? 0 : scheme + 3;
        var slash = url.IndexOf('/', start);
        var authorityEnd = slash < 0 ? url.Length : slash;
        var at = authorityEnd > start ? url.LastIndexOf('@', authorityEnd - 1, authorityEnd - start) : -1;

        return at < 0 ? url : url[..start] + url[(at + 1)..];
    }

    private static bool IsHttp(Uri uri)
    {
        return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
    }

    /// <summary>
    /// The pipeline registered under <paramref name="name"/> (<see cref="OFormRequestManagerExtension.AddTemplateGalleryPipelines"/>),
    /// or, in a host that registers none, one with the default <paramref name="timeout"/> configured the same way.
    /// GetOrAddPipeline alone would not do: it never looks at the registered pipelines. The registry itself comes with
    /// the standard HTTP clients every host registers (AddStandardHttpClients).
    /// </summary>
    private ResiliencePipeline GetPipeline(string name, TimeSpan timeout)
    {
        return resiliencePipelineRegistry.TryGetPipeline(name, out var pipeline)
            ? pipeline
            : resiliencePipelineRegistry.GetOrAddPipeline(name, builder => ConfigurePipeline(builder, telemetryOptions.Value, timeout));
    }

    /// <summary>
    /// A deadline of <paramref name="timeout"/>, with the levels of <see cref="ConfigureTelemetry{TBuilder}"/>.
    /// </summary>
    internal static void ConfigurePipeline(ResiliencePipelineBuilder builder, TelemetryOptions telemetry, TimeSpan timeout)
    {
        ConfigureTelemetry(builder, telemetry);
        builder.AddTimeout(timeout);
    }

    /// <summary>
    /// The strategies of every request of the download client, the outer one first: retries of a transient failure
    /// (an exception of the network before the headers of the answer, a 5xx, 408 or 429, an attempt past
    /// <paramref name="attemptTimeout"/>), a circuit breaker that fails the requests at once while the gallery keeps
    /// failing, and the timeout of one attempt. The answers are read by their headers, so a connection dropped while the
    /// body is read is past these strategies: it is not retried and fails the download at once. A <c>Retry-After</c> of
    /// the answer is ignored: a proxy or a rate limiter asking for a minute would hold the editor until the download
    /// deadline. They all run inside the download deadline, which ends the retries with the download.
    /// </summary>
    internal static void ConfigureHttpClientPipeline(ResiliencePipelineBuilder<HttpResponseMessage> builder, TelemetryOptions telemetry, TimeSpan retryDelay,
        TimeSpan attemptTimeout)
    {
        ConfigureTelemetry(builder, telemetry);
        builder.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = MaxRetryAttempts,
            Delay = retryDelay,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldRetryAfterHeader = false
        });
        builder.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromSeconds(30),
            ShouldHandle = args => ValueTask.FromResult(HttpClientResiliencePredicates.IsTransient(args.Outcome) && !IsFileAnswer(args.Outcome.Result))
        });
        builder.AddTimeout(attemptTimeout);
    }

    /// <summary>
    /// Whether this is an answer, with whatever status, to the request for a template file: the host answered, so the
    /// error is of that one file, not of the host.
    /// </summary>
    private static bool IsFileAnswer(HttpResponseMessage response)
    {
        return response?.RequestMessage?.Options.TryGetValue(_fileRequestKey, out var isFile) == true && isFile;
    }

    /// <summary>
    /// The levels the telemetry of Polly reports the gallery's events at, set here for all of its pipelines: a timeout
    /// and a failed attempt at Debug and a retry at Information, not at Error and Warning, since the manager logs the
    /// failure of the gallery itself, as a warning; an opened circuit at Warning, not at Error.
    /// </summary>
    private static void ConfigureTelemetry<TBuilder>(TBuilder builder, TelemetryOptions telemetry) where TBuilder : ResiliencePipelineBuilderBase
    {
        var severityProvider = telemetry.SeverityProvider;

        builder.ConfigureTelemetry(new TelemetryOptions(telemetry)
        {
            SeverityProvider = args => args.Event.EventName switch
            {
                TimeoutEventName or ExecutionAttemptEventName => ResilienceEventSeverity.Debug,
                RetryEventName => ResilienceEventSeverity.Information,
                CircuitOpenedEventName => ResilienceEventSeverity.Warning,
                _ => severityProvider?.Invoke(args) ?? args.Event.Severity
            }
        });
    }

    /// <summary>
    /// Whether the exception is a failure of the gallery or of the way to it rather than of this code. The requests get
    /// no token of an HTTP request: the download passes none, and the check passes the token of the cache factory, which
    /// <see cref="IsAvailableAsync"/> starts without one. So a TimeoutRejectedException is the deadline of the pipeline
    /// or of the last attempt, and a cancellation is the timeout of the client. A connection dropped while the body is
    /// read comes as an IOException (HttpIOException), since the body is read from the stream of the answer; an
    /// HttpRequestException is a failure before the headers. A BrokenCircuitException is a gallery host whose circuit
    /// is open, so the client does not ask it. The addresses are checked before the requests, so anything else is a
    /// failure of this code.
    /// </summary>
    private static bool IsGalleryFailure(Exception e)
    {
        return e is TimeoutRejectedException or HttpRequestException or IOException or OperationCanceledException or BrokenCircuitException;
    }

    private static CustomHttpException GalleryUnavailable()
    {
        return new CustomHttpException(HttpStatusCode.BadGateway, FilesCommonResource.ErrorMessage_TemplateGalleryUnavailable);
    }

    /// <summary>
    /// Whether the file starts as a file of its format does: a PDF has its header in the first 1024 bytes, where readers
    /// look for it, and a DOCX, XLSX or PPTX starts with the ZIP signature. Other formats are not checked.
    /// </summary>
    private static bool HasFormatSignature(ReadOnlySpan<byte> head, string ext)
    {
        return ext.ToLowerInvariant() switch
        {
            ".pdf" => head.IndexOf(_pdfSignature) >= 0,
            ".docx" or ".xlsx" or ".pptx" => head.StartsWith(_zipSignature),
            _ => true
        };
    }
}

public static class OFormRequestManagerExtension
{
    /// <summary>
    /// Registers the resilience of the template gallery: the deadlines of the download of a template and of the
    /// availability check, and the client the download asks the host of the template files with
    /// (<see cref="OFormRequestManager.HttpClientName"/>: retries, a circuit breaker per host, an attempt timeout, no
    /// cookies and no redirects).
    /// A host that does not call this gets the same deadlines, <see cref="OFormRequestManager.DownloadTimeout"/> and
    /// <see cref="OFormRequestManager.ProbeTimeout"/>, as long as it has the pipeline registry, which every host gets
    /// from AddStandardHttpClients, but its download client is the default one, with no retries and no breaker: the
    /// factory does not refuse a name never registered. That client also follows a redirect; the download then makes
    /// the request to the other address but refuses its answer with a 502. Files.Server, and the Monolith through it, call this. The
    /// parameters are for tests, which cannot wait that long.
    /// </summary>
    public static IServiceCollection AddTemplateGalleryPipelines(this IServiceCollection services, TimeSpan? downloadTimeout = null, TimeSpan? probeTimeout = null,
        TimeSpan? retryDelay = null, TimeSpan? attemptTimeout = null)
    {
        services.AddResiliencePipeline(OFormRequestManager.DownloadPipelineName, (builder, context) =>
            OFormRequestManager.ConfigurePipeline(builder, GetTelemetryOptions(context.ServiceProvider), downloadTimeout ?? OFormRequestManager.DownloadTimeout));
        services.AddResiliencePipeline(OFormRequestManager.ProbePipelineName, (builder, context) =>
            OFormRequestManager.ConfigurePipeline(builder, GetTelemetryOptions(context.ServiceProvider), probeTimeout ?? OFormRequestManager.ProbeTimeout));

        // Each host of the template files gets a breaker of its own. The cookies a gallery sets would otherwise be shared
        // by all tenants for the life of the handler (bug 83399). A redirect would lead the download out of the trusted
        // address that was checked before it: it is answered as an error status of the file instead
        services.AddHttpClient(OFormRequestManager.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(_ => new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
            .AddResilienceHandler(OFormRequestManager.HttpClientPipelineName, (builder, context) =>
                OFormRequestManager.ConfigureHttpClientPipeline(builder, GetTelemetryOptions(context.ServiceProvider), retryDelay ?? OFormRequestManager.RetryDelay,
                    attemptTimeout ?? OFormRequestManager.AttemptTimeout))
            .SelectPipelineByAuthority();

        return services;
    }

    private static TelemetryOptions GetTelemetryOptions(IServiceProvider serviceProvider)
    {
        return serviceProvider.GetRequiredService<TelemetryOptionsAccessor>().Value;
    }
}
