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

namespace ASC.Files.Tests.Tests._08_Privacy.ExternalLinks;

/// <summary>
/// The router sets the Content-Security-Policy of a page from the value the portal caches in Redis: the one under
/// <c>csp:&lt;host&gt;:private</c> on <c>share/private</c>, the page that opens a link of a private item, and the full
/// one under <c>csp:&lt;host&gt;</c> elsewhere. Requested as a browser asks for a page, through the router of the stand.
/// The stand runs no client, so the router answers with its error page, and the test also covers the policy of an error
/// on <c>share/private</c>: it follows the page asked for, not the error page.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateLinkProxyCspTests(AspireAppFixture fixture) : PrivateLinkTestBase(fixture)
{
    private const string ExtraDomain = "https://cdn.example.com";

    private RawApiClient WebApi => new(_webApiClient);

    [Fact]
    public async Task ThePrivateLinkPage_GetsTheNarrowValue_AndAnotherPage_TheFullOne()
    {
        await Fixture.WaitForRouterAsync().WaitAsync(TestContext.Current.CancellationToken);
        await _webApiClient.Authenticate(Owner);

        using var saved = await WebApi.PostAsync("api/2.0/security/csp", new { domains = new[] { ExtraDomain } }, TestContext.Current.CancellationToken);
        ((int)saved.StatusCode).Should().Be(200);

        using var router = Fixture.CreateRouterClient(PortalName);

        var privateLinkPage = await PageCspAsync(router, "share/private");
        var otherPage = await PageCspAsync(router, "rooms/shared");

        privateLinkPage.Should().Contain("script-src").And.NotContain(ExtraDomain);
        otherPage.Should().Contain(ExtraDomain);
    }

    private static async Task<string> PageCspAsync(HttpClient router, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await router.SendAsync(request, TestContext.Current.CancellationToken);

        response.Headers.TryGetValues("Content-Security-Policy", out var values)
            .Should().BeTrue("the router sets the header on {0} (answered {1})", path, (int)response.StatusCode);

        return string.Join(", ", values!);
    }
}
