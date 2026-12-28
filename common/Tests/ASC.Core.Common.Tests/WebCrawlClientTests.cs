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
/// The client of the AI chat service's route <c>POST /internal/web-search/crawl</c>: what it sends (the current user's
/// cookie, the portal's address, the address and the billing source) and how it reads every answer the route
/// documents, a refusal apart from an answer it cannot know. The service is a handler at the HTTP boundary, behind the
/// standard client without cookies; nothing else of the client is replaced.
/// </summary>
public class WebCrawlClientTests
{
    private const int TenantId = 7;
    private const string ChatUrl = "http://ai-chat.test:9837";
    private const string PortalRoot = "https://portal.example.com:8443/";

    private static readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public async Task Crawl_SendsTheRouteTheUsersCookieAndThePortalsAddress()
    {
        var service = new CrawlService(_ => Answer(HttpStatusCode.OK, """{"data":[]}"""));
        var (client, cookies) = Create(service);

        await client.CrawlAsync("https://example.com/page", cancellationToken: TestContext.Current.CancellationToken);

        var request = service.Requests.Should().ContainSingle().Subject;
        request.Method.Should().Be(HttpMethod.Post);
        request.Uri.Should().Be(new Uri("http://ai-chat.test:9837/internal/web-search/crawl"));
        request.Origin.Should().Be("https://portal.example.com:8443");
        request.ForwardedHost.Should().Be("portal.example.com:8443");
        request.ForwardedProto.Should().Be("https");

        cookies.DecryptCookie(request.Authorization!, out var tenant, out var user, out _, out var expire, out _, out var loginEvent).Should().BeTrue();
        tenant.Should().Be(TenantId);
        user.Should().Be(_userId);
        expire.Should().BeAfter(DateTime.UtcNow);
        loginEvent.Should().Be(0);
    }

    [Theory]
    [InlineData("https://portal.example.com/", "https://portal.example.com", "portal.example.com", "https")]
    [InlineData("http://portal.example.com:8092", "http://portal.example.com:8092", "portal.example.com:8092", "http")]
    public async Task Crawl_PortalAddress_IsSentAsTheBrowserBehindTheRouterSendsIt(string root, string origin, string host, string scheme)
    {
        var service = new CrawlService(_ => Answer(HttpStatusCode.OK, """{"data":[]}"""));
        var (client, _) = Create(service, serverRoot: root);

        await client.CrawlAsync("https://example.com/page", cancellationToken: TestContext.Current.CancellationToken);

        var request = service.Requests.Should().ContainSingle().Subject;
        request.Origin.Should().Be(origin);
        request.ForwardedHost.Should().Be(host);
        request.ForwardedProto.Should().Be(scheme);
    }

    [Theory]
    [InlineData("http://ai-chat.test/chat", "http://ai-chat.test/chat/internal/web-search/crawl")]
    [InlineData("http://ai-chat.test/chat/", "http://ai-chat.test/chat/internal/web-search/crawl")]
    [InlineData(" http://127.0.0.1:9837 ", "http://127.0.0.1:9837/internal/web-search/crawl")]
    public async Task Crawl_ServiceAddressWithAPath_JoinsTheRouteUnderIt(string configured, string expected)
    {
        var service = new CrawlService(_ => Answer(HttpStatusCode.OK, """{"data":[]}"""));
        var (client, _) = Create(service, chatUrl: configured);

        await client.CrawlAsync("https://example.com/page", cancellationToken: TestContext.Current.CancellationToken);

        service.Requests.Should().ContainSingle().Which.Uri.Should().Be(new Uri(expected));
    }

    [Fact]
    public async Task Crawl_WithASource_SendsTheAddressAndTheSource()
    {
        var service = new CrawlService(_ => Answer(HttpStatusCode.OK, """{"data":[]}"""));
        var (client, _) = Create(service);

        await client.CrawlAsync("https://example.com/page", new WebCrawlSource("42", "room", "Handbook"), TestContext.Current.CancellationToken);

        var body = JsonNode.Parse(service.Requests.Should().ContainSingle().Subject.Body!)!.AsObject();
        body.Select(property => property.Key).Should().BeEquivalentTo("url", "source");
        body["url"]!.GetValue<string>().Should().Be("https://example.com/page");
        var source = body["source"]!.AsObject();
        source.Select(property => property.Key).Should().BeEquivalentTo("id", "type", "title");
        source["id"]!.GetValue<string>().Should().Be("42");
        source["type"]!.GetValue<string>().Should().Be("room");
        source["title"]!.GetValue<string>().Should().Be("Handbook");
    }

    [Fact]
    public async Task Crawl_WithoutASourceOrItsOptionalFields_LeavesThemOut()
    {
        var service = new CrawlService(_ => Answer(HttpStatusCode.OK, """{"data":[]}"""));
        var (client, _) = Create(service);

        await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);
        await client.CrawlAsync("https://example.com/b", new WebCrawlSource("42"), TestContext.Current.CancellationToken);

        service.Requests.Should().HaveCount(2);
        JsonNode.Parse(service.Requests[0].Body!)!.AsObject().Select(property => property.Key).Should().Equal("url");
        JsonNode.Parse(service.Requests[1].Body!)!["source"]!.AsObject().Select(property => property.Key).Should().Equal("id");
    }

    [Fact]
    public async Task Crawl_200_ReadsThePagesAndToleratesMissingFields()
    {
        const string data = """
            {"data":[
              {"id":"p1","url":"https://example.com/a","title":"A","text":"Text of A","publishedDate":"2026-01-01","author":null},
              {"url":"https://example.com/b"},
              null,
              {}
            ],"costDollars":{"total":0.001}}
            """;
        var (client, _) = Create(new CrawlService(_ => Answer(HttpStatusCode.OK, data)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Ok>().Which.Pages.Should().Equal(
            new WebPage("https://example.com/a", "A", "Text of A"),
            new WebPage("https://example.com/b", null, null),
            new WebPage(null, null, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("<html><body>Bad gateway</body></html>")]
    [InlineData("{}")]
    [InlineData("""{"data":null}""")]
    [InlineData("""{"data":{}}""")]
    [InlineData("""{"data":["https://example.com/a"]}""")]
    [InlineData("""{"data":[{"title":5}]}""")]
    public async Task Crawl_200ThatCannotBeRead_IsUnavailable(string body)
    {
        var (client, _) = Create(new CrawlService(_ => Answer(HttpStatusCode.OK, body)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Unavailable>();
    }

    public static TheoryData<int, string, Type> Refusals => new()
    {
        { 400, """{"error":"url is required"}""", typeof(WebCrawlResult.Invalid) },
        { 401, """{"error":"Unauthorized"}""", typeof(WebCrawlResult.Forbidden) },
        { 403, """{"error":"Forbidden"}""", typeof(WebCrawlResult.Forbidden) },
        { 409, """{"error":"Web search is not configured."}""", typeof(WebCrawlResult.NotConfigured) },
        { 404, """{"error":"not found"}""", typeof(WebCrawlResult.Unavailable) },
        { 405, "", typeof(WebCrawlResult.Unavailable) },
        { 429, "", typeof(WebCrawlResult.Unavailable) },
        { 500, """{"error":"internal error"}""", typeof(WebCrawlResult.Unavailable) },
        { 503, "<html>Service Unavailable</html>", typeof(WebCrawlResult.Unavailable) },
        { 504, "", typeof(WebCrawlResult.Unavailable) }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Crawl_Status_IsReadAsTheRouteDocumentsIt(int status, string body, Type expected)
    {
        var (client, _) = Create(new CrawlService(_ => Answer((HttpStatusCode)status, body)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType(expected);
    }

    [Theory]
    [InlineData("""{"error":"The provider refused the request","message":"rate limited"}""", "The provider refused the request", "rate limited")]
    [InlineData("""{"error":429}""", "429", null)]
    public async Task Crawl_502WithTheProvidersError_IsProviderFailed(string body, string error, string? message)
    {
        var (client, _) = Create(new CrawlService(_ => Answer(HttpStatusCode.BadGateway, body)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().Be(new WebCrawlResult.ProviderFailed(error, message));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>502 Bad Gateway</body></html>")]
    [InlineData("{}")]
    [InlineData("""{"error":null}""")]
    [InlineData("""{"error":{"code":1}}""")]
    [InlineData("""{"error":"x","message":5}""")]
    public async Task Crawl_502WithoutTheProvidersError_IsUnavailable(string body)
    {
        var (client, _) = Create(new CrawlService(_ => Answer(HttpStatusCode.BadGateway, body)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Unavailable>();
    }

    [Fact]
    public async Task Crawl_ConnectionFails_IsUnavailableWithTheException()
    {
        var failure = new HttpRequestException("connection refused");
        var (client, _) = Create(new CrawlService(_ => Task.FromException<HttpResponseMessage>(failure)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Unavailable>().Which.Exception.Should().BeSameAs(failure);
    }

    [Fact]
    public async Task Crawl_NoAnswerWithinTheClientsTimeout_IsUnavailable()
    {
        var (client, _) = Create(new CrawlService(async cancellation =>
        {
            await Task.Delay(Timeout.Infinite, cancellation);
            return Answer(HttpStatusCode.OK, """{"data":[]}""");
        }), timeout: TimeSpan.FromMilliseconds(200));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Unavailable>().Which.Exception.Should().BeAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public async Task Crawl_CallerCancels_Throws()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var (client, _) = Create(new CrawlService(async token =>
        {
            await cancellation.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
            return Answer(HttpStatusCode.OK, """{"data":[]}""");
        }));

        var crawl = () => client.CrawlAsync("https://example.com/a", cancellationToken: cancellation.Token);

        await crawl.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Crawl_AnswerOfTheLimit_IsRead()
    {
        var (client, _) = Create(new CrawlService(_ => Padded(WebCrawlClient.MaxResponseBytes)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Ok>().Which.Pages.Should().ContainSingle();
    }

    [Fact]
    public async Task Crawl_AnswerAboveTheLimit_IsUnavailable()
    {
        var (client, _) = Create(new CrawlService(_ => Padded(WebCrawlClient.MaxResponseBytes + 1)));

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Unavailable>();
    }

    [Fact]
    public void MaxResponseBytes_HasItsDocumentedValue()
    {
        WebCrawlClient.MaxResponseBytes.Should().Be(16 * 1024 * 1024);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("127.0.0.1:9837", true)]
    [InlineData("ftp://ai-chat.test", true)]
    public async Task Crawl_NoServiceAddress_IsUnavailableWithoutARequest(string? configured, bool warned)
    {
        var service = new CrawlService(_ => Answer(HttpStatusCode.OK, """{"data":[]}"""));
        var logger = new RecordingLogger<AiChatServiceAddress>();
        var (client, _) = Create(service, chatUrl: configured, logger: logger);

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Unavailable>();
        service.Requests.Should().BeEmpty();
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Crawl_NoPortalOrNoSignedInUser_IsForbiddenWithoutARequest(bool withTenant, bool signedIn)
    {
        var service = new CrawlService(_ => Answer(HttpStatusCode.OK, """{"data":[]}"""));
        var (client, _) = Create(service, withTenant: withTenant, signedIn: signedIn);

        var result = await client.CrawlAsync("https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

        result.Should().BeOfType<WebCrawlResult.Forbidden>();
        service.Requests.Should().BeEmpty();
    }

    private static (WebCrawlClient Client, ASC.Core.Security.Authentication.CookieStorage Cookies) Create(
        CrawlService service,
        string? chatUrl = ChatUrl,
        string serverRoot = PortalRoot,
        bool withTenant = true,
        bool signedIn = true,
        TimeSpan? timeout = null,
        ILogger<AiChatServiceAddress>? logger = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [AiChatServiceAddress.ConfigurationKey] = chatUrl,
            ["core:server-root"] = serverRoot,
            ["core:machinekey"] = "machine-key",
            ["web:hide-settings:0"] = "CookieSettings"
        }).Build();

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);

        if (withTenant)
        {
            tenantManager.SetCurrentTenant(new Tenant(TenantId, "portal"));
        }

        var authContext = signedIn ? TestAccount.SignIn(_userId) : new AuthContext(new HttpContextAccessor());
        var cookies = new ASC.Core.Security.Authentication.CookieStorage(
            new InstanceCrypto(new MachinePseudoKeys(configuration)),
            new TenantCookieSettingsHelper(new TenantCookieSettingsConfig(configuration), null!),
            NullLogger<ASC.Core.Security.Authentication.CookieStorage>.Instance);
        var links = new BaseCommonLinkUtility(new NoRequest(), new CoreBaseSettings(configuration), null!, tenantManager, NullLoggerFactory.Instance);
        var address = new AiChatServiceAddress(configuration, logger ?? NullLogger<AiChatServiceAddress>.Instance);

        return (new WebCrawlClient(new NoCookieClientOnly(service, timeout), address, tenantManager, authContext, cookies, links), cookies);
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, string body)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private static HttpResponseMessage Padded(int length)
    {
        const string head = """{"data":[{"url":"https://example.com/a","text":" """;
        const string tail = "\"}]}";
        var bytes = Encoding.UTF8.GetBytes(head + new string('x', length - head.Length - tail.Length) + tail);

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(bytes)) };
    }

    /// <summary>A context with no request, as in a worker: the portal's address comes from the configuration.</summary>
    private sealed class NoRequest : IHttpContextAccessor
    {
        public HttpContext? HttpContext
        {
            get => null;
            set { }
        }
    }

    /// <summary>The standard client without cookies, and no other name: any other client the code asked for fails the test.</summary>
    private sealed class NoCookieClientOnly(CrawlService service, TimeSpan? timeout) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            if (name != "customHttpClientNoCookie")
            {
                throw new InvalidOperationException($"The client {name} is not the one without cookies");
            }

            var client = new HttpClient(service, disposeHandler: false);

            if (timeout is { } value)
            {
                client.Timeout = value;
            }

            return client;
        }
    }

    /// <summary>The AI chat service: records each request as it arrives and answers it.</summary>
    private sealed class CrawlService(Func<CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public CrawlService(Func<CancellationToken, HttpResponseMessage> answer)
            : this(cancellation => Task.FromResult(answer(cancellation)))
        {
        }

        public List<CrawlRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new CrawlRequest(
                request.Method,
                request.RequestUri!,
                Header(request, "Authorization"),
                Header(request, "Origin"),
                Header(request, "X-Forwarded-Host"),
                Header(request, "X-Forwarded-Proto"),
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));

            return await answer(cancellationToken);
        }

        private static string? Header(HttpRequestMessage request, string name)
        {
            return request.Headers.TryGetValues(name, out var values) ? values.Single() : null;
        }
    }

    private sealed record CrawlRequest(HttpMethod Method, Uri Uri, string? Authorization, string? Origin, string? ForwardedHost, string? ForwardedProto, string? Body);
}
