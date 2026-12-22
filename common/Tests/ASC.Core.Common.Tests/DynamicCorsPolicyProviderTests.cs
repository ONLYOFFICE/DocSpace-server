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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The CORS policy of the OAuth protocol endpoints: open, whatever the request carries. The provider of these tests has
/// no identity client, cache or HTTP client, so a request that went on to read the app's origins would fail here.
/// </summary>
public class DynamicCorsPolicyProviderTests
{
    private const string Dynamic = "dynamic";

    [Theory]
    [InlineData("/oauth2/userinfo")]
    [InlineData("/oauth2/token")]
    [InlineData("/oauth2/.well-known/openid-configuration")]
    [InlineData("/.well-known/openid-configuration")]
    [InlineData("/.well-known/oauth-authorization-server")]
    public async Task OAuthEndpoint_WithTheAccessTokenOfAnyUser_GetsTheOpenPolicy_WithoutAskingForTheApp(string path)
    {
        var policy = await Provider().GetPolicyAsync(Request(path, "Bearer " + AccessToken()), Dynamic);

        policy.Should().NotBeNull();
        policy!.AllowAnyOrigin.Should().BeTrue();
        policy.AllowAnyMethod.Should().BeTrue();
        policy.AllowAnyHeader.Should().BeTrue();
        policy.SupportsCredentials.Should().BeFalse();
        policy.PreflightMaxAge.Should().Be(TimeSpan.FromHours(1));
    }

    [Theory]
    [InlineData("/api/2.0/files/@my")]
    [InlineData("/api/2.0/clients/6c7cf17b-1bd3-47d5-94c6-be2d3570e168")]
    [InlineData("/oauth2clients")]
    [InlineData("/.well-known/security.txt")]
    [InlineData("/.well-known/openid-configuration/other")]
    public async Task OtherPath_WithoutAToken_GetsTheConfiguredPolicy(string path)
    {
        var options = OneOrigin();

        var policy = await new DynamicCorsPolicyProvider(Options.Create(options), null!, null!, null!, null!, null!, null!)
            .GetPolicyAsync(Request(path, null), Dynamic);

        policy.Should().BeSameAs(options.GetPolicy(Dynamic));
        DynamicCorsPolicyProvider.IsOAuthEndpoint(path).Should().BeFalse();
    }

    private static DynamicCorsPolicyProvider Provider()
    {
        return new DynamicCorsPolicyProvider(Options.Create(OneOrigin()), null!, null!, null!, null!, null!, null!);
    }

    private static CorsOptions OneOrigin()
    {
        var options = new CorsOptions();
        options.AddPolicy(Dynamic, policy => policy.WithOrigins("https://portal.example").AllowCredentials());

        return options;
    }

    private static DefaultHttpContext Request(string path, string? authorization)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (authorization is not null)
        {
            context.Request.Headers.Authorization = authorization;
        }

        return context;
    }

    // An unsigned token of a user who did not create the app: the provider reads the claims without checking it.
    private static string AccessToken()
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, string> { ["sub"] = Guid.NewGuid().ToString(), ["cid"] = Guid.NewGuid().ToString() });

        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes("{\"alg\":\"none\"}")) + "." + WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(payload)) + ".";
    }
}
