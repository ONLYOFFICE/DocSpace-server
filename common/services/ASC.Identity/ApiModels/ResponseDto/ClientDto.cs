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

/// <summary>The whole stored record of an OAuth 2.0 client.</summary>
public class ClientDto
{
    /// <summary>The client name.</summary>
    /// <example>My application</example>
    [JsonPropertyName("name")]
    public string Name { get; set; }

    /// <summary>The identifier the client presents.</summary>
    /// <example>6c7cf17b-1bd3-47d5-94c6-be2d3570e168</example>
    [JsonPropertyName("client_id")]
    public string ClientId { get; set; }

    /// <summary>The secret the client authenticates with.</summary>
    /// <example>vK3dQm8sT1xZ0aB7cD9eF2gH4iJ6kL8mN0pR</example>
    [JsonPropertyName("client_secret")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string ClientSecret { get; set; }

    /// <summary>The client description.</summary>
    /// <example>Synchronizes documents with the CRM</example>
    [JsonPropertyName("description")]
    public string Description { get; set; }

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

    /// <summary>The logo as a data URL.</summary>
    /// <example>data:image/png;base64,iVBORw0KGgo=</example>
    [JsonPropertyName("logo")]
    public string Logo { get; set; }

    /// <summary><c>client_secret_post</c>, and <c>none</c> when the client may use PKCE without its secret.</summary>
    /// <example>["client_secret_post"]</example>
    [JsonPropertyName("authentication_methods")]
    public List<string> AuthenticationMethods { get; set; }

    /// <summary>The id of the portal the client belongs to.</summary>
    /// <example>1</example>
    [JsonPropertyName("tenant")]
    public int Tenant { get; set; }

    /// <summary>The addresses an authorization code may be sent to.</summary>
    /// <example>["https://app.example.com/callback"]</example>
    [JsonPropertyName("redirect_uris")]
    public List<string> RedirectUris { get; set; }

    /// <summary>The origins the client's pages call the API from.</summary>
    /// <example>["https://app.example.com"]</example>
    [JsonPropertyName("allowed_origins")]
    public List<string> AllowedOrigins { get; set; }

    /// <summary>The addresses the user may be sent to after signing out.</summary>
    /// <example>["https://app.example.com/logout"]</example>
    [JsonPropertyName("logout_redirect_uris")]
    public List<string> LogoutRedirectUris { get; set; }

    /// <summary>The scopes the client may ask for.</summary>
    /// <example>["files:read", "rooms:write"]</example>
    [JsonPropertyName("scopes")]
    public List<string> Scopes { get; set; }

    /// <summary>The moment the client was registered, UTC.</summary>
    /// <example>2026-12-11T14:30:00Z</example>
    [JsonPropertyName("created_on")]
    public DateTime CreatedOn { get; set; }

    /// <summary>The id of the member who registered the client.</summary>
    /// <example>66faa6e4-f133-11ea-b126-00ffeec8b4ef</example>
    [JsonPropertyName("created_by")]
    public string CreatedBy { get; set; }

    /// <summary>The moment of the last change; the moment of creation for a client never changed.</summary>
    /// <example>2026-12-11T14:30:00Z</example>
    [JsonPropertyName("modified_on")]
    public DateTime ModifiedOn { get; set; }

    /// <summary>The id of the member who changed the client last; its creator for a client never changed.</summary>
    /// <example>66faa6e4-f133-11ea-b126-00ffeec8b4ef</example>
    [JsonPropertyName("modified_by")]
    public string ModifiedBy { get; set; }

    /// <summary>Always true: every client is stored as public.</summary>
    /// <example>true</example>
    [JsonPropertyName("is_public")]
    public bool IsPublic { get; set; }

    /// <summary>Whether the client may obtain new tokens.</summary>
    /// <example>true</example>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class ClientDtoMapper
{
    // The ignored fields are read through OpenIddict or decided by ClientDtoHelper.
    [MapProperty(nameof(OAuthApplication.DisplayName), nameof(ClientDto.Name))]
    [MapProperty(nameof(OAuthApplication.TenantId), nameof(ClientDto.Tenant))]
    [MapperIgnoreTarget(nameof(ClientDto.ClientSecret))]
    [MapperIgnoreTarget(nameof(ClientDto.AuthenticationMethods))]
    [MapperIgnoreTarget(nameof(ClientDto.RedirectUris))]
    [MapperIgnoreTarget(nameof(ClientDto.AllowedOrigins))]
    [MapperIgnoreTarget(nameof(ClientDto.LogoutRedirectUris))]
    [MapperIgnoreTarget(nameof(ClientDto.Scopes))]
    [MapperIgnoreTarget(nameof(ClientDto.ModifiedOn))]
    [MapperIgnoreTarget(nameof(ClientDto.ModifiedBy))]
    public static partial ClientDto Map(this OAuthApplication source);
}
