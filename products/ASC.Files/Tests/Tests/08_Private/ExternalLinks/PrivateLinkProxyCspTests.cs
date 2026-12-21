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
/// The router sets the Content-Security-Policy of a page for the page asked for: <c>share/encrypted</c>, the page that
/// opens a link of a private item, and in 4.1 its former path <c>share/private</c>, gets the narrow value (cached under <c>csp:&lt;host&gt;:private</c>, or, when the key
/// is missing, <c>privateLinkHeader</c> of <c>GET security/csp</c>), and another page the full one. Which of the two
/// sources answered is not told apart here. Requested as a browser opens a page, through the router of the stand, whose
/// client pages come from the router's own client server.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateLinkProxyCspTests(AspireAppFixture fixture) : PrivateLinkTestBase(fixture)
{
    private const string ExtraDomain = "https://cdn.example.com";

    [Theory]
    [InlineData("share/encrypted")]
    [InlineData("share/private")]
    public async Task ThePrivateLinkPage_GetsTheNarrowValue_AndAnotherPage_TheFullOne(string page)
    {
        await Fixture.WaitForRouterAsync().WaitAsync(TestContext.Current.CancellationToken);
        await _webApiClient.Authenticate(Owner);

        var saved = await _cspApi.ConfigureCspAsync(new CspRequestDto([ExtraDomain]), TestContext.Current.CancellationToken);
        saved.Response.Header.Should().Contain(ExtraDomain);

        using var router = Fixture.CreateRouterClient(PortalName);

        var privateLinkPage = await PageCspAsync(router, page);
        var otherPage = await PageCspAsync(router, "rooms/shared");

        privateLinkPage.Csp.Should().Contain("script-src").And.NotContain(ExtraDomain, "{0} answered {1}", page, privateLinkPage.Status);
        otherPage.Csp.Should().Contain(ExtraDomain, "rooms/shared answered {0}", otherPage.Status);
    }

    private static async Task<(int Status, string Csp)> PageCspAsync(HttpClient router, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd("text/html");

        using var response = await router.SendAsync(request, TestContext.Current.CancellationToken);

        response.Headers.TryGetValues("Content-Security-Policy", out var values)
            .Should().BeTrue("the router sets the header on {0} (answered {1})", path, (int)response.StatusCode);

        return ((int)response.StatusCode, string.Join(", ", values!));
    }
}
