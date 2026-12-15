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
/// The address an OAuth token is introspected at. The identity service names its endpoints with the scheme of the
/// internal hop behind the proxy, so on an HTTPS portal the discovery document said "http://portal/oauth2/introspect";
/// the request was redirected and every call with a developer token ended in a 500.
/// </summary>
public class IntrospectionEndpointResolutionTests
{
    [Theory]
    [InlineData("https://portal.example.com/oauth2", "http://portal.example.com/oauth2/introspect", "https://portal.example.com/oauth2/introspect")]
    [InlineData("https://portal.example.com/oauth2", "http://PORTAL.example.com/oauth2/introspect", "https://portal.example.com/oauth2/introspect")]
    [InlineData("https://portal.example.com:8443/oauth2", "http://portal.example.com/oauth2/introspect", "https://portal.example.com:8443/oauth2/introspect")]
    [InlineData("http://localhost:8092/oauth2", "http://localhost:8092/oauth2/introspect", "http://localhost:8092/oauth2/introspect")]
    public void EndpointOnTheAuthorityHost_TakesTheAuthoritySchemeAndPort(string authority, string discovered, string expected)
    {
        HttpClientTokenIntrospectionExtensions.ResolveIntrospectionEndpoint(authority, discovered).Should().Be(expected);
    }

    [Fact]
    public void EndpointOnAnotherHost_IsUsedAsTheDocumentNamesIt()
    {
        HttpClientTokenIntrospectionExtensions
            .ResolveIntrospectionEndpoint("https://portal.example.com/oauth2", "http://idp.example.org/connect/introspect")
            .Should().Be("http://idp.example.org/connect/introspect");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void MissingEndpoint_FallsBackToTheIdentityServicePath(string? discovered)
    {
        HttpClientTokenIntrospectionExtensions
            .ResolveIntrospectionEndpoint("https://portal.example.com/oauth2/", discovered)
            .Should().Be("https://portal.example.com/oauth2/introspect");
    }

    [Theory]
    [InlineData("https://portal.example.com/oauth2", "http://portal.example.com/oauth2/jwks", "https://portal.example.com/oauth2/jwks")]
    [InlineData("https://portal.example.com/oauth2", "http://portal.example.com/.well-known/openid-configuration?x=1", "https://portal.example.com/.well-known/openid-configuration?x=1")]
    [InlineData("https://portal.example.com/oauth2", "https://idp.example.org/keys", "https://idp.example.org/keys")]
    [InlineData("/oauth2", "http://portal.example.com/oauth2/jwks", "http://portal.example.com/oauth2/jwks")]
    public void DocumentAddress_OnTheAuthorityHostOnly_TakesTheAuthoritySchemeAndPort(string authority, string address, string expected)
    {
        HttpClientTokenIntrospectionExtensions.ResolveOnAuthority(authority, address).Should().Be(expected);
    }

    [Fact]
    public void RelativeEndpoint_IsResolvedAgainstTheAuthority()
    {
        HttpClientTokenIntrospectionExtensions
            .ResolveIntrospectionEndpoint("https://portal.example.com/oauth2", "/oauth2/introspect")
            .Should().Be("https://portal.example.com/oauth2/introspect");
    }
}
