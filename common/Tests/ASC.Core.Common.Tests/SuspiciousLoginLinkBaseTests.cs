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
/// <c>SuspiciousLoginLinkBase.IsPortalAddress</c>: the address of the sign-in request, which its sender chose, is
/// used for the links of the letter only when its host is the portal's own domain or its mapped domain.
/// </summary>
public class SuspiciousLoginLinkBaseTests
{
    [Theory]
    [InlineData("https://docs.example.com", "docs.example.com", null, true)]
    [InlineData("https://DOCS.example.com:8443/path", "docs.example.com", null, true)]
    [InlineData("http://docs.example.com", "https://docs.example.com", null, true)]
    [InlineData("https://files.customer.org", "docs.example.com", "files.customer.org", true)]
    [InlineData("https://files.customer.org", "docs.example.com", "https://files.customer.org/", true)]
    [InlineData("https://evil.example.net", "docs.example.com", null, false)]
    [InlineData("https://evil.example.net", "docs.example.com", "files.customer.org", false)]
    [InlineData("https://docs.example.com.evil.example.net", "docs.example.com", null, false)]
    [InlineData("https://evildocs.example.com", "docs.example.com", null, false)]
    [InlineData("https://evil.example.net/docs.example.com", "docs.example.com", null, false)]
    [InlineData("https://docs.example.com@evil.example.net", "docs.example.com", null, false)]
    public void IsPortalAddress_ComparesTheHostWithTheDomainsOfThePortal(string baseUri, string portalDomain, string? mappedDomain, bool expected)
    {
        ASC.Web.Studio.Core.Notify.SuspiciousLoginLinkBase.IsPortalAddress(baseUri, portalDomain, mappedDomain).Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an address")]
    [InlineData("/relative/path")]
    public void IsPortalAddress_NoAddressOrNotAnAddress_IsNotOne(string? baseUri)
    {
        ASC.Web.Studio.Core.Notify.SuspiciousLoginLinkBase.IsPortalAddress(baseUri, "docs.example.com", null).Should().BeFalse();
    }

    [Theory]
    [InlineData("ftp://docs.example.com", "docs.example.com")]
    [InlineData("javascript://docs.example.com/%0Aalert(1)", "docs.example.com")]
    [InlineData("file://localhost/etc", "localhost")]
    public void IsPortalAddress_NeitherHttpNorHttps_IsNotOne(string baseUri, string portalDomain)
    {
        ASC.Web.Studio.Core.Notify.SuspiciousLoginLinkBase.IsPortalAddress(baseUri, portalDomain, null).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("localhost")]
    public void IsPortalAddress_PortalKeepsNoAddressOfItsOwn_TakesTheAddressOfTheRequest(string? portalDomain)
    {
        // a standalone portal reached by an address it does not store: there is nothing to compare with, and the
        // address of the request is the only one that leads to it
        ASC.Web.Studio.Core.Notify.SuspiciousLoginLinkBase.IsPortalAddress("https://192.168.1.10:8092", portalDomain, null).Should().BeTrue();
    }

    [Fact]
    public void IsPortalAddress_PortalWithoutAnAddressButWithAMappedDomain_ComparesWithTheMappedDomain()
    {
        ASC.Web.Studio.Core.Notify.SuspiciousLoginLinkBase.IsPortalAddress("https://evil.example.net", "localhost", "files.customer.org").Should().BeFalse();
        ASC.Web.Studio.Core.Notify.SuspiciousLoginLinkBase.IsPortalAddress("https://files.customer.org", "localhost", "files.customer.org").Should().BeTrue();
    }
}
