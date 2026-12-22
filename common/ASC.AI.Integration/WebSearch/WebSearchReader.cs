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

/// <summary>
/// The web search the portal works with. With the AI gateway it is built in and on while the <c>AISearch</c> service of
/// the wallet is enabled; otherwise it is the configuration an administrator stored.
/// </summary>
[Scope]
public class WebSearchReader(
    WebSearchStorage storage,
    AiGateway aiGateway,
    BaseCommonLinkUtility linkUtility)
{
    public async Task<WebSearchConfig?> ReadAsync(int tenantId)
    {
        if (!aiGateway.Configured)
        {
            return await storage.ReadAsync(tenantId);
        }

        if (!await aiGateway.IsSearchEnabledAsync())
        {
            return null;
        }

        return new WebSearchConfig
        {
            Provider = "onlyoffice",
            BaseUrl = linkUtility.GetFullAbsolutePath(string.Empty)
        };
    }

    /// <summary>
    /// Whether <see cref="ReadAsync"/> has a configuration to give, without decrypting its key.
    /// </summary>
    public async Task<bool> IsEnabledAsync(int tenantId)
    {
        return aiGateway.Configured
            ? await aiGateway.IsSearchEnabledAsync()
            : await storage.ExistsAsync(tenantId);
    }
}
