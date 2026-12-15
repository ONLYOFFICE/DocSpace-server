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

namespace ASC.Web.Studio.Socket;

/// <summary>
/// Decides who opens a socket, on the request that opens it - what app/middleware/auth.js of common/ASC.Socket.IO did
/// with calls to the API, here with the request's own tenant and authentication:
/// <list type="bullet">
/// <item>no Authorization header, no auth cookie and no <c>share</c> key: the handshake is refused (403), as
/// <c>allowRequest</c> refused it;</item>
/// <item>an Authorization header, which wins over the cookies: the machine-key token makes a backend client
/// (<see cref="SystemSocketUser"/>); a bearer OAuth token that the API accepts and that holds a files scope makes its
/// user, limited to the rooms of files and folders (<see cref="SocketUser.FilesOnly"/>). The Node service refused that
/// token. Any other value, an API key included, is refused, as auth.js refused it;</item>
/// <item>an auth cookie: the legacy <c>authorization</c> cookie when the request has one, as auth.js read it first,
/// otherwise the portal's auth cookie; the signed-in user of the current portal, plus the link id of a valid
/// <c>share</c> key;</item>
/// <item>a <c>share</c> key alone: an anonymous visitor of the shared link, in the link's portal.</item>
/// </list>
/// The caller, once known, passes the global filters of the API (<see cref="GlobalFilterRunner"/>), as the calls auth.js
/// made to the API did: a removed, suspended or blocked portal opens no socket, an unpaid one none to a visitor of a
/// shared link, and a user outside the portal's allowed IP ranges opens none. A filter added to the API guards the
/// socket as well. A backend client, which belongs to no portal, does not pass them.
/// The endpoint is left out of the default authentication of the pipeline (<see cref="SelfAuthenticatedEndpoint"/>): only
/// the request that opens a session is authenticated, here, not every poll of it.
/// The check is made when the socket opens: an OAuth token that expires or is revoked later does not close it.
/// Anything that does not authenticate opens the transport but is answered CONNECT_ERROR on the Socket.IO CONNECT,
/// as the Node service answered it.
/// </summary>
public class SocketHandshakeAuthenticator(
    SecurityContext securityContext,
    TenantManager tenantManager,
    UserManager userManager,
    CookiesManager cookiesManager,
    ExternalLinkHelper externalLinkHelper,
    MachinePseudoKeys machinePseudoKeys,
    GlobalFilterRunner globalFilters,
    ILogger<SocketHandshakeAuthenticator> logger)
{
    private const string LegacyAuthCookie = "authorization";

    // The handshake as the filters see an action. auth.js asked /people/@self about a signed-in user, which answers on an
    // unpaid portal and during its maintenance, and /files/share/{key} about a visitor of a shared link, which does not.
    public static readonly ControllerActionDescriptor UserAction = CreateAction(new AllowNotPaymentAttribute(), new AllowPortalMaintenanceAttribute());
    public static readonly ControllerActionDescriptor VisitorAction = CreateAction();

    // A database or another dependency that stays down fails every reconnecting client: one warning a minute per
    // process, not one per handshake.
    private static readonly WarningThrottle _failureThrottle = new(TimeSpan.FromMinutes(1));

    public async ValueTask<HandshakeDecision> AuthorizeAsync(HttpContext context)
    {
        string token = context.Request.Headers.Authorization;
        var legacyCookie = context.Request.Cookies[LegacyAuthCookie];
        var cookie = string.IsNullOrEmpty(legacyCookie) ? context.Request.Cookies[cookiesManager.GetAscCookiesName()] : legacyCookie;
        string share = context.Request.Query["share"];

        if (string.IsNullOrEmpty(token) && string.IsNullOrEmpty(cookie) && string.IsNullOrEmpty(share))
        {
            return new HandshakeDecision(false, null);
        }

        try
        {
            string oauthToken = null;

            if (!string.IsNullOrEmpty(token))
            {
                if (SocketAuthToken.Validate(token, machinePseudoKeys.GetMachineConstant(), DateTime.UtcNow))
                {
                    return new HandshakeDecision(true, SystemSocketUser.Instance);
                }

                oauthToken = SocketHandshakeRules.GetBearerToken(token);

                if (!new JwtSecurityTokenHandler().CanReadToken(oauthToken))
                {
                    logger.DebugSocketTokenRefused();
                    return new HandshakeDecision(true, null);
                }
            }

            var tenant = tenantManager.GetCurrentTenant(false);
            if (tenant is null)
            {
                logger.DebugSocketTenantNotFound();
                return new HandshakeDecision(true, null);
            }

            if (oauthToken is not null)
            {
                if (!await AuthenticateOAuthAsync(context, oauthToken))
                {
                    logger.DebugSocketTokenRefused();
                    return new HandshakeDecision(true, null);
                }

                if (!await PassesFiltersAsync(context, UserAction))
                {
                    return new HandshakeDecision(true, null);
                }

                return new HandshakeDecision(true, await GetUserAsync(tenant, share) with { FilesOnly = true });
            }

            if (!string.IsNullOrEmpty(cookie))
            {
                // The legacy cookie wins over the portal's own one, as auth.js read it first: a request that has it is
                // authenticated by it alone.
                if (!await securityContext.AuthenticateMeAsync(cookie))
                {
                    logger.DebugSocketCookieRefused();
                    return new HandshakeDecision(true, null);
                }

                if (!await PassesFiltersAsync(context, UserAction))
                {
                    return new HandshakeDecision(true, null);
                }

                return new HandshakeDecision(true, await GetUserAsync(tenant, share));
            }

            if (!await PassesFiltersAsync(context, VisitorAction))
            {
                return new HandshakeDecision(true, null);
            }

            var link = await externalLinkHelper.ValidateAsync(share);

            // The check starts an anonymous session for a visitor who has none. The page's own call starts the one the
            // browser keeps; a second cookie from here would replace it, and the Node service never passed it on.
            context.Response.Headers.Remove(HeaderNames.SetCookie);

            if (link.Status != Status.Ok)
            {
                logger.DebugSocketShareRefused(link.Status);
                return new HandshakeDecision(true, null);
            }

            return new HandshakeDecision(true, new SocketUser(link.LinkId.ToString(), link.TenantId, Anonymous: true));
        }
        catch (Exception e)
        {
            // auth.js answered a failed API call with a connect error, not with a failed handshake.
            if (_failureThrottle.ShouldLog())
            {
                logger.WarningSocketAuthenticationFailed(e);
            }
            return new HandshakeDecision(true, null);
        }
    }

    private async Task<bool> PassesFiltersAsync(HttpContext context, ControllerActionDescriptor action)
    {
        var refusal = await globalFilters.RunAsync(context, action);
        if (refusal is null)
        {
            return true;
        }

        logger.DebugSocketFilterRefused((refusal as IStatusCodeActionResult)?.StatusCode);
        return false;
    }

    private static ControllerActionDescriptor CreateAction(params object[] attributes) => new()
    {
        ControllerName = "Socket",
        ActionName = "Handshake",
        DisplayName = "Socket handshake",
        EndpointMetadata = attributes
    };

    /// <summary>
    /// Signs the token's user in through the scheme the API authenticates OAuth tokens with, and checks the scopes.
    /// </summary>
    private static async Task<bool> AuthenticateOAuthAsync(HttpContext context, string token)
    {
        // The scheme reads the header itself and takes only "Bearer"; the client sends "bearer".
        context.Request.Headers.Authorization = $"{JwtBearerDefaults.AuthenticationScheme} {token}";

        var result = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);

        return result.Succeeded && SocketHandshakeRules.ScopesAllow(result.Principal.FindAll("scope").Select(claim => claim.Value));
    }

    private async Task<SocketUser> GetUserAsync(Tenant tenant, string share)
    {
        var userId = securityContext.CurrentAccount.ID;
        var user = await userManager.GetUsersAsync(userId);
        var isOwner = user.IsOwner(tenant);

        // EmployeeFullDto, which /people/@self answered auth.js with: an owner is not counted as an admin.
        var isAdmin = !isOwner && await userManager.GetUserTypeAsync(userId) is EmployeeType.DocSpaceAdmin;

        string linkId = null;
        if (!string.IsNullOrEmpty(share))
        {
            var link = await externalLinkHelper.ValidateAsync(share);
            if (link.Status == Status.Ok)
            {
                linkId = link.LinkId.ToString();
            }
        }

        return new SocketUser(userId.ToString(), tenant.Id, isAdmin, isOwner, linkId);
    }
}
