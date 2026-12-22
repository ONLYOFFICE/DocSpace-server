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
/// Contract tests for the Refit-backed <see cref="AccountingClient"/>: the client talks to an <see cref="HttpStub"/>
/// over loopback, and the tests assert the request line, query string, HMAC authorization header, response error
/// mapping and retry behaviour. The paged reads are in <see cref="AccountingClientOperationsTests"/>.
/// </summary>
public class AccountingClientTests
{
    [Fact]
    public async Task GetServicePrices_ResolvesTheServiceThenBuildsByServicePath()
    {
        var paths = new List<string>();
        var (client, _) = CreateAccountingClient(request =>
        {
            paths.Add(request.Path);
            return request.Path.Contains("/servicePrice/")
                ? Reply(HttpStatusCode.OK, """[{"id":12,"serviceId":7,"timeUnit":"Minute","servicePrice":0.5}]""")
                : Reply(HttpStatusCode.OK, """{"id":7,"name":"ai-tools"}""");
        });

        var prices = await client.GetServicePricesAsync("ai-tools", active: true);

        paths.Should().Equal("/api/service/by-name/ai-tools", "/api/servicePrice/by-service/7");
        prices.Should().ContainSingle().Which.TimeUnit.Should().Be(PriceTimeUnit.Minute);
    }

    // The cache of the services ends the wait after 5 s with an exception of its own, sooner than the client does.
    [Fact]
    public async Task GetServicePrices_ServiceIsSilent_IsAFailureOfTheService()
    {
        using var stub = new HttpStub(_ => Reply(HttpStatusCode.OK, """{"id":7,"name":"ai-tools"}""") with { Delay = TimeSpan.FromSeconds(8) });
        var provider = BuildProvider(accounting: stub);
        using var cache = ServiceHybridCache.Create();
        var client = new AccountingClient(provider.GetRequiredService<IOptions<AccountingConfiguration>>(),
            provider.GetRequiredService<IFusionCacheProvider>(), cache, provider.GetRequiredService<IAccountingApi>());

        var exception = await Assert.ThrowsAsync<AccountingException>(() => client.GetServicePricesAsync("ai-tools", active: true));

        exception.ServiceFailed.Should().BeTrue("the API answers 502");
        exception.InnerException.Should().BeOfType<SyntheticTimeoutException>();
    }

    [Fact]
    public async Task GetServicePrices_MembersTheModelDoesNotHaveAreIgnoredAndMissingOnesStayNull()
    {
        // A price answer with members ServicePriceInfo does not model (partnerRewardShare* of the current
        // accounting service, discountCategory* of an older one) and without one it does (timeBound) is read,
        // not refused: the client's serializer ignores the unknown members and leaves the missing one null.
        var (client, _) = CreateAccountingClient(request => request.Path.Contains("/servicePrice/")
            ? Reply(HttpStatusCode.OK, """
                [{"id":12,"serviceId":7,"timeUnit":"Month","servicePrice":5.5,"status":"Approved",
                  "partnerRewardShareId":3,"partnerRewardShare":{"id":3,"name":"Half","valueDiscount":50},
                  "discountCategoryId":4,"discountCategory":{"id":4,"valueDiscount":10}}]
                """)
            : Reply(HttpStatusCode.OK, """{"id":7,"name":"ai-tools"}"""));

        var prices = await client.GetServicePricesAsync("ai-tools", active: true);

        var price = prices.Should().ContainSingle().Subject;
        price.ServicePrice.Should().Be(5.5m);
        price.Status.Should().Be(PriceStatus.Approved);
        price.TimeBound.Should().BeNull();
    }

    [Fact]
    public async Task CompleteCustomerSession_PostsToSessionCompletePath()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, ""));

        await client.CompleteCustomerSessionAsync("portal-1", "backup", 42, 3, "3f2504e0-4f89-11d3-9a0c-0305e82c3301");

        handler.LastMethod.Should().Be(HttpMethod.Post);
        handler.LastUri!.AbsolutePath.Should().Be("/api/session/complete");

        using var body = JsonDocument.Parse(handler.LastRequestBody!);
        body.RootElement.GetProperty("sessionId").GetInt32().Should().Be(42);
        body.RootElement.GetProperty("customerName").GetString().Should().Be("portal-1");
    }

    [Fact]
    public async Task OpenCustomerSession_WithAParticipant_PostsTheNameSoItsLimitsAreChecked()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK,
            """{"sessionId":42,"reservedAmount":1.5,"currency":"USD","expire":"2026-11-27T12:00:00Z"}"""));

        await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10, "3f2504e0-4f89-11d3-9a0c-0305e82c3301");

        handler.LastMethod.Should().Be(HttpMethod.Post);
        handler.LastUri!.AbsolutePath.Should().Be("/api/session/open");

        using var body = JsonDocument.Parse(handler.LastRequestBody!);
        body.RootElement.GetProperty("customerName").GetString().Should().Be("portal-1");
        body.RootElement.GetProperty("customerParticipantName").GetString().Should().Be("3f2504e0-4f89-11d3-9a0c-0305e82c3301");
    }

    [Fact]
    public async Task OpenCustomerSession_WithoutAParticipant_OmitsTheName()
    {
        // A scheduled backup has no user; an absent field is "no participant".
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK,
            """{"sessionId":42,"reservedAmount":1.5,"currency":"USD","expire":"2026-11-27T12:00:00Z"}"""));

        await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        using var body = JsonDocument.Parse(handler.LastRequestBody!);
        body.RootElement.TryGetProperty("customerParticipantName", out _).Should().BeFalse();
    }

    [Fact]
    public async Task CloseCustomerSession_PostsToSessionClosePathWithTheIdInIt()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.NoContent, ""));

        await client.CloseCustomerSessionAsync(42);

        handler.LastMethod.Should().Be(HttpMethod.Post);
        handler.LastUri!.AbsolutePath.Should().Be("/api/session/42/close");
        handler.LastUri.Query.Should().BeEmpty();
    }

    [Fact]
    public async Task ExtendCustomerSession_PostsTheDurationInTheBodyToSessionExtendPath()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK,
            """{"sessionId":42,"reservedAmount":1.5,"currency":"USD","expire":"2026-11-27T12:00:00Z"}"""));

        var session = await client.ExtendCustomerSessionAsync(42, 600);

        handler.LastMethod.Should().Be(HttpMethod.Post);
        handler.LastUri!.AbsolutePath.Should().Be("/api/session/42/extend");
        handler.LastUri.Query.Should().BeEmpty();

        using var body = JsonDocument.Parse(handler.LastRequestBody!);
        body.RootElement.GetProperty("duration").GetInt32().Should().Be(600);
        session.SessionId.Should().Be(42);
    }

    [Fact]
    public async Task Session_IdAboveTheIntRange_IsReadAndSentWhole()
    {
        // The accounting service numbers its sessions as int64.
        const long sessionId = 2147483648L;
        var (client, handler) = CreateAccountingClient(request => request.Uri.AbsolutePath.EndsWith("/close", StringComparison.Ordinal)
            ? Reply(HttpStatusCode.NoContent, "")
            : Reply(HttpStatusCode.OK, $$"""{"sessionId":{{sessionId}},"reservedAmount":1.5,"currency":"USD","expire":"2026-11-27T12:00:00Z"}"""));

        var opened = await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);
        var extended = await client.ExtendCustomerSessionAsync(opened.SessionId, 600);
        handler.LastUri!.AbsolutePath.Should().Be("/api/session/2147483648/extend");

        await client.CompleteCustomerSessionAsync("portal-1", "backup", extended.SessionId, 1, "3f2504e0-4f89-11d3-9a0c-0305e82c3301");
        using (var body = JsonDocument.Parse(handler.LastRequestBody!))
        {
            body.RootElement.GetProperty("sessionId").GetInt64().Should().Be(sessionId);
        }

        await client.CloseCustomerSessionAsync(opened.SessionId);
        handler.LastUri!.AbsolutePath.Should().Be("/api/session/2147483648/close");

        opened.SessionId.Should().Be(sessionId);
        extended.SessionId.Should().Be(sessionId);
    }

    [Fact]
    public async Task GetProductPriceInfo_SendsNamesInOneRequest_AndLeavesUnknownServicesOut()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, ServicesPage(totalQuantity: 2,
            ("backup", 10m, "USD"), ("disk-storage", 0.14m, "EUR"))));

        var prices = await client.GetProductPriceInfoAsync(["backup", "disk-storage", "unknown"]);

        handler.CallCount.Should().Be(1);
        handler.LastMethod.Should().Be(HttpMethod.Get);
        handler.LastUri!.AbsolutePath.Should().Be("/api/service");

        var query = ParseQuery(handler.LastUri);
        query["status"].Should().Be("Approved");
        query["limit"].Should().Be("100");
        query["offset"].Should().Be("0");
        QueryValues(handler.LastUri, "names").Should().BeEquivalentTo("backup", "disk-storage", "unknown");

        prices.Keys.Should().BeEquivalentTo("backup", "disk-storage");
        prices["backup"].Should().Equal(new Dictionary<string, decimal> { ["USD"] = 10m });
        prices["disk-storage"].Should().Equal(new Dictionary<string, decimal> { ["EUR"] = 0.14m });
    }

    [Fact]
    public async Task GetProductPriceInfo_ServiceIgnoringNamesFilter_ReturnsOnlyRequestedServices()
    {
        // An accounting service without the names filter answers with every approved service.
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, ServicesPage(totalQuantity: 3,
            ("backup", 10m, "USD"), ("ai-tools", 0m, "USD"), ("disk-storage", 0.14m, "USD"))));

        var prices = await client.GetProductPriceInfoAsync(["ai-tools"]);

        prices.Keys.Should().Equal("ai-tools");
        prices["ai-tools"].Should().Equal(new Dictionary<string, decimal> { ["USD"] = 0m });
    }

    [Fact]
    public async Task GetProductPriceInfo_NoNames_SendsNoRequest()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, ServicesPage(totalQuantity: 0)));

        var prices = await client.GetProductPriceInfoAsync([]);

        prices.Should().BeEmpty();
        handler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task GetProductPriceInfo_AnswerLargerThanPage_ReadsEveryPage()
    {
        var offsets = new List<string>();
        var (client, _) = CreateAccountingClient(request =>
        {
            var offset = ParseQuery(request.Uri)["offset"];
            offsets.Add(offset);

            // 150 services: the first page holds 100 of them, the second the remaining 50.
            var services = Enumerable.Range(int.Parse(offset), offset == "0" ? 100 : 50)
                .Select(i => ($"service-{i}", (decimal)i, "USD"))
                .ToArray();

            return Reply(HttpStatusCode.OK, ServicesPage(150, services));
        });

        var prices = await client.GetProductPriceInfoAsync(["service-0", "service-149"]);

        offsets.Should().Equal("0", "100");
        prices["service-149"].Should().Equal(new Dictionary<string, decimal> { ["USD"] = 149m });
    }

    [Fact]
    public async Task GetCustomerBalance_BuildsBalancePathAndDeserializesResponse()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK,
            """{"accountNumber":42,"accountCurrency":"USD","subAccounts":[{"currency":"USD","amount":1500.75}]}"""));

        var balance = await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        handler.LastMethod.Should().Be(HttpMethod.Get);
        handler.LastUri!.AbsolutePath.Should().Be("/api/customer/by-name/portal-1/balance");

        balance.AccountNumber.Should().Be(42);
        balance.AccountCurrency.Should().Be("USD");
        balance.SubAccounts.Should().ContainSingle();
        balance.SubAccounts[0].Amount.Should().Be(1500.75m);
    }

    [Fact]
    public async Task RootBaseUrlWithoutSubPath_ProducesSingleSlashPath()
    {
        // A stub of its own: the shared one puts every stub under a path, which would make this a sub-path case.
        using var stub = HttpStub.AtRoot(_ => Reply(HttpStatusCode.OK, "{}"));
        var (client, handler) = CreateAccountingClient(stub, path: "");

        await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        handler.LastUri!.PathAndQuery.Should().Be("/customer/by-name/portal-1/balance");
    }

    [Fact]
    public async Task TransportFailure_IsMappedToAccountingTransportException()
    {
        // A transport failure never reaches ExceptionFactory, which only sees HTTP responses; the
        // TransportExceptionFactory keeps it inside the AccountingException hierarchy instead of leaking
        // Refit.ApiRequestException to the callers.
        var (client, _) = CreateAccountingClient(HttpStub.Unreachable());

        var act = async () => await client.GetAllCurrenciesAsync();

        (await act.Should().ThrowExactlyAsync<AccountingTransportException>())
            .WithInnerException<HttpRequestException>();
    }

    [Fact]
    public async Task Requests_IncludeValidHmacAuthorizationHeader()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, "[]"));

        await client.GetAllCurrenciesAsync();

        handler.LastAuthorization.Should().NotBeNull();

        var token = handler.LastAuthorization!;
        token.Should().StartWith($"ASC {Key}:");

        var parts = token["ASC ".Length..].Split(':');
        parts.Should().HaveCount(3);
        parts[0].Should().Be(Key);

        var timestamp = parts[1];
        timestamp.Should().MatchRegex(@"^\d{14}$");

        // The signature must be the HMAC-SHA1 of "{timestamp}\n{key}" keyed by the secret.
        token.Should().Be(ExpectedToken(Key, Secret, timestamp));
    }

    [Fact]
    public async Task PaymentRequiredResponse_ThrowsAccountingPaymentRequiredException()
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.PaymentRequired, ""));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        await act.Should().ThrowExactlyAsync<AccountingPaymentRequiredException>();
    }

    [Fact]
    public async Task BadRequestNotFoundResponse_ThrowsAccountingCustomerNotFoundException()
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.BadRequest, "Customer not found"));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        await act.Should().ThrowExactlyAsync<AccountingCustomerNotFoundException>();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task CustomerNotFoundCode_ThrowsAccountingCustomerNotFoundException(HttpStatusCode status)
    {
        // The detail does not start with "Customer", so only the code can say that the customer is missing.
        var (client, _) = CreateAccountingClient(_ => Reply(status,
            """{"title":"Error","detail":"The account of session '5' is gone","code":"customer_not_found"}"""));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        await act.Should().ThrowExactlyAsync<AccountingCustomerNotFoundException>();
    }

    [Fact]
    public async Task BadRequestWithServiceNotFoundCode_ThrowsAccountingServiceNotFoundException()
    {
        // A service that is a draft or rejected in the accounting service. The portal still has a customer: taking it
        // for a missing one would make a scheduled backup drop the schedule.
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.BadRequest,
            """{"title":"Bad request","status":400,"detail":"Service account 'backup' not found","code":"service_not_found"}"""));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        (await act.Should().ThrowExactlyAsync<AccountingServiceNotFoundException>())
            .Which.Message.Should().Be("The service is not available: Service account 'backup' not found");
    }

    [Fact]
    public async Task BadRequestWithServiceNotFoundCodeAndNoReason_DoesNotShowTheBody()
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.BadRequest,
            """{"status":400,"instance":"/customer/portal-1/session","code":"service_not_found"}"""));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        (await act.Should().ThrowExactlyAsync<AccountingServiceNotFoundException>())
            .Which.Message.Should().Be("The service is not available");
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("\"text\"")]
    [InlineData("null")]
    [InlineData("<html>Bad gateway</html>")]
    public async Task BadRequestWithABodyThatIsNotAnObject_IsAPlainFailureWithTheBody(string body)
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.BadRequest, body));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        var failure = (await act.Should().ThrowExactlyAsync<AccountingException>()).Which;

        failure.Message.Should().EndWith(body);
        failure.RequestRefused.Should().BeTrue();
    }

    [Fact]
    public async Task CodeOfAnotherKind_LeavesTheDetailReadable()
    {
        // A field of an unexpected kind is skipped; the reason next to it still decides.
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.BadRequest,
            """{"status":400,"code":5,"detail":"Customer 'portal-1' not found"}"""));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        await act.Should().ThrowExactlyAsync<AccountingCustomerNotFoundException>();
    }

    [Theory]
    [InlineData("""{"title":"Bad request","status":400,"detail":"Service account 'backup' not found"}""")]
    [InlineData("""{"title":"Bad request","status":400,"detail":"Service account 'backup' not found","code":"bad_request"}""")]
    public async Task BadRequestOfAServiceWithoutTheServiceCode_IsAPlainFailure(string body)
    {
        // Without the code the answer is neither a missing customer nor a service known to be unavailable.
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.BadRequest, body));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        var failure = (await act.Should().ThrowExactlyAsync<AccountingException>()).Which;

        failure.Message.Should().Contain("Service account 'backup' not found");
        failure.RequestRefused.Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task StatusOtherThanBadRequest_IsNotARefusedRequest(HttpStatusCode status)
    {
        // Only a 400 says the request itself is refused; a 408 or a 429 may pass on the next try.
        var (client, _) = CreateAccountingClient(_ => Reply(status, "{}"));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        (await act.Should().ThrowExactlyAsync<AccountingException>())
            .Which.RequestRefused.Should().BeFalse();
    }

    [Fact]
    public async Task OtherErrorResponse_ThrowsAccountingExceptionWithStatusAndBody()
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.InternalServerError, "boom"));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        (await act.Should().ThrowExactlyAsync<AccountingException>())
            .Which.Message.Should().Contain("InternalServerError").And.Contain("boom");
    }

    /// <summary>
    /// A server error is a failure of the accounting service, which the API reports as 502; any other status that no
    /// subclass maps answers a request of ours and stays a plain failure, 500.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    public async Task OtherErrorResponse_IsAServiceFailureOnlyForServerErrors(HttpStatusCode status, bool serviceFailed)
    {
        var (client, _) = CreateAccountingClient(_ => Reply(status, "boom"));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        (await act.Should().ThrowExactlyAsync<AccountingException>())
            .Which.ServiceFailed.Should().Be(serviceFailed);
    }

    [Fact]
    public async Task TransportFailure_IsAServiceFailure()
    {
        var (client, _) = CreateAccountingClient(HttpStub.Unreachable());

        var act = async () => await client.GetAllCurrenciesAsync();

        (await act.Should().ThrowExactlyAsync<AccountingTransportException>())
            .Which.ServiceFailed.Should().BeTrue();
    }

    [Fact]
    public async Task GetRequest_RetriesOnTransientError_ThenSucceeds()
    {
        var calls = 0;
        var (client, handler) = CreateAccountingClient(_ =>
        {
            calls++;
            return calls == 1
                ? Reply(HttpStatusCode.ServiceUnavailable, "")
                : Reply(HttpStatusCode.OK, """{"accountNumber":7}""");
        });

        var balance = await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        balance.AccountNumber.Should().Be(7);
        handler.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task GetRequest_IsNotRetried_WhenCustomerNotFound()
    {
        // A 404 "customer not found" on a customer read is a definitive result - it must not be retried.
        var (client, handler) = CreateAccountingClient(_ => CustomerNotFound());

        var act = async () => await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        await act.Should().ThrowExactlyAsync<AccountingCustomerNotFoundException>();
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task GetRequest_BadRequest_IsNotRetried()
    {
        // A 400 is an answer about the request, whatever it names: asking again cannot change it.
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.BadRequest,
            """{"title":"Bad request","status":400,"detail":"The request is not valid"}"""));

        var act = async () => await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<AccountingException>();
        handler.CallCount.Should().Be(1);
    }

    [Theory]
    [InlineData("""{"title":"Resource not found","status":404}""")]
    [InlineData("""{"title":"Resource not found","status":404,"detail":"Customer 'portal-1' has no wallet","code":"not_found"}""")]
    public async Task GetRequest_NotFoundOfSomethingElse_ThrowsNotFoundAfterRetries(string body)
    {
        // Only a 404 that names a missing customer is one; any other 404 stays a missing resource and is retried.
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.NotFound, body));

        var act = async () => await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        await act.Should().ThrowExactlyAsync<AccountingNotFoundException>();
        handler.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task PostRequest_IsNotRetried_OnTransientError()
    {
        // POST must never be retried, otherwise a non-idempotent operation could be executed twice.
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.ServiceUnavailable, "unavailable"));

        var act = async () => await client.OpenCustomerSessionAsync("portal-1", "backup", "ref", 1, 10);

        await act.Should().ThrowAsync<AccountingException>();
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task GetRequest_IsNotRetried_OnTransportFailure()
    {
        // Only a non-success answer is retried; a request that got no answer at all fails at once, so a caller that
        // counts failures (the retention job) sees each one as a single request.
        var (client, handler) = CreateAccountingClient(_ => TransportFault());

        var act = async () => await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        (await act.Should().ThrowExactlyAsync<AccountingTransportException>())
            .WithInnerException<HttpRequestException>();
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task NotConfigured_ThrowsAccountingNotConfiguredException()
    {
        var client = BuildProvider().GetRequiredService<AccountingClient>();

        client.Configured.Should().BeFalse();

        var act = async () => await client.GetCustomerBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<AccountingNotConfiguredException>();
    }

    private static string ServicesPage(int totalQuantity, params (string Name, decimal Price, string Currency)[] services)
    {
        var items = services.Select(s =>
            $$$"""{"name":"{{{s.Name}}}","priceValue":{{{s.Price.ToString(CultureInfo.InvariantCulture)}}},"currency":{"code":"{{{s.Currency}}}"}}""");

        return $$"""{"collection":[{{string.Join(",", items)}}],"totalQuantity":{{totalQuantity}}}""";
    }
}
