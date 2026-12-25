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

using Microsoft.AspNetCore.Diagnostics;

namespace ASC.Api.Core.Middleware;

public class CustomExceptionHandler(ILogger<CustomExceptionHandler> logger) : IExceptionHandler
{
    // Retry-After of a 503 for a lock held by another request. An estimate, not a measured wait: no lock provider
    // tells how long the holder keeps the lock
    private const string LockRetryAfterSeconds = "10";

    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var status = (HttpStatusCode)context.Response.StatusCode;
        string message = null;

        if (status == HttpStatusCode.OK)
        {
            status = HttpStatusCode.InternalServerError;
        }

        var withStackTrace = true;
        var criticalException = false;
        var warning = false;

        switch (exception)
        {
            case ItemNotFoundException e:
                status = HttpStatusCode.NotFound;
                message = e.Message;
                break;
            case FileNotFoundException e:
                status = HttpStatusCode.NotFound;
                message = e.Message;
                break;
            case DirectoryNotFoundException e:
                status = HttpStatusCode.NotFound;
                message = e.Message;
                break;
            case ArgumentException e:
                status = HttpStatusCode.BadRequest;
                message = e.Message;
                break;
            case SecurityException:
            case AuthorizingException:
            case UnauthorizedAccessException:
                status = HttpStatusCode.Forbidden;
                message = "Access denied";
                break;
            case BruteForceCredentialException:
            case RecaptchaException:
                status = HttpStatusCode.Forbidden;
                withStackTrace = false;
                break;
            case AuthenticationException:
                status = HttpStatusCode.Unauthorized;
                withStackTrace = false;
                break;
            case InvalidOperationException:
                status = HttpStatusCode.Forbidden;
                break;
            case TenantQuotaException:
            case BillingException:
            case AccountingPaymentRequiredException:
                status = HttpStatusCode.PaymentRequired;
                break;
            // A charge refused by a spending limit belongs with the payment failures above, but it is the caller's
            // own setting rather than a missing payment, so the reason (which limit, what is left, until when) is
            // passed on, without a stack trace.
            case AccountingServiceLimitExceededException e:
                status = HttpStatusCode.PaymentRequired;
                message = e.Message;
                withStackTrace = false;
                break;
            // A paid service the accounting service does not sell now (a draft or a rejected one) cannot be charged
            // either. No payment of the caller changes that, so the reason is passed on, without a stack trace.
            case AccountingServiceNotFoundException e:
                status = HttpStatusCode.PaymentRequired;
                message = e.Message;
                withStackTrace = false;
                break;
            // Asking for the configuration, quota or usage of a DocsCloud tenant the portal never activated is a
            // client error, not a server fault: the caller is told what is missing, without a stack trace.
            // The other DocsCloud failures (service not configured, authorization rejected) are ours to fix,
            // so they stay 500 and keep being logged as critical.
            case DocsCloudNotFoundException e:
                status = HttpStatusCode.BadRequest;
                message = e.Message;
                withStackTrace = false;
                break;
            // A tenant configuration DocsCloud refuses because of a value the caller chose (a converter limit above the
            // maximum DocsCloud is set up with): the caller is told the reason when DocsCloud gave one as plain text,
            // without a stack trace. Without such a reason DocsCloud may not have read the request, so it is a warning
            // with the exception; the status stays 400.
            case DocsCloudBadRequestException e:
                status = HttpStatusCode.BadRequest;
                message = e.Message;
                withStackTrace = false;
                warning = !e.HasReason;
                break;
            // A service limit the accounting service refuses to create or change because of the values the caller chose
            // (a second limit of the same scope, a quantity threshold for services with different units): the caller is
            // told the reason, without a stack trace. The accounting client raises these two for the service limit
            // routes only, so the answers of the other accounting operations stay as they were.
            case AccountingConflictException e:
                status = HttpStatusCode.Conflict;
                message = e.Message;
                withStackTrace = false;
                break;
            case AccountingBadRequestException e:
                status = HttpStatusCode.BadRequest;
                message = e.Message;
                withStackTrace = false;
                break;
            // A connected storage (Dropbox, Google Drive, WebDAV…) is out of space in its own account. The
            // user has to free space there, so it is a client error with a readable reason, not a server
            // fault, and not the portal's own quota (402).
            case ThirdPartyStorageQuotaException e:
                status = HttpStatusCode.BadRequest;
                message = e.Message;
                withStackTrace = false;
                break;
            // DocsCloud, the accounting service or the AI gateway gave no answer or answered with a server error: the
            // failure is on their side, so 502, as for a Document Server that does not answer; they came back as 500.
            // Only the status changes: they are still logged as critical, as before. Their other failures (not
            // configured, an authorization they reject, a 4xx no case above maps) are ours to fix and stay 500.
            case DocsCloudException { ServiceFailed: true }:
            case AccountingException { ServiceFailed: true }:
            case ASC.Core.Common.AI.AiGatewayUnavailableException:
                status = HttpStatusCode.BadGateway;
                criticalException = true;
                break;
            // An address a user of the portal chose (a photo URL, a connected storage) did not answer or failed: 502 as
            // for a service behind the portal, but not ours to look into, and any caller can repeat it, so it is not
            // logged as critical.
            case UserAddressFailedException:
                status = HttpStatusCode.BadGateway;
                withStackTrace = false;
                break;
            // A failure of a service behind the portal (502) is ours to look into, as the 502 cases above are, so it is
            // logged as critical; a refusal of the caller (4xx) is not.
            case CustomHttpException httpException:
                status = (HttpStatusCode)httpException.StatusCode;
                withStackTrace = false;
                criticalException = httpException.StatusCode >= 500;
                break;
            case NotSupportedException:
                status = HttpStatusCode.UnsupportedMediaType;
                withStackTrace = false;
                break;
            // A distributed lock was not acquired in time: another request holds the same resource. Every provider
            // throws it while acquiring, before the work the lock guards, so that step was not done - 503 with
            // Retry-After rather than a 500. Steps of the same request before the lock stay done: most actions take
            // their lock first, but some take it in the middle (deleting a user, marking files new), so the answer does
            // not promise that nothing changed. The exception text names the internal lock key, so the body gets a
            // fixed one.
            case DistributedLockException:
                status = HttpStatusCode.ServiceUnavailable;
                message = "The server is busy with another request for the same data, and the step that needs it was not done. Repeat the request later.";
                withStackTrace = false;
                context.Response.Headers.RetryAfter = LockRetryAfterSeconds;
                break;
            // The server cannot extract text from any file (the built-in extractor's sandbox cannot be created in this
            // process): not the caller's file and not a refusal, so 503 with a fixed text. The extractor logs the cause,
            // throttled, so it is not logged here as critical on every request.
            case ASC.Core.Common.AI.TextExtractionUnavailableException e:
                status = HttpStatusCode.ServiceUnavailable;
                message = e.Message;
                withStackTrace = false;
                break;
            // The request itself is malformed or over a limit ([RequestSizeLimit] gives 413): the exception
            // already carries the status the client must see, it is not a server fault.
            case Microsoft.AspNetCore.Http.BadHttpRequestException e:
                status = (HttpStatusCode)e.StatusCode;
                message = e.Message;
                withStackTrace = false;
                break;
            default:
                criticalException = true;
                break;
        }

        if (criticalException)
        {
            logger.CriticalError(context.Request.Method, context.Request.Path.Value, exception);
        }
        else if (warning)
        {
            logger.WarningError(context.Request.Method, context.Request.Path.Value, exception);
        }
        else
        {
            logger.InformationError(context.Request.Method, context.Request.Path.Value, exception.Message, exception.InnerException?.Message);
        }

        var result = new ErrorApiResponse(status, exception, message, withStackTrace);

        context.Response.StatusCode = (int)status;

        await context.Response.WriteAsJsonAsync(result, cancellationToken);

        return true;
    }
}

public class CustomResponseFilterAttribute : ResultFilterAttribute
{
    public override async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.ActionDescriptor.EndpointMetadata.Any(m => m is DisableResponseWrapperAttribute))
        {
            await next();

            return;
        }

        if (context.Result is ObjectResult result)
        {
            // An IAsyncEnumerable<T> result is buffered here, on the request's own async path, so the response
            // serializer (DynamicIgnoreConverter) can stay synchronous. Nothing is lost: the previous converter already
            // buffered every property into a MemoryStream before writing it, it just did so by blocking a thread-pool
            // thread on the enumeration.
            result.DeclaredType = typeof(SuccessApiResponse);
            result.Value = new SuccessApiResponse(context.HttpContext, await AsyncEnumerableBuffer.MaterializeAsync(result.Value, context.HttpContext.RequestAborted));
        }
        // An action that has sent its answer itself (a download copied to Response.Body) returns nothing to wrap, and
        // the envelope cannot follow that answer. When the filter wrapped it all the same, the server closed the
        // connection after the answer (GetMigrationLogs_AfterAParse_KeepsTheConnectionForTheNextRequest).
        if (context.Result is EmptyResult && !context.HttpContext.Response.HasStarted)
        {
            context.Result = new ObjectResult(new SuccessApiResponse(context.HttpContext, null));
        }

        await next();
    }
}

/// <summary>
/// Turns an <see cref="IAsyncEnumerable{T}"/> of unknown <c>T</c> into a <see cref="List{T}"/>; anything else is returned as is.
/// </summary>
internal static class AsyncEnumerableBuffer
{
    private static readonly ConcurrentDictionary<Type, Func<object, CancellationToken, Task<object>>> _readers = new();
    private static readonly MethodInfo _readMethod = typeof(AsyncEnumerableBuffer).GetMethod(nameof(ReadAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    public static Task<object> MaterializeAsync(object value, CancellationToken token)
    {
        if (value == null)
        {
            return Task.FromResult<object>(null);
        }

        var reader = _readers.GetOrAdd(value.GetType(), static type =>
        {
            var asyncEnumerable = type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>));
            if (asyncEnumerable == null)
            {
                return null;
            }

            return _readMethod.MakeGenericMethod(asyncEnumerable.GetGenericArguments()[0]).CreateDelegate<Func<object, CancellationToken, Task<object>>>();
        });

        return reader == null ? Task.FromResult(value) : reader(value, token);
    }

    private static async Task<object> ReadAsync<T>(object source, CancellationToken token)
    {
        var list = new List<T>();
        await foreach (var item in ((IAsyncEnumerable<T>)source).WithCancellation(token))
        {
            list.Add(item);
        }

        return list;
    }
}
