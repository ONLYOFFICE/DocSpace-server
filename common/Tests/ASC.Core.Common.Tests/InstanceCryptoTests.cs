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
/// The two formats of <see cref="InstanceCrypto"/>. The values of the former format below were written by the
/// implementation this one replaces, and the values of the current format by another implementation of it (HKDF-SHA256
/// and AES-256-GCM of Node's <c>crypto</c> module), so the tests do not only read what this class wrote itself.
/// </summary>
[Trait("Category", "Crypto")]
public class InstanceCryptoTests
{
    private const string MachineKey = "test-machine-key-0123456789";

    // The mark, the format version and the id of the key.
    private const int HeaderSize = 6;

    // "secret value" in the former format, under MachineKey.
    private const string LegacySecretValue = "aSntdgSoCAi854AvUEUVQg==";

    private static readonly InstanceCryptoPurpose[] _purposes = Enum.GetValues<InstanceCryptoPurpose>();

    public static TheoryData<InstanceCryptoPurpose, InstanceCryptoPurpose> PurposePairs()
    {
        var pairs = new TheoryData<InstanceCryptoPurpose, InstanceCryptoPurpose>();

        foreach (var written in _purposes)
        {
            foreach (var read in _purposes.Where(read => read != written))
            {
                pairs.Add(written, read);
            }
        }

        return pairs;
    }

    [Theory]
    [InlineData("", "JPYrxg61vO/r4/ptI3iICg==")]
    [InlineData("a", "MzrvaW06eYX+otC2MrG7Gw==")]
    [InlineData("secret value", LegacySecretValue)]
    [InlineData("user@example.com", "WEBivmuiMAqDRMjDhH+3pkrI5eu23zPCECEfj1vLynU=")]
    [InlineData("пароль 🙂", "jNRJTI7iNaq5S7ZeQOwitmfa4ii0JaU9OubBd4/p/wk=")]
    public async Task Decrypt_ValueOfTheFormerFormat_IsStillRead(string expected, string stored)
    {
        var crypto = CreateCrypto();

        crypto.Decrypt(stored).Should().Be(expected);
        (await crypto.DecryptAsync(stored)).Should().Be(expected);
    }

    [Fact]
    public async Task Decrypt_BytesOfTheFormerFormatInAnotherEncoding_AreStillRead()
    {
        // "pass" as UTF-16, the way the LDAP settings keep their password.
        var stored = Convert.FromBase64String("hNUAT5CDffuEM3q+SvJW3Q==");
        var crypto = CreateCrypto();

        crypto.Decrypt(stored, new UnicodeEncoding()).Should().Be("pass");
        (await crypto.DecryptAsync(stored, new UnicodeEncoding())).Should().Be("pass");
    }

    [Fact]
    public void Decrypt_NothingAtAll_IsAnEmptyTextAsItWasBefore()
    {
        CreateCrypto().Decrypt(string.Empty).Should().BeEmpty();
    }

    [Theory]
    [InlineData(InstanceCryptoPurpose.Storage, "пароль 🙂 secret", "0MWazgEAAAECAwQFBgcICQoLlDc4W5wPckJMOo6pY6RXFQc2oVVXZz6AXxCWePiAEsBEcj6lSSKOhA==")]
    [InlineData(InstanceCryptoPurpose.AuthCookie, "user$1$2", "0MWazgEAoKGio6SlpqeoqaqroZrP9hOQKtHD5dISAp8+uBCgvlN5pIjh")]
    [InlineData(InstanceCryptoPurpose.Storage, "", "0MWazgEA////////////////QLnjDEHxHqh/eHW5SnZ6hw==")]
    [InlineData(InstanceCryptoPurpose.LoginProfile, "Id→external-id", "0MWazgEAEBESExQVFhcYGRobO9mnzAOJFxPT7mb4953iTEs7whDUeU5qOa5g48Fmd+4=")]
    [InlineData(InstanceCryptoPurpose.DownloadName, "Documents.zip", "0MWazgEAICEiIyQlJicoKSorY8poZs5kGI4aBFttS65UfChW2m8oq4d/Unjr4kk=")]
    public void Decrypt_ValueOfTheCurrentFormatWrittenByAnotherImplementation_IsRead(InstanceCryptoPurpose purpose, string expected, string written)
    {
        CreateCrypto().Decrypt(written, purpose).Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Purposes))]
    public async Task Encrypt_AnyPurpose_WritesTheCurrentFormatAndReadsItBack(InstanceCryptoPurpose purpose)
    {
        // Arrange
        const string text = "user-cookie:1:66faa6e4-f133-11ea-b126-00ffeec8b4ef:привет";
        var crypto = CreateCrypto();

        // Act
        var first = crypto.Encrypt(text, purpose);
        var second = await crypto.EncryptAsync(text, purpose);
        var bytes = await crypto.EncryptAsync(Encoding.UTF8.GetBytes(text), purpose);

        // Assert: the header, a 12-byte nonce and a 16-byte tag around the text, and a new nonce each time.
        var raw = Convert.FromBase64String(first);
        raw.Should().HaveCount(6 + 12 + Encoding.UTF8.GetByteCount(text) + 16);
        raw.Take(6).Should().Equal(0xD0, 0xC5, 0x9A, 0xCE, 0x01, 0x00);
        InstanceCrypto.HasCurrentFormat(raw).Should().BeTrue();
        second.Should().NotBe(first);

        crypto.Decrypt(first, purpose).Should().Be(text);
        (await crypto.DecryptAsync(second, purpose)).Should().Be(text);
        crypto.Decrypt(bytes, purpose: purpose).Should().Be(text);
        (await crypto.DecryptAsync(bytes, purpose: purpose)).Should().Be(text);
    }

    // Two lengths of a value: 45 bytes, which no value of the former format has, and 48 bytes, three of its blocks.
    private static readonly string[] _texts = ["eleven byte", "fourteen bytes"];

    public static TheoryData<InstanceCryptoPurpose, InstanceCryptoPurpose, string> PurposePairsAndTexts()
    {
        var rows = new TheoryData<InstanceCryptoPurpose, InstanceCryptoPurpose, string>();

        foreach (var written in _purposes)
        {
            foreach (var read in _purposes.Where(read => read != written))
            {
                foreach (var text in _texts)
                {
                    rows.Add(written, read, text);
                }
            }
        }

        return rows;
    }

    public static TheoryData<InstanceCryptoPurpose, string> PurposesAndTexts()
    {
        var rows = new TheoryData<InstanceCryptoPurpose, string>();

        foreach (var purpose in _purposes)
        {
            foreach (var text in _texts)
            {
                rows.Add(purpose, text);
            }
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(PurposePairsAndTexts))]
    public void Decrypt_ValueOfAnotherPurpose_IsRefused(InstanceCryptoPurpose written, InstanceCryptoPurpose read, string text)
    {
        var crypto = CreateCrypto();
        var value = crypto.Encrypt(text, written);

        var act = () => crypto.Decrypt(value, read);

        act.Should().Throw<CryptographicException>().WithMessage("*for this purpose*");
    }

    [Theory]
    [MemberData(nameof(PurposesAndTexts))]
    public void Decrypt_ValueWithAnyOneByteAfterTheHeaderChanged_IsRefused(InstanceCryptoPurpose purpose, string text)
    {
        // Arrange
        var crypto = CreateCrypto();
        var value = Convert.FromBase64String(crypto.Encrypt(text, purpose));

        for (var i = HeaderSize; i < value.Length; i++)
        {
            var changed = (byte[])value.Clone();
            changed[i] ^= 0x01;

            // Act
            var act = () => crypto.Decrypt(changed, purpose: purpose);

            // Assert: the value still carries the header, so it is checked as one of the current format.
            act.Should().Throw<CryptographicException>($"byte {i} was changed").WithMessage("*has been changed*");
        }
    }

    [Theory]
    [MemberData(nameof(PurposesAndTexts))]
    public void Decrypt_ValueWithAByteOfTheHeaderChanged_IsAValueOfTheFormerFormat(InstanceCryptoPurpose purpose, string text)
    {
        // Arrange
        var crypto = CreateCrypto();
        var value = Convert.FromBase64String(crypto.Encrypt(text, purpose));

        for (var i = 0; i < HeaderSize; i++)
        {
            var changed = (byte[])value.Clone();
            changed[i] ^= 0x01;

            // Act
            InstanceCrypto.HasCurrentFormat(changed).Should().BeFalse($"byte {i} of the header was changed");
            var act = () => crypto.Decrypt(changed, purpose: purpose);

            // Assert: a client value of the former format is refused. A stored one is read as that format, which has
            // no check of its own: it fails on its padding or gives other bytes, never the text.
            if (purpose != InstanceCryptoPurpose.Storage)
            {
                act.Should().Throw<CryptographicException>().WithMessage("*not in the current format*");

                continue;
            }

            string? read;
            try
            {
                read = act();
            }
            catch (CryptographicException)
            {
                read = null;
            }

            read.Should().NotBe(text);
        }
    }

    [Theory]
    [InlineData("eleven byte")]
    [InlineData("fourteen bytes")]
    public void Decrypt_ValueOfAnotherMachineKey_IsRefused(string text)
    {
        var value = CreateCrypto(machineKey: "another key").Encrypt(text);

        var act = () => CreateCrypto().Decrypt(value);

        act.Should().Throw<CryptographicException>().WithMessage("*has been changed*");
    }

    [Fact]
    public void Decrypt_ValueOfTheFormerFormatThatBeginsWithTheHeader_IsRefused()
    {
        // Arrange: three blocks of the former format, the first one beginning with the header of the current format.
        var keys = new MachinePseudoKeys(Configuration(MachineKey));
        using var aes = Aes.Create();
        aes.Key = keys.GetMachineConstant(32);

        var first = new byte[16];
        new byte[] { 0xD0, 0xC5, 0x9A, 0xCE, 0x01, 0x00 }.CopyTo(first, 0);
        var second = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
        var padding = Enumerable.Repeat((byte)16, 16).ToArray();
        var third = aes.EncryptEcb(Xor(padding, second), PaddingMode.None);
        var stored = first.Concat(second).Concat(third).ToArray();

        var expected = aes.DecryptEcb(first, PaddingMode.None).Concat(Xor(aes.DecryptEcb(second, PaddingMode.None), first)).ToArray();

        InstanceCrypto.HasCurrentFormat(stored).Should().BeTrue("the header and the length are those of the current format");
        aes.DecryptCbc(stored, new byte[16]).Should().Equal(expected, "it is a value the former implementation read");

        // Act
        var act = () => new InstanceCrypto(keys).Decrypt(stored, Encoding.Latin1);

        // Assert: a value with the header is one of the current format, whatever else could read it.
        act.Should().Throw<CryptographicException>().WithMessage("*has been changed*");
    }

    [Fact]
    public void HasCurrentFormat_MarkWithAnotherVersionOrKeyId_IsNotTheCurrentFormat()
    {
        var value = Convert.FromBase64String(CreateCrypto().Encrypt("fourteen bytes"));

        foreach (var index in new[] { 4, 5 })
        {
            var other = (byte[])value.Clone();
            other[index] = 0x7F;

            InstanceCrypto.HasCurrentFormat(other).Should().BeFalse();
        }

        InstanceCrypto.HasCurrentFormat(value.AsSpan(0, HeaderSize + 12 + 16 - 1)).Should().BeFalse("it is shorter than a value of an empty text");
        InstanceCrypto.HasCurrentFormat(value.AsSpan(0, HeaderSize + 12 + 16)).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Purposes))]
    public void Decrypt_ValueOfTheFormerFormat_IsReadAsAStoredValueOnly(InstanceCryptoPurpose purpose)
    {
        // Arrange
        var crypto = CreateCrypto();

        // Act
        var act = () => crypto.Decrypt(LegacySecretValue, purpose);

        // Assert: a value a client sends back, such as a cookie issued before this format, is refused.
        if (purpose == InstanceCryptoPurpose.Storage)
        {
            act.Should().NotThrow().Which.Should().Be("secret value");
        }
        else
        {
            act.Should().Throw<CryptographicException>();
        }
    }

    [Fact]
    public void Decrypt_NothingAtAllAsAClientValue_IsRefused()
    {
        var act = () => CreateCrypto().Decrypt(string.Empty, InstanceCryptoPurpose.AuthCookie);

        act.Should().Throw<CryptographicException>();
    }

    [Fact]
    public async Task EncryptFormerFormat_SameData_GivesTheValueTheFormerImplementationGave()
    {
        // Arrange: the ids the site reads keep the former format, in which the same data gives the same value.
        var crypto = CreateCrypto();
        var data = Encoding.UTF8.GetBytes("user@example.com");

        // Act
        var first = await crypto.EncryptFormerFormatAsync(data);
        var second = await crypto.EncryptFormerFormatAsync(data);

        // Assert: the value recorded from the former implementation, read back as a stored value.
        Convert.ToBase64String(first).Should().Be("WEBivmuiMAqDRMjDhH+3pkrI5eu23zPCECEfj1vLynU=");
        second.Should().Equal(first);
        (await crypto.DecryptAsync(first)).Should().Be("user@example.com");
    }

    [Fact]
    public void InstanceCrypto_ResolvedFromTheContainer_UsesTheMachineKeyOfTheHost()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(Configuration(MachineKey));
        services.AddSingleton<MachinePseudoKeys>();
        services.AddSingleton<InstanceCrypto>();
        using var provider = services.BuildServiceProvider();

        // Act
        var crypto = provider.GetRequiredService<InstanceCrypto>();

        // Assert
        crypto.Decrypt(LegacySecretValue).Should().Be("secret value");
        crypto.Decrypt(CreateCrypto().Encrypt("secret value")).Should().Be("secret value");
    }

    public static TheoryData<InstanceCryptoPurpose> Purposes()
    {
        return [.. _purposes];
    }

    private static InstanceCrypto CreateCrypto(string machineKey = MachineKey)
    {
        return new InstanceCrypto(new MachinePseudoKeys(Configuration(machineKey)));
    }

    private static IConfiguration Configuration(string machineKey)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = machineKey })
            .Build();
    }

    private static byte[] Xor(byte[] left, byte[] right)
    {
        return [.. left.Zip(right, (l, r) => (byte)(l ^ r))];
    }
}
