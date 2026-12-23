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

namespace ASC.Identity.Tests.Clients;

/// <summary>The token endpoint, <c>POST /oauth2/token</c>, on the same host as the client operations.</summary>
public partial class ClientsApiTests
{
    private static readonly DateTime _consentedOn = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Code_IsExchangedForABearerAccessTokenAndARefreshToken_Once_AndUsedAgainEndsItsTokensButNotTheConsent()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var code = await CodeAsync(id, user);

        using var response = await Token(CodeGrant(id, secret, code));
        using var again = await Token(CodeGrant(id, secret, code));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await Json(response);
        tokens.GetProperty("token_type").GetString().Should().Be("Bearer");
        tokens.GetProperty("expires_in").GetInt32().Should().BeInRange(3590, 3600);
        tokens.GetProperty("access_token").GetString().Should().NotBeEmpty();
        tokens.GetProperty("refresh_token").GetString().Should().NotBeEmpty();
        tokens.TryGetProperty("scope", out var scope).Should().BeTrue();
        scope.GetString().Should().Be(_scope);
        await ShouldBeError(again, HttpStatusCode.BadRequest, "invalid_grant");
        using var renew = await Token(RefreshGrant(id, secret, tokens.GetProperty("refresh_token").GetString()!));
        await ShouldBeError(renew, HttpStatusCode.BadRequest, "invalid_grant");
        (await ConsentStandsAsync(id, user)).Should().BeTrue();
    }

    [Fact]
    public async Task AccessToken_IsAnEs256Jwt_InTheNameOfTheUsersPortal_WithTheScopesAsAnArray()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());

        using var response = await Token(CodeGrant(id, secret, await CodeAsync(id, user)), host: "shared.example.org");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var jwt = (await Json(response)).GetProperty("access_token").GetString()!;
        Part(jwt, 0).GetProperty("alg").GetString().Should().Be("ES256");
        var claims = Part(jwt, 1);
        claims.GetProperty("iss").GetString().Should().Be(SignatureTokens.TenantUrl + "/oauth2");
        claims.GetProperty("aud").GetString().Should().Be(SignatureTokens.TenantUrl);
        claims.GetProperty("sub").GetString().Should().Be(user.ToString());
        claims.GetProperty("tid").ValueKind.Should().Be(JsonValueKind.Number);
        claims.GetProperty("tid").GetInt32().Should().Be(_tenantId);
        claims.GetProperty("cid").GetString().Should().Be(id);
        claims.GetProperty("scope").EnumerateArray().Select(s => s.GetString()).Should().Equal(_scope);
        claims.TryGetProperty("tenant_url", out _).Should().BeFalse();
        claims.TryGetProperty(ASC.Identity.Authorization.AuthorizeFlow.WithoutSecretClaim, out _).Should().BeFalse();
    }

    [Fact]
    public async Task Code_WithAnotherRedirectAddress_OfAnotherClient_OrNotACode_IsInvalidGrant()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var (otherId, otherSecret) = await CreateAsync(NewUser());

        var wrongAddress = CodeGrant(id, secret, await CodeAsync(id, user));
        wrongAddress["redirect_uri"] = "https://app.example.com/other";
        using var forWrongAddress = await Token(wrongAddress);
        using var forAnotherClient = await Token(CodeGrant(otherId, otherSecret, await CodeAsync(id, user)));
        using var forNoCode = await Token(CodeGrant(id, secret, "not-a-code"));

        await ShouldBeError(forWrongAddress, HttpStatusCode.BadRequest, "invalid_grant");
        await ShouldBeError(forAnotherClient, HttpStatusCode.BadRequest, "invalid_grant");
        await ShouldBeError(forNoCode, HttpStatusCode.BadRequest, "invalid_grant");
    }

    [Fact]
    public async Task Client_ThatIsUnknown_Disabled_WithAWrongSecret_OrWithoutOne_IsInvalidClient_AndTheCodeStaysGood()
    {
        SkipWithoutStores();
        var user = NewUser();
        var owner = NewUser();
        var (id, secret) = await CreateAsync(owner);
        var code = await CodeAsync(id, user);
        var withoutSecret = CodeGrant(id, secret, code);
        withoutSecret.Remove("client_secret");

        var withoutClient = CodeGrant(id, secret, code);
        withoutClient.Remove("client_id");
        using var forNoClient = await Token(withoutClient);
        await ShouldBeError(forNoClient, HttpStatusCode.Unauthorized, "invalid_client");
        using var forUnknown = await Token(CodeGrant(Guid.NewGuid().ToString(), secret, code));
        using var forWrongSecret = await Token(CodeGrant(id, "wrong", code));
        using var forNoSecret = await Token(withoutSecret);
        using var off = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", owner, body: new ChangeClientActivationRequestDto { Status = false });
        using var forDisabled = await Token(CodeGrant(id, secret, code));
        using var on = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", owner, body: new ChangeClientActivationRequestDto { Status = true });
        using var afterAll = await Token(CodeGrant(id, secret, code));

        await ShouldBeError(forUnknown, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(forWrongSecret, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(forNoSecret, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(forDisabled, HttpStatusCode.Unauthorized, "invalid_client");
        afterAll.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PkceClient_ExchangesTheCodeWithItsVerifier_WithoutTheSecret_AndRenewsWithoutIt()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreatePkceAsync();
        var (plainId, _) = await CreatePkceAsync(allowPkce: false);
        var verifier = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var pkce = $"&code_challenge={challenge}&code_challenge_method=S256";

        using var wrongVerifier = await Token(new() { ["grant_type"] = "authorization_code", ["client_id"] = id, ["code"] = await CodeAsync(id, user, pkce), ["redirect_uri"] = RedirectUri, ["code_verifier"] = new string('a', 64) });
        using var noVerifier = await Token(new() { ["grant_type"] = "authorization_code", ["client_id"] = id, ["code"] = await CodeAsync(id, user, pkce), ["redirect_uri"] = RedirectUri });
        using var noChallenge = await Token(new() { ["grant_type"] = "authorization_code", ["client_id"] = id, ["code"] = await CodeAsync(id, user), ["redirect_uri"] = RedirectUri, ["code_verifier"] = verifier });
        using var notAPkceClient = await Token(new() { ["grant_type"] = "authorization_code", ["client_id"] = plainId, ["code"] = await CodeAsync(plainId, user, pkce), ["redirect_uri"] = RedirectUri, ["code_verifier"] = verifier });
        using var response = await Token(new() { ["grant_type"] = "authorization_code", ["client_id"] = id, ["code"] = await CodeAsync(id, user, pkce), ["redirect_uri"] = RedirectUri, ["code_verifier"] = verifier });

        await ShouldBeError(notAPkceClient, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(wrongVerifier, HttpStatusCode.BadRequest, "invalid_grant");
        await ShouldBeError(noVerifier, HttpStatusCode.Unauthorized, "invalid_client");
        (await Json(noChallenge)).GetProperty("error").GetString().Should().BeOneOf("invalid_request", "invalid_grant");
        noChallenge.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshToken = (await Json(response)).GetProperty("refresh_token").GetString()!;

        using var renewed = await Token(new() { ["grant_type"] = "refresh_token", ["client_id"] = id, ["refresh_token"] = refreshToken });
        renewed.StatusCode.Should().Be(HttpStatusCode.OK);
        var second = (await Json(renewed)).GetProperty("refresh_token").GetString()!;
        using var renewedAgain = await Token(new() { ["grant_type"] = "refresh_token", ["client_id"] = id, ["refresh_token"] = second });
        renewedAgain.StatusCode.Should().Be(HttpStatusCode.OK, "the mark of an exchange without the secret travels with the renewed token");
    }

    [Fact]
    public async Task PkceClient_ThatExchangedWithItsSecret_DoesNotRenewWithoutIt()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreatePkceAsync();

        using var response = await Token(CodeGrant(id, secret, await CodeAsync(id, user)));
        var refreshToken = (await Json(response)).GetProperty("refresh_token").GetString()!;
        using var withoutSecret = await Token(new() { ["grant_type"] = "refresh_token", ["client_id"] = id, ["refresh_token"] = refreshToken });

        await ShouldBeError(withoutSecret, HttpStatusCode.Unauthorized, "invalid_client");
    }

    /// <summary>A code used again ends the tokens of that code alone: the tokens of another code of the same consent keep working.</summary>
    [Fact]
    public async Task Code_UsedAgain_EndsItsOwnTokens_NotThoseOfAnotherCodeOfTheSameConsent()
    {
        SkipWithoutStores();
        // Arrange
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var first = await CodeAsync(id, user);
        var second = await CodeAsync(id, user);
        using var firstTokens = await Token(CodeGrant(id, secret, first));
        using var secondTokens = await Token(CodeGrant(id, secret, second));
        var secondRefresh = (await Json(secondTokens)).GetProperty("refresh_token").GetString()!;

        // Act
        using var again = await Token(CodeGrant(id, secret, first));
        using var renew = await Token(RefreshGrant(id, secret, secondRefresh));

        // Assert
        await ShouldBeError(again, HttpStatusCode.BadRequest, "invalid_grant");
        renew.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Each submission of the consent form issues its code on an authorization of its own.</summary>
    [Fact]
    public async Task CodeOfTheConsentForm_UsedAgain_EndsItsOwnTokens_NotThoseOfASecondSubmission()
    {
        SkipWithoutStores();
        // Arrange
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}";
        // Both forms are shown before the first is sent: after it the consent page is no longer shown.
        var (firstState, secondState) = (await StateAsync(query, user), await StateAsync(query, user));
        var first = await FormCodeAsync(id, firstState, user);
        var second = await FormCodeAsync(id, secondState, user);
        using var firstTokens = await Token(CodeGrant(id, secret, first));
        using var secondTokens = await Token(CodeGrant(id, secret, second));
        var secondRefresh = (await Json(secondTokens)).GetProperty("refresh_token").GetString()!;

        // Act
        using var again = await Token(CodeGrant(id, secret, first));
        using var renew = await Token(RefreshGrant(id, secret, secondRefresh));

        // Assert
        await ShouldBeError(again, HttpStatusCode.BadRequest, "invalid_grant");
        renew.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Consent forms of one user and client submitted at the same moment, in several tabs, store one consent.</summary>
    [Fact]
    public async Task ConsentForms_SubmittedAtTheSameMoment_StoreOneConsent()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(NewUser());
        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}";
        var states = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            states.Add(await StateAsync(query, user));
        }

        // Four at once: without the lock two of them find no consent and both store one on almost every run.
        var responses = await Task.WhenAll(states.Select(state => Consent(id, state, user, _scope)));

        try
        {
            responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Redirect && Location(r).StartsWith(RedirectUri + "?code=", StringComparison.Ordinal));
            (await PermanentConsentsAsync(id, user)).Should().Be(1);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>
    /// The client is authenticated before the token is read: a used code sent with its own client id and a wrong secret
    /// is refused as the client's, and revokes nothing.
    /// </summary>
    [Fact]
    public async Task UsedCode_SentWithItsClientIdAndAWrongSecret_IsInvalidClient_AndRevokesNothing()
    {
        SkipWithoutStores();
        // Arrange
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var code = await CodeAsync(id, user);
        using var exchanged = await Token(CodeGrant(id, secret, code));
        var refreshToken = (await Json(exchanged)).GetProperty("refresh_token").GetString()!;

        // Act
        using var wrongSecret = await Token(CodeGrant(id, secret + "x", code));
        using var renew = await Token(RefreshGrant(id, secret, refreshToken));

        // Assert
        await ShouldBeError(wrongSecret, HttpStatusCode.Unauthorized, "invalid_client");
        renew.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// A used code sent by its PKCE client without the secret revokes the tokens of its authorization only with the
    /// verifier of the code's challenge: whoever saw the code in a redirect cannot end the user's tokens.
    /// </summary>
    [Fact]
    public async Task UsedCode_SentByItsPkceClientWithAWrongVerifier_IsInvalidGrant_AndRevokesNothing_WithTheRightOneRevokes()
    {
        SkipWithoutStores();
        // Arrange
        var user = NewUser();
        var (id, _) = await CreatePkceAsync();
        var verifier = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var code = await CodeAsync(id, user, $"&code_challenge={challenge}&code_challenge_method=S256");
        Dictionary<string, string> Exchange(string codeVerifier) =>
            new() { ["grant_type"] = "authorization_code", ["client_id"] = id, ["code"] = code, ["redirect_uri"] = RedirectUri, ["code_verifier"] = codeVerifier };
        using var exchanged = await Token(Exchange(verifier));
        var refreshToken = (await Json(exchanged)).GetProperty("refresh_token").GetString()!;
        Dictionary<string, string> Renew(string token) => new() { ["grant_type"] = "refresh_token", ["client_id"] = id, ["refresh_token"] = token };

        // Act
        using var wrongVerifier = await Token(Exchange(new string('a', 64)));
        using var renew = await Token(Renew(refreshToken));
        var next = (await Json(renew)).GetProperty("refresh_token").GetString()!;
        using var rightVerifier = await Token(Exchange(verifier));
        using var renewAfter = await Token(Renew(next));

        // Assert
        await ShouldBeError(wrongVerifier, HttpStatusCode.BadRequest, "invalid_grant");
        renew.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeError(rightVerifier, HttpStatusCode.BadRequest, "invalid_grant");
        await ShouldBeError(renewAfter, HttpStatusCode.BadRequest, "invalid_grant");
    }

    /// <summary>Another client that sends a used code is refused, and the tokens of the code's own client keep working.</summary>
    [Fact]
    public async Task UsedCode_SentByAnotherClient_IsRefused_AndRevokesNothingOfItsClient()
    {
        SkipWithoutStores();
        // Arrange
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var (otherId, otherSecret) = await CreateAsync(NewUser());
        var code = await CodeAsync(id, user);
        using var exchanged = await Token(CodeGrant(id, secret, code));
        var refreshToken = (await Json(exchanged)).GetProperty("refresh_token").GetString()!;

        // Act
        using var stolen = await Token(CodeGrant(otherId, otherSecret, code));
        using var renew = await Token(RefreshGrant(id, secret, refreshToken));

        // Assert
        await ShouldBeError(stolen, HttpStatusCode.BadRequest, "invalid_grant");
        renew.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RefreshToken_GivesANewPairForTheSameUserPortalAndClient()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        using var exchanged = await Token(CodeGrant(id, secret, await CodeAsync(id, user)));
        var first = await Json(exchanged);
        var refreshToken = first.GetProperty("refresh_token").GetString()!;

        using var response = await Token(RefreshGrant(id, secret, refreshToken), host: "shared.example.org");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var second = await Json(response);
        second.GetProperty("token_type").GetString().Should().Be("Bearer");
        second.GetProperty("expires_in").GetInt32().Should().BeInRange(3590, 3600);
        second.GetProperty("refresh_token").GetString().Should().NotBeEmpty().And.NotBe(refreshToken);
        second.GetProperty("access_token").GetString().Should().NotBe(first.GetProperty("access_token").GetString());
        var before = Part(first.GetProperty("access_token").GetString()!, 1);
        var after = Part(second.GetProperty("access_token").GetString()!, 1);
        foreach (var claim in new[] { "iss", "aud", "sub", "tid", "cid", "scope" })
        {
            after.GetProperty(claim).GetRawText().Should().Be(before.GetProperty(claim).GetRawText(), claim);
        }
    }

    /// <summary>
    /// A used refresh token is refused at once. As in the Java service, the refusal revokes nothing: the tokens it was
    /// renewed into keep working.
    /// </summary>
    [Fact]
    public async Task RefreshToken_UsedASecondTime_AtOnce_IsInvalidGrant_AndTheTokensItWasRenewedIntoKeepWorking()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        using var exchanged = await Token(CodeGrant(id, secret, await CodeAsync(id, user)));
        var refreshToken = (await Json(exchanged)).GetProperty("refresh_token").GetString()!;
        using var renewed = await Token(RefreshGrant(id, secret, refreshToken));
        var next = (await Json(renewed)).GetProperty("refresh_token").GetString()!;

        using var again = await Token(RefreshGrant(id, secret, refreshToken));
        using var withTheNext = await Token(RefreshGrant(id, secret, next));

        renewed.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeError(again, HttpStatusCode.BadRequest, "invalid_grant");
        withTheNext.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ConsentStandsAsync(id, user)).Should().BeTrue();
    }

    /// <summary>
    /// The moment of use is not compared: a token whose stored redemption date lies ahead, as MySQL's rounding up of it
    /// can leave it, is refused all the same.
    /// </summary>
    [Fact]
    public async Task RefreshToken_WhoseRedemptionDateLiesAhead_IsInvalidGrant()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        using var exchanged = await Token(CodeGrant(id, secret, await CodeAsync(id, user)));
        var refreshToken = (await Json(exchanged)).GetProperty("refresh_token").GetString()!;
        using var renewed = await Token(RefreshGrant(id, secret, refreshToken));
        await using (var scope = _apps[0].Services.CreateAsyncScope())
        {
            var applicationId = (await scope.ServiceProvider.GetRequiredService<IClientDirectory>().FindAsync(_tenantId, id))!.Id!;
            await using var context = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
            var ahead = DateTime.UtcNow.AddHours(1);
            (await context.Set<OAuthToken>()
                .Where(t => t.ApplicationId == applicationId && t.RedemptionDate != null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RedemptionDate, ahead), TestContext.Current.CancellationToken))
                .Should().BeGreaterThan(0);
        }

        using var again = await Token(RefreshGrant(id, secret, refreshToken));

        renewed.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeError(again, HttpStatusCode.BadRequest, "invalid_grant");
    }

    [Fact]
    public async Task UsedRefreshToken_AskedAtIntrospectionOrRevocation_IsInactive_AndTheTokensItWasRenewedIntoKeepWorking()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        using var exchanged = await Token(CodeGrant(id, secret, await CodeAsync(id, user)));
        var refreshToken = (await Json(exchanged)).GetProperty("refresh_token").GetString()!;
        using var renewed = await Token(RefreshGrant(id, secret, refreshToken));
        var next = (await Json(renewed)).GetProperty("refresh_token").GetString()!;
        await Task.Delay(TimeSpan.FromSeconds(1.6), TestContext.Current.CancellationToken);

        using var introspected = await Form("oauth2/introspect", new() { ["token"] = refreshToken, ["client_id"] = id, ["client_secret"] = secret });
        using var revoked = await Form("oauth2/revoke", new() { ["token"] = refreshToken, ["client_id"] = id, ["client_secret"] = secret });
        using var withTheNext = await Token(RefreshGrant(id, secret, next));

        (await Json(introspected)).GetProperty("active").GetBoolean().Should().BeFalse();
        withTheNext.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RefreshToken_ThatIsUnknown_OfAnotherClient_OrOfARevokedConsent_IsInvalidGrant()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var (otherId, otherSecret) = await CreateAsync(NewUser());
        using var exchanged = await Token(CodeGrant(id, secret, await CodeAsync(id, user)));
        var refreshToken = (await Json(exchanged)).GetProperty("refresh_token").GetString()!;

        using var unknown = await Token(RefreshGrant(id, secret, "not-a-refresh-token"));
        using var ofAnotherClient = await Token(RefreshGrant(otherId, otherSecret, refreshToken));
        using var revoke = await Send(HttpMethod.Delete, $"{Clients}/{id}/revoke", user);
        using var afterRevoke = await Token(RefreshGrant(id, secret, refreshToken));

        await ShouldBeError(unknown, HttpStatusCode.BadRequest, "invalid_grant");
        await ShouldBeError(ofAnotherClient, HttpStatusCode.BadRequest, "invalid_grant");
        revoke.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeError(afterRevoke, HttpStatusCode.BadRequest, "invalid_grant");
    }

    [Fact]
    public async Task DeveloperToken_IsAnAccessTokenForTheSignedMember_WithoutARefreshToken_AndIsNotAConsent()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());

        using var response = await Token(DeveloperGrant(id, secret, _scope), signedBy: user);
        using var authorize = await Authorize($"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}", user);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await Json(response);
        tokens.GetProperty("token_type").GetString().Should().Be("Bearer");
        tokens.GetProperty("expires_in").GetInt32().Should().BeInRange(3590, 3600);
        tokens.TryGetProperty("refresh_token", out _).Should().BeFalse();
        var claims = Part(tokens.GetProperty("access_token").GetString()!, 1);
        claims.GetProperty("iss").GetString().Should().Be(SignatureTokens.TenantUrl + "/oauth2");
        claims.GetProperty("aud").GetString().Should().Be(SignatureTokens.TenantUrl);
        claims.GetProperty("sub").GetString().Should().Be(user.ToString());
        claims.GetProperty("tid").GetInt32().Should().Be(_tenantId);
        claims.GetProperty("cid").GetString().Should().Be(id);
        claims.GetProperty("scope").EnumerateArray().Select(s => s.GetString()).Should().Equal(_scope);
        Location(authorize).Should().Be($"{Login}?type=oauth2&client_id={id}");
    }

    [Fact]
    public async Task DeveloperToken_WithAWrongSecret_WithoutASignature_ForAGuest_OrForScopesNotOfTheClient_IsRefused()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        var noScope = DeveloperGrant(id, secret, _scope);
        noScope.Remove("scope");
        var noSecret = DeveloperGrant(id, secret, _scope);
        noSecret.Remove("client_secret");

        using var wrongSecret = await Token(DeveloperGrant(id, "wrong", _scope), signedBy: user);
        using var withoutSecret = await Token(noSecret, signedBy: user);
        using var unsigned = await Token(DeveloperGrant(id, secret, _scope));
        using var badSignature = await Token(DeveloperGrant(id, secret, _scope), signature: "not.a.signature");
        using var guest = await Token(DeveloperGrant(id, secret, _scope), signedBy: user, isGuest: true);
        using var notTheClients = await Token(DeveloperGrant(id, secret, _secondScope), signedBy: user);
        using var withoutScope = await Token(noScope, signedBy: user);

        await ShouldBeError(wrongSecret, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(withoutSecret, HttpStatusCode.Unauthorized, "invalid_client");
        await ShouldBeError(unsigned, HttpStatusCode.BadRequest, "unauthorized_client");
        await ShouldBeError(badSignature, HttpStatusCode.BadRequest, "unauthorized_client");
        await ShouldBeError(guest, HttpStatusCode.BadRequest, "access_denied");
        await ShouldBeError(notTheClients, HttpStatusCode.BadRequest, "invalid_request");
        await ShouldBeError(withoutScope, HttpStatusCode.BadRequest, "invalid_request");
    }

    private async Task<(string Id, string Secret)> CreatePkceAsync(bool allowPkce = true)
    {
        var body = Body();
        body.AllowPkce = allowPkce;
        using var created = await Send(HttpMethod.Post, Clients, NewUser(), body: body);
        var client = await Json(created);

        return (client.GetProperty("client_id").GetString()!, client.GetProperty("client_secret").GetString()!);
    }

    /// <summary>The store redeems a token once (<c>EfStoreCharacterizationTests</c>); over HTTP the loser gets invalid_grant.</summary>
    [Fact]
    public async Task Code_ExchangedTwiceAtTheSameMoment_GivesTokensOnce()
    {
        SkipWithoutStores();
        var (id, secret) = await CreateAsync(NewUser());
        var code = await CodeAsync(id, NewUser());

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Token(CodeGrant(id, secret, code))));

        try
        {
            responses.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.BadRequest]);
            await ShouldBeError(responses.Single(r => r.StatusCode == HttpStatusCode.BadRequest), HttpStatusCode.BadRequest, "invalid_grant");
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    private async Task<string> CodeAsync(string clientId, Guid user, string extraQuery = "")
    {
        await ConsentAsync(user, clientId, _consentedOn, _scope);
        using var response = await Authorize($"response_type=code&client_id={clientId}&redirect_uri={RedirectUri}&scope={_scope}{extraQuery}", user);

        return QueryHelpers.ParseQuery(new Uri(Location(response)).Query)["code"].ToString();
    }

    private async Task<string> FormCodeAsync(string clientId, string state, Guid user)
    {
        using var response = await Consent(clientId, state, user, _scope);

        return QueryHelpers.ParseQuery(new Uri(Location(response)).Query)["code"].ToString();
    }

    /// <summary>Whether the user's consent still lets the client get a code without the consent page.</summary>
    private async Task<bool> ConsentStandsAsync(string clientId, Guid user)
    {
        using var response = await Authorize($"response_type=code&client_id={clientId}&redirect_uri={RedirectUri}&scope={_scope}", user);

        return Location(response).StartsWith(RedirectUri, StringComparison.Ordinal)
            && QueryHelpers.ParseQuery(new Uri(Location(response)).Query).ContainsKey("code");
    }

    private protected static Dictionary<string, string> CodeGrant(string clientId, string secret, string code)
    {
        return new() { ["grant_type"] = "authorization_code", ["client_id"] = clientId, ["client_secret"] = secret, ["code"] = code, ["redirect_uri"] = RedirectUri };
    }

    private static Dictionary<string, string> RefreshGrant(string clientId, string secret, string refreshToken)
    {
        return new() { ["grant_type"] = "refresh_token", ["client_id"] = clientId, ["client_secret"] = secret, ["refresh_token"] = refreshToken };
    }

    private static Dictionary<string, string> DeveloperGrant(string clientId, string secret, string scope)
    {
        return new() { ["grant_type"] = "personal_access_token", ["client_id"] = clientId, ["client_secret"] = secret, ["scope"] = scope };
    }

    private protected async Task<HttpResponseMessage> Token(Dictionary<string, string> fields, Guid? signedBy = null, bool isGuest = false, string? signature = null, string? host = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "oauth2/token") { Content = new FormUrlEncodedContent(fields) };
        signature ??= signedBy is null ? null : SignatureTokens.Create(SignatureTokens.Claims(isGuest: isGuest, userId: signedBy, tenantId: _tenantId));

        if (signature is not null)
        {
            request.Headers.Add("x-signature", signature);
        }

        if (host is not null)
        {
            request.Headers.Host = host;
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task ShouldBeError(HttpResponseMessage response, HttpStatusCode status, string error)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(status, text);
        var body = JsonDocument.Parse(text).RootElement;
        body.EnumerateObject().Select(p => p.Name).Should().Equal("error");
        body.GetProperty("error").GetString().Should().Be(error);
    }

    private protected static JsonElement Part(string jwt, int index)
    {
        return JsonDocument.Parse(WebEncoders.Base64UrlDecode(jwt.Split('.')[index])).RootElement;
    }
}
