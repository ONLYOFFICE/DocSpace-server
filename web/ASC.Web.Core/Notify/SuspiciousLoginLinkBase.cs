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

namespace ASC.Web.Studio.Core.Notify;

/// <summary>
/// Decides whether the address of a sign-in request may carry the links of the letter that warns about that sign-in.
/// The address comes from the request the letter is about, so whoever signed in chose it.
/// </summary>
public static class SuspiciousLoginLinkBase
{
    private const string LocalHost = "localhost";

    /// <summary>
    /// True when <paramref name="baseUri"/> is an address of the portal itself: its host is the host of the portal's
    /// own domain or of its mapped domain. A portal that keeps no address of its own (a single portal on
    /// "localhost" with no mapped domain) has nothing to hold the request to, and the address of the request is the
    /// only one it knows, so it is taken. Anything else, an unreadable address and one that is neither http nor https
    /// included, is refused, and the links are built from the stored domain. The host alone is compared: a portal
    /// stores neither a scheme nor a port, so those two stay the request's.
    /// </summary>
    /// <param name="baseUri">Scheme, host and port of the sign-in request.</param>
    /// <param name="portalDomain">The portal's own domain, without the mapped one, as Tenant.GetTenantDomain gives it.</param>
    /// <param name="mappedDomain">The portal's mapped domain, with or without a scheme, or nothing.</param>
    public static bool IsPortalAddress(string baseUri, string portalDomain, string mappedDomain)
    {
        if (string.IsNullOrEmpty(baseUri) || !Uri.TryCreate(baseUri, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var portalHost = HostOf(portalDomain);
        var mappedHost = HostOf(mappedDomain);

        if (mappedHost == null && (portalHost == null || string.Equals(portalHost, LocalHost, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return string.Equals(uri.Host, portalHost, StringComparison.OrdinalIgnoreCase)
               || string.Equals(uri.Host, mappedHost, StringComparison.OrdinalIgnoreCase);
    }

    private static string HostOf(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return null;
        }

        var address = domain.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal) ? domain : Uri.UriSchemeHttp + Uri.SchemeDelimiter + domain;

        return Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : null;
    }
}
