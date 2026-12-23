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

namespace ASC.Identity.Tests.Security;

/// <summary>The decisions of the OAuth endpoints that need no store and no request to the service.</summary>
public class AuthorizationProtocolTests
{
    private static readonly IdentitySettings _settings = IdentitySettings.Read(new ConfigurationBuilder().Build(), NullLogger.Instance);

    /// <summary>OpenIddict takes a plain code challenge unless the server removes the method; the service's server takes S256 alone.</summary>
    [Fact]
    public void Server_TakesAnS256CodeChallengeOnly_WhereOpenIddictAlsoTakesAPlainOneByDefault()
    {
        var services = new ServiceCollection();
        services.AddOpenIddict().AddServer(builder => ServiceCollectionExtensions.ConfigureServer(builder, _settings));
        using var provider = services.BuildServiceProvider();
        var options = new OpenIddictServerOptions();

        var byDefault = options.CodeChallengeMethods.ToList();
        foreach (var configure in provider.GetServices<IConfigureOptions<OpenIddictServerOptions>>())
        {
            configure.Configure(options);
        }

        byDefault.Should().BeEquivalentTo(CodeChallengeMethods.Plain, CodeChallengeMethods.Sha256);
        options.CodeChallengeMethods.Should().BeEquivalentTo(CodeChallengeMethods.Sha256);
    }

    [Theory]
    [InlineData("files:read", "files:read openid", "files:read openid")]
    [InlineData("files:read openid", "files:read openid", "files:read openid")]
    [InlineData("files:read", "files:read", "files:read")]
    [InlineData("", "files:read openid", "")]
    public void OpenId_IsGrantedWithTheAgreedScopes_WhenTheRequestAskedForIt(string agreed, string asked, string granted)
    {
        AuthorizeService.WithOpenId([.. agreed.Split(' ', StringSplitOptions.RemoveEmptyEntries)], asked.Split(' '))
            .Should().Equal(granted.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData("none", "files:read openid", true)]
    [InlineData("none", "files:read", false)]
    [InlineData("consent", "files:read openid", false)]
    [InlineData(null, "files:read openid", false)]
    public void PromptNone_RefusesTheConsentPage_OnAnOpenIdRequestOnly(string? prompt, string scopes, bool refused)
    {
        AuthorizeService.RefusesTheConsentPage(new OpenIddictRequest { Prompt = prompt }, [.. scopes.Split(' ')]).Should().Be(refused);
    }

    /// <summary>A value with the shape of a token that is not one names no region instead of failing the request.</summary>
    [Theory]
    [InlineData("a.b.c")]
    [InlineData("e30.YWJj.c")]
    [InlineData("e30.e30.c")]
    [InlineData("not-a-token")]
    public void Token_ThatIsNotAJwtWithARegion_NamesNoRegion(string token)
    {
        RegionForwardingMiddleware.Region(Form("token", token), Parameters.Token).Should().BeNull();
    }

    [Fact]
    public void AccessToken_NamesItsRegionInAClaim_AndACodeInItsPrefix()
    {
        var jwt = WebEncoders.Base64UrlEncode("{\"alg\":\"none\"}"u8) + "." + WebEncoders.Base64UrlEncode("{\"region\":\"EU\"}"u8) + ".c";

        RegionForwardingMiddleware.Region(Form("token", jwt), Parameters.Token).Should().Be("eu");
        RegionForwardingMiddleware.Region(Form("code", "us:abc"), Parameters.Code).Should().Be("us");
        RegionForwardingMiddleware.Region(Form("code", jwt), Parameters.Code).Should().BeNull("only the token field is read as a JWT");
    }

    [Fact]
    public void AuthorizationAnswer_CarriesTheHeadersOfTheJavaService()
    {
        var http = new DefaultHttpContext();

        AuthorizeFlow.SetSecurityHeaders(http.Response);

        http.Response.Headers.ToDictionary(h => h.Key, h => h.Value.ToString()).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["X-Content-Type-Options"] = "nosniff",
            ["X-Frame-Options"] = "DENY",
            ["X-XSS-Protection"] = "1; mode=block",
            ["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains",
            ["Content-Security-Policy"] = "default-src 'self'",
            ["Referrer-Policy"] = "no-referrer"
        });
    }

    /// <summary>
    /// The portal's schemes leave an endpoint with this metadata alone (<c>SelfAuthenticatedEndpointTests</c>); the
    /// application API keeps them out by its own filter and does not carry it.
    /// </summary>
    [Fact]
    public void OAuthEndpoints_AreSelfAuthenticated_AndTheApplicationApiIsNot()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddMvcCore().ConfigureApplicationPartManager(manager =>
        {
            manager.ApplicationParts.Clear();
            manager.ApplicationParts.Add(new AssemblyPart(typeof(AuthorizationController).Assembly));
        });

        using var app = builder.Build();
        var actions = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>().ToList();
        var oauth = actions.Where(a => a.ControllerTypeInfo.AsType() == typeof(AuthorizationController)).ToList();

        oauth.Select(a => a.ActionName).Should().BeEquivalentTo(
            nameof(AuthorizationController.AuthorizeOAuth),
            nameof(AuthorizationController.SubmitConsent),
            nameof(AuthorizationController.ExchangeToken),
            nameof(AuthorizationController.GetUserInfo),
            nameof(AuthorizationController.PostUserInfo));
        oauth.Should().OnlyContain(a => a.EndpointMetadata.OfType<SelfAuthenticatedEndpoint>().Any());
        actions.Except(oauth).Should().NotBeEmpty().And.OnlyContain(a => !a.EndpointMetadata.OfType<SelfAuthenticatedEndpoint>().Any());
    }

    private static FormCollection Form(string field, string value)
    {
        return new FormCollection(new Dictionary<string, StringValues> { [field] = value });
    }
}
