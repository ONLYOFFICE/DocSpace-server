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

/// <summary>The claims of an access token, as it was issued, but for the ones the server keeps for itself.</summary>
public class UserInfoDto
{
    /// <summary>The user's id.</summary>
    /// <example>66faa6e4-f133-11ea-b126-00ffeec8b4ef</example>
    [JsonPropertyName("sub")]
    public string Subject { get; set; }

    /// <summary>The issuer of the token: the address of the user's portal followed by `/oauth2`.</summary>
    /// <example>https://portal.example.com/oauth2</example>
    [JsonPropertyName("iss")]
    public string Issuer { get; set; }

    /// <summary>The audience of the token: the address of the user's portal.</summary>
    /// <example>["https://portal.example.com"]</example>
    [JsonPropertyName("aud")]
    public List<string> Audience { get; set; }

    /// <summary>The id of the user's portal.</summary>
    /// <example>1</example>
    [JsonPropertyName("tid")]
    public long? TenantId { get; set; }

    /// <summary>The client the token was issued for.</summary>
    /// <example>5b1f3c2a-7d4e-4f0a-9c1b-2e6d8a9f0b13</example>
    [JsonPropertyName("cid")]
    public string ClientId { get; set; }

    /// <summary>The client the token was issued for, under its OAuth name.</summary>
    /// <example>5b1f3c2a-7d4e-4f0a-9c1b-2e6d8a9f0b13</example>
    [JsonPropertyName("client_id")]
    public string OAuthClientId { get; set; }

    /// <summary>The region of the portal's data.</summary>
    /// <example>eu</example>
    [JsonPropertyName("region")]
    public string Region { get; set; }

    /// <summary>The granted scopes.</summary>
    /// <example>["files:read", "openid"]</example>
    [JsonPropertyName("scope")]
    public List<string> Scope { get; set; }

    /// <summary>When the token expires, in seconds since 1970-01-01 UTC.</summary>
    /// <example>1781607600</example>
    [JsonPropertyName("exp")]
    public long? ExpiresAt { get; set; }

    /// <summary>When the token was issued, in seconds since 1970-01-01 UTC.</summary>
    /// <example>1781604000</example>
    [JsonPropertyName("iat")]
    public long? IssuedAt { get; set; }

    /// <summary>The id of the token.</summary>
    /// <example>8c1f3b52-1a7e-4c2d-9f4e-0b6a2d7e9c13</example>
    [JsonPropertyName("jti")]
    public string Id { get; set; }
}
