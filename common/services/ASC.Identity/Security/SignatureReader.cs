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

namespace ASC.Identity.Security;

/// <summary>The caller of a signature, or why the signature was refused.</summary>
public readonly record struct SignatureReadResult(SignatureCaller Caller, string Failure, Exception Exception);

/// <summary>
/// Validates the JWT the portal API issues for the identity service (<c>generateJwtToken</c>: HS256 on the
/// machine key) and reads the caller from it.
/// </summary>
public sealed class SignatureReader(MachinePseudoKeys machinePseudoKeys)
{
    /// <summary>The allowance for clock difference between the portal API and this node.</summary>
    internal static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);

    private static readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    // Issuer and audience are the portal address, which is not known before the signature is read.
    private readonly TokenValidationParameters _parameters = new()
    {
        IssuerSigningKey = new SymmetricSecurityKey(machinePseudoKeys.GetMachineConstant(256)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        RequireSignedTokens = true,
        ValidateIssuerSigningKey = true,
        ValidateIssuer = false,
        ValidateAudience = false,
        RequireExpirationTime = true,
        ValidateLifetime = true,
        ClockSkew = ClockSkew
    };

    public async Task<SignatureReadResult> ReadAsync(string token)
    {
        var result = await _handler.ValidateTokenAsync(token, _parameters);
        if (!result.IsValid)
        {
            return new SignatureReadResult(null, "the signature is not a valid token", result.Exception);
        }

        var claims = result.Claims;

        if (!Guid.TryParse(Text(claims, SignatureDefaults.UserIdClaim), out var userId) || userId == Guid.Empty)
        {
            return Refused(SignatureDefaults.UserIdClaim);
        }

        var userName = Text(claims, SignatureDefaults.UserNameClaim);
        if (string.IsNullOrWhiteSpace(userName))
        {
            return Refused(SignatureDefaults.UserNameClaim);
        }

        var userEmail = Text(claims, SignatureDefaults.UserEmailClaim);
        if (string.IsNullOrWhiteSpace(userEmail))
        {
            return Refused(SignatureDefaults.UserEmailClaim);
        }

        if (!int.TryParse(Text(claims, SignatureDefaults.TenantIdClaim), NumberStyles.None, CultureInfo.InvariantCulture, out var tenantId) || tenantId < 1)
        {
            return Refused(SignatureDefaults.TenantIdClaim);
        }

        var tenantUrl = Text(claims, SignatureDefaults.TenantUrlClaim);
        if (string.IsNullOrWhiteSpace(tenantUrl))
        {
            return Refused(SignatureDefaults.TenantUrlClaim);
        }

        var role = Role(
            Flag(claims, SignatureDefaults.IsAdminClaim),
            Flag(claims, SignatureDefaults.IsGuestClaim),
            Flag(claims, SignatureDefaults.IsPublicClaim));

        return new SignatureReadResult(new SignatureCaller(userId, userName, userEmail, tenantId, tenantUrl, role), null, null);
    }

    /// <summary>
    /// <paramref name="isPublic"/> is the portal's developer tools setting: while it is false, a member who is
    /// neither an administrator nor a guest is treated as a guest.
    /// </summary>
    internal static SignatureRole Role(bool isAdmin, bool isGuest, bool isPublic)
    {
        if (isAdmin)
        {
            return SignatureRole.Admin;
        }

        return !isGuest && isPublic ? SignatureRole.User : SignatureRole.Guest;
    }

    private static SignatureReadResult Refused(string claim)
    {
        return new SignatureReadResult(null, $"the signature has no valid {claim}", null);
    }

    private static string Text(IDictionary<string, object> claims, string name)
    {
        return claims.TryGetValue(name, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
    }

    // The portal API writes the flags as the strings "true" and "false"; a missing or unreadable flag is false.
    private static bool Flag(IDictionary<string, object> claims, string name)
    {
        return bool.TryParse(Text(claims, name), out var value) && value;
    }
}
