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

namespace ASC.Identity.ApiModels.ResponseDto;

/// <summary>The tokens of a grant.</summary>
public class TokenResponseDto
{
    /// <summary>The access token, a signed JWT. Send it to the portal API as `Authorization: Bearer`.</summary>
    /// <example>eyJhbGciOiJFUzI1NiIsInR5cCI6ImF0K2p3dCJ9.eyJzdWIiOiI2NmZhYTZlNCJ9.c2lnbmF0dXJl</example>
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; }

    /// <summary>Always `Bearer`.</summary>
    /// <example>Bearer</example>
    [JsonPropertyName("token_type")]
    public string TokenType { get; set; }

    /// <summary>Seconds until the access token expires.</summary>
    /// <example>3600</example>
    [JsonPropertyName("expires_in")]
    public long ExpiresIn { get; set; }

    /// <summary>The token that obtains the next pair. Absent for `personal_access_token`.</summary>
    /// <example>Zk3pQvX1m0c8sT5uYw2aB7dE9fG4hJ6kL0nM1oP3qRs</example>
    [JsonPropertyName("refresh_token")]
    public string RefreshToken { get; set; }

    /// <summary>The granted scopes, separated by spaces.</summary>
    /// <example>files:read rooms:read</example>
    [JsonPropertyName("scope")]
    public string Scope { get; set; }
}
