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

/// <summary>The address <see cref="BaseCommonLinkUtility.ServerRootPath"/> gives while a request is served.</summary>
public class ServerRootPathTests
{
    private readonly DefaultHttpContext _context = new();
    private readonly BaseCommonLinkUtility _links;

    public ServerRootPathTests()
    {
        _context.Request.Scheme = "https";
        _context.Request.Host = new HostString("portal.example.com");
        _context.Request.Path = "/api/2.0/files/@root";

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal"));

        _links = new BaseCommonLinkUtility(
            new HttpContextAccessor { HttpContext = _context },
            new CoreBaseSettings(new ConfigurationBuilder().Build()),
            null!,
            tenantManager,
            NullLoggerFactory.Instance);
    }

    [Fact]
    public void ServerRootPath_AskedTwice_IsTheRequestsRootBothTimes()
    {
        _links.ServerRootPath.Should().Be("https://portal.example.com");
        _links.ServerRootPath.Should().Be("https://portal.example.com");
    }

    [Fact]
    public void ServerRootPath_PortOfTheRequest_IsKept()
    {
        _context.Request.Host = new HostString("portal.example.com", 8443);

        _links.ServerRootPath.Should().Be("https://portal.example.com:8443");
    }

    [Fact]
    public void ServerRootPath_AddressOfTheRequestRewritten_FollowsIt()
    {
        _links.ServerRootPath.Should().Be("https://portal.example.com");

        _context.Request.Scheme = "http";
        _context.Request.Host = new HostString("other.example.com");
        _links.ServerRootPath.Should().Be("http://other.example.com");

        _context.Request.QueryString = new QueryString("?origin=https%3A%2F%2Fthird.example.com");
        _links.ServerRootPath.Should().Be("https://third.example.com");
    }

    [Fact]
    public void ServerRootPath_ServerUriSetAfterARead_IsUsed()
    {
        _links.ServerRootPath.Should().Be("https://portal.example.com");

        _links.ServerUri = "https://forced.example.com/";

        _links.ServerRootPath.Should().Be("https://forced.example.com");
    }
}
