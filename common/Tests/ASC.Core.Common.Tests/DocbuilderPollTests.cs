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
/// The request that asks about a started build carries its parameters in the address and no body, which the document
/// service would store as the script of the build (<see cref="DocbuilderPollCharacterizationTests"/>); the request that
/// starts a build from an address carries them in the body.
/// </summary>
public sealed class DocbuilderPollTests
{
    private const string Secret = "secret";
    private const string Url = "http://documentserver.test/docbuilder";

    [Theory]
    [InlineData(Secret)]
    [InlineData(null)]
    public async Task RequestAboutAStartedBuild_HasNoBody(string? secret)
    {
        var sent = await SendAsync("bld_1", null, secret);

        sent.Body.Should().BeNull();
        sent.Query["key"].Should().Be("bld_1");
        sent.Query["shardkey"].Should().Be("bld_1");
        sent.Query["async"].Should().Be("true");
    }

    [Fact]
    public async Task RequestAboutAStartedBuild_IsSignedInTheHeaderAndInTheAddress()
    {
        var sent = await SendAsync("bld_1", null, Secret);

        var inAddress = JsonNode.Parse(JsonWebToken.Decode(sent.Query["token"]!, Secret))!;
        var inHeader = JsonNode.Parse(JsonWebToken.Decode(sent.Header!["Bearer ".Length..], Secret))!["payload"]!;

        foreach (var payload in new[] { inAddress, inHeader })
        {
            payload["key"]!.GetValue<string>().Should().Be("bld_1");
            payload["async"]!.GetValue<bool>().Should().BeTrue();
        }
    }

    [Fact]
    public async Task RequestAboutAStartedBuild_WithoutASecret_HasNoToken()
    {
        var sent = await SendAsync("bld_1", null, null);

        sent.Query["token"].Should().BeNull();
        sent.Header.Should().BeNull();
    }

    [Fact]
    public async Task RequestThatStartsABuild_KeepsItsParametersInTheBody()
    {
        var sent = await SendAsync("bld_1", "http://portal.test/script.docbuilder", Secret);

        sent.Body.Should().Contain("http://portal.test/script.docbuilder");
        sent.Query["key"].Should().BeNull();
        sent.Query["token"].Should().BeNull();
    }

    private static async Task<SentRequest> SendAsync(string key, string? scriptUrl, string? secret)
    {
        var handler = new CapturingHandler();
        var services = new ServiceCollection();
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => handler));
        await using var provider = services.BuildServiceProvider();

        await DocumentService.DocbuilderRequestAsync(Url, key, scriptUrl, true, secret, "AuthorizationJwt", true,
            provider.GetRequiredService<IHttpClientFactory>(), TestContext.Current.CancellationToken);

        return handler.Sent!;
    }

    private sealed record SentRequest(NameValueCollection Query, string? Header, string? Body);

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public SentRequest? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = new SentRequest(
                HttpUtility.ParseQueryString(request.RequestUri!.Query),
                request.Headers.TryGetValues("AuthorizationJwt", out var values) ? values.Single() : null,
                request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken));

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"key":"bld_1","end":false}""") };
        }
    }
}
