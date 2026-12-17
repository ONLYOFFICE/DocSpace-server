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
/// socket as well when it decides by the portal, the user or the attributes of the action; what the runner cannot show a
/// filter is listed there. A backend client, which belongs to no portal, does not pass them.
/// The endpoint is left out of the default authentication of the pipeline (<see cref="SelfAuthenticatedEndpoint"/>): only
/// the request that opens a session is authenticated, here, not every poll of it.
/// The check is made when the socket opens. A socket of an OAuth token closes when the token ends; a token revoked
/// before that keeps its socket until then.
/// A caller who does not authenticate opens the transport but is answered CONNECT_ERROR on the Socket.IO CONNECT, as the
/// Node service answered it, and socket.io-client does not connect again by itself. A caller who could not be checked (the
/// database or the identity service is down) is answered 503, which the client retries.
/// </summary>
public class SocketHandshakeAuthenticator(
    ISocketCallerSource callers,
    GlobalFilterRunner globalFilters,
    SocketHandshakeThrottle throttle,
    ILogger<SocketHandshakeAuthenticator> logger)
{
    private const string LegacyAuthCookie = "authorization";

    // The handshake as the filters see an action. auth.js asked /people/@self about a signed-in user, which answers on an
    // unpaid portal and during its maintenance, and /files/share/{key} about a visitor of a shared link, which does not.
    public static readonly ControllerActionDescriptor UserAction = CreateAction(new AllowNotPaymentAttribute(), new AllowPortalMaintenanceAttribute());
    public static readonly ControllerActionDescriptor VisitorAction = CreateAction();

    private static readonly HandshakeDecision _refused = new(true, null);

    public async ValueTask<HandshakeDecision> AuthorizeAsync(HttpContext context)
    {
        string token = context.Request.Headers.Authorization;
        var legacyCookie = context.Request.Cookies[LegacyAuthCookie];
        var cookie = string.IsNullOrEmpty(legacyCookie) ? context.Request.Cookies[callers.AuthCookieName] : legacyCookie;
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
                if (callers.IsBackend(token))
                {
                    return new HandshakeDecision(true, SystemSocketUser.Instance);
                }

                oauthToken = SocketHandshakeRules.GetBearerToken(token);

                if (!new JwtSecurityTokenHandler().CanReadToken(oauthToken))
                {
                    logger.DebugSocketTokenRefused();
                    return _refused;
                }
            }

            if (!callers.HasPortal)
            {
                logger.DebugSocketTenantNotFound();
                return _refused;
            }

            if (oauthToken is not null)
            {
                if (await callers.SignInByTokenAsync(context, oauthToken) is not { } endsAt)
                {
                    logger.DebugSocketTokenRefused();
                    return _refused;
                }

                return await PassesFiltersAsync(context, UserAction)
                    ? new HandshakeDecision(true, await callers.GetSignedInUserAsync(share) with { FilesOnly = true }, endsAt)
                    : _refused;
            }

            if (!string.IsNullOrEmpty(cookie))
            {
                // The legacy cookie wins over the portal's own one, as auth.js read it first: a request that has it is
                // authenticated by it alone.
                if (!await callers.SignInByCookieAsync(cookie))
                {
                    logger.DebugSocketCookieRefused();
                    return _refused;
                }

                return await PassesFiltersAsync(context, UserAction)
                    ? new HandshakeDecision(true, await callers.GetSignedInUserAsync(share))
                    : _refused;
            }

            if (!await PassesFiltersAsync(context, VisitorAction))
            {
                return _refused;
            }

            var visitor = await callers.GetVisitorAsync(share);

            // The check starts an anonymous session for a visitor who has none. The page's own call starts the one the
            // browser keeps; a second cookie from here would replace it, and the Node service never passed it on.
            context.Response.Headers.Remove(HeaderNames.SetCookie);

            return new HandshakeDecision(true, visitor);
        }
        catch (Exception e)
        {
            if (throttle.Failures.ShouldLog())
            {
                logger.WarningSocketAuthenticationFailed(e);
            }
            return new HandshakeDecision(false, null, Unavailable: true);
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
}

/// <summary>
/// The limit of the warnings about handshakes that could not be checked. A dependency that stays down fails every
/// reconnecting client of every portal: one warning a minute for the process.
/// </summary>
public sealed class SocketHandshakeThrottle
{
    public WarningThrottle Failures { get; } = new();
}
