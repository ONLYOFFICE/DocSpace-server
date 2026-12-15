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

using System.Net.Http.Json;

namespace ASC.Api.Core.Extensions;

public static class HttpClientTokenIntrospectionExtensions
{
    /// <summary>
    /// Sends an OAuth token introspection request.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns></returns>
    public static async Task<TokenIntrospectionResponse> IntrospectTokenAsync(this HttpClient client, TokenIntrospectionRequest request, CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, string>
        {
            { "token", request.Token }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, request.Address);
        req.Content = new FormUrlEncodedContent(dict);
        using var response = await client.SendAsync(req, cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<TokenIntrospectionResponse>(cancellationToken);
    }

    /// <summary>
    /// Returns the address the introspection request is sent to.
    /// </summary>
    /// <remarks>
    /// The endpoint the discovery document names, moved onto the authority by <see cref="ResolveOnAuthority"/>. A
    /// document without the endpoint falls back to "{authority}/introspect", the path of the DocSpace identity service.
    /// </remarks>
    /// <param name="authority">The absolute address of the authority, for example "https://portal/oauth2".</param>
    /// <param name="discoveredEndpoint">The introspection endpoint the discovery document names, absolute or relative; may be empty.</param>
    /// <returns>The address to send the introspection request to.</returns>
    public static string ResolveIntrospectionEndpoint(string authority, string discoveredEndpoint)
    {
        if (string.IsNullOrWhiteSpace(discoveredEndpoint) && Uri.IsWellFormedUriString(authority, UriKind.Absolute))
        {
            return $"{authority.TrimEnd('/')}/introspect";
        }

        return ResolveOnAuthority(authority, discoveredEndpoint);
    }

    /// <summary>
    /// Returns an address of the authority's discovery document (the JWKS, the introspection endpoint) as it is
    /// reached from this service.
    /// </summary>
    /// <remarks>
    /// The identity service builds the addresses of its discovery document from the request it receives behind the
    /// proxy, so on a portal served over HTTPS the document names them with the scheme and port of the internal hop
    /// ("http://portal/oauth2/jwks", "http://portal/oauth2/introspect"). There a GET is redirected or refused, and a
    /// redirected POST to the introspection endpoint is not an introspection answer. An address on the authority's
    /// own host keeps its path and query and takes the scheme and port of the authority, which the discovery document
    /// itself was read from. An address on another host (an external OpenID provider) is used as the document names
    /// it; a relative one is resolved against the authority. When the authority is not an absolute address, the
    /// address is returned unchanged.
    /// </remarks>
    /// <param name="authority">The absolute address of the authority, for example "https://portal/oauth2".</param>
    /// <param name="address">The address the discovery document names, absolute or relative.</param>
    /// <returns>The address to send the request to.</returns>
    public static string ResolveOnAuthority(string authority, string address)
    {
        if (string.IsNullOrWhiteSpace(address) || !Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri))
        {
            return address;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out var endpointUri))
        {
            return new Uri(authorityUri, address).ToString();
        }

        if (!string.Equals(endpointUri.Host, authorityUri.Host, StringComparison.OrdinalIgnoreCase))
        {
            return address;
        }

        return new UriBuilder(endpointUri)
        {
            Scheme = authorityUri.Scheme,
            Port = authorityUri.Port
        }.Uri.ToString();
    }
}

public class TokenIntrospectionRequest
{
    /// <summary>
    /// Gets or sets the token.
    /// </summary>
    /// <value>
    /// The token.
    /// </value>
    public string Token { get; set; } = null!;

    /// <summary>
    /// Gets or sets the endpoint address
    /// </summary>
    /// <value>
    /// The address.
    /// </value>
    public string Address { get; set; }
}

public class TokenIntrospectionResponse
{
    /// <summary>
    /// Gets a value indicating whether the token is active.
    /// </summary>
    /// <value>
    ///   <c>true</c> if the token is active; otherwise, <c>false</c>.
    /// </value>
    [JsonPropertyName("active")]
    public bool IsActive { get; set; }
}