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
/// The stream <see cref="InstanceCrypto"/> gives its transforms to does not dispose them, and
/// <see cref="InstanceCrypto"/>, which disposes them itself for that reason, keeps encrypting and decrypting to the
/// same values in each of its four methods. That it disposes them is read in its code, not asserted here.
/// </summary>
public class InstanceCryptoTransformTests
{
    private const string Text = "user-cookie:1:66faa6e4-f133-11ea-b126-00ffeec8b4ef:привет";

    [Theory]
    [InlineData(CryptoStreamMode.Write)]
    [InlineData(CryptoStreamMode.Read)]
    public void CryptoStream_Disposed_DoesNotDisposeItsTransform(CryptoStreamMode mode)
    {
        using var aes = Aes.Create();
        using var inner = mode == CryptoStreamMode.Write ? aes.CreateEncryptor() : aes.CreateDecryptor();
        var transform = new CountingTransform(inner);

        using (var stream = new CryptoStream(new MemoryStream(), transform, mode))
        {
            if (mode == CryptoStreamMode.Write)
            {
                stream.Write([1, 2, 3]);
            }
        }

        transform.DisposeCalls.Should().Be(0);
    }

    [Fact]
    public async Task EncryptAndDecrypt_SyncAndAsync_AgreeOnTheSameValues()
    {
        var crypto = CreateCrypto();

        var encrypted = crypto.Encrypt(Text);
        var encryptedAsync = await crypto.EncryptAsync(Text);

        encryptedAsync.Should().Be(encrypted);
        crypto.Decrypt(encrypted).Should().Be(Text);
        (await crypto.DecryptAsync(encrypted)).Should().Be(Text);
    }

    [Fact]
    public async Task EncryptAndDecrypt_RepeatedOnOneInstance_KeepReturningTheText()
    {
        var crypto = CreateCrypto();

        for (var i = 0; i < 50; i++)
        {
            var text = Text + i;

            crypto.Decrypt(crypto.Encrypt(text)).Should().Be(text);
            (await crypto.DecryptAsync(await crypto.EncryptAsync(text))).Should().Be(text);
        }
    }

    private static InstanceCrypto CreateCrypto()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = "instance-crypto-test-key" })
            .Build();

        return new InstanceCrypto(new MachinePseudoKeys(configuration));
    }

    private sealed class CountingTransform(ICryptoTransform inner) : ICryptoTransform
    {
        public int DisposeCalls { get; private set; }

        public bool CanReuseTransform => inner.CanReuseTransform;
        public bool CanTransformMultipleBlocks => inner.CanTransformMultipleBlocks;
        public int InputBlockSize => inner.InputBlockSize;
        public int OutputBlockSize => inner.OutputBlockSize;

        public int TransformBlock(byte[] inputBuffer, int inputOffset, int inputCount, byte[] outputBuffer, int outputOffset)
        {
            return inner.TransformBlock(inputBuffer, inputOffset, inputCount, outputBuffer, outputOffset);
        }

        public byte[] TransformFinalBlock(byte[] inputBuffer, int inputOffset, int inputCount)
        {
            return inner.TransformFinalBlock(inputBuffer, inputOffset, inputCount);
        }

        public void Dispose()
        {
            DisposeCalls++;
        }
    }
}
