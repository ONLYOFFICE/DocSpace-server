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
/// Covers how a DocsCloud failure reaches the API caller: the Refit-backed <see cref="DocsCloudClient"/> talks to an
/// <see cref="HttpStub"/> over loopback, and the exception it raises is passed through the
/// real <see cref="CustomExceptionHandler"/> — the same object the API pipeline uses — so the assertions are
/// made on the status code and the error body the portal actually answers with.
/// </summary>
public class DocsCloudClientTests
{
    private const string PlainText = "text/plain; charset=utf-8";

    private const string PortalId = "portal-1";
    private const string NotFoundMessage = "DocsCloud resource not found";

    private static readonly JsonSerializerOptions _responseOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A portal whose DocsCloud tenant was never activated has no configuration to read: DocsCloud answers 404,
    /// which used to escape as an unhandled exception and turn into 500 Internal Server Error. It is a client
    /// error and is now reported as 400 Bad Request with the reason in the message.
    /// </summary>
    [Fact]
    [Trait("Bug", "83320")]
    public async Task GetTenantConfig_TenantNotActivated_IsReportedAsBadRequest()
    {
        var (client, handler) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.NotFound, "\"not found\""));

        var response = await CallAndHandleAsync(() => client.GetTenantConfigAsync(PortalId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be(NotFoundMessage);

        // A definitive client error is not worth retrying, and it is not a server fault, so no stack trace is exposed.
        handler.CallCount.Should().Be(1);
        response.Error.Stack.Should().BeNull();
    }

    /// <summary>
    /// Same as <see cref="GetTenantConfig_TenantNotActivated_IsReportedAsBadRequest"/>, for the tenant information
    /// endpoint. Note that the neighbouring "get tenant" endpoint is not affected: it swallows the 404 and answers
    /// 200 with no tenant.
    /// </summary>
    [Fact]
    [Trait("Bug", "83321")]
    public async Task GetTenantInfo_TenantNotActivated_IsReportedAsBadRequest()
    {
        var (client, _) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.NotFound, "\"not found\""));

        var response = await CallAndHandleAsync(() => client.GetTenantInfoAsync(PortalId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be(NotFoundMessage);
    }

    /// <summary>
    /// Same as <see cref="GetTenantConfig_TenantNotActivated_IsReportedAsBadRequest"/>, for the usage endpoint.
    /// </summary>
    [Fact]
    [Trait("Bug", "83322")]
    public async Task GetTenantUsage_TenantNotActivated_IsReportedAsBadRequest()
    {
        var (client, _) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.NotFound, "\"not found\""));

        var response = await CallAndHandleAsync(() => client.GetTenantUsageAsync(PortalId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be(NotFoundMessage);
    }

    /// <summary>
    /// Same as <see cref="GetTenantConfig_TenantNotActivated_IsReportedAsBadRequest"/>, for writing the
    /// configuration. The write is never retried, so the single 404 is what the caller sees.
    /// </summary>
    [Fact]
    [Trait("Bug", "83323")]
    public async Task UpdateTenantConfig_TenantNotActivated_IsReportedAsBadRequest()
    {
        var (client, handler) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.NotFound, "\"not found\""));

        var response = await CallAndHandleAsync(() => client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig { Wopi = new DocsCloudWopiConfig { Enable = true } }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be(NotFoundMessage);
        handler.CallCount.Should().Be(1);
    }

    /// <summary>
    /// Same as <see cref="GetTenantConfig_TenantNotActivated_IsReportedAsBadRequest"/>, for the quota endpoint.
    /// </summary>
    [Fact]
    [Trait("Bug", "83325")]
    public async Task GetTenantQuota_TenantNotActivated_IsReportedAsBadRequest()
    {
        var (client, _) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.NotFound, "\"not found\""));

        var response = await CallAndHandleAsync(() => client.GetTenantQuotaAsync(PortalId));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be(NotFoundMessage);
    }

    /// <summary>
    /// Only the "no such tenant" case is a client error. A server error of DocsCloud is a failure of the dependency,
    /// so it is reported as 502 - never as a 400 that would hide a broken dependency. It used to be a 500.
    /// </summary>
    [Fact]
    public async Task GetTenantConfig_ServiceFailure_IsReportedAsBadGateway()
    {
        var (client, _) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.InternalServerError, "\"boom\""));

        var response = await CallAndHandleAsync(() => client.GetTenantConfigAsync(PortalId));

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    /// <summary>
    /// No answer at all is a failure of the dependency too: 502, as a server error. It used to be a 500.
    /// </summary>
    [Fact]
    public async Task GetTenantConfig_ServiceUnreachable_IsReportedAsBadGateway()
    {
        var (client, _) = CreateDocsCloudClient(HttpStub.Unreachable());

        var response = await CallAndHandleAsync(() => client.GetTenantConfigAsync(PortalId));

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    /// <summary>
    /// A 4xx that no case maps answers a request of ours, and a rejected authorization is ours to fix: both stay 500,
    /// so the 502 above cannot hide a defect of our own behind a failure of the dependency.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task GetTenantConfig_RequestRefused_StaysInternalServerError(HttpStatusCode status)
    {
        var (client, _) = CreateDocsCloudClient(_ => Reply(status, "\"refused\""));

        var response = await CallAndHandleAsync(() => client.GetTenantConfigAsync(PortalId));

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    /// <summary>
    /// The configuration carries values the portal admin chose, and DocsCloud is the one that knows some of their
    /// bounds (the maximum of a converter limit). Its 400 to the update is therefore a mistake of the caller: 400
    /// with the answer of DocsCloud as the reason, no stack trace, no retry.
    /// </summary>
    [Fact]
    [Trait("Bug", "71310")]
    public async Task UpdateTenantConfig_RefusedByDocsCloud_IsReportedAsBadRequest()
    {
        // The answer of DocsCloud to a limit above its maximum, as it is: plain text, not JSON.
        const string reason = "converter.maxDownloadBytes must be between 1 and 524288000 bytes";
        var (client, handler) = CreateDocsCloudClient(_ => StubResponse.Of(HttpStatusCode.BadRequest, reason, PlainText));
        var logger = new RecordingLogger<CustomExceptionHandler>();

        var response = await CallAndHandleAsync(() => client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig
        {
            Converter = new DocsCloudConverterConfig { MaxDownloadBytes = 629145600 }
        }), logger);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be($"Docs Connect refused the configuration: {reason}");
        response.Error.Stack.Should().BeNull();
        handler.CallCount.Should().Be(1);

        // A value the caller chose and DocsCloud refused is the caller's mistake: an information entry, no warning.
        logger.Information.Should().ContainSingle().Which.Should().Contain(reason);
        logger.Warnings.Should().BeEmpty();
    }

    /// <summary>
    /// The answer of DocsCloud is shown to the caller of the API, so only its first 512 characters are.
    /// </summary>
    [Fact]
    [Trait("Bug", "71310")]
    public async Task UpdateTenantConfig_RefusedWithLongAnswer_ShowsItsFirst512Characters()
    {
        const string prefix = "Docs Connect refused the configuration: ";
        var answer = new string('a', 512) + new string('b', 100);
        var (client, _) = CreateDocsCloudClient(_ => StubResponse.Of(HttpStatusCode.BadRequest, answer, PlainText));

        var response = await CallAndHandleAsync(() => client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig()));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be(prefix + new string('a', 512));
    }

    /// <summary>
    /// Only the plain text DocsCloud writes for a refused value is shown to the caller. A 400 with another body (the
    /// problem details of a request it could not bind, a page of a proxy, nothing) is still a 400, but its body names
    /// types and hosts the caller has no use for, so the reason is left out.
    /// </summary>
    [Theory]
    [Trait("Bug", "71310")]
    [InlineData("""{"type":"https://tools.ietf.org/html/rfc7231#section-6.5.1","title":"One or more validation errors occurred.","status":400,"errors":{"$.converter.maxDownloadBytes":["The JSON value could not be converted to System.Nullable`1[System.Int64]."]}}""")]
    [InlineData("<html><head><title>400 Bad Request</title></head><body>internal-host</body></html>")]
    [InlineData("\"converter.maxDownloadBytes is wrong\"")]
    [InlineData("")]
    public async Task UpdateTenantConfig_RefusedWithoutPlainTextReason_IsReportedWithoutTheAnswer(string answer)
    {
        // Sent as text/plain, so it is the look of the body alone that keeps it from the caller.
        var (client, _) = CreateDocsCloudClient(_ => StubResponse.Of(HttpStatusCode.BadRequest, answer, PlainText));

        var response = await CallAndHandleAsync(() => client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig()));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be("Docs Connect refused the configuration");
        response.Error.Stack.Should().BeNull();
    }

    /// <summary>
    /// The reason is shown only when DocsCloud sends it as text/plain. A body of another type, or of none, can be
    /// plain to look at (a JSON string, a page of a proxy that is no markup) and still not be meant for the caller.
    /// </summary>
    [Theory]
    [Trait("Bug", "71310")]
    [InlineData("application/json; charset=utf-8", "\"converter.maxDownloadBytes is wrong\"")]
    [InlineData("application/problem+json; charset=utf-8", "converter.maxDownloadBytes is wrong")]
    [InlineData("text/html", "400 Bad Request at internal-host")]
    [InlineData(null, "converter.maxDownloadBytes is wrong")]
    public async Task UpdateTenantConfig_RefusedWithAnswerOfAnotherContentType_IsReportedWithoutTheAnswer(string? contentType, string answer)
    {
        var (client, _) = CreateDocsCloudClient(_ => StubResponse.Of(HttpStatusCode.BadRequest, answer, contentType));

        var response = await CallAndHandleAsync(() => client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig()));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Error!.Message.Should().Be("Docs Connect refused the configuration");
    }

    /// <summary>
    /// The answer the caller is not shown is still what tells an operator which field DocsCloud refused, so it is
    /// written to the log with the request, and only there. Such an answer can be to a body DocsCloud could not read,
    /// which no value of the caller explains, so the entry is a warning and carries the exception.
    /// </summary>
    [Fact]
    [Trait("Bug", "71310")]
    public async Task UpdateTenantConfig_RefusedWithoutPlainTextReason_LogsTheAnswerAsAWarning()
    {
        const string answer = """{"title":"One or more validation errors occurred.","status":400,"errors":{"$.converter.maxDownloadBytes":["could not be converted"]}}""";
        var (client, _) = CreateDocsCloudClient(_ => StubResponse.Of(HttpStatusCode.BadRequest, answer, "application/problem+json; charset=utf-8"));
        var logger = new RecordingLogger<CustomExceptionHandler>();

        var response = await CallAndHandleAsync(() => client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig()), logger);

        response.Error!.Message.Should().Be("Docs Connect refused the configuration");
        logger.Warnings.Should().ContainSingle();
        logger.WarningExceptions.Should().ContainSingle().Which!.InnerException!.Message.Should().Contain("$.converter.maxDownloadBytes");
        logger.Information.Should().BeEmpty();
    }

    /// <summary>
    /// The configuration as DocsCloud answers it once the converter limits are set: numbers of bytes, a limit that
    /// is not set as null, and the IP filter under the lower-case key "ipfilter".
    /// </summary>
    [Fact]
    [Trait("Bug", "71310")]
    public async Task GetTenantConfig_ReadsTheConverterLimits()
    {
        const string answer = """
            {"tenantName":"","server":{"isAnonymousSupport":true,"fileSizeLimit":104857600},
             "security":{"secret":"s","header":"AuthorizationJWT"},"wopi":{"enable":false},
             "ipfilter":{"rules":[{"address":"*","allowed":true}]},
             "converter":{"maxDownloadBytes":209715200,
                          "inputLimits":{"document":104857600,"spreadsheet":314572800,"presentation":null,"diagram":null}}}
            """;
        var (client, _) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.OK, answer));

        var config = await client.GetTenantConfigAsync(PortalId, refresh: true);

        config.Converter.MaxDownloadBytes.Should().Be(209715200);
        config.Converter.InputLimits.Document.Should().Be(104857600);
        config.Converter.InputLimits.Spreadsheet.Should().Be(314572800);
        config.Converter.InputLimits.Presentation.Should().BeNull();
        config.Converter.InputLimits.Diagram.Should().BeNull();
        config.IpFilter.Rules.Should().ContainSingle().Which.Address.Should().Be("*");
    }

    /// <summary>
    /// A tenant whose converter limits were never set has no section at all: DocsCloud answers "converter": null.
    /// </summary>
    [Fact]
    [Trait("Bug", "71310")]
    public async Task GetTenantConfig_ConverterNeverSet_IsNull()
    {
        var (client, _) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.OK, """{"tenantName":"","converter":null}"""));

        var config = await client.GetTenantConfigAsync(PortalId, refresh: true);

        config.Converter.Should().BeNull();
    }

    /// <summary>
    /// A limit that is not set is left out of the body, it is not sent as null, and so is a section that is not
    /// set.
    /// </summary>
    [Fact]
    [Trait("Bug", "71310")]
    public async Task UpdateTenantConfig_SendsOnlyTheConverterLimitsThatAreSet()
    {
        var (client, handler) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.OK, "{}"));

        await client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig
        {
            Converter = new DocsCloudConverterConfig
            {
                InputLimits = new DocsCloudInputLimitsConfig { Document = 104857600 }
            }
        });

        handler.LastRequestBody.Should().Be("""{"converter":{"inputLimits":{"document":104857600}}}""");
    }

    /// <summary>
    /// An update without the converter section sends none, and one with an empty section sends it empty.
    /// </summary>
    [Fact]
    [Trait("Bug", "71310")]
    public async Task UpdateTenantConfig_WithoutConverterOrWithAnEmptyOne_SendsItThatWay()
    {
        var (client, handler) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.OK, "{}"));

        await client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig { Wopi = new DocsCloudWopiConfig { Enable = true } });
        handler.LastRequestBody.Should().Be("""{"wopi":{"enable":true}}""");

        await client.UpdateTenantConfigAsync(PortalId, new DocsCloudConfig { Converter = new DocsCloudConverterConfig() });
        handler.LastRequestBody.Should().Be("""{"converter":{}}""");
    }

    /// <summary>
    /// Runs the call the way the API pipeline does: the exception it throws is handed to
    /// <see cref="CustomExceptionHandler"/>, and the response it writes is read back.
    /// </summary>
    private static async Task<ErrorApiResponse> CallAndHandleAsync<T>(Func<Task<T>> call, ILogger<CustomExceptionHandler>? logger = null)
    {
        var exception = await Record.ExceptionAsync(call);

        exception.Should().NotBeNull();

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var handled = await new CustomExceptionHandler(logger ?? NullLogger<CustomExceptionHandler>.Instance)
            .TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        handled.Should().BeTrue();

        context.Response.Body.Position = 0;

        var response = await JsonSerializer.DeserializeAsync<ErrorApiResponse>(context.Response.Body, _responseOptions, TestContext.Current.CancellationToken);

        response.Should().NotBeNull();
        // The handler writes the status on the response and repeats it in the body; they must agree.
        response!.StatusCode.Should().Be((HttpStatusCode)context.Response.StatusCode);

        return response;
    }

    [Fact]
    public async Task TransportFailure_IsMappedToDocsCloudException()
    {
        // A transport failure never reaches ExceptionFactory, which only sees HTTP responses; the
        // TransportExceptionFactory keeps it inside the DocsCloudException hierarchy instead of leaking
        // Refit.ApiRequestException to the callers.
        var (client, _) = CreateDocsCloudClient(HttpStub.Unreachable());

        var act = async () => await client.GetTenantConfigAsync(PortalId);

        (await act.Should().ThrowExactlyAsync<DocsCloudException>())
            .WithInnerException<HttpRequestException>();
    }

    /// <summary>
    /// DocsCloud signs its requests like billing and accounting, but with the standard Base64 alphabet: the hash of
    /// <c>"{timestamp}\n{key}"</c> keyed by the secret, padding and all.
    /// </summary>
    [Fact]
    public async Task Requests_IncludeValidHmacAuthorizationHeader()
    {
        var (client, handler) = CreateDocsCloudClient(_ => Reply(HttpStatusCode.OK, "{}"));

        await client.GetTenantConfigAsync(PortalId);

        var token = handler.LastAuthorization;
        token.Should().NotBeNull().And.StartWith($"ASC {Key}:");

        var parts = token!["ASC ".Length..].Split(':');
        parts.Should().HaveCount(3);

        var timestamp = parts[1];
        timestamp.Should().MatchRegex(@"^\d{14}$");

        using var hasher = new HMACSHA1(Encoding.UTF8.GetBytes(Secret));
        var hash = Convert.ToBase64String(hasher.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", timestamp, Key))));
        token.Should().Be($"ASC {Key}:{timestamp}:{hash}");
    }
}
