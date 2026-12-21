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

namespace ASC.Identity.Authorization;

/// <summary>
/// A code or a refresh token used again. OpenIddict refuses it and revokes its authorization with every token of it;
/// this handler refuses every used one first, as the Java service did, so OpenIddict's own check is not reached. A refresh
/// token used again revokes nothing. A code used again
/// at the token endpoint revokes its authorization and the tokens of it (the one authorization of that code, never the user's
/// consent), and only when the client it was issued to sends it with its secret or with the verifier of the code's challenge.
/// </summary>
public sealed class TokenReplayHandler(
    OpenIddictTokenManager<OAuthToken> tokenManager,
    OpenIddictAuthorizationManager<OAuthAuthorization> authorizationManager,
    OpenIddictApplicationManager<OAuthApplication> applicationManager) : IOpenIddictServerHandler<ValidateTokenContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<ValidateTokenContext>()
        .UseScopedHandler<TokenReplayHandler>()
        .SetOrder(OpenIddictServerHandlers.Protection.ValidateTokenEntry.Descriptor.Order - 1)
        .SetType(OpenIddictServerHandlerType.Custom)
        .Build();

    public async ValueTask HandleAsync(ValidateTokenContext context)
    {
        if (string.IsNullOrEmpty(context.TokenId))
        {
            return;
        }

        var cancellationToken = context.CancellationToken;
        var token = await tokenManager.FindByIdAsync(context.TokenId, cancellationToken);

        if (token == null || !await tokenManager.HasStatusAsync(token, Statuses.Redeemed, cancellationToken))
        {
            return;
        }

        // A refresh token is refused whenever it was used, and revokes nothing: its redemption date is not compared.
        if (!await tokenManager.HasTypeAsync(token, TokenTypeIdentifiers.RefreshToken, cancellationToken)
            && context.EndpointType == OpenIddictServerEndpointType.Token
            && (!string.IsNullOrEmpty(context.Request?.ClientSecret) || VerifierMatches(context.Principal, context.Request?.CodeVerifier))
            && await IsOfTheSenderAsync(context, token, cancellationToken)
            && await tokenManager.GetAuthorizationIdAsync(token, cancellationToken) is { Length: > 0 } authorizationId)
        {
            // The authorization first, then the tokens it has.
            if (await authorizationManager.FindByIdAsync(authorizationId, cancellationToken) is { } authorization
                && await authorizationManager.HasTypeAsync(authorization, AuthorizationTypes.AdHoc, cancellationToken))
            {
                await authorizationManager.TryRevokeAsync(authorization, cancellationToken);
            }

            await tokenManager.RevokeByAuthorizationIdAsync(authorizationId, cancellationToken);
        }

        // OpenIddict answers it as invalid_grant at the token endpoint.
        context.Reject(Errors.InvalidToken, "The token is no longer valid.");
    }

    // The client is authenticated before the token is read (ClientAuthenticationHandler checks a secret it is sent):
    // a code another client sends revokes nothing of its owner.
    private async Task<bool> IsOfTheSenderAsync(ValidateTokenContext context, OAuthToken token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(context.Request?.ClientId)
            || await applicationManager.FindByClientIdAsync(context.Request.ClientId, cancellationToken) is not { } sender)
        {
            return false;
        }

        return string.Equals(
            await tokenManager.GetApplicationIdAsync(token, cancellationToken),
            await applicationManager.GetIdAsync(sender, cancellationToken),
            StringComparison.Ordinal);
    }

    /// <summary>Whether <paramref name="verifier"/> answers the challenge the code was issued with, as OpenIddict checks it later.</summary>
    internal static bool VerifierMatches(ClaimsPrincipal principal, string verifier)
    {
        var challenge = principal?.GetClaim(Claims.Private.CodeChallenge);
        if (string.IsNullOrEmpty(challenge) || string.IsNullOrEmpty(verifier))
        {
            return false;
        }

        // S256 is the one method the server accepts (ConfigureServer).
        var expected = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(challenge));
    }
}
