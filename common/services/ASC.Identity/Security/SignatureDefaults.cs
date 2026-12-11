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

public static class SignatureDefaults
{
    public const string AuthenticationScheme = "Signature";

    /// <summary>The name of both the cookie and the header that carry the signature.</summary>
    public const string Name = "x-signature";

    public const string UserIdClaim = "user_id";
    public const string UserNameClaim = "user_name";
    public const string UserEmailClaim = "user_email";
    public const string TenantIdClaim = "tenant_id";
    public const string TenantUrlClaim = "tenant_url";
    public const string IsAdminClaim = "is_admin";
    public const string IsGuestClaim = "is_guest";
    public const string IsPublicClaim = "is_public";

    public const string AdminRole = "admin";
    public const string UserRole = "user";
    public const string GuestRole = "guest";

    public static string RoleName(SignatureRole role)
    {
        return role switch
        {
            SignatureRole.Admin => AdminRole,
            SignatureRole.User => UserRole,
            _ => GuestRole
        };
    }
}

/// <summary>
/// Requires a valid signature whose role is one of the roles given; any role when none is given.
/// Roles and the scheme are set on the attribute itself because a named policy would be read by the host's
/// policy provider as a list of API scopes. The roles are always named: an attribute with a scheme alone
/// also takes the host's default policy, which asks for an API scope a signature does not carry.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class SignatureAuthorizeAttribute : AuthorizeAttribute
{
    public SignatureAuthorizeAttribute(params SignatureRole[] roles)
    {
        AuthenticationSchemes = SignatureDefaults.AuthenticationScheme;

        Roles = string.Join(',', (roles.Length > 0 ? roles : Enum.GetValues<SignatureRole>()).Select(SignatureDefaults.RoleName));
    }
}
