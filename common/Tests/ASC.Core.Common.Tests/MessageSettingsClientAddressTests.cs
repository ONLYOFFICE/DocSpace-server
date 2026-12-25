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
/// The address and the user agent the portal records and decides by (the second factor of <c>trustedIps</c>, the login
/// and link-password lockouts, the audit) are the connection's. Only a verified document server callback names the
/// editor's in its query (<c>request-x-real-ip</c>, <c>request-user-agent</c>); any other request that names them is
/// not believed.
/// </summary>
public class MessageSettingsClientAddressTests
{
    private const string ConnectionIp = "192.0.2.1";
    private const string NamedIp = "203.0.113.7";
    private const string ConnectionAgent = "ConnectionAgent/1.0";
    private const string NamedAgent = "NamedAgent/2.0";

    private static DefaultHttpContext NewContext(string? headerName = null, string? headerValue = null, string namedIp = NamedIp)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ConnectionIp);
        context.Request.Headers.UserAgent = ConnectionAgent;
        context.Request.QueryString = new QueryString(
            $"?request-x-real-ip={Uri.EscapeDataString(namedIp)}&request-user-agent={Uri.EscapeDataString(NamedAgent)}");

        if (headerName != null)
        {
            context.Request.Headers[headerName] = headerValue;
        }

        return context;
    }

    [Fact]
    public void GetIP_AddressNamedInTheQueryOfAnyRequest_IsNotBelieved()
    {
        var context = NewContext();

        MessageSettings.GetIP(context.Request).Should().Be(ConnectionIp);
        MessageSettings.GetUAHeader(context.Request).Should().Be(ConnectionAgent);
    }

    [Fact]
    public void GetIP_VerifiedCallback_TakesTheEditorsAddressAndAgentFromTheQuery()
    {
        var context = NewContext();

        MessageSettings.UseCallbackClient(context);

        MessageSettings.GetIP(context.Request).Should().Be(NamedIp);
        MessageSettings.GetUAHeader(context.Request).Should().Be(NamedAgent);
    }

    [Theory]
    [InlineData("2001:db8::7")]
    [InlineData("::ffff:203.0.113.7")]
    public void GetIP_VerifiedCallback_TakesAnIPv6AddressToo(string named)
    {
        var context = NewContext(namedIp: named);

        MessageSettings.UseCallbackClient(context);

        MessageSettings.GetIP(context.Request).Should().Be(named);
    }

    /// <summary>
    /// The callback's URL is believed for an address only: any other value of the parameter leaves the record with
    /// the connection's address. The user agent of the same URL is still taken.
    /// </summary>
    [Theory]
    [InlineData("not-an-address")]
    [InlineData("203.0.113.7, 198.51.100.1")]
    [InlineData("203.0.113.7<script>")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void GetIP_VerifiedCallbackWhoseAddressIsNotAnAddress_KeepsTheConnectionsAddress(string named)
    {
        var context = NewContext(namedIp: named);

        MessageSettings.UseCallbackClient(context);

        MessageSettings.GetIP(context.Request).Should().Be(ConnectionIp);
        MessageSettings.GetUAHeader(context.Request).Should().Be(NamedAgent);
    }

    [Theory]
    [InlineData("X-Remote-Ip-Address")]
    [InlineData("x-remote-ip-address")]
    public void GetHttpHeaders_RemoteAddressHeaderTheCallerSent_IsReplacedByTheRequestsAddress(string headerName)
    {
        var context = NewContext(headerName, NamedIp);

        var headers = MessageSettings.GetHttpHeaders(context.Request);

        MessageSettings.GetIP(headers).Should().Be(ConnectionIp);
        headers.Keys.Where(k => string.Equals(k, "X-Remote-Ip-Address", StringComparison.OrdinalIgnoreCase))
            .Should().ContainSingle("the caller's copy is dropped, not kept next to ours");
    }
}
