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

/// <summary>Decides an authorization request of a signed user: a code when they consented, the consent page when not.</summary>
public class AuthorizeService(
    OpenIddictApplicationManager<OAuthApplication> applicationManager,
    OpenIddictAuthorizationManager<OAuthAuthorization> authorizationManager,
    IDistributedLockProvider lockProvider,
    IdentitySettings settings,
    ConsentState consentState)
{
    /// <summary>The scopes of the request; a request that names none asks for every scope of the client.</summary>
    public async Task<ImmutableArray<string>> ScopesAsync(OpenIddictRequest request, OAuthApplication application)
    {
        var scopes = request.GetScopes();

        return scopes.IsDefaultOrEmpty ? await ClientScopesAsync(application) : scopes;
    }

    /// <summary>
    /// The scopes a consent form grants: the ones the user agreed to and, as in the Java service, <c>openid</c> with
    /// them when the request asked for it. A request that named no scope asked for every scope of the client.
    /// </summary>
    public async Task<ImmutableArray<string>> GrantedScopesAsync(ConsentDecision decision, OAuthApplication application)
    {
        return decision.AskedForEveryScope ? WithOpenId(decision.Scopes, await ClientScopesAsync(application)) : decision.Scopes;
    }

    /// <summary>
    /// Whether a request that needs the user's consent is refused instead of sent to the consent page: as in the Java
    /// service, <c>prompt=none</c> is read only on a request for <c>openid</c>.
    /// </summary>
    internal static bool RefusesTheConsentPage(OpenIddictRequest request, ImmutableArray<string> scopes)
    {
        return scopes.Contains(Scopes.OpenId) && request.HasPromptValue(PromptValues.None);
    }

    /// <summary>Adds <c>openid</c> to the scopes the user agreed to when there are any and the request asked for it.</summary>
    internal static ImmutableArray<string> WithOpenId(ImmutableArray<string> agreed, IEnumerable<string> asked)
    {
        return !agreed.IsEmpty && !agreed.Contains(Scopes.OpenId) && asked.Contains(Scopes.OpenId) ? agreed.Add(Scopes.OpenId) : agreed;
    }

    private async Task<ImmutableArray<string>> ClientScopesAsync(OAuthApplication application)
    {
        return [.. (await applicationManager.GetPermissionsAsync(application))
            .Where(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
            .Select(p => p[Permissions.Prefixes.Scope.Length..])];
    }

    /// <summary>
    /// Whether the caller has consented to the scopes: a consent of theirs to the client covers every one of them but
    /// <c>openid</c>, which needs none, as in the Java service.
    /// </summary>
    public async Task<bool> HasConsentedAsync(SignatureCaller caller, OAuthApplication application, ImmutableArray<string> scopes)
    {
        var needed = scopes.Remove(Scopes.OpenId);

        return needed.IsEmpty || await FindConsentAsync(caller, application, needed) != null;
    }

    /// <summary>The caller's consent to the client that covers every one of the scopes, or null.</summary>
    private async Task<OAuthAuthorization> FindConsentAsync(SignatureCaller caller, OAuthApplication application, ImmutableArray<string> scopes)
    {
        var consents = authorizationManager.FindAsync(
            subject: caller.UserId.ToString(),
            client: await applicationManager.GetIdAsync(application),
            status: Statuses.Valid,
            type: AuthorizationTypes.Permanent,
            scopes: scopes);

        await foreach (var consent in consents)
        {
            // The subject alone does not name the user: the same id may exist in another portal.
            if (consent.TenantId == caller.TenantId)
            {
                return consent;
            }
        }

        return null;
    }

    /// <summary>
    /// Stores the caller's consent to the scopes: one permanent authorization per user and client of a portal,
    /// widened by the scopes when it exists. Two submissions of one user and client are stored one after the other.
    /// </summary>
    public async Task<OAuthAuthorization> StoreConsentAsync(SignatureCaller caller, OAuthApplication application, ImmutableArray<string> scopes, CancellationToken cancellationToken)
    {
        var applicationId = await applicationManager.GetIdAsync(application, cancellationToken);

        await using (await lockProvider.TryAcquireLockAsync($"identity:oauth:consent:{caller.TenantId}:{caller.UserId}:{applicationId}", ServerKeys.LockTimeout, cancellationToken: cancellationToken))
        {
            return await StoreConsentLockedAsync(caller, applicationId, scopes, cancellationToken);
        }
    }

    private async Task<OAuthAuthorization> StoreConsentLockedAsync(SignatureCaller caller, string applicationId, ImmutableArray<string> scopes, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        now = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);

        OAuthAuthorization consent = null;

        await foreach (var existing in authorizationManager.FindAsync(caller.UserId.ToString(), applicationId, Statuses.Valid, AuthorizationTypes.Permanent, scopes: null, cancellationToken))
        {
            if (existing.TenantId == caller.TenantId)
            {
                consent = existing;

                break;
            }
        }

        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = caller.UserId.ToString(),
            Type = AuthorizationTypes.Permanent,
            Status = Statuses.Valid,
            CreationDate = now
        };

        if (consent == null)
        {
            descriptor.Scopes.UnionWith(scopes);
            consent = new OAuthAuthorization { TenantId = caller.TenantId, ModifiedOn = now };
            await authorizationManager.PopulateAsync(consent, descriptor, cancellationToken);
            await authorizationManager.CreateAsync(consent, cancellationToken);

            return consent;
        }

        await authorizationManager.PopulateAsync(descriptor, consent, cancellationToken);
        descriptor.Scopes.UnionWith(scopes);
        consent.ModifiedOn = now;
        await authorizationManager.PopulateAsync(consent, descriptor, cancellationToken);
        await authorizationManager.UpdateAsync(consent, cancellationToken);

        return consent;
    }

    /// <summary>
    /// The authorization one code or one developer token rests on, with the tokens issued from it. OpenIddict would create
    /// one itself, without the portal the model requires. It is not a consent: no later authorization request is answered
    /// by it, and a code or refresh token used again revokes this authorization's tokens alone.
    /// </summary>
    public async Task<OAuthAuthorization> CreateAdHocAuthorizationAsync(SignatureCaller caller, OAuthApplication application, ImmutableArray<string> scopes, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        now = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);

        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = await applicationManager.GetIdAsync(application, cancellationToken),
            Subject = caller.UserId.ToString(),
            Type = AuthorizationTypes.AdHoc,
            Status = Statuses.Valid,
            CreationDate = now
        };
        descriptor.Scopes.UnionWith(scopes);

        var authorization = new OAuthAuthorization { TenantId = caller.TenantId, ModifiedOn = now };
        await authorizationManager.PopulateAsync(authorization, descriptor, cancellationToken);
        await authorizationManager.CreateAsync(authorization, cancellationToken);

        return authorization;
    }

    /// <summary>The principal OpenIddict turns into a code: the user, their portal, the client and the authorization the code rests on.</summary>
    public ClaimsPrincipal CreatePrincipal(SignatureCaller caller, string clientId, ImmutableArray<string> scopes, OAuthAuthorization authorization, bool renewable = true)
    {
        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Claims.Subject, Claims.Role);

        identity.SetClaim(Claims.Subject, caller.UserId.ToString());
        identity.SetClaim(AuthorizeFlow.TenantClaim, caller.TenantId);
        identity.SetClaim(AuthorizeFlow.ClientClaim, clientId);
        identity.SetClaim(AuthorizeFlow.RegionClaim, settings.Region);
        identity.SetClaim(AuthorizeFlow.PortalClaim, caller.TenantUrl);

        // OpenIddict returns a refresh token only for offline_access; every code exchange returns one here.
        identity.SetScopes(renewable ? scopes.Add(Scopes.OfflineAccess) : scopes);
        identity.SetResources(caller.TenantUrl);
        identity.SetAuthorizationId(authorization.Id);
        identity.SetDestinations(claim => claim.Type == AuthorizeFlow.PortalClaim ? [] : [Destinations.AccessToken]);

        return new ClaimsPrincipal(identity);
    }

    /// <summary>Keeps a request that waits for the caller's consent; the value of the <c>client_state</c> cookie names it.</summary>
    public Task<string> SaveRequestAsync(HttpRequest request, SignatureCaller caller, CancellationToken cancellationToken)
    {
        return consentState.SaveAsync(new ConsentRequest(request.QueryString.Value, caller.UserId, caller.TenantId, DateTime.UtcNow), cancellationToken);
    }
}
