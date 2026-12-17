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

[Trait("Category", "Socket")]
public class SocketHandshakeRulesTests
{
    [Theory]
    [InlineData("bearer a.b.c", "a.b.c")]
    [InlineData("Bearer a.b.c", "a.b.c")]
    [InlineData("Basic a", null)]
    [InlineData("a.b.c", null)]
    [InlineData(null, null)]
    public void A_bearer_token_is_read_whatever_the_case_of_the_scheme(string? authorization, string? expected)
    {
        SocketHandshakeRules.GetBearerToken(authorization).Should().Be(expected);
    }

    [Theory]
    [InlineData("files:read", true)]
    [InlineData("files:write", true)]
    [InlineData("*:read", true)]
    [InlineData("*:write", true)]
    [InlineData("rooms:write", false)]
    [InlineData("accounts:read", false)]
    [InlineData("openid", false)]
    public void Only_a_files_scope_opens_a_socket(string scope, bool expected)
    {
        SocketHandshakeRules.ScopesAllow(["openid", scope]).Should().Be(expected);
        SocketHandshakeRules.ScopesAllow([]).Should().BeFalse();
    }

    [Fact]
    public void The_scopes_that_open_a_socket_are_those_the_api_reads_files_with()
    {
        SocketHandshakeRules.OAuthScopes.Should().BeEquivalentTo(
            [.. ASC.Api.Core.Auth.AuthorizationExtension.ScopesMap["GET api/[^/]+/files"], "*:read", "*:write"]);
    }

    [Theory]
    [InlineData(-86_400, false)]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(3_600, true)]
    public void A_socket_of_a_token_ends_with_it_and_a_token_that_is_over_opens_none(int secondsLeft, bool opens)
    {
        var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var validTo = now.AddSeconds(secondsLeft);

        SocketHandshakeRules.GetSocketEnd(validTo, now).Should().Be(opens ? validTo : null);
    }

    [Fact]
    public void A_token_without_an_end_opens_no_socket()
    {
        SocketHandshakeRules.GetSocketEnd(new JwtSecurityToken().ValidTo, DateTime.UtcNow).Should().BeNull();
    }

    [Fact]
    public void A_warning_is_let_through_once_per_interval()
    {
        // The interval of every throttle of the sockets: they are all created without one.
        var throttle = new WarningThrottle();

        throttle.ShouldLog(1_000).Should().BeTrue();
        throttle.ShouldLog(1_000 + 59_999).Should().BeFalse();
        throttle.ShouldLog(1_000 + 60_000).Should().BeTrue();
    }
}
