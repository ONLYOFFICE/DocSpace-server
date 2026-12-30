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

// The ports below are those a development run binds. A test run binds free ones in their place: the port a listener
// of the run uses is HostPorts.Of(<the constant>), which a host-side address a test profile builds goes through - the
// listener's own endpoint and every address of it the others are given. A port inside a container (the right-hand
// side of a published port, RESTY_HTTP_PORT, an address on the container network) stays the constant, and so does a
// proxied endpoint's port (MySQL, the forms PostgreSQL, the service containers of the docker mode): under the test
// fixture the testing builder replaces it with one of its own, while an AppHost started on its own with a test
// profile binds the constant. The resources no test
// profile starts - SsoAuth, the document agent, WebDav, the DocSpace MCP server, the Playwright UIs - listen on their
// constants whatever the run. A test run in the docker mode (Docker=true) does not take free ports: HostPorts.Of gives
// the constants (Program.cs), and only the testing builder's proxied ports differ.
public static class Constants
{
    public const int AppHostPort = 8092;
    public const int AppHostHttpsPort = 443;
    public const string AppHostHttpsHost = "docspace.dev.localhost";

    public const int RestyPort = 8092;
    public const int RestyHttpsPort = 443;
    public const int SsoAuthPort = 9834;
    public const int AiChatPort = 9837;
    public const int DocumentAgentPort = 9838;
    /// <summary>The port the agent image listens on inside its container (its Dockerfile's default).</summary>
    public const int AgentContainerPort = 8081;
    public const int WebDavPort = 1900;
    public const int IdentityRegistrationPort = 9090;
    public const int IdentityAuthorizationPort = 8080;

    /// <summary>The .NET identity service (common/services/ASC.Identity), see <see cref="IsDotNetIdentity(IConfiguration)"/>.</summary>
    public const int IdentityPort = 5028;

    /// <summary>
    /// Whether the identity service is the .NET one, started under the name of the Java registration container so
    /// the tests and the router reach it where they reached the container. IDENTITY_DYNAMODB=true adds a DynamoDB local
    /// for its client table on a SaaS stack (ProjectConfigurator.AddIdentityDynamoDb). IDENTITY_JAVA=true starts the two Java
    /// containers instead, for a run to compare with. Both flags are read from the AppHost's configuration, so an
    /// environment variable and an appsettings value of the AppHost set them alike.
    /// </summary>
    public static bool IsDotNetIdentity(IConfiguration configuration) => !IsOn(configuration, "IDENTITY_JAVA");

    /// <summary>
    /// Whether a flag of the AppHost is on. The AppHost does not reference ASC.Common, so the flag takes the values of
    /// <c>ConfigurationValueExtensions.ReadBool</c> here; any other value is off, with no warning, since the graph is
    /// built before the AppHost has a logger.
    /// </summary>
    public static bool IsOn(IConfiguration configuration, string key) =>
        configuration[key]?.Trim().ToLowerInvariant() is "true" or "1" or "yes" or "on";

    public const int PeoplePort = 5004;
    public const int FilesPort = 5007;
    public const int WebApiPort = 5000;
    public const int ApiSystemPort = 5010;
    public const int BackupPort = 5012;
    public const int WebstudioPort = 5003;
    public const int AiPort = 5157;
    public const int AiWorkerPort = 5154;
    public const int ClearEventsPort = 5027;
    public const int BackupWorkerPort = 5032;
    public const int FilesWorkerPort = 5009;
    public const int NotifyPort = 5005;
    public const int StudioNotifyPort = 5006;
    public const int OpensearchPort = 9200;
    public const int MySqlPort = 33306;
    public const int RedisPort = 6379;
    public const int RabbitMqPort = 5672;
    public const int DocSpaceMcpPort = 8000;
    public const int PlaywrightUiPort = 3333;
    public const int E2ETestsUiPort = 3334;

    public const int TelegramPort = 5050;
    public const int MonolithPort = 5027;

    // The hosts of the cluster profiles (integration-test-cluster, development-cluster): the Monolith started once per
    // role (core:hosting:roles). They take the ports of services these profiles do not start, and the socket host that
    // of Web.Studio, where the tests look for the hub.
    public const string ApiRole = "api";
    public const string FilesRole = "files";
    public const string SocketRole = "socket";
    public const string IdentityRole = "identity";
    public const string WorkerRole = "worker";
    public const string FilesWorkerRole = "files-worker";
    public const string BackupWorkerRole = "backup-worker";

    /// <summary>The resource of the host that runs <paramref name="role"/> in the cluster profiles.</summary>
    public static string RoleHost(string role) => "onlyoffice-role-" + role;

    private static readonly string[] _roles = [ApiRole, FilesRole, SocketRole, IdentityRole, WorkerRole, FilesWorkerRole, BackupWorkerRole];

    /// <summary>The setting of the AppHost that names the roles the cluster profiles run twice, see <see cref="CopiedRoles"/>.</summary>
    public const string ClusterCopiesKey = "CLUSTER_COPIES";

    /// <summary>The roles <paramref name="value"/> names, separated by commas; <c>all</c> stands for every role, no value for none.</summary>
    /// <exception cref="InvalidOperationException">A name is not a role: the run would test one copy and pass for a run with two.</exception>
    public static IReadOnlyCollection<string> CopiedRoles(string? value)
    {
        var names = (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.ToLowerInvariant()).Distinct().ToList();

        if (names is ["all"])
        {
            return _roles;
        }

        return names.Except(_roles).FirstOrDefault() is { } unknown
            ? throw new InvalidOperationException($"'{unknown}' is not a role to run twice: name some of {string.Join(", ", _roles)}, or all.")
            : names;
    }

    /// <summary>The second host of a role: its suffix in the resource and log names.</summary>
    public const string SecondCopySuffix = "-2";

    /// <summary>The key of the port of a role's second host; a test run binds a free one in its place (<see cref="HostPorts"/>).</summary>
    public static int SecondCopyPort(int port) => port + 50000;

    // Keep in sync with OPENRESTY_VERSION in
    // buildtools/install/docker/build/Dockerfile, so the dev router runs the
    // release the production router image is built from.
    public const string OpenRestyVersion = "1.31.1.1-2";

    public const int OtelCollectorGrpcPort = 4317;
    public const int OtelCollectorHttpPort = 4318;

    public const string HostDockerInternal = "host.docker.internal";
    public const string OpenRestyContainer = "onlyoffice-openresty";
    public const string EditorsContainer = "onlyoffice-editors";
    public const string OpensearchContainer = "opensearch";
    public const string OpensearchVersion = "3.5.0";

    // The built-in forms database (ConnectionStrings:formsAdmin): PostgreSQL with pg_cron, set up as a server shared
    // by portals of different owners needs it. The port keeps clear of a local PostgreSQL on 5432.
    public const string FormsPostgresContainer = "forms-postgres";
    public const string PostgresVersion = "17";
    public const int FormsPostgresPort = 35432;
    public const string FormsDatabase = "forms";
    public const string FormsAdminUser = "forms_admin";
    public const string DocSpaceMcpContainer = "onlyoffice-docspace-mcp";
    public const string DocumentAgentContainer = "onlyoffice-document-agent";
    public const string OtelCollectorContainer = "onlyoffice-otel-collector";

    public const string IdentityRegistrationContainer = "onlyoffice-identity-registration";
    public const string IdentityAuthorizationContainer = "onlyoffice-identity-authorization";

    // The DynamoDB local of the .NET identity service's client table (IDENTITY_DYNAMODB=true on a SaaS stack).
    public const string IdentityDynamoDbContainer = "onlyoffice-identity-dynamodb";
    public const string DynamoDbLocalVersion = "3.0.0";
    public const int DynamoDbLocalPort = 8000;

    // The Nextcloud the integration tests connect as third-party storage. The account is created by
    // the image on first start (SQLite, no volume), so every run begins with an empty one.
    public const string NextcloudContainer = "nextcloud";
    public const string NextcloudVersion = "33-apache";
    public const string NextcloudUser = "docspace";
    public const string NextcloudPassword = "docspace-tests";

    // Where the webhook tests run the WireMock they subscribe to, in the test process: on a loopback alias the
    // integration-test blacklist leaves open (ConnectionStringManager.AddBaseConfig) while 127.0.0.1 stays blocked.
    // The port is HostPorts.Of(WebhookReceiverPort), like every other one of a test run.
    public const int WebhookReceiverPort = 18089;
    public const string WebhookReceiverHost = "127.0.0.2";

    // The port of the webhook target of the Files suite (WebhookTarget there), on WebhookReceiverHost; the port is
    // HostPorts.Of(FilesWebhookTargetPort), like every other one of a test run.
    public const int FilesWebhookTargetPort = 18091;

    // Where the integration-test-billing profile points the billing, accounting and docscloud services
    // (ConnectionStringManager.UsePaymentServices): one WireMock the billing tests run in the test process, started
    // before the stack, since the services ask billing as soon as a portal is registered. Each path is the base URL
    // that service's client joins its routes to, so the three stay apart on the one server. The port is
    // HostPorts.Of(PaymentStubPort), like every other one of a test run.
    public const string PaymentStubHost = "127.0.0.1";
    public const int PaymentStubPort = 18090;
    public const string PaymentStubBillingPath = "/billing/api";
    public const string PaymentStubAccountingPath = "/accounting/api";
    public const string PaymentStubDocsCloudPath = "/docscloud/api/";

    // What the services of that profile are told about the payment services in place of what buildtools/config says:
    // the addresses, key, secret, region, default quota and the first accounting currency. A portal's payment key is
    // the region followed by the tenant id, which is how the stub tells the portals apart; a portal billing knows
    // nothing about falls back to the free startup quota rather than becoming unpaid. The other payment settings
    // (core:payment:test and :delay, the limits) still come from buildtools/config.
    public const string PaymentStubRegion = "stub-";
    public const string PaymentStubKey = "stub-key";
    public const string PaymentStubSecret = "stub-secret";
    public const int PaymentStubDefaultQuota = -3;

    // core:accounting:topupperiod of that profile: how often TopUpWalletService walks the portals with wallet settings.
    // The billing tests of what it does (LowBalanceWarningTests) wait for its next run, so it is seconds, not the
    // minute buildtools/config sets.
    public static TimeSpan PaymentStubTopUpPeriod { get; } = TimeSpan.FromSeconds(5);
    // The most bytes an uploaded migration backup may unpack to under the integration-test profile
    // (migration:maxExtractedSize, set in ProjectConfigurator). The test portals run on an unlimited quota, which sets
    // no limit of its own, so without it MigrationSizeLimitTests would have to unpack gigabytes to reach one.
    public const long MigrationTestMaxExtractedSize = 64L * 1024 * 1024;
    // migration:maxExtractedEntries of the same profile: the most entries such a backup may hold, low enough that
    // MigrationSizeLimitTests reach it with an archive of a few kilobytes.
    public const long MigrationTestMaxExtractedEntries = 1000;

    // files:oform:trustedUrl of the integration-test profiles (set in ProjectConfigurator), whatever buildtools/config
    // says: the template gallery tests of Files (FileCreateFromGalleryTests) check the file addresses against it, and
    // a buildtools/config without the key would switch the gallery off and answer them 404.
    public const string TemplateGalleryTrustedUrl = "https://static-oforms.onlyoffice.com/files/";

    // core:accounting:renewperiod of that profile: how often RenewSubscriptionService looks for wallet subscriptions
    // that are due, and - as core:accounting:renewadvance is not set - how long before its due date one is renewed.
    // The renewal tests (WalletRenewalTests) give a subscription a due date a few such periods ahead and wait for it.
    public static TimeSpan PaymentStubRenewPeriod { get; } = TimeSpan.FromSeconds(5);

    // The delivery schedule of the integration-test profile (webhooks:retryIntervals and webhooks:requestTimeout,
    // set in ConnectionStringManager.AddBaseConfig): WebhookTestRetryCount retries WebhookTestRetryInterval apart,
    // four attempts in all, instead of the production schedule of minutes to hours, and an attempt that gives up on a
    // silent target after WebhookTestRequestTimeout instead of 30 seconds. The delivery tests in ASC.Web.Api.Tests
    // (WebhookDeliveryTestBase) read the same values.
    public const int WebhookTestRetryCount = 3;
    public static TimeSpan WebhookTestRetryInterval { get; } = TimeSpan.FromMilliseconds(500);
    public static TimeSpan WebhookTestRequestTimeout { get; } = TimeSpan.FromSeconds(12);

    // webhooks:pollPeriod of the same profile: the sender looks for due retries this often instead of every 5 seconds.
    public static TimeSpan WebhookTestPollPeriod { get; } = TimeSpan.FromSeconds(1);

    // UrlValidator.DefaultBlacklist with 127.0.0.0/8 narrowed to 127.0.0.1/32: the receiver is reached as
    // WebhookReceiverHost, while localhost stays refused (bug 80980). A non-empty list replaces the default as a
    // whole, so a test in ASC.Web.Api.Tests (WebhookTestProfileTests) keeps the two in step.
    public static IReadOnlyList<string> WebhookTestBlacklist { get; } =
    [
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.1/32", "169.254.0.0/16", "172.16.0.0/12",
        "192.168.0.0/16", "::/128", "::1/128", "fc00::/8", "fd00::/8", "fe80::/10"
    ];

    // The services that get WebhookTestBlacklist: Web.Api checks the target of a subscription when it is saved, and
    // Web.Studio sends the deliveries. Every other UrlValidator caller of the profile keeps the default list, so the
    // SSRF tests of the other suites run against what production refuses. The Monolith of integration-test-monolith
    // hosts both, so there the list reaches every UrlValidator caller of the one process. In integration-test-cluster
    // the two are the hosts of the api and worker roles, and the list reaches everything else those run.
    public static IReadOnlyList<string> WebhookTestBlacklistServices { get; } =
    [
        ProjectConfigurator.GetProjectName<ASC_Web_Api>(), ProjectConfigurator.GetProjectName<ASC_Web_Studio>(),
        ProjectConfigurator.GetProjectName<ASC_Monolith>(), RoleHost(ApiRole), RoleHost(WorkerRole),
        RoleHost(ApiRole) + SecondCopySuffix, RoleHost(WorkerRole) + SecondCopySuffix
    ];
}
