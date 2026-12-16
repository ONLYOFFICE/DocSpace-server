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

namespace ASC.Identity.ApiModels.RequestDto;

/// <summary>The form of a token request.</summary>
public class ExchangeTokenRequestDto
{
    /// <summary>The grant: `authorization_code`, `refresh_token` or `personal_access_token`.</summary>
    /// <example>authorization_code</example>
    [FromForm(Name = "grant_type")]
    public string GrantType { get; set; }

    /// <summary>The client's id.</summary>
    /// <example>5b1f3c2a-7d4e-4f0a-9c1b-2e6d8a9f0b13</example>
    [FromForm(Name = "client_id")]
    public string ClientId { get; set; }

    /// <summary>The client's secret. A client registered with PKCE may leave it out and send `code_verifier`.</summary>
    /// <example>0d3f9a52-6c1e-4b7a-8f2d-91c4e7a05b36</example>
    [FromForm(Name = "client_secret")]
    public string ClientSecret { get; set; }

    /// <summary>With `authorization_code`: the code the authorization request returned. It works once.</summary>
    /// <example>a7zt3HxCjIi_qlwlNVnbcVT1KnoOjBFj71t4YC4Dylg</example>
    [FromForm(Name = "code")]
    public string Code { get; set; }

    /// <summary>With `authorization_code`: the redirect address of the authorization request, when it named one.</summary>
    /// <example>https://app.example.com/callback</example>
    [FromForm(Name = "redirect_uri")]
    public string RedirectUri { get; set; }

    /// <summary>With `authorization_code`: the PKCE verifier of the `code_challenge` the authorization request sent.</summary>
    /// <example>dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk</example>
    [FromForm(Name = "code_verifier")]
    public string CodeVerifier { get; set; }

    /// <summary>With `refresh_token`: the refresh token of the last token response.</summary>
    /// <example>Zk3pQvX1m0c8sT5uYw2aB7dE9fG4hJ6kL0nM1oP3qRs</example>
    [FromForm(Name = "refresh_token")]
    public string RefreshToken { get; set; }

    /// <summary>With `personal_access_token`: the scopes of the token, separated by spaces, from the client's own.</summary>
    /// <example>files:read rooms:read</example>
    [FromForm(Name = "scope")]
    public string Scope { get; set; }
}
