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
/// The named clients of the document service: each one carries a single resilience pipeline, however many of a
/// process's service extensions register them, the clients behind the "SSL verification off" switch accept any
/// certificate, a timeout shorter than the client's own bounds one attempt and not the request, and a timeout or
/// retry count that does not parse
/// or is out of bounds neither stops the registration nor breaks the clients.
/// </summary>
/// <remarks>
/// The Monolith runs the services of every host in one process, so it calls <c>AddDocumentServiceHttpClient</c> once
/// for each host extension that registers the clients. Every call used to add another resilience handler to the same
/// named client, and the handlers nest: the outer one retries the inner one, so a request that fails fast was tried
/// many more times than configured, within the client's 100-second timeout.
/// </remarks>
public sealed class DocumentServiceHttpClientTests : IDisposable
{
    private readonly ServiceProvider _provider;

    public DocumentServiceHttpClientTests()
    {
        var configuration = Configuration(timeout: null, @try: null);
        var services = new ServiceCollection();

        services.AddDocumentServiceHttpClient(configuration);
        services.AddDocumentServiceHttpClient(configuration);
        services.AddDocumentServiceHttpClient(configuration);

        _provider = services.BuildServiceProvider();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RegisteredThreeTimes_ClientHasOneResiliencePipeline(bool sslVerification)
    {
        HttpHandlerProbe.ResilienceHandlers(_provider, DocumentService.GetHttpClientName(sslVerification)).Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SslIgnoringClients_AcceptAnUntrustedCertificate(bool customClient)
    {
        var name = customClient ? DocumentService.CustomSslVerificationClient : DocumentService.GetHttpClientName(sslVerification: false);

        HttpHandlerProbe.AcceptsUntrustedCertificate(HttpHandlerProbe.Primary(_provider, name)).Should().BeTrue();
    }

    [Fact]
    public void VerifyingClient_KeepsTheDefaultCertificateValidation()
    {
        var primary = HttpHandlerProbe.Primary(_provider, DocumentService.GetHttpClientName(sslVerification: true));

        HttpHandlerProbe.AcceptsUntrustedCertificate(primary).Should().BeFalse();
    }

    /// <summary>
    /// The values used to be read with <c>Convert.ToInt32</c> during the registration, so one that did not parse
    /// stopped the host from starting; a timeout under a second became a zero timeout and a retry count of 0 or less
    /// an invalid strategy, which failed every request once the host ran.
    /// </summary>
    [Theory]
    [InlineData("x", null)]
    [InlineData("500", null)]
    [InlineData("0", null)]
    [InlineData(null, "x")]
    [InlineData(null, "0")]
    [InlineData(null, "-1")]
    public void BrokenSettings_ClientsStillRegisterAndBuild(string? timeout, string? @try)
    {
        var services = new ServiceCollection();

        services.AddDocumentServiceHttpClient(Configuration(timeout, @try));

        using var provider = services.BuildServiceProvider();

        HttpHandlerProbe.ResilienceHandlers(provider, DocumentService.GetHttpClientName(sslVerification: true)).Should().Be(1);
        HttpHandlerProbe.ResilienceHandlers(provider, DocumentService.GetHttpClientName(sslVerification: false)).Should().Be(1);
    }

    /// <summary>
    /// The timeout bounds one attempt: an attempt that hangs is cancelled and the next one is sent.
    /// </summary>
    /// <remarks>
    /// The pipeline used to add the timeout before the retry. The first strategy added is the outer one, so the
    /// timeout bounded all attempts together, and an attempt that hung ended the request with
    /// <c>TimeoutRejectedException</c> at the configured timeout, with no retry.
    /// </remarks>
    [Fact]
    public async Task HangingAttempt_IsCancelledByTheTimeoutAndRetried()
    {
        var name = DocumentService.GetHttpClientName(sslVerification: true);
        var primary = new FirstAttemptHangsHandler();
        var services = new ServiceCollection();

        services.AddDocumentServiceHttpClient(Configuration(timeout: "1000", @try: "1"));
        services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(() => primary);

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(name);

        using var response = await client.GetAsync("http://docservice.test/", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        primary.Attempts.Should().Be(2);
    }

    /// <summary>
    /// A refusal the same request would meet again is answered at once; everything that can pass is retried.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, 1)]
    [InlineData(HttpStatusCode.Unauthorized, 1)]
    [InlineData(HttpStatusCode.PaymentRequired, 1)]
    [InlineData(HttpStatusCode.Forbidden, 1)]
    [InlineData(HttpStatusCode.MethodNotAllowed, 1)]
    [InlineData(HttpStatusCode.NotAcceptable, 1)]
    [InlineData(HttpStatusCode.Gone, 1)]
    [InlineData(HttpStatusCode.LengthRequired, 1)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, 1)]
    [InlineData(HttpStatusCode.RequestUriTooLong, 1)]
    [InlineData(HttpStatusCode.UnsupportedMediaType, 1)]
    [InlineData(HttpStatusCode.UnprocessableEntity, 1)]
    [InlineData(HttpStatusCode.NotFound, 2)]
    [InlineData(HttpStatusCode.RequestTimeout, 2)]
    [InlineData(HttpStatusCode.Conflict, 2)]
    [InlineData(HttpStatusCode.Locked, 2)]
    [InlineData((HttpStatusCode)425, 2)]
    [InlineData(HttpStatusCode.TooManyRequests, 2)]
    [InlineData(HttpStatusCode.InternalServerError, 2)]
    [InlineData(HttpStatusCode.BadGateway, 2)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 2)]
    public async Task ErrorStatus_IsRetriedUnlessItRefusesTheRequestItself(HttpStatusCode status, int attempts)
    {
        var name = DocumentService.GetHttpClientName(sslVerification: true);
        var primary = new AlwaysAnswersHandler(status);
        var services = new ServiceCollection();

        services.AddDocumentServiceHttpClient(Configuration(timeout: null, @try: "1"));
        services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(() => primary);

        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(name);

        using var response = await client.GetAsync("http://docservice.test/", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(status);
        primary.Attempts.Should().Be(attempts);
    }

    /// <summary>
    /// A refused connection ends a request that asks for it and is retried for every other one; another failure of the
    /// connection is retried for both.
    /// </summary>
    [Theory]
    [InlineData(SocketError.ConnectionRefused, true, 1)]
    [InlineData(SocketError.ConnectionRefused, false, 2)]
    [InlineData(SocketError.ConnectionRefused, null, 2)]
    [InlineData(SocketError.ConnectionReset, true, 2)]
    public async Task FailedConnection_IsRetriedUnlessRefusedAndTheRequestAsksToEnd(SocketError error, bool? failOnRefused, int attempts)
    {
        var primary = new CountingHandler(new FailingConnectionHandler(error));

        await SendRefusedAsync(primary, "http://docservice.test/", failOnRefused);

        primary.Attempts.Should().Be(attempts);
    }

    /// <summary>
    /// The exception the predicate reads is the one the real handler throws for a port nobody listens on.
    /// </summary>
    [Fact]
    public async Task ClosedPort_IsTheRefusedConnectionThatEndsTheRequest()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var primary = new CountingHandler(new SocketsHttpHandler());

        await SendRefusedAsync(primary, $"http://127.0.0.1:{port}/", failOnRefused: true);

        primary.Attempts.Should().Be(1);
    }

    private static async Task SendRefusedAsync(HttpMessageHandler primary, string address, bool? failOnRefused)
    {
        var name = DocumentService.GetHttpClientName(sslVerification: true);
        var services = new ServiceCollection();

        services.AddDocumentServiceHttpClient(Configuration(timeout: null, @try: "1"));
        services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(() => primary);

        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(name);

        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (failOnRefused is { } value)
        {
            request.Options.Set(DocumentServiceHttpClientSettings.FailOnRefusedConnectionKey, value);
        }

        var send = async () => await client.SendAsync(request, TestContext.Current.CancellationToken);

        await send.Should().ThrowAsync<HttpRequestException>();
    }

    public void Dispose()
    {
        _provider.Dispose();
    }

    private sealed class CountingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private int _attempts;

        public int Attempts => _attempts;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attempts);

            return base.SendAsync(request, cancellationToken);
        }
    }

    /// <summary>Fails every request the way a failed connection does.</summary>
    private sealed class FailingConnectionHandler(SocketError error) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException(HttpRequestError.ConnectionError, "connection failed", new SocketException((int)error));
        }
    }

    /// <summary>Gives every request the same status.</summary>
    private sealed class AlwaysAnswersHandler(HttpStatusCode status) : HttpMessageHandler
    {
        private int _attempts;

        public int Attempts => _attempts;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attempts);

            return Task.FromResult(new HttpResponseMessage(status));
        }
    }

    /// <summary>
    /// Hangs on the first request until it is cancelled, and answers 200 to every later one.
    /// </summary>
    private sealed class FirstAttemptHangsHandler : HttpMessageHandler
    {
        private int _attempts;

        public int Attempts => _attempts;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _attempts) == 1)
            {
                await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private static IConfiguration Configuration(string? timeout, string? @try)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["files:docservice:timeout"] = timeout,
                ["files:docservice:try"] = @try
            })
            .Build();
    }
}
