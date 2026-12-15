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

using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.WebUtilities;

namespace ASC.Identity.Tests.Characterization;

/// <summary>The requests a third-party application and the consent page make, against one node.</summary>
public static class OAuthFlow
{
    public const string Portal = "https://portal1.example";
    public const string PortalHost = "portal1.example";
    public const string SharedHost = "oauth.example";
    public const string User = "66faa6e4-f133-11ea-b126-00ffeec8b4ef";
    public const long Tenant = 42;

    /// <summary>Asks for a code on the portal host, as the consent page does. Returns the code as sent to the application.</summary>
    public static async Task<string> AuthorizeAsync(TestIdentityNode server, string scope = "files:read rooms:write")
    {
        using var client = server.CreateClient();

        var url = QueryHelpers.AddQueryString("/oauth2/authorize", new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = TestIdentityNode.ClientId,
            ["redirect_uri"] = TestIdentityNode.RedirectUri,
            ["scope"] = scope,
            ["state"] = "s1"
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Host = PortalHost;
        request.Headers.Add(TestIdentityNode.PortalHeader, Portal);
        request.Headers.Add(TestIdentityNode.UserHeader, User);
        request.Headers.Add(TestIdentityNode.TenantHeader, Tenant.ToString());

        using var response = await client.SendAsync(request);
        var location = response.Headers.Location
            ?? throw new InvalidOperationException($"No redirect: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");

        var query = QueryHelpers.ParseQuery(location.Query);

        return query.TryGetValue("code", out var code)
            ? code.ToString()
            : throw new InvalidOperationException("No code in " + location);
    }

    public static Task<TokenResponse> ExchangeCodeAsync(TestIdentityNode server, string code, string host)
    {
        return TokenAsync(server, host, new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = TestIdentityNode.RedirectUri
        });
    }

    public static Task<TokenResponse> RefreshAsync(TestIdentityNode server, string refreshToken, string host)
    {
        return TokenAsync(server, host, new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken
        });
    }

    public static async Task<TokenResponse> TokenAsync(TestIdentityNode server, string host, Dictionary<string, string> form, bool withPortalHeaders = false)
    {
        using var client = server.CreateClient();

        form["client_id"] = TestIdentityNode.ClientId;
        form["client_secret"] = TestIdentityNode.ClientSecret;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth2/token") { Content = new FormUrlEncodedContent(form) };
        request.Headers.Host = host;

        if (withPortalHeaders)
        {
            request.Headers.Add(TestIdentityNode.PortalHeader, Portal);
            request.Headers.Add(TestIdentityNode.UserHeader, User);
            request.Headers.Add(TestIdentityNode.TenantHeader, Tenant.ToString());
        }

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        return new TokenResponse((int)response.StatusCode, JsonDocument.Parse(body).RootElement.Clone(), body);
    }

    public static async Task<JsonElement> GetJsonAsync(TestIdentityNode server, string path, string host)
    {
        using var client = server.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        return response.IsSuccessStatusCode
            ? JsonDocument.Parse(body).RootElement.Clone()
            : throw new InvalidOperationException($"{path}: {(int)response.StatusCode} {body}");
    }

    public static JsonElement JwtHeader(string jwt) => JwtPart(jwt, 0);

    public static JsonElement JwtPayload(string jwt) => JwtPart(jwt, 1);

    private static JsonElement JwtPart(string jwt, int index)
    {
        var parts = jwt.Split('.');
        if (parts.Length != 3)
        {
            throw new InvalidOperationException($"Not a signed JWT: {parts.Length} parts");
        }

        return JsonDocument.Parse(Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(parts[index]))).RootElement.Clone();
    }
}

public sealed record TokenResponse(int Status, JsonElement Json, string Body)
{
    public string AccessToken => Json.GetProperty("access_token").GetString()!;

    public string? RefreshToken => Json.TryGetProperty("refresh_token", out var value) ? value.GetString() : null;

    public string? Error => Json.TryGetProperty("error", out var value) ? value.GetString() : null;
}
