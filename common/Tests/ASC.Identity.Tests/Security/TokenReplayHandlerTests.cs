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

/// <summary>What a code or a refresh token used again revokes, on managers without a store.</summary>
public class TokenReplayHandlerTests
{
    private const string ApplicationId = "application-1";
    private const string AuthorizationId = "authorization-1";
    private const string ClientId = "6c7cf17b-1bd3-47d5-94c6-be2d3570e168";

    private readonly List<string> _calls = [];

    /// <summary>
    /// The authorization goes first: the tokens the first exchange issues while the second runs are not among the
    /// revoked ones, and OpenIddict refuses a token whose authorization is not valid.
    /// </summary>
    [Fact]
    public async Task Code_UsedAgainByItsClient_RevokesItsAuthorization_AndThenItsTokens()
    {
        var authorization = new OAuthAuthorization { Id = AuthorizationId, Type = AuthorizationTypes.AdHoc, Status = Statuses.Valid };

        var context = await HandleAsync(TokenTypeIdentifiers.Private.AuthorizationCode, authorization, new OpenIddictRequest { ClientId = ClientId, ClientSecret = "secret" });

        context.IsRejected.Should().BeTrue();
        authorization.Status.Should().Be(Statuses.Revoked);
        _calls.Should().Equal("authorization:" + AuthorizationId, "tokens:" + AuthorizationId);
    }

    [Fact]
    public async Task Code_UsedAgain_OfAnAuthorizationThatIsAConsent_LeavesTheConsent()
    {
        var consent = new OAuthAuthorization { Id = AuthorizationId, Type = AuthorizationTypes.Permanent, Status = Statuses.Valid };

        var context = await HandleAsync(TokenTypeIdentifiers.Private.AuthorizationCode, consent, new OpenIddictRequest { ClientId = ClientId, ClientSecret = "secret" });

        context.IsRejected.Should().BeTrue();
        consent.Status.Should().Be(Statuses.Valid);
        _calls.Should().Equal("tokens:" + AuthorizationId);
    }

    [Fact]
    public async Task Code_UsedAgainWithoutASecretOrAVerifier_OrARefreshTokenUsedAgain_RevokesNothing()
    {
        var authorization = new OAuthAuthorization { Id = AuthorizationId, Type = AuthorizationTypes.AdHoc, Status = Statuses.Valid };

        var withoutProof = await HandleAsync(TokenTypeIdentifiers.Private.AuthorizationCode, authorization, new OpenIddictRequest { ClientId = ClientId });
        var refreshToken = await HandleAsync(TokenTypeIdentifiers.RefreshToken, authorization, new OpenIddictRequest { ClientId = ClientId, ClientSecret = "secret" });

        withoutProof.IsRejected.Should().BeTrue();
        refreshToken.IsRejected.Should().BeTrue();
        authorization.Status.Should().Be(Statuses.Valid);
        _calls.Should().BeEmpty();
    }

    private async Task<ValidateTokenContext> HandleAsync(string tokenType, OAuthAuthorization authorization, OpenIddictRequest request)
    {
        var applications = new FakeApplications();
        applications.Items.Add(new OAuthApplication { Id = ApplicationId, ClientId = ClientId });
        var authorizations = new FakeAuthorizations(_calls);
        authorizations.Items.Add(authorization);
        var tokens = new FakeTokens(_calls)
        {
            Token = new OAuthToken { Id = "token-1", Status = Statuses.Redeemed, Type = tokenType },
            AuthorizationId = AuthorizationId,
            ApplicationId = ApplicationId
        };
        var transaction = new OpenIddictServerTransaction
        {
            EndpointType = OpenIddictServerEndpointType.Token,
            Request = request,
            Options = new OpenIddictServerOptions(),
            Logger = NullLogger.Instance,
            CancellationToken = TestContext.Current.CancellationToken
        };
        var context = new ValidateTokenContext(transaction) { TokenId = "token-1", Principal = new ClaimsPrincipal(new ClaimsIdentity()) };

        await new TokenReplayHandler(tokens, authorizations, applications).HandleAsync(context);

        return context;
    }
}
