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

/// <summary>The settings of a new OAuth 2.0 client.</summary>
public class CreateClientRequestDto
{
    /// <summary>The client name, 3 to 256 characters.</summary>
    /// <example>My application</example>
    [JsonPropertyName("name")]
    public string Name { get; set; }

    /// <summary>The client description, up to 65535 bytes in UTF-8.</summary>
    /// <example>Synchronizes documents with the CRM</example>
    [JsonPropertyName("description")]
    public string Description { get; set; }

    /// <summary>The logo as a data URL: <c>data:image/png;base64,...</c> (png, jpeg, jpg or svg+xml), up to 25600 bytes decoded.</summary>
    /// <example>data:image/png;base64,iVBORw0KGgo=</example>
    [JsonPropertyName("logo")]
    public string Logo { get; set; }

    /// <summary>Whether the client may use PKCE without its secret.</summary>
    /// <example>true</example>
    [JsonPropertyName("allow_pkce")]
    public bool AllowPkce { get; set; }

    /// <summary>Ignored: every client is stored as public.</summary>
    /// <example>true</example>
    [JsonPropertyName("is_public")]
    public bool IsPublic { get; set; }

    /// <summary>The address of the client's website.</summary>
    /// <example>https://app.example.com</example>
    [JsonPropertyName("website_url")]
    public string WebsiteUrl { get; set; }

    /// <summary>The address of the client's terms of service.</summary>
    /// <example>https://app.example.com/terms</example>
    [JsonPropertyName("terms_url")]
    public string TermsUrl { get; set; }

    /// <summary>The address of the client's privacy policy.</summary>
    /// <example>https://app.example.com/privacy</example>
    [JsonPropertyName("policy_url")]
    public string PolicyUrl { get; set; }

    /// <summary>The addresses an authorization code may be sent to, 1 to 12.</summary>
    /// <example>["https://app.example.com/callback"]</example>
    [JsonPropertyName("redirect_uris")]
    public HashSet<string> RedirectUris { get; set; }

    /// <summary>The origins the client's pages call the API from, 1 to 12.</summary>
    /// <example>["https://app.example.com"]</example>
    [JsonPropertyName("allowed_origins")]
    public HashSet<string> AllowedOrigins { get; set; }

    /// <summary>The address the user is sent to after signing out.</summary>
    /// <example>https://app.example.com/logout</example>
    [JsonPropertyName("logout_redirect_uri")]
    public string LogoutRedirectUri { get; set; }

    /// <summary>The scopes the client may ask for, each a name of the scope catalogue.</summary>
    /// <example>["files:read", "rooms:write"]</example>
    [JsonPropertyName("scopes")]
    public HashSet<string> Scopes { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Source)]
public static partial class CreateClientRequestDtoMapper
{
    // The name, the addresses and the scopes go through the OpenIddict descriptor, which stores them in its own format.
    [MapperIgnoreSource(nameof(CreateClientRequestDto.Name))]
    [MapperIgnoreSource(nameof(CreateClientRequestDto.IsPublic))]
    [MapperIgnoreSource(nameof(CreateClientRequestDto.RedirectUris))]
    [MapperIgnoreSource(nameof(CreateClientRequestDto.AllowedOrigins))]
    [MapperIgnoreSource(nameof(CreateClientRequestDto.LogoutRedirectUri))]
    [MapperIgnoreSource(nameof(CreateClientRequestDto.Scopes))]
    public static partial OAuthApplication Map(this CreateClientRequestDto source);
}
