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

namespace ASC.Identity.Clients;

/// <summary>A refusal of a request to the application API: the status and the body the caller gets.</summary>
public sealed class IdentityProblemException(int status, string detail, List<FieldErrorDto> errors = null) : Exception(detail)
{
    public const string ValidationFailed = "Validation failed";

    public int Status { get; } = status;

    public List<FieldErrorDto> Errors { get; } = errors;

    public static IdentityProblemException NotFound(string detail)
    {
        return new IdentityProblemException(StatusCodes.Status404NotFound, detail);
    }

    public static IdentityProblemException BadRequest(string detail)
    {
        return new IdentityProblemException(StatusCodes.Status400BadRequest, detail);
    }

    public static IdentityProblemException Invalid(List<FieldErrorDto> errors)
    {
        return new IdentityProblemException(StatusCodes.Status400BadRequest, ValidationFailed, errors);
    }
}

/// <summary>
/// Writes what goes wrong in the application API as its own problem body, not as the portal API's error
/// envelope: a refusal with its status, anything else as a 500 that names no cause.
/// </summary>
public sealed class IdentityProblemFilterAttribute : ExceptionFilterAttribute
{
    public const string DatabaseError = "A database error occurred";
    public const string UnexpectedError = "Something went wrong";

    public override void OnException(ExceptionContext context)
    {
        // The caller went away; there is nobody to answer.
        if (context.Exception is OperationCanceledException && context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            return;
        }

        var (status, detail, errors) = context.Exception switch
        {
            IdentityProblemException e => (e.Status, e.Message, e.Errors),
            // OpenIddict refuses to save a stored client its own model does not allow. The addresses of a request are
            // refused before that, with their fields (ClientValidator, ClientService.Refused).
            OpenIddictExceptions.ValidationException e => (StatusCodes.Status400BadRequest, e.Message, null),
            DbException or DbUpdateException => (StatusCodes.Status500InternalServerError, DatabaseError, null),
            _ => (StatusCodes.Status500InternalServerError, UnexpectedError, (List<FieldErrorDto>)null)
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            context.HttpContext.RequestServices.GetRequiredService<ILogger<IdentityProblemFilterAttribute>>()
                .ErrorApplicationApi(context.HttpContext.Request.Method, context.HttpContext.Request.Path.Value, context.Exception);
        }

        context.Result = IdentityJson.Result(IdentityProblem.Create(context.HttpContext, status, detail, errors), status, IdentityProblem.ContentType);
        context.ExceptionHandled = true;
    }
}

public static class IdentityProblem
{
    public const string ContentType = "application/problem+json";
    public const string AccessDenied = "Access denied";

    private const string ProblemType = "https://api.onlyoffice.com/docspace/api-backend/get-started/basic-concepts";

    public static ProblemDto Create(HttpContext context, int status, string detail, List<FieldErrorDto> errors = null)
    {
        return new ProblemDto
        {
            Type = ProblemType,
            Title = ReasonPhrases.GetReasonPhrase(status),
            Status = status,
            Detail = detail,
            Instance = context.Request.Path.Value,
            Errors = errors
        };
    }
}

/// <summary>
/// The JSON of the application API: nulls are written and dates are UTC with a "Z", whatever the portal API's
/// own options say. A <see cref="JsonResult"/> is also left alone by the host's response wrapper.
/// </summary>
public static class IdentityJson
{
    public static readonly JsonSerializerOptions Options = CreateOptions();

    public static JsonResult Result(object value, int status = StatusCodes.Status200OK, string contentType = "application/json")
    {
        return new JsonResult(value, Options) { StatusCode = status, ContentType = contentType };
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new UtcDateTimeConverter());

        return options;
    }

    private sealed class UtcDateTimeConverter : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return reader.GetDateTime().ToUniversalTime();
        }

        // The database returns the stored UTC moment without a kind.
        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;

            writer.WriteStringValue(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture));
        }
    }
}
