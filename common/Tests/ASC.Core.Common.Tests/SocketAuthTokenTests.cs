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
public class SocketAuthTokenTests
{
    private static readonly byte[] _key = Encoding.UTF8.GetBytes("machine-key");
    private static readonly DateTime _issued = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Token_of_the_same_key_is_accepted()
    {
        var token = SocketAuthToken.Create(_key, _issued);

        token.Should().StartWith("ASC socketio:20261210120000:");
        SocketAuthToken.Validate(token, _key, _issued).Should().BeTrue();
    }

    [Fact]
    public void Token_is_accepted_for_five_minutes_and_refused_a_second_later()
    {
        var token = SocketAuthToken.Create(_key, _issued);

        SocketAuthToken.Validate(token, _key, _issued.AddMinutes(5)).Should().BeTrue();
        SocketAuthToken.Validate(token, _key, _issued.AddMinutes(5).AddSeconds(1)).Should().BeFalse();
    }

    [Fact]
    public void Token_of_a_clock_up_to_five_minutes_ahead_is_accepted_and_a_second_more_is_refused()
    {
        var token = SocketAuthToken.Create(_key, _issued);

        SocketAuthToken.Validate(token, _key, _issued.AddMinutes(-5)).Should().BeTrue();
        SocketAuthToken.Validate(token, _key, _issued.AddMinutes(-5).AddSeconds(-1)).Should().BeFalse();
    }

    [Fact]
    public void Token_of_another_key_is_refused()
    {
        var token = SocketAuthToken.Create(Encoding.UTF8.GetBytes("other-key"), _issued);

        SocketAuthToken.Validate(token, _key, _issued).Should().BeFalse();
    }

    [Fact]
    public void Token_with_a_changed_date_is_refused()
    {
        var token = SocketAuthToken.Create(_key, _issued);
        var forged = token.Replace(":20261210120000:", ":20261210120100:");

        SocketAuthToken.Validate(forged, _key, _issued.AddMinutes(1)).Should().BeFalse();
    }

    [Fact]
    public void Token_the_node_service_accepted_is_accepted()
    {
        // authService.js: HMAC-SHA1 over "date\nkey", base64, key name read from the fifth character on.
        using var hmac = new HMACSHA1(_key);
        var hash = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes("20261210120000\nsocketio")));

        SocketAuthToken.Validate($"ASC socketio:20261210120000:{hash}", _key, _issued).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bearer eyJhbGciOiJIUzI1NiJ9.e30.x")]
    [InlineData("ASC socketio:not-a-date:hash")]
    [InlineData("ASC socketio:20261210120000")]
    public void Malformed_token_is_refused(string? token)
    {
        SocketAuthToken.Validate(token, _key, _issued).Should().BeFalse();
    }
}
