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

namespace ASC.Identity.Core.Migration;

/// <summary>
/// A value as the Java identity service encrypts it with its <c>aes</c> encryption type: Base64 of
/// <c>iv(12) | salt(16) | ciphertext | tag(16)</c>, AES-128-GCM under a key derived from the service's
/// encryption secret with PBKDF2-HMAC-SHA256, 1200 iterations.
/// </summary>
public static class JavaCiphertext
{
    private const int IvLength = 12;
    private const int SaltLength = 16;
    private const int TagLength = 16;
    private const int KeyLength = 16;
    private const int Iterations = 1200;

    /// <summary>Encrypts <paramref name="plainText"/> as <c>AesEncryptionService.encrypt</c> does, with a new IV and salt.</summary>
    public static string Encrypt(string plainText, string secret)
    {
        ArgumentNullException.ThrowIfNull(plainText);
        ArgumentException.ThrowIfNullOrEmpty(secret);

        var plain = Encoding.UTF8.GetBytes(plainText);
        var bytes = new byte[IvLength + SaltLength + plain.Length + TagLength];
        var iv = bytes.AsSpan(0, IvLength);
        var salt = bytes.AsSpan(IvLength, SaltLength);
        RandomNumberGenerator.Fill(iv);
        RandomNumberGenerator.Fill(salt);

        Span<byte> key = stackalloc byte[KeyLength];
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, key, Iterations, HashAlgorithmName.SHA256);

        var body = bytes.AsSpan(IvLength + SaltLength);
        using var aes = new AesGcm(key, TagLength);
        aes.Encrypt(iv, plain, body[..^TagLength], body[^TagLength..]);

        return Convert.ToBase64String(bytes);
    }

    /// <summary>Decrypts <paramref name="cipherText"/>; throws <see cref="CryptographicException"/> on a wrong secret or a damaged value.</summary>
    public static string Decrypt(string cipherText, string secret)
    {
        ArgumentNullException.ThrowIfNull(cipherText);
        ArgumentException.ThrowIfNullOrEmpty(secret);

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(cipherText);
        }
        catch (FormatException)
        {
            throw new CryptographicException("The value is not Base64.");
        }

        if (bytes.Length < IvLength + SaltLength + TagLength)
        {
            throw new CryptographicException("The value is too short.");
        }

        var iv = bytes.AsSpan(0, IvLength);
        var salt = bytes.AsSpan(IvLength, SaltLength);
        var body = bytes.AsSpan(IvLength + SaltLength);
        var cipher = body[..^TagLength];
        var tag = body[^TagLength..];

        Span<byte> key = stackalloc byte[KeyLength];
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, key, Iterations, HashAlgorithmName.SHA256);

        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, TagLength);
        aes.Decrypt(iv, cipher, tag, plain);

        return Encoding.UTF8.GetString(plain);
    }
}
