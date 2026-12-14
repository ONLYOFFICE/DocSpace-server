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

using System.Security.Cryptography;

using ASC.Identity.Core.Migration;

using FluentAssertions;

namespace ASC.Identity.Tests.Migration;

/// <summary>
/// Values the Java service encrypted: produced by its own compiled <c>AesEncryptionService</c>
/// (common-utilities/target/classes) on 2026-12-13, one call of <c>encrypt</c> per row.
/// </summary>
public class JavaCiphertextTests
{
    private const string Secret = "test-encryption-secret-key";
    private const string ClientSecret = "6zIv2SfqhuaHfzvHKQ4Ob6pO735yYKFYcTVmpK4snKFOClj8dqXFO0k2Geq0e7yYGEIU/sTJ1BVnsa9CVzp6kSUIaiTJdBn7tkM+fdseqAo=";

    [Theory]
    [InlineData("test-encryption-secret-key", "7c8a3f0e-5b2d-4e91-9a6c-1f2e3d4c5b6a", "6zIv2SfqhuaHfzvHKQ4Ob6pO735yYKFYcTVmpK4snKFOClj8dqXFO0k2Geq0e7yYGEIU/sTJ1BVnsa9CVzp6kSUIaiTJdBn7tkM+fdseqAo=")]
    [InlineData("secret", "aB3$kL9#mN2@pQ7!", "hjCv3M+XTQwB3iDpljQtrwaLs2ZclUQYB6t6EwvfcSv2wyGNweJAYcxq0weRs2HPZkukZY1AIyrhNhU/")]
    [InlineData("пароль-ключ", "секрет клиента ✓", "R4/zNFTfy0vQ9vD+opws5Zqp6/mRkBq5DATZToobDeTiW/02seQFS/5pa119iH2aY+zuFWTgkEGyv0YKAWhn8ZveMVl5GljRg+M0")]
    [InlineData("test-encryption-secret-key", "", "bm+O3gIQMjfMYhhnG6S9VC2KodvKMIriAolv0xSv7jKtBlASaHURQtJF7l0=")]
    public void ValueTheJavaServiceEncrypted_IsDecrypted(string secret, string plain, string cipherText)
    {
        JavaCiphertext.Decrypt(cipherText, secret).Should().Be(plain);
    }

    /// <summary>
    /// Values this service encrypted, decrypted by the Java <c>AesEncryptionService</c> (common-utilities/target/classes) on
    /// 2026-12-14: an item of the client table the new service writes is read by the Java one.
    /// </summary>
    [Theory]
    [InlineData("test-encryption-secret-key", "7c8a3f0e-5b2d-4e91-9a6c-1f2e3d4c5b6a", "vWgg4eMR0W6ugn4Ubpyg4ZLqa9iNtc973Os56+qai9te4AjLekm+29/8oXH6SgtLY1wkckqPzwQKW2d3A/NHy9QLQMtpTO/MzGlReIJeOBI=")]
    [InlineData("пароль-ключ", "секрет клиента ✓", "sUaq0lT4KJ2OfpiE1d5AXzu/dkOUWJwGthRd5CfHJnZtRK6oZAQFu/RpTBbOm3WlxwY8+w4SBiwxP8fzx6xzwWOIJ5GkRHIIjAm1")]
    [InlineData("secret", "", "owNWHBPx/OfNGVotXo/6tmoJgBOoCm07EAA6USfLN6DtYNeOD7FaPajCi/Y=")]
    public void ValueThisServiceEncrypted_HasTheJavaLayout(string secret, string plain, string cipherText)
    {
        JavaCiphertext.Decrypt(cipherText, secret).Should().Be(plain);
    }

    [Fact]
    public void Encrypt_IsDecrypted_WithANewIvAndSaltEachTime()
    {
        var first = JavaCiphertext.Encrypt("a secret", Secret);
        var second = JavaCiphertext.Encrypt("a secret", Secret);

        JavaCiphertext.Decrypt(first, Secret).Should().Be("a secret");
        var firstBytes = Convert.FromBase64String(first);
        var secondBytes = Convert.FromBase64String(second);
        firstBytes.Should().HaveCount(12 + 16 + "a secret".Length + 16);
        firstBytes[..12].Should().NotEqual(secondBytes[..12], "the iv");
        firstBytes[12..28].Should().NotEqual(secondBytes[12..28], "the salt");
    }

    [Fact]
    public void WrongSecret_OrADamagedValue_IsRefused()
    {
        var bytes = Convert.FromBase64String(ClientSecret);
        bytes[^1] ^= 1;

        FluentActions.Invoking(() => JavaCiphertext.Decrypt(ClientSecret, "another-secret")).Should().Throw<CryptographicException>();
        FluentActions.Invoking(() => JavaCiphertext.Decrypt(Convert.ToBase64String(bytes), Secret)).Should().Throw<CryptographicException>();
        FluentActions.Invoking(() => JavaCiphertext.Decrypt("not-base64", Secret)).Should().Throw<CryptographicException>();
        FluentActions.Invoking(() => JavaCiphertext.Decrypt(Convert.ToBase64String(new byte[43]), Secret)).Should().Throw<CryptographicException>();
    }
}
