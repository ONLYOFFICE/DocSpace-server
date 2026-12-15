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

namespace ASC.AI.Tests.Tests.ScopeTests;

/// <summary>
/// The scopes of the public AI routes (<c>/api/2.0/ai/*</c>) on an OAuth access token: an application is registered
/// with the scopes under test at the identity service, and a User gets a token for it by the
/// <c>personal_access_token</c> grant, the one the portal's "generate token" dialog uses. The stack does not validate
/// the token's signature, issuer and audience (<c>core:oidc:disableValidateToken</c>), so these tests cover the path
/// from the token's <c>scope</c> claim to the answer, not that validation.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Scopes")]
public class AiScopeOAuthTokenTests(AspireAppFixture fixture) : ScopeTestBase(fixture)
{
    /// <summary>A minimal valid PNG data URI: the identity service checks the format of the logo.</summary>
    private const string ApplicationLogo =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private const string SignatureName = "x-signature";

    protected override bool NeedsLazyResources => true;

    // Through the router, as a browser calls: a service asks the identity service for the application of a token at
    // the address the request came to, and only the router passes that on.
    private AiThreadsApi RoutedThreads => new(
        _aiChatClient,
        new Configuration { BasePath = $"http://localhost:{ASC.AppHost.Configuration.HostPorts.Of(ASC.AppHost.Configuration.Constants.AppHostPort)}" });

    [Fact]
    public async Task ReadScopeToken_ListsTheThreads()
    {
        // Arrange: the token's user has one thread, created in their own session
        var profile = await GetDefaultProfileAsync();
        var user = await InviteKeyOwnerAsync();
        await _aiChatClient.Authenticate(user);
        var thread = await CreateThreadAsync("Autotest scope thread", profile.Id);
        SignInWithBearer(_aiChatClient, await IssueTokenAsync(user, "ai:read"));

        // Act
        var threads = await RoutedThreads.AiThreadsListAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        threads.Select(t => t.ThreadId).Should().Equal(thread.ThreadId);
    }

    [Fact]
    public async Task WriteScopeToken_CreatesAndListsAThread()
    {
        // Arrange
        var profile = await GetDefaultProfileAsync();
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await IssueTokenAsync(user, "ai:write"));

        // Act
        var routed = RoutedThreads;
        var thread = await routed.AiThreadsCreateAsync(
            new AiThreadsCreateRequest(title: "Autotest scope thread", profileId: profile.Id),
            TestContext.Current.CancellationToken);
        var threads = await routed.AiThreadsListAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        threads.Select(t => t.ThreadId).Should().Equal(thread.ThreadId);
    }

    [Fact]
    public async Task FilesReadScopeToken_CannotListTheThreads()
    {
        // Arrange
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await IssueTokenAsync(user, "files:read"));

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await RoutedThreads.AiThreadsListAsync(cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Forbidden");
    }

    /// <summary>
    /// Registers an application of <paramref name="user"/> holding exactly <paramref name="scopes"/> and returns an
    /// access token of the same user for it with the same scopes. The application is the user's own: a service that
    /// gets a token reads its application as the token's user, and a User sees only the applications they created.
    /// </summary>
    private async Task<string> IssueTokenAsync(User user, params string[] scopes)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await WaitForRouterAsync();

        var signature = await GetSignatureAsync(user);

        // The registration service takes the signature as a header or as a cookie of the same name
        IdentityRegistrationHttpClient.DefaultRequestHeaders.Remove(SignatureName);
        IdentityRegistrationHttpClient.DefaultRequestHeaders.TryAddWithoutValidation(SignatureName, signature);

        var application = await ClientManagementApi.CreateClientAsync(
            new CreateClientRequest(
                name: "Autotest AI scope application",
                logo: ApplicationLogo,
                websiteUrl: "https://example.com",
                termsUrl: "https://example.com/terms",
                policyUrl: "https://example.com/policy",
                redirectUris: ["https://example.com/callback"],
                allowedOrigins: ["https://example.com"],
                logoutRedirectUri: "https://example.com/logout",
                scopes: [.. scopes]),
            cancellationToken);

        // Raw: the SDK's exchangeToken has no scope parameter, and the grant reads the user's signature from a header
        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth2/token");
        request.Headers.TryAddWithoutValidation(SignatureName, signature);
        request.Headers.TryAddWithoutValidation("X-Disable-Redirect", "true");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "personal_access_token",
            ["client_id"] = application.ClientId,
            ["client_secret"] = application.ClientSecret,
            ["scope"] = string.Join(' ', scopes)
        });

        using var response = await IdentityAuthorizationHttpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, "the token endpoint answered: {0}", body);

        var token = JsonSerializer.Deserialize<TokenResponse>(body)!;
        token.AccessToken.Should().NotBeNullOrEmpty("the token endpoint answered: {0}", body);

        return token.AccessToken;
    }

    /// <summary>The signature the identity services identify <paramref name="user"/> by, issued by Web.Api.</summary>
    private async Task<string> GetSignatureAsync(User user)
    {
        await WebApiHttpClient.Authenticate(user);

        return (await OAuth2Api.GenerateJwtTokenAsync(TestContext.Current.CancellationToken)).Response;
    }

    private sealed record TokenResponse(
        [property: System.Text.Json.Serialization.JsonPropertyName("access_token")] string AccessToken);
}
