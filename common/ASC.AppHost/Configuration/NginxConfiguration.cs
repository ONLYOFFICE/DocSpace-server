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

    /// <summary>Where buildtools/config/nginx is mounted when the router runs on its own copy of conf.d.</summary>
    public const string ConfSource = "/etc/nginx/conf-src";

    /// <summary>The Redis address the CSP block of onlyoffice.conf is pointed at in the router's own copy.</summary>
    public const string CspRedisHostVariable = "CSP_REDIS_HOST";

    /// <inheritdoc cref="CspRedisHostVariable"/>
    public const string CspRedisPortVariable = "CSP_REDIS_PORT";

    /// <summary>
    /// The port the router's own server for the client listens on inside the container
    /// (buildtools/config/nginx/onlyoffice-client.conf, root /var/www/client). That server answers a page with
    /// index.html of client/packages/client, a file kept in the client repository, so also without a client build;
    /// its 404 comes only when that file is missing.
    /// </summary>
    private const string RouterClientPort = "5001";

    /// <inheritdoc cref="RouterClientPort"/>
    private const string RouterClientUrl = "http://127.0.0.1:" + RouterClientPort;

    public static IResourceBuilder<ContainerResource> ConfigureOpenResty(
        IDistributedApplicationBuilder builder,
        string basePath,
        string clientBasePath,
        IResourceBuilder<ExecutableResource>? startPackages,
        bool isDocker,
        bool isPreview = false,
        bool cspFromRedis = false,
        bool clientFromRouter = false,
        bool isCluster = false)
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
        // very same release (it ships luarocks and a compiler; the plain
        // image ships neither).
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

        // With cspFromRedis the router reads a copy of conf.d made at its start, in which the CSP block of
        // onlyoffice.conf names the Redis of this run (CspRedisHostVariable, CspRedisPortVariable, set by the caller)
        // instead of 127.0.0.1:6379, the container itself, where no Redis runs and the block sets no header. The
        // address is written into the copy only, never into the buildtools folder every checkout and run shares.
        // Without it conf.d is that folder, as before, and the CSP block sets no header (the locations with a policy
        // of their own still send it).
        var openResty = builder.AddContainer(Constants.OpenRestyContainer, "openresty/openresty", restyTag)
            .WithBindMount(Path.Combine(basePath, "buildtools", "config", "nginx"), cspFromRedis ? ConfSource : "/etc/nginx/conf.d/", isReadOnly: cspFromRedis)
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

        var serviceUrls = GetServiceUrls(isDocker, Constants.IsDotNetIdentity(builder.Configuration), isPreview);

        if (isCluster)
        {
            // The host of the api role runs all of these; the files role, the sockets and identity keep addresses of
            // their own (SERVICE_SOCKET apart from SERVICE_STUDIO: RouterKeepAlive.Upstreams).
            foreach (var service in (string[])["SERVICE_PEOPLE_SERVER", "SERVICE_BACKUP", "SERVICE_STUDIO", "SERVICE_AI", "SERVICE_MIGRATION"])
            {
                serviceUrls[service] = serviceUrls["SERVICE_API"];
            }
        }

        // A stand that starts no client process sends the pages to the router's own client server instead of a host port
        // nothing listens on. Otherwise every page is an error the router answers with its error page (error_page), an
        // internal redirect after which the CSP block runs again and decides the policy for the error page.
        if (clientFromRouter)
        {
            serviceUrls["SERVICE_CLIENT"] = RouterClientUrl;
        }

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
        var keepAliveUpstreams = isDocker ? null : RouterKeepAlive.Upstreams(serviceUrls);

        if (keepAliveUpstreams is not null)
        {
            openResty.WithEnvironment(RouterKeepAlive.Variable, keepAliveUpstreams);
        }

        // Variables consumed by the dev SSL vhost template. Keep them separate
        // from serviceUrls so the substitution of the upstream map is not affected.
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
            otelInstall +
            (cspFromRedis ? OwnConfCopyCommand : "") +
            (clientFromRouter ? RouterClientCheckCommand : "") +
            $"mkdir -p /etc/nginx/includes && cp -R {IncludesSource}/. /etc/nginx/includes/ && " +
            SubstituteCommand(serviceUrls.Keys, "/etc/nginx/includes/onlyoffice-upstream-map.conf.template", "/etc/nginx/includes/onlyoffice-upstream-map.conf") +
            (keepAliveUpstreams is null ? "" : RouterKeepAlive.AppendCommand("/etc/nginx/includes/onlyoffice-upstream-map.conf")) +
            // Without cspFromRedis conf.d is the buildtools folder every checkout and run shares (with it, the router's own
            // copy, where the steps below change nothing outside the container). The vhost names only the container's own
            // port, so it differs between runs only when their checkouts' templates do; a router keeps the vhost it read
            // at its start, so then each one runs on the one last written before it started. It is written only when it
            // differs, and then under a name nginx does not include (*.conf only) and renamed over the old one in the
            // same folder - a temporary name mktemp makes unique there ($$ is not: the shell is PID 1 in every router,
            // so it would be one name for all of them) - so a router starting next to this one reads a whole vhost.
            SubstituteCommand([sslEnvVar], "/etc/nginx/dev-templates/docspace-ssl.conf.template", "/tmp/docspace-ssl.conf") +
            "{ cmp -s /tmp/docspace-ssl.conf /etc/nginx/conf.d/docspace-ssl.conf || " +
            "{ t=$(mktemp -p /etc/nginx/conf.d .docspace-ssl.XXXXXX) && cp /tmp/docspace-ssl.conf \"$t\" && chmod 644 \"$t\" && mv -f \"$t\" /etc/nginx/conf.d/docspace-ssl.conf; }; } && " +
            $"/usr/local/openresty/bin/openresty -g 'daemon off;'");

        return openResty;
    }

    /// <summary>
    /// Fills conf.d from <see cref="ConfSource"/> and points the CSP block at the Redis of the run. The image's own
    /// default.conf goes first, since the bind mount hid it before. The otel files are left out: with telemetry on
    /// they are bound into conf.d read-only, and writing over them would fail the start (that combination was not
    /// run). tar, because cp -Rn of the busybox 1.37 in openresty/openresty:1.31.1.1-2-alpine copied nothing from a
    /// "dir/." source and still exited 0. The copy, an empty Redis address and each of the two lines of onlyoffice.conf
    /// the sed relies on write why to the container log before the start stops; the sed itself and the other steps of
    /// the start command (the substitution, the vhost) stop it without a line of their own. Public for
    /// RouterStartCommandTests, which run it on the router image; it ends with "&amp;&amp; ".
    /// </summary>
    public static readonly string OwnConfCopyCommand =
        "rm -f /etc/nginx/conf.d/default.conf && " +
        StartStep("tar -C " + ConfSource + " --exclude=./00-otel.conf --exclude=./00-otel.main -cf /tmp/conf.d.tar . && " +
                  "tar -C /etc/nginx/conf.d -xf /tmp/conf.d.tar",
            "copying buildtools/config/nginx into conf.d failed") +
        StartStep("[ -n \"$" + CspRedisHostVariable + "\" ] && [ -n \"$" + CspRedisPortVariable + "\" ]",
            CspRedisHostVariable + " or " + CspRedisPortVariable + " is empty, the CSP block would have no Redis") +
        StartStep("grep -q '^[[:space:]]*local redis_host = \"127.0.0.1\"' /etc/nginx/conf.d/onlyoffice.conf",
            "onlyoffice.conf has no line local redis_host = \"127.0.0.1\" for the CSP Redis") +
        StartStep("grep -q '^[[:space:]]*local redis_port = 6379' /etc/nginx/conf.d/onlyoffice.conf",
            "onlyoffice.conf has no line local redis_port = 6379 for the CSP Redis") +
        "sed -i -e \"s~local redis_host = \\\"127.0.0.1\\\"~local redis_host = \\\"$" + CspRedisHostVariable + "\\\"~\" " +
        "-e \"s~local redis_port = 6379~local redis_port = $" + CspRedisPortVariable + "~\" /etc/nginx/conf.d/onlyoffice.conf && ";

    /// <summary>
    /// Writes <paramref name="template"/> to <paramref name="target"/> with <c>$NAME</c> and <c>${NAME}</c> replaced by the
    /// container's environment, for the names given and no other: nginx has variables of its own. What envsubst does, with
    /// the sed of the image: the plain image has no envsubst, and installing it from the Alpine mirror at each start kept
    /// the router from listening for 37 to 70 s (measured 2026-12-22). The values are addresses and ports; one with a
    /// <c>~</c>, an <c>&amp;</c> or a backslash would be read as a part of the sed command. Public for
    /// RouterStartCommandTests, which run it on the router image; it ends with "&amp;&amp; ".
    /// </summary>
    public static string SubstituteCommand(IEnumerable<string> names, string template, string target) =>
        "sed " + string.Concat(names.Select(name => $"-e \"s~\\${{{name}}}~${name}~g\" -e \"s~\\${name}\\b~${name}~g\" ")) + $"{template} > {target} && ";

    /// <summary>
    /// Stops the start, with a line in the container log, when onlyoffice-client.conf no longer listens on
    /// <see cref="RouterClientPort"/>: the pages would go to a port nothing listens on. Public for
    /// RouterStartCommandTests; it ends with "&amp;&amp; ".
    /// </summary>
    public static readonly string RouterClientCheckCommand =
        StartStep("grep -q '^[[:space:]]*listen " + RouterClientPort + ";' /etc/nginx/conf.d/onlyoffice-client.conf",
            "onlyoffice-client.conf does not listen on " + RouterClientPort + ", where SERVICE_CLIENT points");

    /// <summary>A step of the start command that, when it fails, writes why to the container log and stops the start.</summary>
    private static string StartStep(string command, string message) =>
        "{ " + command + " || { echo 'router start: " + message + "' >&2; false; }; } && ";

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

    /// <summary>
    /// The .NET identity service: a container under the registration container's name in docker mode; the monolith,
    /// which hosts it, in preview.
    /// </summary>
    private static string IdentityUrl(bool isDocker, bool isPreview)
    {
        if (isPreview)
        {
            return BackendUrl<ASC_Monolith>(Constants.MonolithPort, isDocker, isPreview);
        }

        return isDocker
            ? $"http://{Constants.IdentityRegistrationContainer}:{Constants.IdentityPort}"
            : HostUrl(Constants.IdentityPort, isDocker: false);
    }

    private static Dictionary<string, string> GetServiceUrls(bool isDocker, bool isDotNetIdentity, bool isPreview = false)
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
            {
                "SERVICE_IDENTITY_API", isDotNetIdentity
                    ? IdentityUrl(isDocker, isPreview)
                    : $"http://{Constants.IdentityRegistrationContainer}:{Constants.IdentityRegistrationPort}"
            },
            {
                "SERVICE_IDENTITY", isDotNetIdentity
                    ? IdentityUrl(isDocker, isPreview)
                    : $"http://{Constants.IdentityAuthorizationContainer}:{Constants.IdentityAuthorizationPort}"
            },
            { "SERVICE_SSOAUTH", HostUrl(Constants.SsoAuthPort, isDocker) },
            { "SERVICE_AI_CHAT", HostUrl(Constants.AiChatPort, isDocker) },
            // Web.Studio (the monolith in preview) serves /socket.io. Only a buildtools checkout from before the Node
            // service was removed reads this variable; the current one takes SERVICE_STUDIO.
            { "SERVICE_SOCKET", BackendUrl<ASC_Web_Studio>(Constants.WebstudioPort, isDocker, isPreview) },
            { "SERVICE_LOGIN", HostUrl(5011, isDocker) },
            { "SERVICE_SDK", HostUrl(5099, isDocker) },
            { "DASHBOARDS_CONTAINER_NAME", HostUrl(5601, isDocker) },
            { "STORYBOOK_CONTAINER_NAME", HostUrl(6006, isDocker) },
            { "DNS_NAMESERVER", "127.0.0.11" }
        };
    }
}
