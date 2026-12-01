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

public static class NginxConfiguration
{
    /// <summary>Where buildtools/config/nginx/includes is mounted; the router reads the copy in /etc/nginx/includes.</summary>
    private const string IncludesSource = "/etc/nginx/includes-src";

    public static IResourceBuilder<ContainerResource> ConfigureOpenResty(
        IDistributedApplicationBuilder builder,
        string basePath,
        string clientBasePath,
        IResourceBuilder<ExecutableResource>? startPackages,
        bool isDocker,
        bool isPreview = false)
    {
        var isArm64 = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64;

        // Router telemetry (request logs + server spans) goes to the dashboard's
        // OTLP/HTTP receiver: the Lua exporter in buildtools/config/nginx/lua/otel
        // speaks no gRPC. Profiles that want it set the endpoint below; without it
        // the router runs exactly as it did before, on the plain image.
        var otel = Uri.TryCreate(builder.Configuration["ASPIRE_DASHBOARD_OTLP_HTTP_ENDPOINT_URL"],
            UriKind.Absolute, out var otlpHttpUri);

        // Tracing needs lua-protobuf, a C module that has to be compiled against
        // the LuaJIT it will run on, so it is built from the -fat flavour of the
        // very same release (it ships luarocks, a compiler and envsubst; the plain
        // image ships none of them).
        var restyTag = Constants.OpenRestyVersion
            + (otel ? "-alpine-fat" : "-alpine")
            + (isArm64 ? "-arm64" : "");

        // APPHOST_HTTPS=false keeps the router off host port 443, so another local stack that needs it can run next
        // to this one. The SSL vhost still listens inside the container; only https://docspace.dev.localhost is lost,
        // http://localhost:8092 works as before.
        var publishHttps = !string.Equals(builder.Configuration["APPHOST_HTTPS"], "false", StringComparison.OrdinalIgnoreCase);

        string[] publishedPorts = publishHttps
            ? ["-p", $"0.0.0.0:{HostPorts.Of(Constants.AppHostPort)}:{Constants.RestyPort}",
               "-p", $"0.0.0.0:{HostPorts.Of(Constants.AppHostHttpsPort)}:{Constants.RestyHttpsPort}"]
            : ["-p", $"0.0.0.0:{HostPorts.Of(Constants.AppHostPort)}:{Constants.RestyPort}"];

        var certDir = DevCertificateGenerator.EnsureCertificate(basePath);
        var sslConfPath = Path.Combine(builder.AppHostDirectory, "nginx", "docspace-ssl.conf.template");
        var otelConfPath = Path.Combine(builder.AppHostDirectory, "nginx", "otel.conf");
        var otelEnvPath = Path.Combine(builder.AppHostDirectory, "nginx", "otel.main");

        var openResty = builder.AddContainer(Constants.OpenRestyContainer, "openresty/openresty", restyTag)
            .WithBindMount(Path.Combine(basePath, "buildtools", "config", "nginx"), "/etc/nginx/conf.d/")
            // Read-only and copied into the container at start (see the command below): the upstream map is rendered
            // there, so a run never writes it into the buildtools folder every checkout and every other run shares.
            .WithBindMount(Path.Combine(basePath, "buildtools", "config", "nginx", "includes"), IncludesSource, isReadOnly: true)
            .WithBindMount(Path.Combine(basePath, "buildtools", "install", "docker", "config", "nginx", "templates"), "/etc/nginx/templates/")
            .WithBindMount(Path.Combine(clientBasePath, "public"), "/var/www/public")
            .WithBindMount(Path.Combine(clientBasePath, "packages", "client"), "/var/www/client")
            .WithBindMount(Path.Combine(clientBasePath, "packages", "login"), "/var/www/login")
            .WithBindMount(Path.Combine(clientBasePath, "packages", "management"), "/var/www/management")
            .WithBindMount(certDir, "/etc/nginx/certs/", isReadOnly: true)
            .WithBindMount(sslConfPath, "/etc/nginx/dev-templates/docspace-ssl.conf.template", isReadOnly: true)
            .WithContainerRuntimeArgs(publishedPorts);

        if (otel)
        {
            // The lua hooks are only mounted when telemetry is on. The modules
            // behind them bail out on their own when the OTEL_* flags are unset,
            // but not mounting them at all keeps the plain image free of any
            // dependency on the Lua tree.
            openResty
                .WithBindMount(otelConfPath, "/etc/nginx/conf.d/00-otel.conf", isReadOnly: true)
                .WithBindMount(otelEnvPath, "/etc/nginx/conf.d/00-otel.main", isReadOnly: true);
        }

        if (startPackages != null)
        {
            openResty.WaitFor(startPackages);
        }

        var serviceUrls = GetServiceUrls(isDocker, isPreview);

        foreach (var (key, value) in serviceUrls)
        {
            openResty.WithEnvironment(key, value);
        }

        // The error pages the router's error_page directives name (/custom_50x.html and the others) live in
        // /etc/nginx/html, where the production image copies them (buildtools/install/docker/build/Dockerfile).
        // Without them a 504 from a service reaches the client as nginx's own 404 page, which reads like a missing
        // endpoint.
        openResty.WithBindMount(Path.Combine(basePath, "buildtools", "config", "nginx", "html"), "/etc/nginx/html", isReadOnly: true);

        // Not in the docker mode: the services are containers on the router's network there, and no connection
        // crosses Docker Desktop's forwarding to the host.
        var keepAliveUpstreams = isDocker ? null : KeepAliveUpstreams(serviceUrls);

        if (keepAliveUpstreams is not null)
        {
            openResty.WithEnvironment(KeepAliveUpstreamsVariable, keepAliveUpstreams);
        }

        // Variables consumed by the dev SSL vhost template. Keep them separate
        // from serviceUrls so the existing upstream-map envsubst is not affected.
        const string sslEnvVar = "RESTY_HTTP_PORT";
        openResty.WithEnvironment(sslEnvVar, Constants.RestyPort.ToString());

        if (otel)
        {
            // Hands the container the dashboard's OTLP api key as
            // OTEL_EXPORTER_OTLP_HEADERS, which otel/config.lua parses and both
            // exporters send - so the receiver can keep its authentication on.
            // The endpoint this picks is the gRPC one, which the Lua exporter
            // cannot speak; the override below has to stay after this call.
            openResty.WithOtlpExporter();

            openResty.WithEnvironment("OTEL_LOGS_ENABLED", "true");
            openResty.WithEnvironment("OTEL_TRACES_ENABLED", "true");
            openResty.WithEnvironment("OTEL_SERVICE_NAME", Constants.OpenRestyContainer);
            openResty.WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT",
                "http://" + Constants.HostDockerInternal + ":" + otlpHttpUri!.Port.ToString());
            // config.lua reads none of this - nginx does not even declare the
            // variable in otel.main, so Lua cannot see it. It is corrected only
            // so it stops contradicting the endpoint next to it, which
            // WithOtlpExporter left pointing at gRPC.
            openResty.WithEnvironment("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf");
        }

        // None of the three Lua dependencies ships with OpenResty. All three are
        // pinned to the versions the otel-build stage of
        // buildtools/install/docker/build/Dockerfile bakes into the production
        // router image; here they are installed at start (~12 s) so the dev router
        // can stay a stock image.
        //
        // Clearing the flags on failure is what keeps a failed install harmless:
        // with them still set, rewrite.lua requires opentelemetry on every request
        // and the router answers 500 to everything instead of merely losing its
        // telemetry. The exports reach nginx because it is started from this shell.
        var otelInstall = otel
            ? "{ /usr/local/openresty/luajit/bin/luarocks install lua-protobuf 0.3.3 && " +
              "/usr/local/openresty/bin/opm get ledgetech/lua-resty-http=0.16.1 && " +
              "curl -sSL https://github.com/yangxikun/opentelemetry-lua/archive/refs/tags/v0.2.6.tar.gz | tar -xz -C /tmp && " +
              "cp -r /tmp/opentelemetry-lua-0.2.6/lib/opentelemetry /usr/local/openresty/site/lualib/ ; } " +
              "|| { echo 'otel: dependency install failed, router telemetry is off'; " +
              "export OTEL_TRACES_ENABLED=false OTEL_LOGS_ENABLED=false; }; "
            : "";

        openResty.WithArgs("/bin/sh", "-c",
            // the -fat image the otel path runs on already carries envsubst
            (otel ? "" : "apk add --no-cache gettext && ") +
            otelInstall +
            $"mkdir -p /etc/nginx/includes && cp -R {IncludesSource}/. /etc/nginx/includes/ && " +
            $"envsubst '{string.Join(' ', serviceUrls.Select(r => $"${r.Key}"))}' < /etc/nginx/includes/onlyoffice-upstream-map.conf.template > /etc/nginx/includes/onlyoffice-upstream-map.conf && " +
            (keepAliveUpstreams is null ? "" : _appendKeepAliveUpstreams) +
            // conf.d is the buildtools folder every checkout and run shares. The vhost names only the container's own
            // port, so it differs between runs only when their checkouts' templates do; a router keeps the vhost it read
            // at its start, so then each one runs on the one last written before it started. It is written only when it
            // differs, and then under a name nginx does not include (*.conf only) and renamed over the old one in the
            // same folder - a temporary name mktemp makes unique there ($$ is not: the shell is PID 1 in every router,
            // so it would be one name for all of them) - so a router starting next to this one reads a whole vhost.
            $"envsubst '${sslEnvVar}' < /etc/nginx/dev-templates/docspace-ssl.conf.template > /tmp/docspace-ssl.conf && " +
            "{ cmp -s /tmp/docspace-ssl.conf /etc/nginx/conf.d/docspace-ssl.conf || " +
            "{ t=$(mktemp -p /etc/nginx/conf.d .docspace-ssl.XXXXXX) && cp /tmp/docspace-ssl.conf \"$t\" && chmod 644 \"$t\" && mv -f \"$t\" /etc/nginx/conf.d/docspace-ssl.conf; }; } && " +
            $"/usr/local/openresty/bin/openresty -g 'daemon off;'");

        return openResty;
    }

    /// <summary>The router's environment variable that carries <see cref="KeepAliveUpstreams"/>.</summary>
    private const string KeepAliveUpstreamsVariable = "ROUTER_KEEPALIVE_UPSTREAMS";

    /// <summary>Stands for the host's IPv4 address in <see cref="KeepAliveUpstreams"/>; the router fills it in at start.</summary>
    private const string HostAddressToken = "@HOST_IPV4@";

    /// <summary>
    /// The router variable of each .NET service, by the environment variable that carries the service's address
    /// (the maps of buildtools/config/nginx/includes/onlyoffice-upstream-map.conf.template). The Node services are
    /// left out: they close an idle connection after 5 s, and a pooled connection closed under a request fails it.
    /// </summary>
    private static readonly (string Service, string Variable)[] _keepAliveServices =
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

    // Appends the upstreams to the rendered map, with the host's IPv4 address put in: an upstream server is resolved
    // once, when the configuration is loaded, and host.docker.internal also resolves to an IPv6 address the container
    // cannot reach. Without an IPv4 address the map stays as rendered and every request opens its own connection, as
    // before this was added.
    private static readonly string _appendKeepAliveUpstreams =
        "{ h=$(getent ahostsv4 " + Constants.HostDockerInternal + " | awk 'NR==1{print $1}'); " +
        "if [ -n \"$h\" ]; then printf '%s\\n' \"$" + KeepAliveUpstreamsVariable + "\" | sed \"s/" + HostAddressToken + "/$h/g\" >> /etc/nginx/includes/onlyoffice-upstream-map.conf; " +
        "else echo 'router: no IPv4 address for " + Constants.HostDockerInternal + ", services are reached without keep-alive'; fi; } && ";

    /// <summary>
    /// Keep-alive connections from the router to the .NET services on the host. The router proxies through variables
    /// and sends "Connection: close", so every request opens a new TCP connection through Docker Desktop's forwarding
    /// to the host, which under a load test stalls a share of them for tens of seconds until the proxy timeout
    /// (60 s) ends them with a 504. An <c>upstream</c> block with <c>keepalive</c> per service, a later map of the
    /// service's variable onto that block (the last map of a variable is the one nginx uses, and this text is
    /// appended after the rendered maps), and a <c>$proxy_connection</c> that sends no <c>close</c> keep the
    /// connections open; a WebSocket upgrade still sends <c>upgrade</c>.
    /// </summary>
    /// <returns>The nginx text to append, with <see cref="HostAddressToken"/> for the host address; null when no
    /// .NET service is reached on the host.</returns>
    private static string? KeepAliveUpstreams(IReadOnlyDictionary<string, string> serviceUrls)
    {
        var text = new StringBuilder();

        foreach (var (service, variable) in _keepAliveServices)
        {
            if (!serviceUrls.TryGetValue(service, out var url)
                || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || !string.Equals(uri.Host, Constants.HostDockerInternal, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var upstream = "keepalive_" + variable;
            var port = uri.Port.ToString(CultureInfo.InvariantCulture);

            text.Append("upstream ").Append(upstream).AppendLine(" {")
                .Append("    server ").Append(HostAddressToken).Append(':').Append(port).AppendLine(";")
                .AppendLine("    keepalive 32;")
                .AppendLine("}")
                .Append("map $scheme $").Append(variable).AppendLine(" {")
                .Append("    default \"http://").Append(upstream).AppendLine("\";")
                .AppendLine("}");
        }

        if (text.Length == 0)
        {
            return null;
        }

        return text
            .AppendLine("map $http_upgrade $proxy_connection {")
            .AppendLine("    default upgrade;")
            .AppendLine("    '' \"\";")
            .AppendLine("}")
            .ToString();
    }

    private static string BackendUrl<TProject>(int port, bool isDocker, bool isPreview) where TProject : IProjectMetadata, new()
    {
        if (isPreview)
        {
            return isDocker
                ? $"http://{ProjectConfigurator.GetProjectName<ASC_Monolith>()}:{Constants.MonolithPort}"
                : HostUrl(Constants.MonolithPort, isDocker: false);
        }

        return isDocker
            ? $"http://{ProjectConfigurator.GetProjectName<TProject>()}:{port}"
            : HostUrl(port, isDocker: false);
    }

    /// <summary>
    /// A listener on the host, reached from the router container. Its port is this run's (HostPorts): in a test run
    /// a free one, and what nothing of the run starts then answers nothing instead of a development stack's service
    /// on the fixed port. In docker mode the services publish their fixed ports, so the fixed port it stays.
    /// </summary>
    private static string HostUrl(int port, bool isDocker)
    {
        return $"http://{Constants.HostDockerInternal}:{(isDocker ? port : HostPorts.Of(port))}";
    }

    private static Dictionary<string, string> GetServiceUrls(bool isDocker, bool isPreview = false)
    {
        return new Dictionary<string, string>
        {
            { "SERVICE_CLIENT", HostUrl(5001, isDocker) },
            { "SERVICE_DOCEDITOR", HostUrl(5013, isDocker) },
            { "DOCUMENT_SERVER_URL_EXTERNAL", $"http://{Constants.EditorsContainer}" },
            { "DOCUMENT_CONTAINER_NAME", $"http://{Constants.EditorsContainer}" },
            { "SERVICE_MANAGEMENT", HostUrl(5015, isDocker) },
            { "SERVICE_PEOPLE_SERVER", BackendUrl<ASC_People>(Constants.PeoplePort, isDocker, isPreview) },
            { "SERVICE_FILES", BackendUrl<ASC_Files>(Constants.FilesPort, isDocker, isPreview) },
            { "SERVICE_API", BackendUrl<ASC_Web_Api>(Constants.WebApiPort, isDocker, isPreview) },
            { "SERVICE_API_SYSTEM", BackendUrl<ASC_ApiSystem>(Constants.ApiSystemPort, isDocker, isPreview) },
            { "SERVICE_BACKUP", BackendUrl<ASC_Data_Backup>(Constants.BackupPort, isDocker, isPreview) },
            { "SERVICE_STUDIO", BackendUrl<ASC_Web_Studio>(Constants.WebstudioPort, isDocker, isPreview) },
            { "SERVICE_AI", BackendUrl<ASC_AI>(Constants.AiPort, isDocker, isPreview) },
            { "SERVICE_API_CACHE", BackendUrl<ASC_Web_Api>(Constants.MonolithPort, isDocker, isPreview) },
            { "SERVICE_HELTHCHECKS", BackendUrl<ASC_Web_Api>(5033, isDocker, isPreview) },
            { "SERVICE_MIGRATION", BackendUrl<ASC_Web_Studio>(5034, isDocker, isPreview) },
            { "SERVICE_PLUGINS", HostUrl(5014, isDocker) },
            { "SERVICE_IDENTITY_API", $"http://{Constants.IdentityRegistrationContainer}:{Constants.IdentityRegistrationPort}" },
            { "SERVICE_IDENTITY", $"http://{Constants.IdentityAuthorizationContainer}:{Constants.IdentityAuthorizationPort}" },
            { "SERVICE_SSOAUTH", HostUrl(Constants.SsoAuthPort, isDocker) },
            { "SERVICE_AI_CHAT", HostUrl(Constants.AiChatPort, isDocker) },
            { "SERVICE_SOCKET", HostUrl(Constants.SocketIoPort, isDocker) },
            { "SERVICE_LOGIN", HostUrl(5011, isDocker) },
            { "SERVICE_SDK", HostUrl(5099, isDocker) },
            { "DASHBOARDS_CONTAINER_NAME", HostUrl(5601, isDocker) },
            { "STORYBOOK_CONTAINER_NAME", HostUrl(6006, isDocker) },
            { "DNS_NAMESERVER", "127.0.0.11" }
        };
    }
}
