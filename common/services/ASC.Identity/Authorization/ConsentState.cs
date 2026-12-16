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

namespace ASC.Identity.Authorization;

/// <summary>
/// The authorization request a user is asked to consent to, as the value of the <c>client_state</c> cookie.
/// Nothing is stored for it: the value itself carries the request, encrypted with AES-GCM under a key derived from the
/// machine key, so any node with the same machine key can read it back when the consent arrives and a changed value
/// is refused.
/// </summary>
public sealed class ConsentState(MachinePseudoKeys machinePseudoKeys)
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, machinePseudoKeys.GetMachineConstant(), 32, info: "ASC.Identity.ConsentState"u8.ToArray());

    public string Protect(ConsentRequest request)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(request);
        var value = new byte[NonceSize + plain.Length + TagSize];
        var nonce = value.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, value.AsSpan(NonceSize, plain.Length), value.AsSpan(NonceSize + plain.Length));

        // The login page copies the cookie into a form field: only characters that need no encoding in either.
        return System.Buffers.Text.Base64Url.EncodeToString(value);
    }

    /// <summary>The request of a value issued with the same machine key; null for anything else.</summary>
    public ConsentRequest Unprotect(string state)
    {
        if (string.IsNullOrEmpty(state))
        {
            return null;
        }

        try
        {
            var value = System.Buffers.Text.Base64Url.DecodeFromChars(state);
            if (value.Length < NonceSize + TagSize)
            {
                return null;
            }

            var plain = new byte[value.Length - NonceSize - TagSize];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(value.AsSpan(0, NonceSize), value.AsSpan(NonceSize, plain.Length), value.AsSpan(NonceSize + plain.Length), plain);

            return JsonSerializer.Deserialize<ConsentRequest>(plain);
        }
        catch (Exception e) when (e is FormatException or CryptographicException or JsonException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>An authorization request waiting for the user's decision.</summary>
/// <param name="Query">The query string of the authorization request, with its leading question mark.</param>
/// <param name="UserId">The user the request was made by; a consent of another user does not answer it.</param>
/// <param name="TenantId">The portal of that user.</param>
/// <param name="IssuedOn">When the user was sent to the consent page, UTC.</param>
public sealed record ConsentRequest(string Query, Guid UserId, int TenantId, DateTime IssuedOn);
