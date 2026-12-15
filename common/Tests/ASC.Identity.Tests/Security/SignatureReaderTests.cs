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

using ASC.Identity.Security;

using FluentAssertions;

using Microsoft.IdentityModel.Tokens;

namespace ASC.Identity.Tests.Security;

/// <summary>What <see cref="SignatureReader"/> accepts as a signature and whom it reads from it. No host.</summary>
public class SignatureReaderTests
{
    private readonly SignatureReader _reader = new(SignatureTokens.Keys());

    [Fact]
    public async Task SignatureOfThePortalApi_GivesTheCaller()
    {
        var result = await _reader.ReadAsync(SignatureTokens.Create());

        result.Caller.Should().Be(new SignatureCaller(
            SignatureTokens.UserId, "Test User", "user@example.com", 7, SignatureTokens.TenantUrl, SignatureRole.User));
        result.Failure.Should().BeNull();
    }

    /// <summary>The developer tools restriction: is_public false turns a member who is neither admin nor guest into a guest.</summary>
    [Theory]
    [InlineData(true, false, true, SignatureRole.Admin)]
    [InlineData(true, false, false, SignatureRole.Admin)]
    [InlineData(true, true, false, SignatureRole.Admin)]
    [InlineData(false, false, true, SignatureRole.User)]
    [InlineData(false, false, false, SignatureRole.Guest)]
    [InlineData(false, true, true, SignatureRole.Guest)]
    [InlineData(false, true, false, SignatureRole.Guest)]
    public async Task Role_FollowsTheFlagsOfTheSignature(bool isAdmin, bool isGuest, bool isPublic, SignatureRole expected)
    {
        var result = await _reader.ReadAsync(SignatureTokens.Create(SignatureTokens.Claims(isAdmin, isGuest, isPublic)));

        result.Caller!.Role.Should().Be(expected);
    }

    [Theory]
    [InlineData("is_admin")]
    [InlineData("is_public")]
    public async Task MissingOrUnreadableFlag_IsFalse(string flag)
    {
        var missing = SignatureTokens.Claims(isAdmin: true, isPublic: true);
        missing.Remove(flag);
        var unreadable = SignatureTokens.Claims(isAdmin: true, isPublic: true);
        unreadable[flag] = "yes";

        var expected = flag == "is_admin" ? SignatureRole.User : SignatureRole.Admin;
        var withoutAdmin = SignatureTokens.Claims(isAdmin: false, isPublic: true);
        withoutAdmin.Remove("is_public");

        (await _reader.ReadAsync(SignatureTokens.Create(missing))).Caller!.Role.Should().Be(expected);
        (await _reader.ReadAsync(SignatureTokens.Create(unreadable))).Caller!.Role.Should().Be(expected);
        (await _reader.ReadAsync(SignatureTokens.Create(withoutAdmin))).Caller!.Role.Should().Be(SignatureRole.Guest);
    }

    [Theory]
    [InlineData("user_id", null)]
    [InlineData("user_id", "not-a-guid")]
    [InlineData("user_id", "00000000-0000-0000-0000-000000000000")]
    [InlineData("user_name", null)]
    [InlineData("user_name", " ")]
    [InlineData("user_email", null)]
    [InlineData("tenant_id", null)]
    [InlineData("tenant_id", "0")]
    [InlineData("tenant_id", "-1")]
    [InlineData("tenant_id", "one")]
    [InlineData("tenant_url", null)]
    public async Task SignatureWithoutAValidClaim_IsRefused_AndNamesTheClaim(string claim, string? value)
    {
        var claims = SignatureTokens.Claims();
        if (value is null)
        {
            claims.Remove(claim);
        }
        else
        {
            claims[claim] = value;
        }

        var result = await _reader.ReadAsync(SignatureTokens.Create(claims));

        result.Caller.Should().BeNull();
        result.Failure.Should().Contain(claim);
    }

    [Fact]
    public async Task SignatureOfAnotherMachineKey_IsRefused()
    {
        var result = await _reader.ReadAsync(SignatureTokens.Create(machineKey: SignatureTokens.OtherMachineKey));

        result.Caller.Should().BeNull();
        result.Exception.Should().BeAssignableTo<SecurityTokenException>();
    }

    [Fact]
    public async Task ExpiredSignature_IsRefused_OnceTheClockSkewIsOver()
    {
        var skew = SignatureReader.ClockSkew;

        var within = await _reader.ReadAsync(SignatureTokens.Create(expires: DateTime.UtcNow - skew + TimeSpan.FromSeconds(20)));
        var past = await _reader.ReadAsync(SignatureTokens.Create(expires: DateTime.UtcNow - skew - TimeSpan.FromSeconds(20)));

        skew.Should().Be(TimeSpan.FromSeconds(60));
        within.Caller.Should().NotBeNull();
        past.Caller.Should().BeNull();
        past.Exception.Should().BeOfType<SecurityTokenExpiredException>();
    }

    [Fact]
    public async Task SignatureWithoutExpiry_IsRefused()
    {
        var result = await _reader.ReadAsync(SignatureTokens.Create(withExpiry: false));

        result.Caller.Should().BeNull();
        result.Exception.Should().BeOfType<SecurityTokenNoExpirationException>();
    }

    [Fact]
    public async Task UnsignedToken_IsRefused()
    {
        var result = await _reader.ReadAsync(SignatureTokens.Unsigned());

        result.Caller.Should().BeNull();
    }

    [Fact]
    public async Task SignatureOfAnotherAlgorithmOnTheSameKey_IsRefused()
    {
        var result = await _reader.ReadAsync(SignatureTokens.Create(algorithm: SecurityAlgorithms.HmacSha512));

        result.Caller.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a token")]
    [InlineData("a.b.c")]
    public async Task TextThatIsNotAToken_IsRefused(string token)
    {
        var result = await _reader.ReadAsync(token);

        result.Caller.Should().BeNull();
    }
}
