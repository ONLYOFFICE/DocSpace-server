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

namespace System.Web;

public static class HttpRequestExtensions
{
    public const string RequestTokenHeader = "Request-Token";
    public const string OriginQueryName = "origin";

    extension(HttpContext context)
    {
        public Uri PushRewritenUri()
        {
            return context != null ? PushRewritenUri(context, context.Request.Url()) : null;
        }

        private Uri PushRewritenUri(Uri rewrittenUri)
        {
            Uri oldUri = null;

            if (context != null)
            {
                var request = context.Request;

                var url = new Uri(request.GetDisplayUrl());

                if (url != rewrittenUri)
                {
                    try
                    {
                        //Push it
                        request.Headers.SetCommaSeparatedValues("HTTPS", rewrittenUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "on" : "off");
                        request.Headers.SetCommaSeparatedValues("SERVER_NAME", rewrittenUri.Host);
                        request.Headers.SetCommaSeparatedValues("SERVER_PORT",
                            rewrittenUri.Port.ToString(CultureInfo.InvariantCulture));

                        if (rewrittenUri.IsDefaultPort)
                        {
                            request.Headers.SetCommaSeparatedValues("HTTP_HOST",
                                rewrittenUri.Host);
                        }
                        else
                        {
                            request.Headers.SetCommaSeparatedValues("HTTP_HOST",
                                rewrittenUri.Host + ":" + url.Port);
                        }
                        //Hack:
                        typeof(HttpRequest).InvokeMember("_url",
                            BindingFlags.NonPublic | BindingFlags.SetField |
                            BindingFlags.Instance,
                            null, request,
                            [null]);
                        oldUri = url;
                        context.Items["oldUri"] = oldUri;

                    }
                    catch (Exception) { }
                }
            }

            return oldUri;
        }

        public Uri PopRewritenUri()
        {
            if (context?.Items["oldUri"] != null)
            {
                var rewriteTo = context.Items["oldUri"] as Uri;

                if (rewriteTo != null)
                {
                    return PushRewritenUri(context, rewriteTo);
                }
            }

            return null;
        }
    }

    extension(HttpRequest request)
    {
        public bool DesktopApp()
        {
            return request != null
                   && (!string.IsNullOrEmpty(request.Query["desktop"])
                       || !string.IsNullOrEmpty(request.Headers[HeaderNames.UserAgent]) && request.Headers[HeaderNames.UserAgent].ToString().Contains("AscDesktopEditor"));
        }

        public bool MobileApp()
        {
            return !string.IsNullOrEmpty(request.Headers[HeaderNames.UserAgent]) && (request.Headers[HeaderNames.UserAgent].ToString().Contains("iPhone") || request.Headers[HeaderNames.UserAgent].ToString().Contains("iOS") || request.Headers[HeaderNames.UserAgent].ToString().Contains("Android"));
        }

        /// <summary>
        /// The address the request came by: scheme, host and port as the request and its forwarded headers give them.
        /// Whoever sends the request chooses them, so the result names the portal only after it is compared with the
        /// addresses the portal keeps.
        /// </summary>
        public Uri Url()
        {
            return request != null ? new Uri(request.GetDisplayUrl()) : null;
        }

        /// <summary>
        /// The public portal address the editing service's calls carry in the <c>origin</c> query parameter, when
        /// they come by the internal address (DocumentServiceConnector.ReplaceCommunityAddress), or null. Whoever
        /// sends the request chooses it: what it may decide is for the reader to bound (TenantManager selects a
        /// portal by it only when its host is a portal's address; links follow it only in a callback that passed
        /// its checks, and only among kept addresses, PortalLinkAddress.TrustCallbackOrigin; SecureHelper takes the scheme of storage addresses
        /// from it).
        /// </summary>
        public Uri OriginQuery()
        {
            string origin = request?.Query[OriginQueryName];

            return Uri.TryCreate(origin, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                ? uri
                : null;
        }
    }
}