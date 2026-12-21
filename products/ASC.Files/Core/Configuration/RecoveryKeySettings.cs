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


namespace ASC.Web.Files.Classes;

/// <summary>
/// The recovery key of the portal: the public key that the keys of files of private rooms are wrapped for, so that the
/// portal owner and the recovery administrators can return access to them. A portal without a key keeps the default record, whose id is empty.
/// </summary>
public class RecoveryKeySettings : ISettings<RecoveryKeySettings>
{
    /// <summary>The id the server issued to the key; wraps for the key are file-key rows under this id.</summary>
    public Guid Id { get; init; }

    /// <summary>The public X25519 key, 32 bytes in base64.</summary>
    public string PublicKey { get; init; }

    /// <summary>The state of the key.</summary>
    public RecoveryKeyState State { get; init; }

    /// <summary>
    /// The server's UTC time of the last finished verification of the wraps for this key, or null while it has none. A
    /// replacement stores a new record without it.
    /// </summary>
    public DateTime? VerifiedOn { get; init; }

    public static Guid ID => new("{2CE5DDBB-26C8-455B-9AF3-D63F26A8E02A}");

    public RecoveryKeySettings GetDefault() => new();

    /// <summary>
    /// The recovery key of the portal as stored, read past the cache, or null when it has none or the installation is not
    /// self-hosted. Also for the code <see cref="RecoveryKeyManager"/> depends on, which cannot take the manager itself.
    /// </summary>
    public static async Task<RecoveryKeySettings> ReadStoredAsync(SettingsManager settingsManager, CoreBaseSettings coreBaseSettings)
    {
        if (!coreBaseSettings.Standalone)
        {
            return null;
        }

        // The portal's record is the row of the empty user id.
        var key = (await settingsManager.LoadForUsersAsync<RecoveryKeySettings>([Guid.Empty]))[Guid.Empty];

        return key.Id == Guid.Empty ? null : key;
    }

    public DateTime LastModified { get; set; }
}
