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

namespace ASC.Web.Api.Tests.Tests._04_Portal.Lifecycle;

/// <summary>
/// POST apisystem/portal/validateportalname — the rules a portal name has to pass, anonymously, on a server
/// installation (the tenant service checks the name; no hosting cache).
/// </summary>
[Trait("Category", "Portal")]
public class SystemApiPortalNameTests(AspireAppFixture fixture) : PortalLifecycleTestBase(fixture)
{
    [Fact]
    public async Task ValidatePortalName_FreeName_IsReadyToRegister()
    {
        var (status, body) = await ApiSystemAsync(HttpMethod.Post, "portal/validateportalname", new { portalName = FreePortalName() });

        status.Should().Be(HttpStatusCode.OK);
        body.GetProperty("message").GetString().Should().Be("portalNameReadyToRegister");
    }

    [Fact]
    public async Task ValidatePortalName_TakenNameInUpperCaseWithSpaces_IsTakenWithVariants()
    {
        var (status, body) = await ApiSystemAsync(HttpMethod.Post, "portal/validateportalname", new { portalName = $"  {Clients.PortalName.ToUpperInvariant()} " });

        status.Should().Be(HttpStatusCode.BadRequest, "the name is trimmed and lower-cased before it is checked");
        body.GetProperty("error").GetString().Should().Be("portalNameExist");
        body.GetProperty("variants").EnumerateArray().Select(v => v.GetString()).Should().Contain(Clients.PortalName);
    }

    [Theory]
    [InlineData("", "portalNameEmpty")]
    [InlineData("ab", "tooShortError")]
    [InlineData("a234567890123456789012345678901234567890123456789012345678901234", "tooShortError")]
    [InlineData("bad_name", "portalNameIncorrect")]
    [InlineData("-abcdefg", "portalNameIncorrect")]
    [InlineData("abcdefg-", "portalNameIncorrect")]
    [InlineData("xn--80akhbyknj4f", "portalNameIncorrect")]
    public async Task ValidatePortalName_BrokenRule_ReturnsItsCode(string portalName, string expectedError)
    {
        var (status, body) = await ApiSystemAsync(HttpMethod.Post, "portal/validateportalname", new { portalName });

        status.Should().Be(HttpStatusCode.BadRequest);
        body.GetProperty("error").GetString().Should().Be(expectedError);
    }

    [Fact]
    public async Task ValidatePortalName_ConfiguredMinimumAndSixtyThreeCharacters_AreAccepted()
    {
        // buildtools/config/appsettings.json lowers web:alias:min from the default 6 to 3; the maximum stays 63.
        var shortest = "s" + Guid.NewGuid().ToString("N")[..2];
        var sixtyThree = "l" + string.Concat(Enumerable.Repeat(Guid.NewGuid().ToString("N"), 2))[..62];

        foreach (var portalName in new[] { shortest, sixtyThree })
        {
            var (status, body) = await ApiSystemAsync(HttpMethod.Post, "portal/validateportalname", new { portalName });

            status.Should().Be(HttpStatusCode.OK, $"{portalName.Length} characters are within the configured 3-63");
            body.GetProperty("message").GetString().Should().Be("portalNameReadyToRegister");
        }
    }

    /// <summary>
    /// A removed portal keeps its renamed alias (<c>name_deleted</c>) and its mapped domain until it is purged. When
    /// the name was taken again, the variants of the busy name listed that alias too and told anyone that a portal of
    /// that name had been deleted. They now list only the names of portals that are not pending removal.
    /// </summary>
    [Fact]
    public async Task ValidatePortalName_NameTakenAgainAfterDeletion_ListsNeitherTheDeletedAliasNorItsMappedDomain()
    {
        // Arrange
        var portalName = Clients.PortalName;
        var mappedDomain = $"{Stem(portalName)}md.example.com";
        await _webApiClient.Authenticate(Owner);
        await _commonSettingsApi.SaveDnsSettingsAsync(new DnsSettingsRequestDto(mappedDomain, true), TestContext.Current.CancellationToken);

        using (var deleted = await _webApi.DeleteAsync("api/2.0/portal/deleteportalimmediately", TestContext.Current.CancellationToken))
        {
            deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var (registered, registration) = await ApiSystemAsync(HttpMethod.Post, "portal/register", new
        {
            portalName,
            firstName = "Portal",
            lastName = "Owner",
            email = Initializer.OwnerEmail,
            password = Initializer.OwnerPassword,
            language = "en-US",
            timeZoneName = "UTC",
            skipWelcome = true
        });
        registered.Should().Be(HttpStatusCode.OK, registration.ToString());

        // Act
        var (status, body) = await ApiSystemAsync(HttpMethod.Post, "portal/validateportalname", new { portalName });

        // Assert
        status.Should().Be(HttpStatusCode.BadRequest);
        var variants = Variants(body);
        variants.Should().Contain(portalName);
        variants.Should().NotContain(v => v.Contains("_deleted"));
        variants.Should().NotContain(mappedDomain);
    }

    [Fact]
    public async Task ValidatePortalName_TakenName_ListsTheMappedDomainsOfItsStem()
    {
        // Arrange
        var mappedDomain = $"{Stem(Clients.PortalName)}md.example.com";
        await _webApiClient.Authenticate(Owner);
        await _commonSettingsApi.SaveDnsSettingsAsync(new DnsSettingsRequestDto(mappedDomain, true), TestContext.Current.CancellationToken);

        // Act
        var (status, body) = await ApiSystemAsync(HttpMethod.Post, "portal/validateportalname", new { portalName = Clients.PortalName });

        // Assert
        status.Should().Be(HttpStatusCode.BadRequest);
        Variants(body).Should().Contain([Clients.PortalName, mappedDomain]);
    }

    /// <summary>
    /// No API writes <c>tenants_forbiden</c>, so the address is inserted for the test and removed after it; it is
    /// unique to this portal's stem, so no other test can meet it.
    /// </summary>
    [Fact]
    public async Task ValidatePortalName_TakenName_ListsTheForbiddenAddressesOfItsStem()
    {
        // Arrange
        var forbidden = $"{Stem(Clients.PortalName)}fb";
        await AddForbiddenAddressAsync(forbidden);

        try
        {
            // Act
            var (status, body) = await ApiSystemAsync(HttpMethod.Post, "portal/validateportalname", new { portalName = Clients.PortalName });

            // Assert
            status.Should().Be(HttpStatusCode.BadRequest);
            Variants(body).Should().Contain([Clients.PortalName, forbidden]);
        }
        finally
        {
            await RemoveForbiddenAddressAsync(forbidden);
        }
    }

    /// <summary>
    /// The name with its trailing digits cut, as the variants of a busy name are looked up. The 3 is the stack's
    /// shortest portal name (<c>web:alias:min</c> in the test configuration).
    /// </summary>
    private static string Stem(string name)
    {
        while (name.Length > 3 && char.IsDigit(name[^1]))
        {
            name = name[..^1];
        }

        return name;
    }

    private static List<string> Variants(JsonElement body)
    {
        return body.GetProperty("variants").EnumerateArray().Select(v => v.GetString()!).ToList();
    }

    private async Task AddForbiddenAddressAsync(string address)
    {
        await using var db = await Fixture.CreateDbContextAsync<TenantDbContext>(TestContext.Current.CancellationToken);

        db.TenantForbiden.Add(new DbTenantForbiden { Address = address });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task RemoveForbiddenAddressAsync(string address)
    {
        await using var db = await Fixture.CreateDbContextAsync<TenantDbContext>(TestContext.Current.CancellationToken);

        await db.TenantForbiden.Where(row => row.Address == address).ExecuteDeleteAsync(TestContext.Current.CancellationToken);
    }
}
