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
/// What a request about a started build does to a build that still waits in the queue of a real document service: its
/// body is stored as the script of the build, so the build runs the body, and a request without a body leaves the script
/// alone, and that a request about a build takes its token from the header or from the address. More builds are started
/// at once than the service runs at the same time (4 converters in the AppHost). The tests of the body: red and
/// green the same on 10.0.0 and 10.0.5.1 (2026-12-19); the test of the token: run on 10.0.5.1 only (2026-12-21). Skipped unless DOCSPACE_TEST_DOCSERVICE_URL and
/// DOCSPACE_TEST_DOCSERVICE_SECRET are set, as <see cref="FillFormBuilderCharacterizationTests"/>; the name of the
/// header of the token is DOCSPACE_TEST_DOCSERVICE_HEADER, AuthorizationJwt by default.
/// </summary>
public sealed class DocbuilderPollCharacterizationTests
{
    private const int Builds = 24;
    private const string Original = "original.docx";

    private static readonly string? _url = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_URL")?.TrimEnd('/');
    private static readonly string? _secret = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_SECRET");
    private static readonly string _header = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_HEADER") ?? "AuthorizationJwt";

    private static readonly IHttpClientFactory _clientFactory = new ServiceCollection().AddHttpClient().BuildServiceProvider().GetRequiredService<IHttpClientFactory>();

    [Fact]
    public async Task RequestWithoutABody_LeavesTheScriptOfAQueuedBuildAlone()
    {
        var saved = await RunAtOnceAsync(key => DocumentService.DocbuilderRequestAsync(_url + "/docbuilder", key, null, true, _secret, _header, true, _clientFactory, TestContext.Current.CancellationToken));

        saved.Should().HaveCount(Builds).And.OnlyContain(name => name == Original);
    }

    [Fact]
    public async Task BodyOfARequest_ReplacesTheScriptOfAQueuedBuild()
    {
        var saved = await RunAtOnceAsync(async key =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{_url}/docbuilder?shardkey={key}");
            request.Headers.Add(_header, "Bearer " + JsonWebToken.Encode(new { payload = new { async = true, key } }, _secret));
            request.Headers.Accept.ParseAdd("application/json");
            request.Content = new StringContent(Script("replaced.docx"), Encoding.UTF8, "application/octet-stream");

            using var response = await _clientFactory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);
            var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;

            // a script caught half written fails the build
            if (answer["error"] != null)
            {
                return (key, new Dictionary<string, string> { ["failed"] = "" });
            }

            return (key, answer["end"]!.GetValue<bool>() ? answer["urls"].Deserialize<Dictionary<string, string>>() : null);
        });

        saved.Should().Contain("replaced.docx");
    }

    [Fact]
    public async Task StatusRequest_TakesItsTokenFromTheHeaderOrTheAddress()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(_url) && !string.IsNullOrEmpty(_secret),
            "DOCSPACE_TEST_DOCSERVICE_URL and DOCSPACE_TEST_DOCSERVICE_SECRET name no document service to ask.");

        var key = Guid.NewGuid().ToString("N");
        var payload = new { async = true, key };

        var inHeader = await AskAsync(key, JsonWebToken.Encode(new { payload }, _secret!), null);
        var inAddress = await AskAsync(key, null, JsonWebToken.Encode(payload, _secret!));
        var none = await AskAsync(key, null, null);

        inHeader["error"].Should().BeNull();
        inAddress["error"].Should().BeNull();
        none["error"]!.GetValue<int>().Should().Be(-8);
    }

    private static async Task<JsonNode> AskAsync(string key, string? headerToken, string? addressToken)
    {
        var address = $"{_url}/docbuilder?shardkey={key}&async=true&key={key}" + (addressToken == null ? "" : $"&token={addressToken}");
        using var request = new HttpRequestMessage(HttpMethod.Post, address);
        if (headerToken != null)
        {
            request.Headers.Add(_header, "Bearer " + headerToken);
        }

        request.Headers.Accept.ParseAdd("application/json");

        using var response = await _clientFactory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<string[]> RunAtOnceAsync(Func<string, Task<(string Key, Dictionary<string, string>? Urls)>> askAsync)
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(_url) && !string.IsNullOrEmpty(_secret),
            "DOCSPACE_TEST_DOCSERVICE_URL and DOCSPACE_TEST_DOCSERVICE_SECRET name no document service to run the builder on.");

        return await Task.WhenAll(Enumerable.Range(0, Builds).Select(async _ =>
        {
            await using var script = new MemoryStream(Encoding.UTF8.GetBytes(Script(Original)));
            var (key, urls) = await DocumentService.DocbuilderRequestFromFileAsync(_url + "/docbuilder/from-file", script, "script.docbuilder",
                new DocumentService.BuilderFromFileBody { Async = true }, _secret, true, _clientFactory);

            var deadline = DateTime.UtcNow.AddMinutes(2);

            while (urls == null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
                (key, urls) = await askAsync(key);
            }

            urls.Should().NotBeNull("build {0} has to end within two minutes", key);

            return urls!.Keys.Single();
        }));
    }

    // long enough for the builds started together to queue up
    private static string Script(string name) => $$"""
        builder.CreateFile("docx");
        var doc = Api.GetDocument();
        for (var i = 0; i < 3000; i++) { var p = Api.CreateParagraph(); p.AddText("Line " + i); doc.Push(p); }
        builder.SaveFile("docx", "{{name}}");
        builder.CloseFile();
        """;
}
