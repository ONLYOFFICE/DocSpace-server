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


namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// <c>POST privacyroom/recoveryKey</c>: <c>publicKey</c> is canonical base64 of exactly 32 bytes whose X25519 exchange
/// can be other than all zero; anything else is 400 and creates nothing. Bodies a typed model cannot carry go raw.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyValidationTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    public static TheoryData<string> RefusedBodies => new()
    {
        { $$"""{"publicKey":"{{NewPublicKey(31)}}"}""" },
        { $$"""{"publicKey":"{{NewPublicKey(33)}}"}""" },
        { """{"publicKey":"not base64!"}""" },
        { $$"""{"publicKey":" {{NewPublicKey()}}"}""" },
        { $$"""{"publicKey":"{{NewPublicKey()}} "}""" },
        { """{"publicKey":""}""" },
        { "{}" }
    };

    [Theory]
    [MemberData(nameof(RefusedBodies))]
    public async Task APublicKeyOfAnotherShape_Is400_AndCreatesNothing(string body)
    {
        await _filesClient.Authenticate(Owner);

        // as an object, so that the owner's password goes with it and the key alone is what is refused
        var (status, _) = await CreateRecoveryKey(JsonNode.Parse(body)!);

        status.Should().Be(400);
        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    /// <summary>
    /// The encodings of the points of small order of Curve25519 and its twist, little-endian as X25519 reads them: 0, 1,
    /// p - 1, p and p + 1 (0 and 1 again), the two points of order 8, and two with the top bit set, which the exchange
    /// ignores. With each of them the exchange is all zero whatever the private key.
    /// </summary>
    public static TheoryData<string> AllZeroExchangeKeys => new()
    {
        { "0000000000000000000000000000000000000000000000000000000000000000" },
        { "0100000000000000000000000000000000000000000000000000000000000000" },
        { "ecffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f" },
        { "edffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f" },
        { "eeffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f" },
        { "e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b800" },
        { "5f9c95bca3508c24b1d0b1559c83ef5b04445cc4581c8e86d8224eddd09f1157" },
        { "0000000000000000000000000000000000000000000000000000000000000080" },
        { "e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b880" }
    };

    [Theory]
    [MemberData(nameof(AllZeroExchangeKeys))]
    public async Task APublicKeyWithAnAllZeroExchange_Is400_AndCreatesNothing(string hex)
    {
        await _filesClient.Authenticate(Owner);

        var (status, _) = await CreateRecoveryKey(new { publicKey = Convert.ToBase64String(Convert.FromHexString(hex)) });

        status.Should().Be(400);
        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    /// <summary>The public key of Alice in RFC 7748, section 6.1: the public half of a generated pair.</summary>
    [Fact]
    public async Task ThePublicKeyOfAGeneratedPair_IsAccepted()
    {
        await _filesClient.Authenticate(Owner);
        var publicKey = Convert.ToBase64String(Convert.FromHexString("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a"));

        var (status, response) = await CreateRecoveryKey(new { publicKey });

        status.Should().Be(201);
        response.GetProperty("publicKey").GetString().Should().Be(publicKey);
    }

    [Fact]
    public async Task APublicKeyOf32Bytes_IsAccepted()
    {
        await _filesClient.Authenticate(Owner);

        var (status, _) = await CreateRecoveryKey(new { publicKey = NewPublicKey(32) });

        status.Should().Be(201);
    }

    /// <summary>
    /// The last character before the padding carries two bits after the 32nd byte. A decoder that ignores them reads the
    /// same 32 bytes as from the canonical spelling; the server refuses the value, since values are stored and compared
    /// as sent.
    /// </summary>
    [Fact]
    public async Task Base64WithSpareBitsSet_Is400()
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        var canonical = NewPublicKey();
        var spare = string.Concat(canonical.AsSpan(0, 42), alphabet[alphabet.IndexOf(canonical[42]) | 3].ToString(), "=");
        await _filesClient.Authenticate(Owner);

        var (status, _) = await CreateRecoveryKey(new { publicKey = spare });

        status.Should().Be(400);
        (await RecoveryKeyInSettings()).Should().BeNull();
    }
}
