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

namespace ASC.AI.Integration.WebSearch;

[Scope]
public class WebSearchStorage(SettingsManager settingsManager, InstanceCrypto crypto)
{
    public async Task<WebSearchConfig?> ReadAsync(int tenantId)
    {
        var settings = await settingsManager.LoadAsync<WebSearchSettings>(tenantId);
        if (!IsConfigured(settings))
        {
            return null;
        }

        return new WebSearchConfig
        {
            Provider = settings.Provider!,
            Key = await DecryptKeyAsync(settings.EncryptedKey),
            BaseUrl = settings.BaseUrl
        };
    }

    public async Task<bool> ExistsAsync(int tenantId)
    {
        return IsConfigured(await settingsManager.LoadAsync<WebSearchSettings>(tenantId));
    }

    public async Task UpsertAsync(int tenantId, WebSearchConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var settings = new WebSearchSettings
        {
            Provider = config.Provider,
            EncryptedKey = await EncryptKeyAsync(config.Key),
            BaseUrl = config.BaseUrl
        };

        await settingsManager.SaveAsync(settings, tenantId);
    }

    public async Task DeleteAsync(int tenantId)
    {
        await settingsManager.SaveAsync(new WebSearchSettings(), tenantId);
    }

    private static bool IsConfigured(WebSearchSettings settings)
    {
        return !string.IsNullOrEmpty(settings.Provider);
    }

    private async Task<string?> EncryptKeyAsync(string? key)
    {
        return string.IsNullOrEmpty(key) ? key : await crypto.EncryptAsync(key);
    }

    private async Task<string?> DecryptKeyAsync(string? encryptedKey)
    {
        if (string.IsNullOrEmpty(encryptedKey))
        {
            return encryptedKey;
        }

        try
        {
            return await crypto.DecryptAsync(encryptedKey);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return string.Empty;
        }
    }
}
