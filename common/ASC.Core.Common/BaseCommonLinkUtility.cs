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

namespace ASC.Core.Common;

[Scope]
public class BaseCommonLinkUtility
{
    private const string LocalHost = "localhost";

    // The address chosen for the request. Links of one request are built from several threads at once (a folder's
    // entries), so it is a field replaced as a whole and not an item of the HttpContext.
    private volatile ChosenAddress _chosenAddress;

    private sealed record ChosenAddress(HttpContext Context, int TenantId, string Alias, string MappedDomain, KnownPortalAddresses Known, Uri Origin, Uri Address);

    private UriBuilder _serverRoot;
    private string _vpath;

    protected readonly IHttpContextAccessor _httpContextAccessor;
    private bool _serverUriForce;
    public string ServerUri
    {
        set
        {
            var uri = new Uri(value.Replace('*', 'x').Replace('+', 'x'));
            _serverRoot = new UriBuilder(uri.Scheme, uri.Host != "x" ? uri.Host : LocalHost, uri.Port);
            _vpath = "/" + uri.AbsolutePath.Trim('/');
            _serverUriForce = true;
        }
    }

    public BaseCommonLinkUtility(
        IHttpContextAccessor httpContextAccessor,
        CoreBaseSettings coreBaseSettings,
        CoreSettings coreSettings,
        TenantManager tenantManager,
        ILoggerFactory loggerFactory)
    {

        try
        {
            _httpContextAccessor = httpContextAccessor;

            if (_httpContextAccessor?.HttpContext?.Request != null)
            {
                var u = _httpContextAccessor?.HttpContext.Request.Url();

                ArgumentNullException.ThrowIfNull(u);

                _serverRoot = new UriBuilder(u.Scheme, LocalHost, u.Port);
            }
            else
            {
                var serverRoot = coreBaseSettings.ServerRoot;

                if (string.IsNullOrEmpty(serverRoot))
                {
                    _serverRoot = new UriBuilder(Uri.UriSchemeHttp, LocalHost);
                }
                else
                {
                    ServerUri = serverRoot;
                }
            }
        }
        catch (Exception error)
        {
            loggerFactory.CreateLogger("ASC.Web").ErrorWithException(error);
        }

        _coreBaseSettings = coreBaseSettings;
        _coreSettings = coreSettings;
        _tenantManager = tenantManager;
    }

    public string VirtualRoot => ToAbsolute("~");

    protected readonly CoreBaseSettings _coreBaseSettings;
    private readonly CoreSettings _coreSettings;
    protected readonly TenantManager _tenantManager;

    public string ServerRootPath
    {
        get
        {
            UriBuilder result;
            // first, take from current request
            if (_httpContextAccessor?.HttpContext?.Request != null && !_serverUriForce)
            {
                var context = _httpContextAccessor.HttpContext;
                var u = context.Request.Url();

                ArgumentNullException.ThrowIfNull(u);

                var portal = _tenantManager.GetCurrentTenant(false);
                if (portal != null)
                {
                    // Whoever sends the request chooses the address it names, so the links follow it only when it is
                    // an address the portal keeps; otherwise they lead to the kept one.
                    var known = context.Items[PortalLinkAddress.KnownAddressesItem] as KnownPortalAddresses;

                    // the address is the same for every link of a request while the portal and its list are the same
                    var origin = PortalLinkAddress.CallbackOrigin(context);
                    var cached = _chosenAddress;
                    if (cached == null || !ReferenceEquals(cached.Context, context) ||
                        cached.TenantId != portal.Id || cached.Alias != portal.Alias || cached.MappedDomain != portal.MappedDomain ||
                        !ReferenceEquals(cached.Known, known) || !ReferenceEquals(cached.Origin, origin))
                    {
                        var baseDomain = _coreSettings.BaseDomain;
                        cached = new ChosenAddress(context, portal.Id, portal.Alias, portal.MappedDomain, known, origin, PortalLinkAddress.Choose(
                            u,
                            origin,
                            portal.GetTenantDomain(_coreSettings, false),
                            string.IsNullOrEmpty(baseDomain) ? null : $"{portal.Alias}.{baseDomain}",
                            portal.MappedDomain,
                            PortalLinkAddress.KnownFor(known, portal.Id),
                            PortalLinkAddress.ConfiguredAddress(_coreBaseSettings.ServerRoot)));
                        _chosenAddress = cached;
                    }

                    var chosen = cached.Address;

                    if (_coreBaseSettings.Standalone && !chosen.IsLoopback)
                    {
                        // save for stanalone
                        _serverRoot.Host = chosen.Host;
                    }

                    return chosen.ToString().TrimEnd('/');
                }

                result = new UriBuilder(u.Scheme, u.Host, u.Port);

                if (_coreBaseSettings.Standalone && !result.Uri.IsLoopback)
                {
                    // save for stanalone
                    _serverRoot.Host = result.Host;
                }
            }
            else
            {
                result = new UriBuilder(_serverRoot.Uri);
            }

            if (result.Uri.IsLoopback)
            {
                // take values from db if localhost or no http context thread
                var tenant = _tenantManager.GetCurrentTenant();
                result.Host = tenant.GetTenantDomain(_coreSettings);

                if (!string.IsNullOrEmpty(tenant.MappedDomain))
                {
                    var mapped = tenant.MappedDomain.ToLowerInvariant();
                    if (!mapped.Contains(Uri.SchemeDelimiter))
                    {
                        mapped = result.Scheme + Uri.SchemeDelimiter + mapped;
                    }
                    result = new UriBuilder(mapped);
                }
            }

            return result.Uri.ToString().TrimEnd('/');
        }
    }

    public string GetFullAbsolutePath(string virtualPath)
    {
        if (string.IsNullOrEmpty(virtualPath))
        {
            return ServerRootPath;
        }

        if (virtualPath.StartsWith("http://", StringComparison.InvariantCultureIgnoreCase) ||
            virtualPath.StartsWith("mailto:", StringComparison.InvariantCultureIgnoreCase) ||
            virtualPath.StartsWith("javascript:", StringComparison.InvariantCultureIgnoreCase) ||
            virtualPath.StartsWith("https://", StringComparison.InvariantCultureIgnoreCase))
        {
            return virtualPath;
        }

        if (virtualPath.StartsWith('/'))
        {
            return ServerRootPath + virtualPath;
        }

        return ServerRootPath + VirtualRoot.TrimEnd('/') + "/" + virtualPath.TrimStart('~', '/');
    }

    public string ToAbsolute(string virtualPath)
    {
        if (_vpath == null)
        {
            return VirtualPathUtility.ToAbsolute(virtualPath);
        }

        if (string.IsNullOrEmpty(virtualPath) || virtualPath.StartsWith('/'))
        {
            return virtualPath;
        }

        return (_vpath != "/" ? _vpath : string.Empty) + "/" + virtualPath.TrimStart('~', '/');
    }

    public static string GetRegionalUrl(string url, string lang)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url;
        }

        //-replace language
        var regex = new Regex("{.*?}");
        var matches = regex.Matches(url);

        if (string.IsNullOrEmpty(lang))
        {
            url = matches.Aggregate(url, (current, match) => current.Replace(match.Value, string.Empty));
        }
        else
        {
            foreach (var match in matches.Select(r => r.Value))
            {
                var values = match.TrimStart('{').TrimEnd('}').Split('|');
                url = url.Replace(match, values.Contains(lang) ? lang : string.Empty);
            }
        }

        //remove redundant slashes
        url = Regex.Replace(url, @"(?<!:)//+", "/");

        return url.TrimEnd('/');
    }
}