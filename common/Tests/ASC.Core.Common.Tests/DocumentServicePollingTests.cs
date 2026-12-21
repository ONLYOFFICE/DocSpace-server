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
/// How long a build or a conversion waits before each request about it, 250 ms before the first 12 and then a second, and
/// how a conversion the caller waits for is asked about until it ends.
/// </summary>
public sealed class DocumentServicePollingTests
{
    [Theory]
    [InlineData(1, 250)]
    [InlineData(12, 250)]
    [InlineData(13, 1000)]
    [InlineData(5000, 1000)]
    public void GetDelay_IsShortOnlyForTheFirstRequests(int request, int milliseconds)
    {
        DocumentServicePolling.GetDelay(request).Should().Be(TimeSpan.FromMilliseconds(milliseconds));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    public async Task Conversion_IsStartedAsynchronouslyAndAskedAboutUntilItsEnd(bool isAsync, int requests)
    {
        var handler = new ConverterHandler("""{"endConvert":false,"percent":10}""", """{"endConvert":false,"percent":100}""",
            """{"endConvert":true,"fileUrl":"http://documentserver.test/result.pdf","fileType":"pdf"}""");

        var (percent, url, _) = await ConvertAsync(handler, isAsync);

        handler.Bodies.Should().HaveCount(requests).And.OnlyContain(body => body.Contains("\"Async\":true", StringComparison.OrdinalIgnoreCase));
        percent.Should().Be(isAsync ? 10 : 100);
        url.Should().Be(isAsync ? "" : "http://documentserver.test/result.pdf");
    }

    [Fact]
    public async Task Conversion_ThatFailsWhileItIsAskedAbout_FailsWithItsError()
    {
        var handler = new ConverterHandler("""{"endConvert":false,"percent":10}""", """{"error":-5}""");

        var failed = () => ConvertAsync(handler, false);

        (await failed.Should().ThrowAsync<DocumentService.DocumentServiceException>()).Which.Code.Should().Be(DocumentService.DocumentServiceException.ErrorCode.ConvertPassword);
    }

    [Fact]
    public async Task AskUntilEnded_PastTheLimit_EndsWithATimeout()
    {
        var asked = 0;

        var late = () => DocumentServicePolling.AskUntilEndedAsync(_ => Task.FromResult(++asked), _ => false, TimeSpan.FromMilliseconds(400));

        await late.Should().ThrowAsync<TimeoutException>();
        // asked at the start and, unless the machine is slow, after the first pause of 250 ms; the second pause runs into
        // the limit
        asked.Should().BeInRange(1, 2);
    }

    [Fact]
    public async Task AskUntilEnded_ARequestHangsPastTheLimit_EndsAtTheLimit()
    {
        var hanging = () => DocumentServicePolling.AskUntilEndedAsync(async cancellationToken =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);

            return 0;
        }, _ => false, TimeSpan.FromMilliseconds(200));

        // without the limit on the request itself the call would wait for ever, here until this guard
        await hanging.Should().ThrowAsync<TimeoutException>().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Conversion_WhoseRequestHangs_EndsAtTheLimitOfTheWait()
    {
        var services = new ServiceCollection();
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => new HangingHandler()));
        await using var provider = services.BuildServiceProvider();

        var converting = () => DocumentService.GetConvertedUriAsync("http://documentserver.test/converter", "http://portal.test/a.docx", ".docx", ".pdf", "key", null, null, null, null, null,
            false, null, null, true, provider.GetRequiredService<IHttpClientFactory>(), false, TimeSpan.FromMilliseconds(200));

        // the limit has to reach the request: without it the call would wait for the timeout of the client, here for
        // this guard
        await converting.Should().ThrowAsync<TimeoutException>().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    private static async Task<(int ResultPercent, string Url, string FileType)> ConvertAsync(ConverterHandler handler, bool isAsync)
    {
        var services = new ServiceCollection();
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => handler));
        await using var provider = services.BuildServiceProvider();

        return await DocumentService.GetConvertedUriAsync("http://documentserver.test/converter", "http://portal.test/a.docx", ".docx", ".pdf", "key", null, null, null, null, null,
            isAsync, null, null, true, provider.GetRequiredService<IHttpClientFactory>(), false);
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class ConverterHandler(params string[] answers) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answers[Bodies.Count - 1]) };
        }
    }
}
