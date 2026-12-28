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

namespace ASC.Core.Tenants;

/// <summary>
/// The addresses a portal without a domain of its own was opened by, as the browser of its owner named them. Such a
/// portal (a self-hosted installation reached by an IP address or by a name that is not stored with the portal) has
/// nothing else to tell its own address from a Host header that whoever sends a request chooses.
/// </summary>
public class TenantPortalAddressSettings : ISettings<TenantPortalAddressSettings>
{
    /// <summary>Scheme, host and port of each address, in lower case, the one the owner used last at the end.</summary>
    public List<string> Addresses { get; set; } = [];

    public DateTime LastModified { get; set; }

    public static Guid ID => new("{6B3F0A52-9D0E-4C0B-8C5A-2B1B7E0C4D19}");

    public TenantPortalAddressSettings GetDefault()
    {
        return new TenantPortalAddressSettings();
    }
}

/// <summary>
/// The known addresses of one portal, as a request carries them from the middleware that read them to the code that
/// builds links. They count only for the portal they were read for.
/// </summary>
public sealed record KnownPortalAddresses(int TenantId, IReadOnlyList<string> Addresses);

/// <summary>
/// Decides which address the absolute links of a portal are built from. The request names an address (its Host, the
/// forwarded host), and whoever sends the request
/// chooses it, so it is used only when it is an address the portal keeps: its domain, its mapped domain or, for a
/// portal without a domain, an address its owner opened it by. Another request gets links to the kept address, when
/// the portal keeps one.
/// </summary>
public static class PortalLinkAddress
{
    /// <summary>How many addresses of the owner a portal without a domain keeps; the one used longest ago is dropped.</summary>
    public const int MaxKnownAddresses = 5;

    /// <summary>The HttpContext item, a <see cref="KnownPortalAddresses"/>, of a portal that has no domain.</summary>
    public const string KnownAddressesItem = "PortalKnownAddresses";

    /// <summary>The HttpContext item, a Uri, of a callback of the editing service that passed its checks.</summary>
    public const string CallbackOriginItem = "PortalCallbackOrigin";

    private const string LocalHost = "localhost";

    /// <summary>
    /// Whether the portal keeps a host of its own: a mapped domain, or a domain other than <c>localhost</c>.
    /// </summary>
    public static bool HasOwnHost(string portalDomain, string mappedDomain)
    {
        return GetHost(mappedDomain) != null || IsDomain(portalDomain);
    }

    /// <summary>
    /// Scheme, host and port for the portal's links.
    /// </summary>
    /// <param name="request">The address the request came by.</param>
    /// <param name="origin">The address a callback of the editing service names, once the callback passed its checks (<see cref="CallbackOrigin"/>), or null. It comes before the address of the request and only chooses among the addresses the portal keeps.</param>
    /// <param name="portalDomain">The portal's domain without the mapped one, as Tenant.GetTenantDomain gives it.</param>
    /// <param name="aliasDomain">The portal's alias under the base domain portals are found by, or null.</param>
    /// <param name="mappedDomain">The portal's mapped domain, with or without a scheme, or null.</param>
    /// <param name="knownAddresses">The addresses of the owner, for a portal without a host of its own.</param>
    /// <param name="configuredAddress">The address the installation is configured with (<see cref="ConfiguredAddress"/>), or null. For a portal without a host of its own it is the address while the portal keeps none, and a kept address next to the owner's: a request or a callback that names its host gets it.</param>
    public static Uri Choose(Uri request, Uri origin, string portalDomain, string aliasDomain, string mappedDomain, IReadOnlyList<string> knownAddresses, Uri configuredAddress = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var mappedHost = GetHost(mappedDomain);
        var hasDomain = IsDomain(portalDomain);

        if (mappedHost != null || hasDomain)
        {
            // the address a signed callback names comes first: the callback itself comes by an internal address
            foreach (var candidate in new[] { origin, request })
            {
                if (candidate != null &&
                    (IsHost(candidate, mappedHost) || hasDomain && (IsHost(candidate, portalDomain) || IsHost(candidate, aliasDomain))))
                {
                    return Authority(candidate);
                }
            }

            if (mappedHost != null)
            {
                var mapped = mappedDomain.Trim().ToLowerInvariant();

                return Authority(new Uri(mapped.Contains(Uri.SchemeDelimiter) ? mapped : request.Scheme + Uri.SchemeDelimiter + mapped));
            }

            return new UriBuilder(request.Scheme, portalDomain, request.Port).Uri;
        }

        var known = new List<Uri>();
        foreach (var address in knownAddresses ?? [])
        {
            if (Uri.TryCreate(address, UriKind.Absolute, out var uri))
            {
                known.Add(uri);
            }
        }

        if (known.Count > 0)
        {
            foreach (var candidate in new[] { origin, request })
            {
                if (candidate == null)
                {
                    continue;
                }

                var entry = known.LastOrDefault(x => IsHost(x, candidate.Host) && x.Scheme == candidate.Scheme && x.Port == candidate.Port)
                            ?? known.LastOrDefault(x => IsHost(x, candidate.Host));

                if (entry != null)
                {
                    return Authority(entry);
                }

                // the address the installation is configured with is kept too
                if (configuredAddress != null && IsHost(candidate, configuredAddress.Host))
                {
                    return Authority(configuredAddress);
                }
            }

            return Authority(known[^1]);
        }

        // Nothing to compare with: a portal without a domain whose owner has not opened it yet. The address the
        // installation is configured with is taken, and without one the address the request came by. The address
        // a callback names is not: it only chooses among kept addresses.
        if (configuredAddress != null)
        {
            return Authority(configuredAddress);
        }

        return request.IsLoopback ? new UriBuilder(request.Scheme, LocalHost, request.Port).Uri : Authority(request);
    }

    /// <summary>
    /// The public address an installation is configured with (<c>core:server-root</c>), or null when the value is
    /// empty, is not an http address, names any host (<c>*</c>, <c>+</c>) or a loopback one.
    /// </summary>
    public static Uri ConfiguredAddress(string serverRoot)
    {
        return !string.IsNullOrEmpty(serverRoot) &&
               !serverRoot.Contains('*') && !serverRoot.Contains('+') &&
               Uri.TryCreate(serverRoot, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
               !uri.IsLoopback
            ? Authority(uri)
            : null;
    }

    /// <summary>The addresses of <paramref name="known"/> when they were read for the portal <paramref name="tenantId"/>.</summary>
    public static IReadOnlyList<string> KnownFor(KnownPortalAddresses known, int tenantId)
    {
        return known?.TenantId == tenantId ? known.Addresses : null;
    }

    /// <summary>
    /// The known addresses with the address of an owner's request put last, or null when it is last already or is
    /// not taken. The address is the one the browser names in the Origin header, taken only when the request came by
    /// the same host and port: a call from another site, from a page on another port of the host and a call a
    /// service makes by an internal address name two different addresses. One difference is taken: an https
    /// Origin with an http request, on the same port or each on the default port of its scheme, since a proxy that
    /// ends TLS and does not pass the scheme on leaves the request as http. The last address is the one a request by an unknown host gets, so the address the owner
    /// uses now moves there.
    /// </summary>
    public static List<string> Remember(IReadOnlyList<string> knownAddresses, string originHeader, Uri request)
    {
        if (request == null ||
            !Uri.TryCreate(originHeader, UriKind.Absolute, out var origin) ||
            origin.Scheme != Uri.UriSchemeHttp && origin.Scheme != Uri.UriSchemeHttps ||
            origin.IsLoopback ||
            !IsHost(request, origin.Host) ||
            !(origin.Scheme == request.Scheme && origin.Port == request.Port || origin.Scheme == Uri.UriSchemeHttps && request.Scheme == Uri.UriSchemeHttp &&
              (origin.Port == request.Port || origin.IsDefaultPort && request.IsDefaultPort)))
        {
            return null;
        }

        var address = origin.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
        var known = knownAddresses ?? [];

        if (known.Count > 0 && known[^1].Equals(address, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return known.Where(x => !x.Equals(address, StringComparison.OrdinalIgnoreCase)).Append(address).TakeLast(MaxKnownAddresses).ToList();
    }

    /// <summary>
    /// Whether the request is signed by the session of a browser and not by a key or a token: a client that sends
    /// an Authorization header names the Host and the Origin of its request itself, whatever it is allowed to do,
    /// so no address is kept from it.
    /// </summary>
    public static bool IsSessionRequest(HttpRequest request)
    {
        return request != null && string.IsNullOrEmpty(request.Headers.Authorization);
    }

    /// <summary>
    /// The address a callback of the editing service names in its origin parameter, once the callback passed its
    /// checks (<see cref="TrustCallbackOrigin"/>), or null. The portal wrote the parameter into the callback's URL
    /// itself. The checks do not prove that the editing service sent the request: whoever may open the file in the
    /// editor holds the callback's URL and a token signed with the same secret. So the address only chooses among
    /// the addresses the portal keeps (<see cref="Choose"/>), and the parameter of any other request names nothing
    /// for the links.
    /// </summary>
    public static Uri CallbackOrigin(HttpContext context)
    {
        return context?.Items[CallbackOriginItem] as Uri;
    }

    /// <summary>
    /// Takes the origin parameter of the request as the address its links may be built from. To be called only
    /// after the checks of a callback of the editing service (the key of the file, and the signature when a secret
    /// is set).
    /// </summary>
    public static void TrustCallbackOrigin(HttpContext context)
    {
        var origin = context?.Request.OriginQuery();

        if (origin != null && !origin.IsLoopback)
        {
            context.Items[CallbackOriginItem] = Authority(origin);
        }
    }

    private static bool IsDomain(string portalDomain)
    {
        return !string.IsNullOrEmpty(portalDomain) && !portalDomain.Equals(LocalHost, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHost(Uri address, string host)
    {
        return !string.IsNullOrEmpty(host) && address.Host.Equals(host, StringComparison.OrdinalIgnoreCase);
    }

    private static Uri Authority(Uri address)
    {
        return new UriBuilder(address.Scheme, address.Host, address.Port).Uri;
    }

    private static string GetHost(string mappedDomain)
    {
        if (string.IsNullOrWhiteSpace(mappedDomain))
        {
            return null;
        }

        var mapped = mappedDomain.Trim();

        return Uri.TryCreate(mapped.Contains(Uri.SchemeDelimiter) ? mapped : Uri.UriSchemeHttp + Uri.SchemeDelimiter + mapped, UriKind.Absolute, out var uri)
            ? uri.Host
            : null;
    }
}
