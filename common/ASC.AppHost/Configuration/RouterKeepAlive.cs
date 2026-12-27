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

namespace ASC.AppHost.Configuration;

/// <summary>
/// Keep-alive connections from the development router to the .NET services on the host. The router proxies through
/// variables and sends "Connection: close", so without this every request opens a new TCP connection through Docker
/// Desktop's forwarding to the host, which under a load test stalls a share of them until the router's proxy timeout
/// ends them with a 504. <see cref="Upstreams"/> gives one <c>upstream</c> block per host address, a map of each
/// service's router variable onto its block, and a <c>$proxy_connection</c> that sends no <c>close</c>; the router
/// appends it to its rendered upstream map at start (<see cref="AppendCommand"/>). <c>RouterKeepAliveTests</c> in
/// ASC.Web.Api.Tests pins, on the router's own image: the appended maps win over the rendered ones and the connection
/// is then reused; the block alone (with <c>close</c>) or the header alone (without the block) opens a connection per
/// request; and the reuse does not depend on the <c>keepalive 32</c> line, which only states the documented limit of
/// idle connections each worker keeps.
/// </summary>
public static class RouterKeepAlive
{
    /// <summary>The router's environment variable that carries <see cref="Upstreams"/>.</summary>
    public const string Variable = "ROUTER_KEEPALIVE_UPSTREAMS";

    /// <summary>Stands for the host's IPv4 address in <see cref="Upstreams"/>; <see cref="AppendCommand"/> fills it in.</summary>
    public const string HostAddressToken = "@HOST_IPV4@";

    /// <summary>
    /// The router variable of each .NET service, by the environment variable that carries the service's address (the
    /// maps of buildtools/config/nginx/includes/onlyoffice-upstream-map.conf.template). The Node services are left out:
    /// no load journey goes through them, and how their idle timeout goes with a connection pool was not checked. So is
    /// <c>socket_io_url</c>, though Web.Studio serves it: a WebSocket keeps its connection to the service to itself.
    /// <see cref="Upstreams"/> maps it only when the sockets have a host of their own.
    /// </summary>
    private static readonly (string Service, string Variable)[] _services =
    [
        ("SERVICE_PEOPLE_SERVER", "people_service_url"),
        ("SERVICE_FILES", "files_service_url"),
        ("SERVICE_API", "webapi_service_url"),
        ("SERVICE_API_SYSTEM", "api_system_url"),
        ("SERVICE_BACKUP", "backup_service_url"),
        ("SERVICE_STUDIO", "webstudio_service_url"),
        ("SERVICE_AI", "ai_service_url"),
        ("SERVICE_API_CACHE", "api_cache_url"),
        ("SERVICE_HELTHCHECKS", "health_checks_url"),
        ("SERVICE_MIGRATION", "migration_service_url")
    ];

    /// <summary>
    /// The nginx text to append, with <see cref="HostAddressToken"/> for the host address, or null when no .NET service
    /// is reached on the host. Services on one port share one upstream block and its pool: in the preview profile every
    /// service is the monolith.
    /// </summary>
    /// <param name="serviceUrls">The router's service addresses, by environment variable.</param>
    public static string? Upstreams(IReadOnlyDictionary<string, string> serviceUrls)
    {
        var maps = new StringBuilder();
        var upstreams = new StringBuilder();
        var ports = new HashSet<int>();

        // The rendered map takes the sockets from SERVICE_STUDIO, so a hub on another host needs a map of its own.
        var services = serviceUrls.TryGetValue("SERVICE_SOCKET", out var socketUrl)
                       && serviceUrls.TryGetValue("SERVICE_STUDIO", out var studioUrl)
                       && socketUrl != studioUrl
            ? _services.Append(("SERVICE_SOCKET", "socket_io_url"))
            : _services;

        foreach (var (service, variable) in services)
        {
            if (!serviceUrls.TryGetValue(service, out var url)
                || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || !string.Equals(uri.Host, Constants.HostDockerInternal, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var port = uri.Port.ToString(CultureInfo.InvariantCulture);
            var upstream = "keepalive_" + port;

            if (ports.Add(uri.Port))
            {
                upstreams.Append("upstream ").Append(upstream).Append(" {\n")
                    .Append("    server ").Append(HostAddressToken).Append(':').Append(port).Append(";\n")
                    .Append("    keepalive 32;\n")
                    .Append("}\n");
            }

            maps.Append("map $scheme $").Append(variable).Append(" {\n")
                .Append("    default \"http://").Append(upstream).Append("\";\n")
                .Append("}\n");
        }

        if (ports.Count == 0)
        {
            return null;
        }

        return upstreams
            .Append(maps)
            .Append("map $http_upgrade $proxy_connection {\n")
            .Append("    default upgrade;\n")
            .Append("    '' \"\";\n")
            .Append("}\n")
            .ToString();
    }

    /// <summary>
    /// The shell step that appends <see cref="Variable"/> to <paramref name="mapFile"/> with the host's IPv4 address
    /// put in: an upstream server is resolved once, when the configuration is loaded, and host.docker.internal also
    /// resolves to an IPv6 address the container cannot reach. Without an IPv4 address the file stays as it is and
    /// every request opens its own connection, as before. Ends with <c>&amp;&amp; </c>, ready for the next step.
    /// </summary>
    /// <param name="mapFile">The rendered upstream map in the router container.</param>
    public static string AppendCommand(string mapFile)
    {
        return "{ h=$(getent ahostsv4 " + Constants.HostDockerInternal + " | awk 'NR==1{print $1}'); " +
               "if [ -n \"$h\" ]; then printf '%s\\n' \"$" + Variable + "\" | sed \"s/" + HostAddressToken + "/$h/g\" >> " + mapFile + "; " +
               "else echo 'router: no IPv4 address for " + Constants.HostDockerInternal + ", services are reached without keep-alive'; fi; } && ";
    }
}
