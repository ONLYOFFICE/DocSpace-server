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

namespace ASC.Tests.Common.Data;

/// <summary>
/// Writes the value a sign-in through an external account carries from its callback to the calls that read it
/// (<c>LoginProfileTransport</c> of the product): the id of the portal, or nothing for a value of no portal, a
/// separator and the profile fields, encrypted with the machine key of the installation for that use and
/// Base64url-encoded. No OAuth provider is configured on the stand, so the suites build the value themselves; its
/// form is written here once.
/// </summary>
public static class CarriedLoginProfile
{
    /// <param name="machineKey">The <c>core:machinekey</c> the services of the stand work with.</param>
    /// <param name="fields">The serialized profile, as <c>Id→external-id·APr→google</c>.</param>
    /// <param name="portal">The portal the value is written on; <c>null</c> for a value of no portal.</param>
    public static async Task<string> WriteAsync(string machineKey, string fields, int? portal)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = machineKey })
            .Build();
        var crypto = new ASC.Security.Cryptography.InstanceCrypto(new ASC.Security.Cryptography.MachinePseudoKeys(configuration));

        var text = (portal?.ToString(CultureInfo.InvariantCulture) ?? string.Empty) + "|" + fields;
        var encrypted = await crypto.EncryptAsync(Encoding.UTF8.GetBytes(text), ASC.Security.Cryptography.InstanceCryptoPurpose.LoginProfile);

        return Convert.ToBase64String(encrypted).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }
}
