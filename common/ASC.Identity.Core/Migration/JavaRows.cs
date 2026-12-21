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

namespace ASC.Identity.Core.Migration;

/// <summary>A row of the Java service's <c>identity_clients</c>, not deleted.</summary>
public sealed class JavaClientRow
{
    public string ClientId { get; set; }
    public long TenantId { get; set; }
    public string ClientSecret { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string Logo { get; set; }
    public string WebsiteUrl { get; set; }
    public string TermsUrl { get; set; }
    public string PolicyUrl { get; set; }
    public string LogoutRedirectUri { get; set; }
    public bool? IsPublic { get; set; }
    public bool? IsEnabled { get; set; }
    public DateTime? CreatedOn { get; set; }
    public string CreatedBy { get; set; }
    public DateTime? ModifiedOn { get; set; }
    public string ModifiedBy { get; set; }
}

/// <summary>A value of one of the child tables of a Java client: a redirect URI, an origin, a scope, an authentication method.</summary>
public sealed class JavaClientValueRow
{
    public string ClientId { get; set; }
    public string Value { get; set; }
}

/// <summary>A row of the Java service's <c>identity_consents</c>, not invalidated.</summary>
public sealed class JavaConsentRow
{
    public string ClientId { get; set; }
    public string PrincipalId { get; set; }
    public DateTime? ModifiedAt { get; set; }
}

/// <summary>The start of a portal's migration: the principal of its row (<see cref="OAuthJavaMove.PortalStart"/>) and when it began.</summary>
public sealed class JavaPortalStartRow
{
    public string PrincipalId { get; set; }
    public DateTime MovedOn { get; set; }
}

/// <summary>A row of the Java service's <c>identity_consent_scopes</c>.</summary>
public sealed class JavaConsentScopeRow
{
    public string ClientId { get; set; }
    public string PrincipalId { get; set; }
    public string Scope { get; set; }
}
