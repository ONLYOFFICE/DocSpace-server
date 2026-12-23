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

/// <summary>
/// The two actions of the authorization endpoint when a store or the consent state fails, and what they decide about
/// <c>prompt=none</c> and <c>openid</c>: the controller itself, over managers without a store. A refusal is the
/// challenge OpenIddict turns into a redirect to the client's address (<c>ClientsApiTests.Authorize</c> shows it over HTTP).
/// </summary>
public class AuthorizationFailureTests
{
    private const string ClientId = "6c7cf17b-1bd3-47d5-94c6-be2d3570e168";
    private const string Scope = "files:read";

    private static readonly IdentitySettings _settings = IdentitySettings.Read(new ConfigurationBuilder().Build(), NullLogger.Instance);

    private readonly SignatureCaller _caller = new(Guid.NewGuid(), "user", "user@example.com", 7, "https://portal.example", default);
    private readonly FakeApplications _applications = new();
    private readonly FakeAuthorizations _authorizations = new([]);
    private readonly ConsentStateFailureTests.WriteFailingCache _distributed = new();
    private readonly ConsentState _consentState;

    public AuthorizationFailureTests()
    {
        _applications.Items.Add(new OAuthApplication { Id = "application-1", ClientId = ClientId });
        _applications.Permissions = [Permissions.Prefixes.Scope + Scope, Permissions.Prefixes.Scope + Scopes.OpenId];
        _consentState = ConsentStateFailureTests.State(_distributed);
    }

    [Fact]
    public async Task Authorize_WhenTheConsentRequestIsNotKept_AnswersServerError_NotTheConsentPage()
    {
        _distributed.FailWrites = true;

        var result = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope }).AuthorizeOAuth();

        Error(result).Should().Be(Errors.ServerError);
    }

    [Fact]
    public async Task Authorize_WhenTheConsentsAreNotRead_OrTheAuthorizationIsNotWritten_AnswersServerError()
    {
        _authorizations.ReadFailure = new IOException("down");
        var notRead = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope }).AuthorizeOAuth();

        _authorizations.ReadFailure = null;
        _authorizations.WriteFailure = new IOException("down");
        var notWritten = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scopes.OpenId }).AuthorizeOAuth();

        Error(notRead).Should().Be(Errors.ServerError);
        Error(notWritten).Should().Be(Errors.ServerError);
    }

    [Fact]
    public async Task Authorize_WithoutAConsent_GoesToTheConsentPage_ButWithPromptNoneOnAnOpenIdRequest_AnswersConsentRequired()
    {
        var plain = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope + " " + Scopes.OpenId }).AuthorizeOAuth();
        var silent = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope + " " + Scopes.OpenId, Prompt = PromptValues.None }).AuthorizeOAuth();
        var silentWithoutOpenId = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope, Prompt = PromptValues.None }).AuthorizeOAuth();

        plain.Should().BeOfType<RedirectResult>();
        Error(silent).Should().Be(Errors.ConsentRequired);
        silentWithoutOpenId.Should().BeOfType<RedirectResult>();
    }

    [Fact]
    public async Task Consent_WhenItIsNotStored_AnswersServerError_AndTheRequestItTookIsPutBack()
    {
        var (state, decision) = await TakenDecisionAsync(askedForEveryScope: false);
        _authorizations.WriteFailure = new IOException("down");

        var result = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope }, decision).SubmitConsent(new SubmitConsentRequestDto());

        Error(result).Should().Be(Errors.ServerError);
        (await _consentState.TakeAsync(state, TestContext.Current.CancellationToken)).Should().Be(decision.Request);
    }

    [Fact]
    public async Task Consent_WhenTheClientIsNotRead_AnswersServerError_AndTheRequestItTookIsPutBack()
    {
        var (state, decision) = await TakenDecisionAsync(askedForEveryScope: false);
        _applications.Failure = new IOException("down");

        var result = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope }, decision).SubmitConsent(new SubmitConsentRequestDto());

        Error(result).Should().Be(Errors.ServerError);
        (await _consentState.PeekAsync(state, TestContext.Current.CancellationToken)).Should().Be(decision.Request);
    }

    [Fact]
    public async Task Consent_ThatIsStored_LeavesTheRequestTaken()
    {
        var (state, decision) = await TakenDecisionAsync(askedForEveryScope: false);

        var result = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope }, decision).SubmitConsent(new SubmitConsentRequestDto());

        result.Should().BeOfType<Microsoft.AspNetCore.Mvc.SignInResult>();
        (await _consentState.PeekAsync(state, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    /// <summary>A request without a scope asked for every scope of the client, <c>openid</c> among them.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Consent_AfterARequestWithoutAScope_GrantsOpenIdWithTheAgreedScopes_WhenTheClientHasIt(bool clientHasOpenId, bool granted)
    {
        if (!clientHasOpenId)
        {
            _applications.Permissions = [Permissions.Prefixes.Scope + Scope];
        }

        var (_, decision) = await TakenDecisionAsync(askedForEveryScope: true);

        var result = await Controller(new OpenIddictRequest { ClientId = ClientId, Scope = Scope }, decision).SubmitConsent(new SubmitConsentRequestDto());

        var principal = result.Should().BeOfType<Microsoft.AspNetCore.Mvc.SignInResult>().Subject.Principal;
        principal.HasScope(Scopes.OpenId).Should().Be(granted);
        principal.HasScope(Scope).Should().BeTrue();
        _authorizations.Items.Single(a => a.Type == AuthorizationTypes.Permanent).Scopes.Should().Be(
            granted ? $"[\"{Scope}\",\"{Scopes.OpenId}\"]" : $"[\"{Scope}\"]");
    }

    private async Task<(string State, ConsentDecision Decision)> TakenDecisionAsync(bool askedForEveryScope)
    {
        var request = new ConsentRequest("?response_type=code&client_id=" + ClientId, _caller.UserId, _caller.TenantId, DateTime.UtcNow);
        var state = await _consentState.SaveAsync(request, TestContext.Current.CancellationToken);
        await _consentState.TakeAsync(state, TestContext.Current.CancellationToken);

        return (state, new ConsentDecision(state, request, [Scope], WithinTheRequest: true, askedForEveryScope));
    }

    private AuthorizationController Controller(OpenIddictRequest request, ConsentDecision? decision = null)
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("portal.example");
        http.Request.QueryString = new QueryString("?response_type=code&client_id=" + ClientId);
        http.Features.Set(new OpenIddictServerAspNetCoreFeature { Transaction = new OpenIddictServerTransaction { Request = request } });
        http.Items[AuthorizeFlow.CallerItem] = _caller;
        if (decision is not null)
        {
            http.Items[AuthorizeFlow.ConsentItem] = decision;
        }

        var service = new AuthorizeService(_applications, _authorizations, new InMemoryLockProvider(), _settings, _consentState);

        return new AuthorizationController(
            _applications,
            service,
            _consentState,
            _settings,
            NullLogger<AuthorizationController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    private static string? Error(IActionResult result)
    {
        return result.Should().BeOfType<ForbidResult>().Subject.Properties!.Items[OpenIddictServerAspNetCoreConstants.Properties.Error];
    }
}
