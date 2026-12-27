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

#pragma warning disable ASPIREINTERACTION001

var builder = DistributedApplication.CreateBuilder(args);
IResourceBuilder<JavaScriptAppResource>? playwright = null;
var basePath = AppPaths.GetBasePath(builder.AppHostDirectory);
var isDocker = string.Compare(builder.Configuration["Docker"], "true", StringComparison.OrdinalIgnoreCase) == 0;
var skipClient = string.Compare(builder.Configuration["SKIP_CLIENT"], "true", StringComparison.OrdinalIgnoreCase) == 0;
var storybook = string.Compare(builder.Configuration["STORYBOOK"], "true", StringComparison.OrdinalIgnoreCase) == 0;

var launchProfile = builder.Configuration["DOTNET_LAUNCH_PROFILE"];
var otelFileLogging = string.Compare(builder.Configuration["OTEL_FILE_LOGGING"], "true", StringComparison.OrdinalIgnoreCase) == 0;
var isIntegrationTest = launchProfile is "integration-test" or "integration-test-monolith" or "integration-test-cluster" or "notify-test" or "integration-test-billing";
// Meetings and the team chat of the portals, from their published images (MeetChatConfiguration); not in a test run.
var meet = MeetChatConfiguration.Runs(builder.Configuration, "MEET", isIntegrationTest);
var chat = MeetChatConfiguration.Runs(builder.Configuration, "CHAT", isIntegrationTest);
// The test stack of the single-process host: the Monolith in place of the services, given no Redis and no RabbitMQ.
var isMonolithTest = launchProfile == "integration-test-monolith";
// The test stack of a cluster: the Monolith started once per role.
var isClusterTest = launchProfile == "integration-test-cluster";

// A test run binds free ports instead of the fixed ones of a development stack, so runs from checkouts on different
// branches, and a test run next to a development stack, do not compete for them (HostPorts). Before anything reads a
// port; the test fixture has already switched them on in its own process, which this AppHost runs in. Not in the
// docker mode: the unproxied listeners keep their constants there (the testing builder still
// re-ports the proxied ones, the service containers included), and the fixture passes the same Docker value it
// decided by.
if (isIntegrationTest && !isDocker)
{
    HostPorts.UseFreePorts();
}
else if (isDocker && HostPorts.FreePorts)
{
    throw new InvalidOperationException(
        "Docker=true keeps the fixed ports, but this process was switched to free ones before the AppHost started: " +
        "pass the same Docker value to both (AspireHostFixture.IsDocker).");
}

// A test run keeps no editing state of the editors across runs, nor shares the development stack's: its database is
// thrown away with the run (see AddEditors). It mounts no custom fonts either, so its editors image has them prebuilt.
var connectionManager = new ConnectionStringManager(builder, basePath)
    .AddEditors(isIntegrationTest ? null : ConnectionStringManager.EditorsStateVolume, testRun: isIntegrationTest);

var baseConfigurationBuilder = new ConfigurationManager().AddJsonFile(Path.Combine(basePath, "buildtools", "config", "appsettings.json"), true, true);
var baseConfig = baseConfigurationBuilder.Build();
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { { "core:machinekey", baseConfig["core:machinekey"] } });

if (otelFileLogging)
{
    connectionManager.AddOpenTelemetryCollector();
}

var configurator = new ProjectConfigurator(builder, connectionManager, basePath, isDocker, isIntegrationTest);

switch (launchProfile)
{
    case "integration-test":
        connectionManager
            .AddMySql(withDataVolume: false, withTmpfs: true)
            // a short limit for the read-only roles, so a long query of one is ended within seconds on the test stack
            .AddFormsPostgres(withDataVolume: false, withTmpfs: true, roQueryTimeoutSeconds: 10)
            .AddRabbitMq(withManagementPlugin: false)
            .AddRedis()
            // no data volume, like MySQL: the tenant and entry ids start over with every run, so documents
            // kept from a previous run would match the new entries by (TenantId, Id) and leak into the search
            .AddOpensearch(withDashboard: false, withDataVolume: false, isProxied: false)
            .AddNextcloud()
            .UseWebhookTestSettings()
            // No payment services, whatever buildtools/config says: the payment tests of this profile expect the
            // tariff service to be reported as not configured. integration-test-billing gives them a stub.
            .UsePaymentServices()
            .AllowPortalRegistration();

        configurator
            .AddProject<ASC_Files>(Constants.FilesPort)
            .AddProject<ASC_Files_Worker>(Constants.FilesWorkerPort)
            .AddProject<ASC_People>(Constants.PeoplePort)
            .AddProject<ASC_Web_Api>(Constants.WebApiPort)
            .AddProject<ASC_ApiSystem>(Constants.ApiSystemPort)
            .AddProject<ASC_AI>(Constants.AiPort)
            // The AI worker subscribes to the text-to-docx export event (TextToDocxIntegrationHandler) and writes the
            // exported file; without it an export is accepted (202) and never lands.
            .AddProject<ASC_AI_Worker>(Constants.AiWorkerPort)
            // Audit events reach the bus from every service, but the only subscriber to
            // EventDataIntegrationEvent is registered in Web.Studio (WebStudioServiceExtensions).
            // Without it nothing persists them and every history endpoint - GET /files/file/{id}/log
            // and GET /files/folder/{id}/log - answers with an empty list whatever the test did.
            // It also serves the sockets (/socket.io and the socket events the other services publish).
            .AddProject<ASC_Web_Studio>(Constants.WebstudioPort)
            // The backup API (schedule, history, start/restore requests) for ASC.Data.Backup.Tests, and
            // the worker that receives the requested backups from the bus and writes the archives.
            .AddProject<ASC_Data_Backup>(Constants.BackupPort)
            .AddProject<ASC_Data_Backup_Worker>(Constants.BackupWorkerPort)
            .AddIdentity()
            // The chat surface (/api/2.0/ai) for the AI chat tests, which stand in for the model with a WireMock.
            .AddAiChat();

        break;
    case "integration-test-monolith":
        // The integration-test graph with the Monolith in place of the services, as a single-server installation
        // runs it: the Monolith gets no Redis and no RabbitMQ, so the cache has the memory of the one process, and
        // the event bus, the cache notifications and the locks are the in-process ones. A suite asks for it with
        // DOCSPACE_TEST_MONOLITH=true (AspireHostFixture.Monolith). The Monolith hosts the .NET identity service too,
        // so no other identity process shares its tables; the two containers are in the stack for the Java identity
        // services of IDENTITY_JAVA=true, which do not start without them. What needs the services on Redis or RabbitMQ - the
        // router's CSP block, a test that reads the cache or the bus directly - is not there.
        connectionManager
            .AddRabbitMq(withManagementPlugin: false)
            .AddRedis()
            .KeepBrokersFromServices()
            .AddMySql(withDataVolume: false, withTmpfs: true)
            .AddFormsPostgres(withDataVolume: false, withTmpfs: true, roQueryTimeoutSeconds: 10)
            .AddOpensearch(withDashboard: false, withDataVolume: false, isProxied: false)
            .AddNextcloud()
            .UseWebhookTestSettings()
            .UsePaymentServices()
            .AllowPortalRegistration();

        configurator
            // It also serves the sockets, as Web.Studio does in integration-test.
            .AddProject<ASC_Monolith>(Constants.MonolithPort)
            .AddAiChat();

        if (!Constants.IsDotNetIdentity(builder.Configuration))
        {
            configurator.AddIdentity();
        }

        break;
    case "integration-test-cluster":
        // The integration-test graph with the services grouped as a cluster runs them: seven hosts of the Monolith, one
        // per role, and ASC.ApiSystem. The hosts share Redis and RabbitMQ, so what one role publishes for another goes
        // over the broker. Unlike integration-test it runs the letter, Telegram and event cleanup services too, in the
        // worker. A suite asks for it with DOCSPACE_TEST_CLUSTER=true (AspireHostFixture.Cluster).
        connectionManager
            .AddMySql(withDataVolume: false, withTmpfs: true)
            .AddFormsPostgres(withDataVolume: false, withTmpfs: true, roQueryTimeoutSeconds: 10)
            .AddRabbitMq(withManagementPlugin: false)
            .AddRedis()
            .AddOpensearch(withDashboard: false, withDataVolume: false, isProxied: false)
            .AddNextcloud()
            .UseWebhookTestSettings()
            .UsePaymentServices()
            .AllowPortalRegistration();

        configurator
            .AddMonolithRole(Constants.ApiRole, Constants.WebApiPort)
            .AddMonolithRole(Constants.FilesRole, Constants.FilesPort)
            .AddMonolithRole(Constants.SocketRole, Constants.WebstudioPort)
            .AddMonolithRole(Constants.WorkerRole, Constants.NotifyPort)
            .AddMonolithRole(Constants.FilesWorkerRole, Constants.FilesWorkerPort)
            .AddMonolithRole(Constants.BackupWorkerRole, Constants.BackupWorkerPort)
            .AddProject<ASC_ApiSystem>(Constants.ApiSystemPort)
            .AddAiChat(aiServicePort: Constants.WebApiPort);

        if (Constants.IsDotNetIdentity(builder.Configuration))
        {
            configurator.AddMonolithRole(Constants.IdentityRole, Constants.IdentityPort);
        }
        else
        {
            configurator.AddIdentity();
        }

        break;
    case "integration-test-billing":
        // The payment suite's graph (ASC.Web.Api.Billing.Tests): a SaaS stack, where every portal has a payment key
        // of its own - the standalone stack gives all of them the installation's one, so the billing answers of
        // parallel tests could not be told apart. Billing, accounting and docscloud are a WireMock the suite runs in
        // the test process (Constants.PaymentStubPort), started before the stack.
        // A test fixture passes APP_HOSTING_STANDALONE itself (AspireHostFixture.Standalone), which wins over this
        // profile's value: a suite that forgets to ask for SaaS gets this error, not portals that share one key.
        if (string.Equals(builder.Configuration["APP_HOSTING_STANDALONE"], "true", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The integration-test-billing profile is a SaaS stack: start it with APP_HOSTING_STANDALONE=false " +
                "(AspireHostFixture.Standalone => false).");
        }

        connectionManager
            .AddMySql(withDataVolume: false, withTmpfs: true)
            .AddRabbitMq(withManagementPlugin: false)
            .AddRedis()
            .AddOpensearch(withDashboard: false, withDataVolume: false, isProxied: false)
            .UsePaymentServices($"http://{Constants.PaymentStubHost}:{HostPorts.Of(Constants.PaymentStubPort)}")
            .AllowPortalRegistration();

        configurator
            .AddProject<ASC_Web_Api>(Constants.WebApiPort)
            .AddProject<ASC_ApiSystem>(Constants.ApiSystemPort)
            .AddProject<ASC_People>(Constants.PeoplePort)
            // The wallet top-up and low-balance services run in Web.Studio.
            .AddProject<ASC_Web_Studio>(Constants.WebstudioPort);

        break;
    case "notify-test":
        // The letter suite's graph (ASC.Notify.Tests). The letters render in-process out of the
        // suite's own service host, so of the services only portal registration (ApiSystem) and the
        // password salt (Web.Api) are needed, plus the MailPit the previews are delivered to. The
        // containers are the same as integration-test: the two services expect all of them.
        connectionManager
            .AddMySql(withDataVolume: false, withTmpfs: true)
            .AddRabbitMq(withManagementPlugin: false)
            .AddRedis()
            // no data volume, like MySQL: the tenant and entry ids start over with every run, so documents
            // kept from a previous run would match the new entries by (TenantId, Id) and leak into the search
            .AddOpensearch(withDashboard: false, withDataVolume: false, isProxied: false)
            .AddMailPit()
            .UsePaymentServices()
            .AllowPortalRegistration();

        configurator
            .AddProject<ASC_Web_Api>(Constants.WebApiPort)
            .AddProject<ASC_ApiSystem>(Constants.ApiSystemPort);

        break;
    case "preview":
        connectionManager
            .AddMySql()
            .AddMcpServer()
            .AddOpensearch(withDashboard: false);

        configurator
            .AddProject<ASC_Monolith>(Constants.MonolithPort);

        break;
    case "frontend-dev":
        connectionManager.AddMySql(withDbGate: true)
            .AddRabbitMq()
            .AddRedis()
            .AddMailPit()
            .AddMcpServer();

        configurator
            .AddProject<ASC_Files>(Constants.FilesPort)
            .AddProject<ASC_Files_Worker>(Constants.FilesWorkerPort)
            .AddProject<ASC_People>(Constants.PeoplePort)
            .AddProject<ASC_Web_Api>(Constants.WebApiPort)
            .AddProject<ASC_ApiSystem>(Constants.ApiSystemPort)
            .AddProject<ASC_Data_Backup>(Constants.BackupPort)
            .AddProject<ASC_Data_Backup_Worker>(Constants.BackupWorkerPort)
            .AddProject<ASC_Notify>(Constants.NotifyPort)
            .AddProject<ASC_Studio_Notify>(Constants.StudioNotifyPort)
            .AddProject<ASC_Web_Studio>(Constants.WebstudioPort)
            .AddProject<ASC_AI>(Constants.AiPort)
            .AddProject<ASC_AI_Worker>(Constants.AiWorkerPort)
            .AddProject<ASC_TelegramService>(Constants.TelegramPort)
            .AddSsoAuth()
            .AddDocumentAgent()
            .AddAiChat();

        break;
    default:
        connectionManager
            .AddMySql(withDbGate: true)
            .AddFormsPostgres(withDbGate: true)
            .AddRabbitMq()
            .AddRedis(withRedisInsight: true)
            .AddMcpServer()
            .AddOpensearch()
            .AddMailPit();

        if (launchProfile == "test")
        {
            connectionManager
                .AddApiTest()
                .AddE2ETest();
        }

        configurator
            .AddProject<ASC_Files>(Constants.FilesPort)
            .AddProject<ASC_Files_Worker>(Constants.FilesWorkerPort)
            .AddProject<ASC_People>(Constants.PeoplePort)
            .AddProject<ASC_Web_Api>(Constants.WebApiPort)
            .AddProject<ASC_ApiSystem>(Constants.ApiSystemPort)
            .AddProject<ASC_ClearEvents>(Constants.ClearEventsPort)
            .AddProject<ASC_Data_Backup>(Constants.BackupPort)
            .AddProject<ASC_Data_Backup_Worker>(Constants.BackupWorkerPort)
            .AddProject<ASC_Notify>(Constants.NotifyPort)
            .AddProject<ASC_Studio_Notify>(Constants.StudioNotifyPort)
            .AddProject<ASC_Web_Studio>(Constants.WebstudioPort)
            .AddProject<ASC_AI>(Constants.AiPort)
            .AddProject<ASC_AI_Worker>(Constants.AiWorkerPort)
            .AddProject<ASC_TelegramService>(Constants.TelegramPort)
            .AddSsoAuth()
            .AddDocumentAgent()
            .AddAiChat()
            .AddWebDav()
            .AddIdentity();

        break;
}

var meetChat = meet || chat ? new MeetChatConfiguration(builder, basePath) : null;

if (meet)
{
    meetChat!.AddMeet(chat);
}

if (chat)
{
    meetChat!.AddChat();
}

// A test run has a storage of its own (AppPaths.GetTestStorageRoot) and leaves the development stack's plugins alone.
if (!isIntegrationTest)
{
    meetChat?.InstallPlugins(meet, chat);
    MeetChatConfiguration.RemovePlugins(basePath, meet, chat);
}

IResourceBuilder<ExecutableResource>? startPackages = null;

var clientBasePath = Path.Combine(basePath, "client");

if (!skipClient)
{
    var certDir = DevCertificateGenerator.EnsureCertificate(basePath);
    var crtPath = Path.Combine(certDir, DevCertificateGenerator.CrtFileName);

    startPackages = builder.AddJavaScriptApp("onlyoffice-client", clientBasePath, "start")
        .WithPnpm()
        .WithEnvironment("NODE_OPTIONS", $"--use-system-ca")
        .WithEnvironment("NODE_EXTRA_CA_CERTS", crtPath)
        .WithEnvironment("API_HOST", $"http://localhost:{HostPorts.Of(Constants.AppHostPort).ToString(CultureInfo.InvariantCulture)}");
}

if (storybook)
{
    builder.AddJavaScriptApp("onlyoffice-storybook", Path.Combine(clientBasePath, "libs", "ui-kit"), "storybook")
        .WithPnpm(false)
        .WithEnvironment("STORYBOOK_PROXY", "true")
        .WithEnvironment("BROWSER", "none");
}

// The letter and billing suites never go through the proxy - their clients call the services directly - and
// OpenResty mounts the client packages, which a server-only checkout does not have.
if (launchProfile is not ("notify-test" or "integration-test-billing"))
{
    // The router of a Monolith stack sends every service route to the one process.
    var isPreview = launchProfile == "preview" || isMonolithTest;
    // Only the integration-test router sets the CSP header from Redis: the suites test it through the proxy, while a
    // development browser keeps getting pages without one, as before. A test stand that starts no client process
    // (SKIP_CLIENT, as the test fixtures run it) has its router serve the pages from its own client server.
    var cspFromRedis = isIntegrationTest && !isMonolithTest;
    var openresty = NginxConfiguration.ConfigureOpenResty(builder, basePath, clientBasePath, startPackages, isDocker, isPreview,
        cspFromRedis, clientFromRouter: isIntegrationTest && startPackages == null, isCluster: isClusterTest);

    if (cspFromRedis)
    {
        connectionManager.WithCspRedis(openresty);
    }

    meetChat?.Route(openresty, meet, chat);

    playwright?.WaitFor(openresty);
}

if (HostPorts.FreePorts)
{
    // Which port of this run stands for which fixed one: the router is not on 8092 and the services are not on 50xx.
    Console.WriteLine("Host ports of this run (fixed -> used): "
        + string.Join(", ", HostPorts.Assigned.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key} -> {pair.Value}")));
}

await builder.Build().RunAsync();
