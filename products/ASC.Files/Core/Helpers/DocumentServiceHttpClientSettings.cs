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

namespace ASC.Files.Core.Helpers;

/// <summary>
/// The resilience settings of the document service clients: how long one attempt may take and how many times a failed
/// request is retried. Read once, when the first of those clients is built, so that a value that does not parse or is
/// out of bounds gets a warning in the log instead of stopping the host.
/// </summary>
public sealed class DocumentServiceHttpClientSettings
{
    public const string TimeoutKey = "files:docservice:timeout";
    public const string TryKey = "files:docservice:try";

    public const int DefaultTimeoutMilliseconds = 100_000;
    public const int MinTimeoutMilliseconds = 1_000;
    public const int MaxTimeoutMilliseconds = 100_000;

    public const int DefaultRetryCount = 6;
    public const int MinRetryCount = 1;
    public const int MaxRetryCount = 20;

    /// <summary>
    /// Set on a request whose caller waits for the answer and gains nothing from another attempt at an address nobody
    /// listens on: a refused connection ends it at once. Without it a refused connection is retried as any other
    /// failure, which carries a request over a restart of the document service.
    /// </summary>
    public static readonly HttpRequestOptionsKey<bool> FailOnRefusedConnectionKey = new("docservice-fail-on-refused-connection");

    public DocumentServiceHttpClientSettings(IConfiguration configuration, ILogger<DocumentServiceHttpClientSettings> logger)
    {
        // Time one attempt may take, in milliseconds: 1000 to 100000, e.g. 30000. The clients keep the default
        // HttpClient.Timeout of 100 seconds, which bounds all attempts of a request together, so a longer attempt
        // could never end on its own timeout.
        AttemptTimeout = TimeSpan.FromMilliseconds(configuration.ReadInt(TimeoutKey, DefaultTimeoutMilliseconds, MinTimeoutMilliseconds, MaxTimeoutMilliseconds, logger));

        // Retries after the first attempt: 1 to 20, e.g. 3. The retry strategy refuses 0.
        RetryCount = configuration.ReadInt(TryKey, DefaultRetryCount, MinRetryCount, MaxRetryCount, logger);

        var delays = Backoff.DecorrelatedJitterBackoffV2(medianFirstRetryDelay: TimeSpan.FromSeconds(1), retryCount: RetryCount).ToArray();

        Func<RetryPredicateArguments<HttpResponseMessage>, ValueTask<bool>> canPass = new PredicateBuilder<HttpResponseMessage>()
            .Handle<HttpRequestException>()
            .Handle<TaskCanceledException>()
            .Handle<TimeoutRejectedException>()
            .HandleResult(response => !response.IsSuccessStatusCode && !IsDefiniteRefusal(response.StatusCode));

        RetryOptions = new RetryStrategyOptions<HttpResponseMessage>
        {
            MaxRetryAttempts = RetryCount,

            ShouldHandle = args => EndsOnRefusedConnection(args) ? ValueTask.FromResult(false) : canPass(args),

            DelayGenerator = args => ValueTask.FromResult<TimeSpan?>(delays[args.AttemptNumber])
        };
    }

    private static bool EndsOnRefusedConnection(RetryPredicateArguments<HttpResponseMessage> args)
    {
        return args.Outcome.Exception is HttpRequestException { InnerException: SocketException { SocketErrorCode: SocketError.ConnectionRefused } }
            && args.Context.GetRequestMessage() is { } request
            && request.Options.TryGetValue(FailOnRefusedConnectionKey, out var fail)
            && fail;
    }

    /// <summary>
    /// A refusal of the request itself, which the same request meets again: retrying it only held the caller for the
    /// whole backoff. The other client errors are retried as before: 404 and 409 can pass when a file is still being
    /// written or copied to a node, 408, 423, 425 and 429 ask for a later attempt.
    /// </summary>
    private static bool IsDefiniteRefusal(HttpStatusCode status)
    {
        return status is HttpStatusCode.BadRequest
            or HttpStatusCode.Unauthorized
            or HttpStatusCode.PaymentRequired
            or HttpStatusCode.Forbidden
            or HttpStatusCode.MethodNotAllowed
            or HttpStatusCode.NotAcceptable
            or HttpStatusCode.Gone
            or HttpStatusCode.LengthRequired
            or HttpStatusCode.RequestEntityTooLarge
            or HttpStatusCode.RequestUriTooLong
            or HttpStatusCode.UnsupportedMediaType
            or HttpStatusCode.UnprocessableEntity;
    }

    /// <summary>
    /// How long one attempt may take before it is cancelled and retried.
    /// </summary>
    public TimeSpan AttemptTimeout { get; }

    /// <summary>
    /// How many times a failed request is retried after the first attempt.
    /// </summary>
    public int RetryCount { get; }

    /// <summary>
    /// The retry strategy of the clients' resilience pipeline, built from <see cref="RetryCount"/>.
    /// </summary>
    public RetryStrategyOptions<HttpResponseMessage> RetryOptions { get; }
}
