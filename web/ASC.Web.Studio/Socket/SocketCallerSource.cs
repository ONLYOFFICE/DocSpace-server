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

/// <summary>Who makes a handshake, read from the portal: the I/O behind the decisions of <see cref="SocketHandshakeAuthenticator"/>.</summary>
public interface ISocketCallerSource
{
    /// <summary>The name of the portal's auth cookie.</summary>
    string AuthCookieName { get; }

    /// <summary>Whether the request belongs to a portal.</summary>
    bool HasPortal { get; }

    /// <summary>Whether the Authorization header holds the machine-key token.</summary>
    bool IsBackend(string authorization);

    /// <summary>Signs the user of an auth cookie in. False when it does not authenticate; throws when that cannot be told.</summary>
    Task<bool> SignInByCookieAsync(string cookie);

    /// <summary>
    /// Signs the user of an OAuth token in, through the scheme the API authenticates such tokens with. Returns when the
    /// token ends (UTC), null for a token that does not open a socket; throws when the identity service cannot be asked.
    /// </summary>
    Task<DateTime?> SignInByTokenAsync(HttpContext context, string token);

    /// <summary>The signed-in user, with the link of a valid <paramref name="share"/> key.</summary>
    Task<SocketUser> GetSignedInUserAsync(string share);

    /// <summary>The anonymous visitor of a shared link, null for a key that is not valid.</summary>
    Task<SocketUser> GetVisitorAsync(string share);
}

public class SocketCallerSource(
    SecurityContext securityContext,
    TenantManager tenantManager,
    UserManager userManager,
    CookiesManager cookiesManager,
    ExternalLinkHelper externalLinkHelper,
    MachinePseudoKeys machinePseudoKeys,
    ILogger<SocketHandshakeAuthenticator> logger) : ISocketCallerSource
{
    public string AuthCookieName => cookiesManager.GetAscCookiesName();

    public bool HasPortal => tenantManager.GetCurrentTenant(false) is not null;

    public bool IsBackend(string authorization) =>
        SocketAuthToken.Validate(authorization, machinePseudoKeys.GetMachineConstant(), DateTime.UtcNow);

    public Task<bool> SignInByCookieAsync(string cookie) => securityContext.AuthenticateMeOrThrowAsync(cookie);

    public async Task<DateTime?> SignInByTokenAsync(HttpContext context, string token)
    {
        // The scheme reads the header itself and takes only "Bearer"; the client sends "bearer".
        context.Request.Headers.Authorization = $"{JwtBearerDefaults.AuthenticationScheme} {token}";

        AuthenticateResult result;
        try
        {
            result = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
        }
        catch (Exception e) when (e is AuthenticationException or ArgumentException or SecurityTokenException)
        {
            // What is wrong is the token. An identity service that does not answer throws InvalidOperationException.
            logger.DebugSocketTokenInvalid(e);
            return null;
        }

        // The scheme reports every failure to sign the user of a valid token in as a failed authentication, with its cause.
        if (result.Failure?.InnerException is { } cause && !SocketHandshakeRules.IsRefusal(cause))
        {
            throw new InvalidOperationException("The user of an OAuth token could not be signed in.", cause);
        }

        if (!result.Succeeded || !SocketHandshakeRules.ScopesAllow(result.Principal.FindAll("scope").Select(claim => claim.Value)))
        {
            return null;
        }

        return SocketHandshakeRules.GetSocketEnd(new JwtSecurityToken(token).ValidTo, DateTime.UtcNow);
    }

    public async Task<SocketUser> GetSignedInUserAsync(string share)
    {
        var tenant = tenantManager.GetCurrentTenant();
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

    public async Task<SocketUser> GetVisitorAsync(string share)
    {
        var link = await externalLinkHelper.ValidateAsync(share);
        if (link.Status != Status.Ok)
        {
            logger.DebugSocketShareRefused(link.Status);
            return null;
        }

        return new SocketUser(link.LinkId.ToString(), link.TenantId, Anonymous: true);
    }
}
