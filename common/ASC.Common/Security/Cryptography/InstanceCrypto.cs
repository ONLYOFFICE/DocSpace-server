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

namespace ASC.Security.Cryptography;

/// <summary>
/// What a value encrypted by <see cref="InstanceCrypto"/> is for. Each purpose has a key of its own, so a value
/// written for one purpose is refused when it is given as a value of another.
/// </summary>
public enum InstanceCryptoPurpose
{
    /// <summary>A value the server keeps for itself: a password, a token or a key in the database or in a cache.</summary>
    Storage = 0,

    /// <summary>The authentication cookie.</summary>
    AuthCookie = 1,

    /// <summary>The profile of an external account that a sign-in carries from one request to the next.</summary>
    LoginProfile = 2,

    /// <summary>The name of the archive in the address a bulk download is fetched by.</summary>
    DownloadName = 3
}

/// <summary>
/// Encrypts values with keys of this installation, derived from <c>core:machinekey</c>.
/// </summary>
/// <remarks>
/// <para>
/// The current format is AES-256-GCM: the header (a four-byte mark, the format version and the id of the key), a
/// random nonce, the ciphertext and the tag; the header is authenticated with the value. The key of a purpose is
/// HKDF-SHA256 of the whole machine key, so installations with one machine key read each other's values. A changed
/// value, a value of another purpose and a value of another machine key are refused with a
/// <see cref="CryptographicException"/>.
/// </para>
/// <para>
/// Values of the former format are still read for <see cref="InstanceCryptoPurpose.Storage"/>, since stored values
/// keep it until they are saved again. For the other purposes, whose values come from a client, they are refused: a
/// cookie issued before this format is no longer accepted, and its owner signs in again. A process of the previous
/// version cannot read the current format, so the processes of an installation are replaced together.
/// </para>
/// </remarks>
[Singleton]
public class InstanceCrypto
{
    private const byte FormatVersion = 1;
    private const byte MachineKeyId = 0;
    private const int MarkSize = 4;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;
    private const int LegacyBlockSize = 16;

    // The mark, the format version and the id of the key: another way to get the key takes another id, so that the
    // values of both can be told apart and read side by side.
    private static readonly byte[] _header = [0xD0, 0xC5, 0x9A, 0xCE, FormatVersion, MachineKeyId];
    private static readonly byte[] _salt = "ASC.InstanceCrypto"u8.ToArray();

    // The names are part of the keys: a renamed one no longer reads what was written under the old name.
    private static readonly string[] _purposeNames = ["storage", "auth-cookie", "login-profile", "download-name"];

    private readonly byte[][] _keys;
    private readonly byte[] _legacyKey;

    public InstanceCrypto(MachinePseudoKeys machinePseudoKeys)
    {
        _legacyKey = machinePseudoKeys.GetMachineConstant(KeySize);

        var machineKey = machinePseudoKeys.GetMachineConstant();
        _keys = new byte[_purposeNames.Length][];
        for (var i = 0; i < _purposeNames.Length; i++)
        {
            _keys[i] = HKDF.DeriveKey(HashAlgorithmName.SHA256, machineKey, KeySize, _salt, Encoding.UTF8.GetBytes("v" + FormatVersion + ":" + _purposeNames[i]));
        }
    }

    /// <summary>
    /// Whether <paramref name="data"/> is in the current format, by its header and length alone: nothing is decrypted.
    /// </summary>
    public static bool HasCurrentFormat(ReadOnlySpan<byte> data)
    {
        return data.Length >= _header.Length + NonceSize + TagSize && data[..MarkSize].SequenceEqual(_header.AsSpan(0, MarkSize));
    }

    public string Encrypt(string data, InstanceCryptoPurpose purpose = InstanceCryptoPurpose.Storage)
    {
        return Convert.ToBase64String(Encrypt(Encoding.UTF8.GetBytes(data), purpose));
    }

    public Task<string> EncryptAsync(string data, InstanceCryptoPurpose purpose = InstanceCryptoPurpose.Storage)
    {
        return Task.FromResult(Encrypt(data, purpose));
    }

    public Task<byte[]> EncryptAsync(byte[] data, InstanceCryptoPurpose purpose = InstanceCryptoPurpose.Storage)
    {
        return Task.FromResult(Encrypt(data, purpose));
    }

    /// <summary>
    /// Encrypts in the former format, in which the same data gives the same value. It is for
    /// the ids that go to the site in the links of letters, whose reader is outside this repository; they are read
    /// back as values of <see cref="InstanceCryptoPurpose.Storage"/>.
    /// </summary>
    public Task<byte[]> EncryptFormerFormatAsync(byte[] data)
    {
        return Task.FromResult(EncryptLegacy(data));
    }

    public string Decrypt(string data, InstanceCryptoPurpose purpose = InstanceCryptoPurpose.Storage)
    {
        return Decrypt(Convert.FromBase64String(data), null, purpose);
    }

    public string Decrypt(byte[] data, Encoding encoding = null, InstanceCryptoPurpose purpose = InstanceCryptoPurpose.Storage)
    {
        // Read as text the way the former implementation did: a byte order mark is detected and left out.
        using var reader = new StreamReader(new MemoryStream(DecryptBytes(data, purpose)), encoding ?? Encoding.UTF8);

        return reader.ReadToEnd();
    }

    public Task<string> DecryptAsync(string data, InstanceCryptoPurpose purpose = InstanceCryptoPurpose.Storage)
    {
        return Task.FromResult(Decrypt(data, purpose));
    }

    public Task<string> DecryptAsync(byte[] data, Encoding encoding = null, InstanceCryptoPurpose purpose = InstanceCryptoPurpose.Storage)
    {
        return Task.FromResult(Decrypt(data, encoding, purpose));
    }

    private byte[] Encrypt(byte[] data, InstanceCryptoPurpose purpose)
    {
        var result = new byte[_header.Length + NonceSize + data.Length + TagSize];
        var header = result.AsSpan(0, _header.Length);
        var nonce = result.AsSpan(_header.Length, NonceSize);
        var cipher = result.AsSpan(_header.Length + NonceSize, data.Length);
        var tag = result.AsSpan(result.Length - TagSize);

        _header.CopyTo(header);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(GetKey(purpose), TagSize);
        aes.Encrypt(nonce, data, cipher, tag, header);

        return result;
    }

    private byte[] DecryptBytes(byte[] data, InstanceCryptoPurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(data);

        var key = GetKey(purpose);
        var legacyRead = purpose == InstanceCryptoPurpose.Storage;

        if (HasCurrentFormat(data))
        {
            if (TryDecryptCurrent(data, key, out var plain))
            {
                return plain;
            }

            // A value of the former format can begin with the bytes of the mark: one of that length is tried as such.
            if (!legacyRead || data.Length % LegacyBlockSize != 0)
            {
                throw new CryptographicException("The value was not written by this installation for this purpose, or it has been changed.");
            }
        }
        else if (!legacyRead)
        {
            throw new CryptographicException("The value is not in the current format.");
        }

        return DecryptLegacy(data);
    }

    private static bool TryDecryptCurrent(byte[] data, byte[] key, out byte[] plain)
    {
        plain = null;

        var header = data.AsSpan(0, _header.Length);

        if (!header.SequenceEqual(_header))
        {
            // The mark with a version or a key id this code does not know.
            return false;
        }

        var result = new byte[data.Length - _header.Length - NonceSize - TagSize];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(data.AsSpan(_header.Length, NonceSize), data.AsSpan(_header.Length + NonceSize, result.Length), data.AsSpan(data.Length - TagSize), result, header);
        }
        catch (AuthenticationTagMismatchException)
        {
            return false;
        }

        plain = result;

        return true;
    }

    private byte[] EncryptLegacy(byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = _legacyKey;

        return aes.EncryptCbc(data, new byte[LegacyBlockSize]);
    }

    private byte[] DecryptLegacy(byte[] data)
    {
        if (data.Length == 0)
        {
            // The former implementation read nothing as an empty text.
            return [];
        }

        using var aes = Aes.Create();
        aes.Key = _legacyKey;

        return aes.DecryptCbc(data, new byte[LegacyBlockSize]);
    }

    private byte[] GetKey(InstanceCryptoPurpose purpose)
    {
        var index = (int)purpose;

        if (index < 0 || index >= _keys.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(purpose), purpose, null);
        }

        return _keys[index];
    }
}
