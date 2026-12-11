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

/// <summary>What the application API lets the caller of a signature do.</summary>
public enum SignatureRole
{
    Guest,
    User,
    Admin
}

/// <summary>The caller a valid <c>x-signature</c> describes: the member, the portal and the role the portal API signed.</summary>
public sealed record SignatureCaller(Guid UserId, string UserName, string UserEmail, int TenantId, string TenantUrl, SignatureRole Role);

/// <summary>The identity of a request authenticated by its signature.</summary>
public sealed class SignatureIdentity : ClaimsIdentity
{
    public SignatureCaller Caller { get; }

    public SignatureIdentity(SignatureCaller caller)
        : base(SignatureDefaults.AuthenticationScheme, SignatureDefaults.UserNameClaim, ClaimTypes.Role)
    {
        Caller = caller;

        AddClaim(new Claim(SignatureDefaults.UserIdClaim, caller.UserId.ToString()));
        AddClaim(new Claim(SignatureDefaults.UserNameClaim, caller.UserName));
        AddClaim(new Claim(SignatureDefaults.TenantIdClaim, caller.TenantId.ToString(CultureInfo.InvariantCulture)));
        AddClaim(new Claim(ClaimTypes.Role, SignatureDefaults.RoleName(caller.Role)));
    }
}

public static class SignaturePrincipalExtensions
{
    /// <summary>The caller of the request's signature, or null when the request was not authenticated by one.</summary>
    public static SignatureCaller GetSignatureCaller(this ClaimsPrincipal principal)
    {
        return principal?.Identities.OfType<SignatureIdentity>().FirstOrDefault()?.Caller;
    }
}
