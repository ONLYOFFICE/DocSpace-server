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
/// Which address the links of a portal are built from. Whoever sends a request chooses the address it names (the
/// Host, the forwarded host, the <c>origin</c> query parameter), and a confirmation link built from it hands its key
/// to that host (bug 86456). The address is used only when the portal keeps it.
/// </summary>
[Trait("Bug", "86456")]
public sealed class PortalLinkAddressTests
{
    private const string Domain = "docs.example.com";
    private const string AliasDomain = "docs.example.org";
    private const string Mapped = "files.company.com";
    private const string Foreign = "another.example.net";

    private static readonly string[] _known = ["https://203.0.113.7", "http://docspace.lan:8080"];

    [Theory]
    // the portal's own hosts are kept with the scheme and the port of the request
    [InlineData("https://docs.example.com/x", "", "https://docs.example.com/")]
    [InlineData("http://DOCS.example.com:8443/x", "", "http://docs.example.com:8443/")]
    [InlineData("https://docs.example.org/x", "", "https://docs.example.org/")]
    [InlineData("https://files.company.com/x", "", "https://files.company.com/")]
    [InlineData("http://files.company.com:8443/x", "", "http://files.company.com:8443/")]
    // any other host of the request gives the mapped domain
    [InlineData("https://another.example.net/x", "", "https://files.company.com/")]
    [InlineData("http://localhost:5000/x", "", "http://files.company.com/")]
    [InlineData("https://docs.example.com.another.example.net/x", "", "https://files.company.com/")]
    // the origin parameter is taken when the request came by another host and it names the portal's
    [InlineData("http://internal:8092/x", "https://docs.example.com", "https://docs.example.com/")]
    [InlineData("https://docs.example.com/x", "http://another.example.net", "https://docs.example.com/")]
    [InlineData("http://internal:8092/x", "http://another.example.net", "http://files.company.com/")]
    // a request by the portal's own host keeps its scheme and port whatever the origin parameter names
    [InlineData("https://docs.example.com/x", "http://docs.example.com:81", "https://docs.example.com/")]
    [InlineData("https://files.company.com/x", "http://docs.example.com:81", "https://files.company.com/")]
    // an https request is not moved to http by the origin parameter, also when it came by another host
    [InlineData("https://another.example.net/x", "http://docs.example.com:81", "https://files.company.com/")]
    // an internal call over http by the portal's own host follows the https address the origin parameter names
    [InlineData("http://docs.example.com:8092/x", "https://docs.example.com", "https://docs.example.com/")]
    [InlineData("http://files.company.com:8092/x", "https://files.company.com", "https://files.company.com/")]
    // the same call with an origin of another host stays the request's
    [InlineData("http://docs.example.com:8092/x", "https://another.example.net", "http://docs.example.com:8092/")]
    public void Choose_PortalWithMappedDomain_UsesOnlyItsOwnHosts(string request, string origin, string expected)
    {
        var address = PortalLinkAddress.Choose(new Uri(request), ToUri(origin), Domain, AliasDomain, Mapped, _known);

        address.Should().Be(new Uri(expected));
    }

    [Theory]
    // without a mapped domain another host gives the portal's domain, with the scheme and the port of the request
    [InlineData("https://another.example.net/x", "", "https://docs.example.com/")]
    [InlineData("http://another.example.net:8092/x", "", "http://docs.example.com:8092/")]
    [InlineData("http://127.0.0.1:8092/x", "", "http://docs.example.com:8092/")]
    [InlineData("http://files.company.com/x", "", "http://docs.example.com/")]
    // an address the owner opened another portal by means nothing to a portal with a domain
    [InlineData("https://203.0.113.7/x", "", "https://docs.example.com/")]
    [InlineData("https://docs.example.com/x", "https://203.0.113.7", "https://docs.example.com/")]
    // an https request by another host is not moved to http by the origin parameter
    [InlineData("https://another.example.net/x", "http://docs.example.com:81", "https://docs.example.com/")]
    public void Choose_PortalWithDomain_OtherHostGivesTheDomain(string request, string origin, string expected)
    {
        var address = PortalLinkAddress.Choose(new Uri(request), ToUri(origin), Domain, AliasDomain, null, _known);

        address.Should().Be(new Uri(expected));
    }

    [Theory]
    // a mapped domain kept with its scheme gives that scheme
    [InlineData("https://files.company.com", "http://another.example.net/x", "https://files.company.com/")]
    [InlineData("HTTP://Files.Company.com/", "https://another.example.net/x", "http://files.company.com/")]
    // a portal that has only a mapped domain
    [InlineData("files.company.com", "http://203.0.113.7/x", "http://files.company.com/")]
    // the mapped domain is kept without a port: the port of a request by another host is not taken
    [InlineData("files.company.com", "http://203.0.113.7:8443/x", "http://files.company.com/")]
    // a mapped domain kept with a port and a path gives its own port
    [InlineData("files.company.com:8443/docs", "http://203.0.113.7/x", "http://files.company.com:8443/")]
    // a request by an address the owner opened the portal by is still not the mapped domain
    [InlineData("files.company.com", "https://203.0.113.7/x", "https://files.company.com/")]
    public void Choose_MappedDomainOfAPortalWithoutDomain_IsTheKeptAddress(string mapped, string request, string expected)
    {
        var address = PortalLinkAddress.Choose(new Uri(request), null, "localhost", null, mapped, _known);

        address.Should().Be(new Uri(expected));
    }

    [Theory]
    // a known address is given as it was kept: the scheme and the port of the request do not change it
    [InlineData("https://203.0.113.7/x", "", "https://203.0.113.7/")]
    [InlineData("http://203.0.113.7:8092/x", "", "https://203.0.113.7/")]
    [InlineData("http://DocSpace.lan:8080/x", "", "http://docspace.lan:8080/")]
    // any other host gives the address kept last
    [InlineData("http://another.example.net/x", "", "http://docspace.lan:8080/")]
    [InlineData("http://localhost:5000/x", "", "http://docspace.lan:8080/")]
    // the origin parameter is a known address, or it is passed over
    [InlineData("http://internal:8092/x", "https://203.0.113.7", "https://203.0.113.7/")]
    [InlineData("https://203.0.113.7/x", "http://another.example.net", "https://203.0.113.7/")]
    [InlineData("http://internal:8092/x", "http://another.example.net", "http://docspace.lan:8080/")]
    // the origin parameter names a known host by another port: the kept address of that host
    [InlineData("http://internal:8092/x", "http://docspace.lan:9999", "http://docspace.lan:8080/")]
    // a request by a known address is not moved to another known address by the origin parameter
    [InlineData("https://203.0.113.7/x", "http://docspace.lan:8080", "https://203.0.113.7/")]
    public void Choose_PortalWithoutDomain_UsesOnlyKnownAddresses(string request, string origin, string expected)
    {
        var address = PortalLinkAddress.Choose(new Uri(request), ToUri(origin), "localhost", null, null, _known);

        address.Should().Be(new Uri(expected));
    }

    [Fact]
    public void Choose_KnownAddressesOfOneHost_PrefersTheSchemeAndPortOfTheRequest()
    {
        string[] known = ["http://203.0.113.7:8080", "https://203.0.113.7", "http://203.0.113.7:9090"];

        PortalLinkAddress.Choose(new Uri("https://203.0.113.7/x"), null, "localhost", null, null, known).Should().Be(new Uri("https://203.0.113.7/"));
        PortalLinkAddress.Choose(new Uri("http://203.0.113.7:8080/x"), null, "localhost", null, null, known).Should().Be(new Uri("http://203.0.113.7:8080/"));
        PortalLinkAddress.Choose(new Uri("http://203.0.113.7/x"), null, "localhost", null, null, known).Should().Be(new Uri("http://203.0.113.7:9090/"));
    }

    /// <summary>
    /// Until an address of the owner is kept (its browser names one in a request other than a GET) there is nothing
    /// to compare with, and the address the request came by
    /// is used; a loopback address gives <c>localhost</c>. The origin parameter is not taken.
    /// </summary>
    [Theory]
    [InlineData("http://203.0.113.7:8092/x", "", "http://203.0.113.7:8092/")]
    [InlineData("http://127.0.0.1:8092/x", "", "http://localhost:8092/")]
    [InlineData("http://203.0.113.7/x", "http://another.example.net", "http://203.0.113.7/")]
    public void Choose_PortalWithoutDomainAndKnownAddresses_UsesTheRequest(string request, string origin, string expected)
    {
        var uri = new Uri(request);
        var originUri = ToUri(origin);

        PortalLinkAddress.Choose(uri, originUri, "localhost", null, null, []).Should().Be(new Uri(expected));
        PortalLinkAddress.Choose(uri, originUri, null, null, null, null).Should().Be(new Uri(expected));
        PortalLinkAddress.Choose(uri, originUri, "localhost", null, null, ["not an address"]).Should().Be(new Uri(expected));
    }

    /// <summary>
    /// A portal without a domain that keeps no address yet uses the address the installation is configured with,
    /// when there is one, and not the address a request came by.
    /// </summary>
    [Theory]
    [InlineData("http://another.example.net/x", "", "https://docspace.company.com:8443/")]
    [InlineData("http://127.0.0.1:8092/x", "http://another.example.net", "https://docspace.company.com:8443/")]
    public void Choose_PortalWithoutDomainAndKnownAddresses_UsesTheConfiguredAddress(string request, string origin, string expected)
    {
        var configured = PortalLinkAddress.ConfiguredAddress("https://docspace.company.com:8443/");

        PortalLinkAddress.Choose(new Uri(request), ToUri(origin), "localhost", null, null, [], configured).Should().Be(new Uri(expected));
        // the owner's addresses and a host of the portal's own come before it
        PortalLinkAddress.Choose(new Uri(request), null, "localhost", null, null, _known, configured).Should().Be(new Uri("http://docspace.lan:8080/"));
        PortalLinkAddress.Choose(new Uri("https://another.example.net/x"), null, Domain, null, null, [], configured).Should().Be(new Uri("https://docs.example.com/"));
    }

    [Theory]
    [InlineData("https://docspace.company.com:8443/docs", "https://docspace.company.com:8443/")]
    [InlineData("HTTP://DocSpace.Company.com", "http://docspace.company.com/")]
    [InlineData("", "")]
    [InlineData("http://*/", "")]
    [InlineData("http://+:80", "")]
    [InlineData("http://localhost:8092", "")]
    [InlineData("http://127.0.0.1", "")]
    [InlineData("docspace.company.com", "")]
    [InlineData("ftp://docspace.company.com", "")]
    public void ConfiguredAddress_ServerRoot_IsAPublicHttpAddressOrNothing(string serverRoot, string expected)
    {
        PortalLinkAddress.ConfiguredAddress(serverRoot).Should().Be(ToUri(expected));
    }

    /// <summary>
    /// The editing service's callback names the portal's address in its origin parameter. Once the callback's
    /// signature is checked, a portal that keeps no address yet builds the links of that request from it.
    /// </summary>
    [Fact]
    public void WithCallbackOrigin_NoAddressKept_UsesTheOriginForTheRequest()
    {
        var known = PortalLinkAddress.WithCallbackOrigin(new KnownPortalAddresses(1, []), new Uri("https://203.0.113.7:8443/x?y=1"));

        known.Should().NotBeNull();
        known.TenantId.Should().Be(1);
        known.Addresses.Should().Equal("https://203.0.113.7:8443");

        PortalLinkAddress.Choose(new Uri("http://internal:8092/x"), new Uri("https://203.0.113.7:8443"), "localhost", null, null, known.Addresses)
            .Should().Be(new Uri("https://203.0.113.7:8443/"));
    }

    [Fact]
    public void WithCallbackOrigin_NothingToTake_ReturnsNull()
    {
        var origin = new Uri("https://203.0.113.7");

        // a portal with a host of its own has no list
        PortalLinkAddress.WithCallbackOrigin(null, origin).Should().BeNull();
        // the owner's addresses are not replaced
        PortalLinkAddress.WithCallbackOrigin(new KnownPortalAddresses(1, _known), origin).Should().BeNull();
        PortalLinkAddress.WithCallbackOrigin(new KnownPortalAddresses(1, []), null).Should().BeNull();
        PortalLinkAddress.WithCallbackOrigin(new KnownPortalAddresses(1, []), new Uri("http://localhost:8092")).Should().BeNull();
    }

    /// <summary>
    /// An address is kept from the owner's session in a browser only: a client that signs requests with a key or a
    /// token names the Host and the Origin itself.
    /// </summary>
    [Theory]
    [InlineData("", true)]
    [InlineData("Bearer sk-a.0123456789", false)]
    [InlineData("Basic dXNlcjpwYXNz", false)]
    [InlineData("0123456789", false)]
    public void IsSessionRequest_AuthorizationHeader_IsNotASession(string authorization, bool expected)
    {
        var context = new DefaultHttpContext();
        if (authorization.Length > 0)
        {
            context.Request.Headers.Authorization = authorization;
        }

        PortalLinkAddress.IsSessionRequest(context.Request).Should().Be(expected);
    }

    /// <summary>
    /// The editing service's calls come by the internal address over http and name the portal's address in the
    /// origin parameter: storage addresses for them follow the scheme of that address.
    /// </summary>
    [Theory]
    [InlineData("https", "", true)]
    [InlineData("http", "", false)]
    [InlineData("http", "?origin=https://docs.example.com", true)]
    [InlineData("https", "?origin=http://docs.example.com", false)]
    [InlineData("http", "?origin=docs.example.com", false)]
    public void IsSecure_OriginParameter_GivesTheScheme(string scheme, string query, bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        context.Request.Host = new HostString("internal", 8092);
        context.Request.QueryString = new QueryString(query);

        SecureHelper.IsSecure(context, NullLoggerFactory.Instance).Should().Be(expected);
    }

    [Theory]
    [InlineData("localhost", "", false)]
    [InlineData("LOCALHOST", " ", false)]
    [InlineData("", "", false)]
    [InlineData("docs.example.com", "", true)]
    [InlineData("localhost", "files.company.com", true)]
    [InlineData("localhost", "https://files.company.com", true)]
    public void HasOwnHost_DomainOrMappedDomain_DecidesWhetherThePortalKeepsAHost(string domain, string mapped, bool expected)
    {
        PortalLinkAddress.HasOwnHost(domain, mapped).Should().Be(expected);
    }

    [Theory]
    // the browser's Origin, when the request came by the same host
    [InlineData("https://198.51.100.9", "https://198.51.100.9/api/2.0/people", "https://198.51.100.9")]
    [InlineData("HTTP://DocSpace.Example.NET:8080", "http://docspace.example.net:8080/x", "http://docspace.example.net:8080")]
    // a proxy that ends TLS and does not pass the scheme on: the browser's scheme is kept
    [InlineData("https://198.51.100.9", "http://198.51.100.9/x", "https://198.51.100.9")]
    [InlineData("https://198.51.100.9:8443", "http://198.51.100.9:8443/x", "https://198.51.100.9:8443")]
    public void Remember_OriginOfTheRequestsHost_IsAddedLast(string origin, string request, string added)
    {
        var addresses = PortalLinkAddress.Remember(_known, origin, new Uri(request));

        addresses.Should().Equal("https://203.0.113.7", "http://docspace.lan:8080", added);
    }

    [Theory]
    // no Origin, or one that is not an address
    [InlineData("", "http://198.51.100.9/x")]
    [InlineData("null", "http://198.51.100.9/x")]
    [InlineData("ftp://198.51.100.9", "http://198.51.100.9/x")]
    // a call from another site, and a call a service makes by an internal address
    [InlineData("https://another.example.net", "https://198.51.100.9/x")]
    [InlineData("https://198.51.100.9", "http://onlyoffice-router:8092/x")]
    // this machine
    [InlineData("http://localhost:8092", "http://localhost:8092/x")]
    [InlineData("http://127.0.0.1", "http://127.0.0.1/x")]
    // a page on another port of the host, and another scheme
    [InlineData("http://198.51.100.9:8081", "http://198.51.100.9/x")]
    [InlineData("http://198.51.100.9", "http://198.51.100.9:8081/x")]
    [InlineData("https://198.51.100.9:8443", "http://198.51.100.9/x")]
    [InlineData("http://198.51.100.9:8443", "https://198.51.100.9:8443/x")]
    [InlineData("https://198.51.100.9", "http://198.51.100.9:8081/x")]
    // an http page of a host the portal is reached by over https
    [InlineData("http://198.51.100.9", "https://198.51.100.9/x")]
    // already the last one
    [InlineData("HTTP://DOCSPACE.LAN:8080", "http://docspace.lan:8080/x")]
    public void Remember_NothingToAdd_ReturnsNull(string origin, string request)
    {
        PortalLinkAddress.Remember(_known, origin, new Uri(request)).Should().BeNull();
    }

    /// <summary>
    /// A request by an unknown host gets the last address, so the address the owner uses now has to be the last:
    /// an address opened once, long ago, must not stay the answer.
    /// </summary>
    [Fact]
    public void Remember_KnownAddressThatIsNotTheLast_MovesToTheEnd()
    {
        var addresses = PortalLinkAddress.Remember(_known, "https://203.0.113.7", new Uri("https://203.0.113.7/x"));

        addresses.Should().Equal("http://docspace.lan:8080", "https://203.0.113.7");
        PortalLinkAddress.Choose(new Uri("http://another.example.net/x"), null, "localhost", null, null, addresses).Should().Be(new Uri("https://203.0.113.7/"));
    }

    /// <summary>
    /// A service with no internal address of its own is reached by its public one, a path under the portal's
    /// address: there is nothing to replace the address with, and the file is left where the service named it.
    /// </summary>
    [Fact]
    public void ReplaceDocumentAddress_NoInternalAddress_LeavesTheFileOfAnotherHost()
    {
        const string url = "https://docs.company.com/ds-vpath/cache/files/1/output.docx";

        var result = DocumentServiceConnector.ReplaceDocumentAddress(url, "https://203.0.113.7/ds-vpath/", "/ds-vpath/", "https://203.0.113.7/ds-vpath/", "/ds-vpath/");

        result.Should().Be(url);
    }

    [Fact]
    public void KnownFor_AddressesOfAnotherPortal_AreNotUsed()
    {
        var known = new KnownPortalAddresses(7, _known);

        PortalLinkAddress.KnownFor(known, 7).Should().Equal(_known);
        PortalLinkAddress.KnownFor(known, 8).Should().BeNull();
        PortalLinkAddress.KnownFor(null, 7).Should().BeNull();
    }

    [Fact]
    public void Remember_ListIsFull_DropsTheOldestAddress()
    {
        var known = Enumerable.Range(1, PortalLinkAddress.MaxKnownAddresses).Select(i => $"http://198.51.100.{i}").ToList();

        var addresses = PortalLinkAddress.Remember(known, "http://198.51.100.99", new Uri("http://198.51.100.99/x"));

        addresses.Should().HaveCount(PortalLinkAddress.MaxKnownAddresses);
        addresses.Should().NotContain("http://198.51.100.1");
        addresses[^1].Should().Be("http://198.51.100.99");
        addresses[0].Should().Be("http://198.51.100.2");
    }

    [Fact]
    public void Remember_NoAddressesYet_StartsTheList()
    {
        PortalLinkAddress.Remember(null, "https://198.51.100.9", new Uri("https://198.51.100.9/x")).Should().Equal("https://198.51.100.9");
    }
    [Fact]
    public void Remember_NoOriginHeader_ReturnsNull()
    {
        PortalLinkAddress.Remember(_known, null, new Uri("http://198.51.100.9/x")).Should().BeNull();
    }

    [Fact]
    public void HasOwnHost_NothingKept_IsFalse()
    {
        PortalLinkAddress.HasOwnHost(null, null).Should().BeFalse();
    }

    /// <summary>
    /// The editing service names its files by the public address its session was opened by. With the service kept
    /// under the portal's own address, a file is taken from the internal address whichever host names it; with a
    /// service on an address of its own, only a file under that address is.
    /// </summary>
    [Theory]
    // under the address of the portal's links
    [InlineData("/ds-vpath/", "https://203.0.113.7/ds-vpath/cache/files/1/output.docx?md5=a", "http://docservice:8000/cache/files/1/output.docx?md5=a")]
    // under another address of the portal, which its links do not lead to
    [InlineData("/ds-vpath/", "https://docs.company.com/ds-vpath/cache/files/1/output.docx", "http://docservice:8000/cache/files/1/output.docx")]
    [InlineData("ds-vpath", "https://docs.company.com/DS-vpath/cache/files/1/output.docx", "http://docservice:8000/cache/files/1/output.docx")]
    // internal already
    [InlineData("/ds-vpath/", "http://docservice:8000/cache/files/1/output.docx", "http://docservice:8000/cache/files/1/output.docx")]
    // another path, on any host: not the service's address
    [InlineData("/ds-vpath/", "https://docs.company.com/other/cache/files/1/output.docx", "https://docs.company.com/other/cache/files/1/output.docx")]
    [InlineData("/ds-vpath/", "https://docs.company.com/ds-vpath-2/output.docx", "https://docs.company.com/ds-vpath-2/output.docx")]
    // a service on an address of its own: the path alone decides nothing
    [InlineData("https://203.0.113.7/ds-vpath/", "https://203.0.113.7/ds-vpath/cache/files/1/output.docx", "http://docservice:8000/cache/files/1/output.docx")]
    [InlineData("https://203.0.113.7/ds-vpath/", "https://docs.company.com/ds-vpath/cache/files/1/output.docx", "https://docs.company.com/ds-vpath/cache/files/1/output.docx")]
    [InlineData("", "https://docs.company.com/ds-vpath/cache/files/1/output.docx", "https://docs.company.com/ds-vpath/cache/files/1/output.docx")]
    [InlineData("/", "https://docs.company.com/ds-vpath/cache/files/1/output.docx", "https://docs.company.com/ds-vpath/cache/files/1/output.docx")]
    [InlineData("/", "https://docs.company.com//cache/files/1/output.docx", "https://docs.company.com//cache/files/1/output.docx")]
    public void ReplaceDocumentAddress_FileOfTheService_GoesToTheInternalAddress(string publicUrl, string url, string expected)
    {
        var result = DocumentServiceConnector.ReplaceDocumentAddress(url, "https://203.0.113.7/ds-vpath/", publicUrl, "http://docservice:8000/", "http://docservice:8000/");

        new Uri(result).Should().Be(new Uri(expected));
    }

    private static Uri? ToUri(string address)
    {
        return string.IsNullOrEmpty(address) ? null : new Uri(address);
    }
}
