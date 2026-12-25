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

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

using StackExchange.Redis;

#pragma warning disable ASPIREINTERACTION001

namespace ASC.AppHost.Configuration;

public record RedisConfig(string Host, string Port, string? Password = null);

public class ConnectionStringManager(IDistributedApplicationBuilder builder, string basePath)
{
    // The pool options production runs with (buildtools/config/appsettings.json), minus the character set: the
    // test databases are created by the migration runner and keep the server default.
    private const string MySqlPoolOptions = "Pooling=true;AutoEnlist=false;SSL Mode=none;AllowPublicKeyRetrieval=True;Connection Timeout=30;Maximum Pool Size=300;ConnectionReset=false";

    // The pool size and the connect timeout of MySqlPoolOptions; Npgsql keeps its own defaults otherwise.
    private const string PostgresPoolOptions = "Pooling=true;Maximum Pool Size=300;Timeout=30";

    private MySqlConnectionStringBuilder? MySqlConnectionStringBuilder { get; set; }

    // The main PostgreSQL database as Aspire hands it out (Host, Port, Username, Password, Database), for Identity.
    private DbConnectionStringBuilder? MainPostgresConnectionStringBuilder { get; set; }
    public Uri? RabbitMqUri { get; private set; }
    public RedisConfig? Redis { get; private set; }

    private IResourceBuilder<MySqlDatabaseResource>? MySqlDatabaseResource { get; set; }
    private IResourceBuilder<PostgresDatabaseResource>? MainPostgresDatabaseResource { get; set; }
    private IResourceBuilder<PostgresServerResource>? FormsPostgresResource { get; set; }
    private ReferenceExpression? FormsAdminConnectionString { get; set; }
    private IResourceBuilder<RabbitMQServerResource>? RabbitMqResource { get; set; }
    private IResourceBuilder<RedisResource>? RedisResource { get; set; }
    private int? RedisDatabase { get; set; }
    private bool BrokersForContainersOnly { get; set; }
    private IResourceBuilder<ProjectResource>? MigrateResource { get; set; }
    private IResourceBuilder<ContainerResource>? SchemaDumpResource { get; set; }
    private IResourceBuilder<ContainerResource>? EditorResource { get; set; }
    private IResourceBuilder<MailPitContainerResource>? MailResource { get; set; }
    private IResourceBuilder<ContainerResource>? OpensearchResource { get; set; }
    private bool WebhookTestSettings { get; set; }

    /// <summary>The editing-state volume of a development stack (<see cref="AddEditors"/>).</summary>
    public const string EditorsStateVolume = "docspace-editors-state";

    // how many conversions and builds the editors run at once
    private const int EditorsConverters = 4;

    // Set by UsePaymentServices: the stub the billing, accounting and docscloud services are pointed at, "" for none;
    // null leaves the services with whatever buildtools/config says.
    private string? PaymentServicesUrl { get; set; }

    private IResourceBuilder<ContainerResource>? McpResource { get; set; }
    private IResourceBuilder<ContainerResource>? OtelCollectorResource { get; set; }
    private IResourceBuilder<JavaScriptAppResource>? ApiTestResource { get; set; }
    private IResourceBuilder<JavaScriptAppResource>? E2ETestResource { get; set; }
    private Dictionary<string, string>? _parameters;

    public bool HasOtelCollector => OtelCollectorResource != null;

    /// <summary>Whether the main database was added on PostgreSQL (AddMainPostgres).</summary>
    public bool MainDatabaseOnPostgreSql => MainPostgresDatabaseResource != null;

    /// <summary>
    /// DbGate, RedisInsight, the OpenSearch dashboard and the RabbitMQ management UI together cost
    /// ~450 MiB of the Docker VM and nothing in the graph depends on them. They are on by default;
    /// DEV_TOOLS=false leaves them out when the memory matters more than the UIs.
    /// </summary>
    private bool DevTools => string.Compare(builder.Configuration["DEV_TOOLS"], "false", StringComparison.OrdinalIgnoreCase) != 0;


    /// <summary>
    /// In a test run on free ports (<see cref="HostPorts"/>) publishes the container's port on the host itself instead
    /// of behind Aspire's proxy, which every SQL statement, cache call and event would otherwise pass: the proxy took
    /// about one core of a whole run. The address is 127.0.0.1, not localhost: Docker publishes on IPv4 only, and
    /// Windows tries ::1 first, ~2 s per new connection. A development stack and the docker mode keep the proxy.
    /// </summary>
    private static IResourceBuilder<T> PublishDirectlyInTests<T>(IResourceBuilder<T> container, int defaultPort) where T : ContainerResource
    {
        if (!HostPorts.FreePorts)
        {
            return container;
        }

        return container.WithEndpoint("tcp", endpoint =>
        {
            endpoint.Port = HostPorts.Of(defaultPort);
            endpoint.IsProxied = false;
            endpoint.TargetHost = IPAddress.Loopback.ToString();
        });
    }

    public ConnectionStringManager AddMySql(bool withDbGate = false, bool withDataVolume = true, bool withTmpfs = false)
    {
        var mysqlRootPassword = builder.AddParameter("mysql-root-password", "root", secret: true);

        var mysqlResourceBuilder = builder.AddMySql("mysql", password: mysqlRootPassword)
            .WithEndpoint("tcp", endpoint => endpoint.Port = Constants.MySqlPort)
            // performance_schema alone holds ~220 MiB of a fresh mysql:9 (433 -> 211 MiB measured); the
            // buffer pool is pinned at the server default so the figure does not drift with the image.
            // Every service keeps a pool of its own (Maximum Pool Size in MySqlPoolOptions), and together they run past the
            // server default of 151 connections during a full run of the Files tests; 1000 is what the installers set.
            .WithArgs("--performance-schema=OFF", "--innodb-buffer-pool-size=128M", "--max_connections=1000");

        mysqlResourceBuilder = PublishDirectlyInTests(mysqlResourceBuilder, Constants.MySqlPort);

        // The datadir lives in exactly one place: a data volume when asked for, otherwise tmpfs when asked
        // for, otherwise the container's writable layer. The same flag drives the cap below, so a caller
        // passing both withDataVolume and withTmpfs gets the volume and keeps the cap.
        var datadirOnTmpfs = !withDataVolume && withTmpfs;

        if (withDataVolume)
        {
            mysqlResourceBuilder = mysqlResourceBuilder.WithDataVolume("docspace-mysql-data");
        }
        else if (datadirOnTmpfs)
        {
            // Keep the whole MySQL datadir in RAM: throwaway databases (integration tests) pay a lot
            // for InnoDB fsync-heavy init and migrations when the datadir sits on the virtualized
            // Docker Desktop disk. Data disappears with the container, which is fine without a volume.
            // For the same reason nothing is written for a recovery that never happens: no binary log, no flush and no
            // doublewrite per commit. Transactions, locks and isolation stay those of the default configuration.
            mysqlResourceBuilder = mysqlResourceBuilder
                .WithContainerRuntimeArgs("--tmpfs", "/var/lib/mysql")
                .WithArgs("--skip-log-bin", "--innodb-flush-log-at-trx-commit=0", "--innodb-doublewrite=OFF");
        }

        // The cap stays off the tmpfs variant: tmpfs pages are charged to the container's cgroup, so a cap
        // would count the datadir of every test portal and kill the server mid-run.
        if (!datadirOnTmpfs)
        {
            mysqlResourceBuilder = mysqlResourceBuilder.WithMemoryLimit(ContainerMemoryExtensions.MySqlLimit);
        }

        if (withDbGate && DevTools)
        {
            mysqlResourceBuilder = mysqlResourceBuilder.WithDbGate();
        }

        // Only the throwaway database of a test stack, whose server the dump container reaches by a port of its own.
        var isStandalone = string.Compare(builder.Configuration["APP_HOSTING_STANDALONE"], "true", StringComparison.OrdinalIgnoreCase) == 0;
        var mysqlImage = mysqlResourceBuilder.Resource.TryGetContainerImageName(out var imageName) ? imageName : null;
        var snapshot = datadirOnTmpfs && HostPorts.FreePorts && mysqlImage != null
            ? SchemaSnapshot.Find(basePath, new ASC_Migration_Runner().ProjectPath, mysqlImage, isStandalone)
            : null;
        // asked once: another run can write or remove the file while this one builds its graph
        var existingSnapshot = snapshot is { Exists: true } ? snapshot : null;

        if (existingSnapshot != null)
        {
            // the image loads it while it initializes the server, before the server is reachable
            mysqlResourceBuilder = mysqlResourceBuilder.WithInitFiles(existingSnapshot.FilePath);
        }

        MySqlDatabaseResource = mysqlResourceBuilder.AddDatabase("docspace");

        // The editors keep their own schema in this server instead of a bundled PostgreSQL (AddEditors).
        EditorResource?.WaitFor(mysqlResourceBuilder);

        builder.Eventing.Subscribe(MySqlDatabaseResource.Resource, async (ConnectionStringAvailableEvent _, CancellationToken ct) =>
        {
            var connectionString = await MySqlDatabaseResource.Resource.ConnectionStringExpression.GetValueAsync(ct).ConfigureAwait(false);
            if (connectionString != null && MySqlConnectionStringBuilder == null)
            {
                MySqlConnectionStringBuilder = new MySqlConnectionStringBuilder(connectionString);
            }
        });

        // with the database in the dump, the runner does not wait for the health check of it, seconds after the server's
        AddMigrate(MySqlDatabaseResource, "MySql", existingSnapshot != null ? mysqlResourceBuilder : MySqlDatabaseResource);

        if (snapshot != null && existingSnapshot == null)
        {
            AddSchemaDump(snapshot, mysqlImage!, mysqlRootPassword);
        }

        return this;
    }

    /// <summary>
    /// Whether the main database runs on PostgreSQL: <see cref="Constants.DbProviderKey"/> set to
    /// <see cref="Constants.PostgreSqlDbProvider"/>. Empty or <see cref="Constants.MySqlDbProvider"/> keeps MySQL; any
    /// other value stops the AppHost, since a typo would otherwise run the whole stack on the database not asked for.
    /// </summary>
    public static bool IsMainDatabaseOnPostgreSql(string? dbProvider)
    {
        if (string.IsNullOrWhiteSpace(dbProvider) || string.Equals(dbProvider, Constants.MySqlDbProvider, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.Equals(dbProvider, Constants.PostgreSqlDbProvider, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        throw new InvalidOperationException(
            $"{Constants.DbProviderKey}='{dbProvider}' is not a known database: use '{Constants.MySqlDbProvider}' (the default) or '{Constants.PostgreSqlDbProvider}'.");
    }

    /// <summary>The main database (ConnectionStrings:default) on MySQL or, with <paramref name="onPostgreSql"/>, on PostgreSQL.</summary>
    public ConnectionStringManager AddMainDatabase(bool onPostgreSql, bool withDbGate = false, bool withDataVolume = true, bool withTmpfs = false)
    {
        return onPostgreSql
            ? AddMainPostgres(withDbGate, withDataVolume, withTmpfs)
            : AddMySql(withDbGate, withDataVolume, withTmpfs);
    }

    /// <summary>
    /// The main database on PostgreSQL, a server of its own next to the forms one: the forms server is set up for the
    /// read-only roles of the portals (AddFormsPostgres), and the main schema would share its limits. The migration
    /// runner applies migrations/postgre; the services get the provider name with the connection string, over the
    /// MySQL entry of buildtools/config. The editors keep their bundled database (they read only MySQL settings from
    /// here); the Java identity containers get this database through AddIdentityEnv. Code of the services that is written for MySQL only
    /// fails on this stack (CLAUDE.md, Testing, lists what is known).
    /// </summary>
    public ConnectionStringManager AddMainPostgres(bool withDbGate = false, bool withDataVolume = true, bool withTmpfs = false)
    {
        var password = builder.AddParameter("postgres-password", "postgres", secret: true);

        // Every service keeps pools of its own, so the server default of 100 connections is raised. 500 is a guess: no
        // connection peak has been measured on PostgreSQL, and the pools (up to 300 each) could still reach past it.
        var postgresResourceBuilder = builder.AddPostgres(Constants.MainPostgresContainer, password: password, port: Constants.MainPostgresPort)
            .WithImageTag(Constants.PostgresVersion)
            .WithArgs("-c", "max_connections=500");

        // As for MySQL: a data volume when asked for, otherwise tmpfs when asked for, the cap only off tmpfs.
        var datadirOnTmpfs = !withDataVolume && withTmpfs;

        if (withDataVolume)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithDataVolume("docspace-postgres-data");
        }
        else if (datadirOnTmpfs)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithContainerRuntimeArgs("--tmpfs", "/var/lib/postgresql/data");
        }

        if (!datadirOnTmpfs)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithMemoryLimit(ContainerMemoryExtensions.PostgresLimit);
        }

        if (withDbGate && DevTools)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithDbGate();
        }

        // The same name as the MySQL database: the test fixtures ask for the connection string of "docspace".
        MainPostgresDatabaseResource = postgresResourceBuilder.AddDatabase("docspace");

        builder.Eventing.Subscribe(MainPostgresDatabaseResource.Resource, async (ConnectionStringAvailableEvent _, CancellationToken ct) =>
        {
            var connectionString = await MainPostgresDatabaseResource.Resource.ConnectionStringExpression.GetValueAsync(ct).ConfigureAwait(false);
            if (connectionString != null && MainPostgresConnectionStringBuilder == null)
            {
                MainPostgresConnectionStringBuilder = new DbConnectionStringBuilder { ConnectionString = connectionString };
            }
        });

        AddMigrate(MainPostgresDatabaseResource, "PostgreSql", MainPostgresDatabaseResource);

        return this;
    }

    // The runner applies the SaaS migrations of the provider, and the Standalone ones after them on a standalone stack.
    private void AddMigrate(IResourceBuilder<IResourceWithConnectionString> database, string provider, IResourceBuilder<IResource> waitFor)
    {
        var isStandalone = string.Compare(builder.Configuration["APP_HOSTING_STANDALONE"], "true", StringComparison.OrdinalIgnoreCase) == 0;

        MigrateResource = builder
            .AddProject<ASC_Migration_Runner>("migrate")
            .WithoutCliTelemetry()
            .WithReference(database)
            .WaitFor(waitFor)
            .WithEnvironment("provider", provider)
            .WithEnvironment("standalone", isStandalone ? "true" : "");
    }

    /// <summary>
    /// Dumps the migrated database for the next runs (<see cref="SchemaSnapshot"/>) before any service writes to it. The
    /// file appears under its final name only when it is complete. A dump that fails costs the next run its time, not
    /// this one its stack, so the command always ends well; a container that cannot be created at all, for instance
    /// when the runtime cannot mount the folder, still fails the services that wait for it.
    /// </summary>
    private void AddSchemaDump(SchemaSnapshot snapshot, string image, IResourceBuilder<ParameterResource> rootPassword)
    {
        var separator = image.LastIndexOf(':');

        SchemaDumpResource = builder
            .AddContainer("schema-dump", image[..separator], image[(separator + 1)..])
            .WithBindMount(snapshot.Directory, "/snapshot")
            .WithEnvironment("MYSQL_PWD", rootPassword)
            .WithEntrypoint("sh")
            .WithArgs("-c",
                $"f=/snapshot/{snapshot.FileName}; t=$f.$(hostname); " +
                $"mysqldump -h {Constants.HostDockerInternal} -P {HostPorts.Of(Constants.MySqlPort).ToString(CultureInfo.InvariantCulture)} -u root " +
                "--databases docspace --routines --triggers --events --skip-dump-date --set-gtid-purged=OFF > $t && mv $t $f || rm -f $t; exit 0")
            .WaitForCompletion(MigrateResource!);
    }

    /// <summary>
    /// The built-in forms database (ConnectionStrings:formsAdmin), set up as a server shared by portals of different
    /// owners needs it: DocSpace connects as the owner of the database rather than a superuser, as it does in
    /// production, and the read-only roles of the portals cannot load the server. The init script creates the owner
    /// and applies the steps that need a superuser; a query of a read-only role is ended after
    /// <paramref name="roQueryTimeoutSeconds"/>. The image runs the init script on an empty data directory only, so a
    /// change of the script or of the limit reaches a development stack after its volume docspace-forms-postgres-data
    /// is removed.
    /// </summary>
    public ConnectionStringManager AddFormsPostgres(bool withDbGate = false, bool withDataVolume = true, bool withTmpfs = false, int roQueryTimeoutSeconds = 60)
    {
        var superuserPassword = builder.AddParameter("forms-postgres-password", "postgres", secret: true);
        var adminPassword = builder.AddParameter("forms-admin-password", "forms", secret: true);
        var basePath = Path.Combine(builder.AppHostDirectory, "Dockerfiles", "postgres");

        // Steps 1 and 4 of the hardening: a role cannot lift temp_file_limit, and pg_cron ends the long queries of the
        // read-only roles. Its jobs run in background workers: a job that connects over TCP is refused by the password
        // authentication the image sets for every host. Each portal role keeps pools of its own in Files and Files.Worker,
        // so a test run registering dozens of portals a minute runs past the default 100 connections.
        var postgresResourceBuilder = builder.AddPostgres(Constants.FormsPostgresContainer, password: superuserPassword, port: Constants.FormsPostgresPort)
            .WithDockerfile(basePath)
            .WithImage("onlyoffice-postgres")
            .WithImageTag(Constants.PostgresVersion)
            .WithBuildArg("POSTGRES_VERSION", Constants.PostgresVersion)
            .WithArgs("-c", "temp_file_limit=1GB", "-c", "shared_preload_libraries=pg_cron", "-c", $"cron.database_name={Constants.FormsDatabase}",
                "-c", "cron.use_background_workers=on", "-c", "max_connections=300")
            .WithEnvironment("POSTGRES_DB", Constants.FormsDatabase)
            .WithEnvironment("FORMS_ADMIN_USER", Constants.FormsAdminUser)
            .WithEnvironment("FORMS_ADMIN_PASSWORD", adminPassword)
            .WithEnvironment("FORMS_RO_TIMEOUT", roQueryTimeoutSeconds.ToString())
            // pg_cron takes an interval of 1 to 59 seconds; a longer one fails the init script and the container.
            .WithEnvironment("FORMS_RO_CHECK", Math.Clamp(roQueryTimeoutSeconds / 2, 1, 59).ToString())
            .WithInitFiles(Path.Combine(basePath, "init"));

        // As for MySQL: a data volume when asked for, otherwise tmpfs when asked for, the cap only off tmpfs.
        var datadirOnTmpfs = !withDataVolume && withTmpfs;

        if (withDataVolume)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithDataVolume("docspace-forms-postgres-data");
        }
        else if (datadirOnTmpfs)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithContainerRuntimeArgs("--tmpfs", "/var/lib/postgresql/data");
        }

        if (!datadirOnTmpfs)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithMemoryLimit(ContainerMemoryExtensions.PostgresLimit);
        }

        if (withDbGate && DevTools)
        {
            postgresResourceBuilder = postgresResourceBuilder.WithDbGate();
        }

        FormsPostgresResource = postgresResourceBuilder;

        // The database the image creates from POSTGRES_DB, as its owner: the later keys win over the superuser's.
        FormsAdminConnectionString = ReferenceExpression.Create(
            $"{postgresResourceBuilder.Resource};Database={Constants.FormsDatabase};Username={Constants.FormsAdminUser};Password={adminPassword.Resource}");

        return this;
    }

    public ConnectionStringManager AddRabbitMq(bool withManagementPlugin = true)
    {
        RabbitMqResource = builder
            .AddRabbitMQ("messaging");

        RabbitMqResource = PublishDirectlyInTests(RabbitMqResource, Constants.RabbitMqPort);

        if (withManagementPlugin && DevTools)
        {
            // Enabling the plugin at boot costs a few seconds and memory, and nothing opens the UI
            // during an integration-test run — so that profile asks for the plain image instead.
            RabbitMqResource = RabbitMqResource.WithManagementPlugin();
        }

        EditorResource?.WaitFor(RabbitMqResource);

        builder.Eventing.Subscribe(RabbitMqResource.Resource, async (ConnectionStringAvailableEvent _, CancellationToken ct) =>
        {
            var connectionString = await RabbitMqResource.Resource.ConnectionStringExpression.GetValueAsync(ct).ConfigureAwait(false);
            if (connectionString != null && RabbitMqUri == null && Uri.IsWellFormedUriString(connectionString, UriKind.Absolute))
            {
                RabbitMqUri = new Uri(connectionString);
            }
        });

        return this;
    }

    /// <param name="withRedisInsight">Adds the RedisInsight UI.</param>
    /// <param name="database">The database of the services; null leaves the one of buildtools/config. The test profiles
    /// pass 0, the one the tests read.</param>
    public ConnectionStringManager AddRedis(bool withRedisInsight = false, int? database = null)
    {
        RedisDatabase = database;

#pragma warning disable ASPIRECERTIFICATES001
        RedisResource = builder
            .AddRedis("cache")
            .WithClearCommand()
            .WithPassword(null)
            .WithoutHttpsCertificate();
#pragma warning restore ASPIRECERTIFICATES001

        RedisResource = PublishDirectlyInTests(RedisResource, Constants.RedisPort);

        if (withRedisInsight && DevTools)
        {
            RedisResource = RedisResource.WithRedisInsight();
        }

        EditorResource?.WaitFor(RedisResource);

        builder.Eventing.Subscribe(RedisResource.Resource, async (ConnectionStringAvailableEvent _, CancellationToken ct) =>
        {
            var connectionString = await RedisResource.Resource.ConnectionStringExpression.GetValueAsync(ct).ConfigureAwait(false);
            if (connectionString != null && Redis == null)
            {
                var hostAndPassword = connectionString.Split(',');
                var splitted = hostAndPassword[0].Split(':');
                if (splitted.Length == 2)
                {
                    string? password = null;
                    if (hostAndPassword.Length > 1)
                    {
                        var splittedHostAndPassword = hostAndPassword[1].Split('=');
                        if (splittedHostAndPassword.Length == 2)
                        {
                            password = splittedHostAndPassword[1];
                        }
                    }
                    Redis = new RedisConfig(splitted[0], splitted[1], password);
                }
            }
        });

        return this;
    }

    /// <summary>
    /// Points the CSP block of the router's own conf.d copy (<see cref="NginxConfiguration.ConfigureOpenResty"/> with
    /// cspFromRedis) at this run's Redis: the published port, with localhost swapped for host.docker.internal, as the
    /// editors reach it. The router waits for Redis, so the address is known when its start command runs. Called
    /// before <see cref="AddRedis"/>, it throws: the router's start would otherwise stop on the empty address.
    /// </summary>
    public ConnectionStringManager WithCspRedis(IResourceBuilder<ContainerResource> router)
    {
        if (RedisResource == null)
        {
            throw new InvalidOperationException("The router's CSP block needs Redis: call AddRedis before WithCspRedis.");
        }

        router
            .WithEnvironment(NginxConfiguration.CspRedisHostVariable, () => SubstituteLocalhost(Redis?.Host) ?? string.Empty)
            .WithEnvironment(NginxConfiguration.CspRedisPortVariable, () => Redis?.Port ?? string.Empty)
            .WaitFor(RedisResource);

        return this;
    }

    public ConnectionStringManager AddOpenTelemetryCollector()
    {
        var configPath = Path.Combine(basePath, "server", "common", "ASC.AppHost", "Configuration", "otel-collector-config.yaml");
        var logsPath = Path.Combine(basePath, "Logs");

        Directory.CreateDirectory(Path.Combine(logsPath, "otel"));

        OtelCollectorResource = builder
            .AddContainer(Constants.OtelCollectorContainer, "otel/opentelemetry-collector-contrib")
            .WithImageTag("latest")
            .WithBindMount(configPath, "/etc/otelcol-contrib/config.yaml")
            .WithBindMount(logsPath, "/logs")
            .WithArgs("--config=/etc/otelcol-contrib/config.yaml")
            .WithHttpEndpoint(port: HostPorts.Of(Constants.OtelCollectorGrpcPort), targetPort: Constants.OtelCollectorGrpcPort, name: "otlp-grpc", isProxied: false)
            .WithHttpEndpoint(port: HostPorts.Of(Constants.OtelCollectorHttpPort), targetPort: Constants.OtelCollectorHttpPort, name: "otlp-http", isProxied: false);

        return this;
    }

    public ConnectionStringManager AddMcpServer(bool withMcpInspector = false)
    {
        McpResource = builder
            .AddContainer(Constants.DocSpaceMcpContainer, "onlyoffice/docspace-mcp")
            .WithEnvironment("DOCSPACE_INTERNAL", "true")
            .WithEnvironment("DOCSPACE_TRANSPORT", "http")
            .WithEnvironment("DOCSPACE_HOST", "0.0.0.0")
            .WithEnvironment("DOCSPACE_PORT", Constants.DocSpaceMcpPort.ToString())
            .WithHttpEndpoint(Constants.DocSpaceMcpPort, Constants.DocSpaceMcpPort);

        if (withMcpInspector)
        {
            WithMcpInspector(McpResource);
        }

        AddWaitFor(McpResource, includeFormsPostgres: false);

        return this;
    }

    private IResourceBuilder<McpInspectorResource> WithMcpInspector(IResourceBuilder<ContainerResource> mcp) => mcp
        .ApplicationBuilder.AddMcpInspector("mcp-inspector")
        .WithMcpServer(mcp)
        .WithParentRelationship(mcp)
        .WaitFor(mcp)
        .WithUrls(x =>
        {
            x.Urls[0].DisplayText = "Inspector";
        });


    /// <summary>
    /// Document Server. A test run takes the developer edition 10.0.5.1 unless APP_EDITION or APP_EDITOR_VERSION say
    /// otherwise: the submission of a form with roles needs 10.0.5, and the community edition has none yet (2026-12-19).
    /// Only the image changes: the services read APP_EDITION themselves. A development stack takes the latest
    /// community image.
    /// </summary>
    /// <param name="stateVolume">
    /// The named volume of the editing state (see below); <c>null</c> keeps the image's anonymous volume, which goes
    /// with the container. A test run passes <c>null</c>: its database lives only as long as the run, so there is no
    /// state to keep, and two runs, or a run and a development stack, never share the cached files of their documents.
    /// </param>
    /// <param name="testRun">The stack of a test run: see above, and the image with the fonts prebuilt (see below).</param>
    public ConnectionStringManager AddEditors(string? stateVolume = EditorsStateVolume, bool testRun = false)
    {
        var forTesting = builder.Configuration["APP_EDITOR_TEST"] == "true";
        var edition = builder.Configuration["APP_EDITION"];
        var version = builder.Configuration["APP_EDITOR_VERSION"];

        if (testRun && !forTesting && string.IsNullOrEmpty(edition) && string.IsNullOrEmpty(version))
        {
            edition = "developer";
            version = "10.0.5.1";
        }

        var image = edition switch
        {
            "enterprise" => forTesting ? "onlyoffice/4testing-documentserver-ee" : "onlyoffice/documentserver-ee",
            "developer" => forTesting ? "onlyoffice/4testing-documentserver-de" : "onlyoffice/documentserver-de",
            _ => forTesting ? "onlyoffice/4testing-documentserver" : "onlyoffice/documentserver"
        };

        var tag = string.IsNullOrEmpty(version) ? "latest" : version;

        // Password of the editors' Admin Panel (/ds-vpath/admin). Generated once, kept in the AppHost user secrets
        // and shown under Parameters in the dashboard. The panel's own rules: 8+ chars, a digit, an uppercase letter
        // and a special character.
        var adminPanelPassword = builder.AddParameter("editors-admin-password",
            new GenerateParameterDefault { MinLength = 16, MinLower = 1, MinUpper = 1, MinNumeric = 1, MinSpecial = 1 },
            secret: true, persist: true);

        // The image regenerates AllFonts.js and the font thumbnails on every start (~30-100 s depending on the
        // version) and restarts its converter afterwards; until then a conversion is slow and a builder script waits.
        // A development stack keeps that: custom fonts may be mounted into it. A test run has none, so it starts an
        // image built from this one with the generation done at build time (Dockerfiles/editors-fonts) and tells the
        // start script to skip it. The script generates anyway when AllFonts.js is missing, so an image that lost
        // the files costs time, not correctness.
        var editors = testRun
            ? builder
                .AddDockerfile(Constants.EditorsContainer, Path.Combine(builder.AppHostDirectory, "Dockerfiles", "editors-fonts"))
                // a name of its own: without one every start tags the build anew
                .WithImage("onlyoffice-editors-fonts")
                .WithImageTag($"{image[(image.LastIndexOf('/') + 1)..]}-{tag}")
                .WithBuildArg("EDITORS_IMAGE", $"{image}:{tag}")
                .WithEnvironment("GENERATE_FONTS", "false")
            : builder.AddContainer(Constants.EditorsContainer, image, tag);

        EditorResource = editors
            //TODO:get from config or set for the rest projects
            .WithEnvironment("JWT_ENABLED", "true")
            .WithEnvironment("JWT_SECRET", "secret")
            .WithEnvironment("JWT_HEADER", "AuthorizationJwt")
            .WithEnvironment("ADMINPANEL_PASSWORD", adminPanelPassword)
            .WithBindMount(Path.Combine(basePath, "Data"), "/var/www/onlyoffice/Data")
            // The Admin Panel has no first administrator until `documentserver-admin` creates one, and the CLI needs
            // the configuration the image's entrypoint writes at startup - so it runs in the background once
            // supervisor reports the panel running. reset-admin-password on later starts keeps the parameter the
            // source of truth (the hash lives in the bind-mounted Data/runtime.json). Editions without the panel
            // (community image) skip it.
            // A submitted form is signed by the document service (DocumentBuilderFormFiller.SignAsync), which signs
            // with the key store at Data/signing-keystore.p12 and fails the build without one. The image ships none,
            // so a self-signed key store without a password is made once in the bind-mounted Data folder; an image
            // without openssl skips it. Its owner is set on every start: the editions run the service under different user
            // ids (100 in the community image, 104 in the developer one, 10.0.5.1), so a key store made under one of them
            // could not be read under the other and every signed build failed.
            // The paid editions run a converter per CPU ("maxprocesscount" is a share of them, rounded up), 24 of them on
            // a 24-CPU machine, which do not fit in EditorsLimit: the service was killed at the start. The share is cut to
            // EditorsConverters; a machine with no more CPUs than that keeps its own number.
            .WithEntrypoint("/bin/bash")
            .WithArgs("-c",
                "k=/var/www/onlyoffice/Data/signing-keystore.p12; " +
                "if [ ! -s \"$k\" ] && command -v openssl >/dev/null; then t=$(mktemp -d) && " +
                "openssl req -x509 -newkey rsa:2048 -nodes -keyout \"$t/k.pem\" -out \"$t/c.pem\" -days 3650 -subj '/CN=DocSpace development signing' >/dev/null 2>&1 && " +
                "openssl pkcs12 -export -inkey \"$t/k.pem\" -in \"$t/c.pem\" -out \"$k\" -passout pass:; rm -rf \"$t\"; fi; " +
                "if [ -s \"$k\" ]; then chown ds:ds \"$k\" && chmod 600 \"$k\"; fi; " +
                $"n=$(nproc); if [ \"$n\" -gt {EditorsConverters} ]; then " +
                $"s=$(awk -v n=\"$n\" 'BEGIN {{ print ({EditorsConverters} - 0.5) / n }}'); " +
                "sed -i -E \"s/(\\\"maxprocesscount\\\": )[0-9.]+/\\1$s/\" /etc/onlyoffice/documentserver/default.json; fi; " +
                "( command -v documentserver-admin >/dev/null || exit 0; " +
                "for i in $(seq 150); do supervisorctl status ds:adminpanel 2>/dev/null | grep -q RUNNING && break; sleep 2; done; " +
                "f=$(mktemp) && chmod 644 \"$f\" && printf '%s' \"$ADMINPANEL_PASSWORD\" > \"$f\"; " +
                "if grep -q passwordHash /var/www/onlyoffice/Data/runtime.json 2>/dev/null; then cmd=reset-admin-password; else cmd=create-admin; fi; " +
                "documentserver-admin $cmd --password-file \"$f\" </dev/null; rm -f \"$f\" ) & " +
                "exec /app/ds/run-document-server.sh")
            .WithResetAdminPasswordCommand(adminPanelPassword, builder.Configuration["ASPIRE_CONTAINER_RUNTIME"] ?? "docker")
            // Give the document service time to finish the saves in flight before the container is killed -
            // the production compose uses the same 60 s stop_grace_period.
            .WithContainerRuntimeArgs("--stop-timeout", "60")
            .WithMemoryLimit(ContainerMemoryExtensions.EditorsLimit);

        // Editing state has two halves that must survive a restart together: the task_result/doc_changes
        // rows (in the AppHost MySQL since the external-DB change above, so they persist) and the cached
        // document files under /var/lib/onlyoffice (an anonymous volume on the image, so a new container
        // starts without them). Rows without files made every document that was open at shutdown fail
        // to reopen and get re-saved damaged (2026-10-09). Production mounts the same path as ds_state
        // (buildtools/install/docker/ds.yml); the name carries no tag because the data is not version-bound.
        if (stateVolume is not null)
        {
            EditorResource.WithVolume(stateVolume, "/var/lib/onlyoffice");
        }

        // The image bundles its own PostgreSQL, RabbitMQ and Redis and starts each one only when the matching
        // host still says "localhost" after the environment is read. Pointing them at the AppHost's own
        // containers drops the bundled broker (~120 MiB) and database (~80 MiB) from the editors container.
        // The values resolve at start time: AddEditors runs before AddMySql/AddRabbitMq/AddRedis (see
        // Program.cs), so the resources do not exist yet here, and a profile without one of them (preview has
        // no RabbitMQ or Redis) sends an empty value, which the script treats as unset and falls back to the
        // bundled service. The editors container reaches the others the way Identity does: through the
        // published host port, with localhost swapped for host.docker.internal.
        // The schema is the image's own business: with DB_TYPE=mysql it runs CREATE DATABASE IF NOT EXISTS
        // and its createdb.sql as DB_USER, hence root. Those resources add a WaitFor on the editors in turn.
        EditorResource
            .WithEnvironment("DB_TYPE", () => MySqlConnectionStringBuilder != null ? "mysql" : string.Empty)
            .WithEnvironment("DB_HOST", () => MySqlConnectionStringBuilder != null ? SubstituteLocalhost(MySqlConnectionStringBuilder.Server) ?? string.Empty : string.Empty)
            .WithEnvironment("DB_PORT", () => MySqlConnectionStringBuilder?.Port.ToString() ?? string.Empty)
            .WithEnvironment("DB_NAME", () => MySqlConnectionStringBuilder != null ? "onlyoffice" : string.Empty)
            .WithEnvironment("DB_USER", () => MySqlConnectionStringBuilder?.UserID ?? string.Empty)
            .WithEnvironment("DB_PWD", () => MySqlConnectionStringBuilder?.Password ?? string.Empty)
            .WithEnvironment("AMQP_URI", () => RabbitMqUri != null ? SubstituteLocalhost(RabbitMqUri.ToString()) ?? string.Empty : string.Empty)
            .WithEnvironment("REDIS_SERVER_HOST", () => SubstituteLocalhost(Redis?.Host) ?? string.Empty)
            .WithEnvironment("REDIS_SERVER_PORT", () => Redis?.Port ?? string.Empty)
            .WithEnvironment("REDIS_SERVER_PASS", () => Redis?.Password ?? string.Empty);

        return this;
    }

    // The plugins of the OpenSearch distribution no service calls, dependents before what they extend. Kept: the
    // attachment processor of the content index, knn and neural-search of the vector and hybrid search with ml-commons
    // and job-scheduler they need.
    private static readonly string[] _opensearchPluginsUnusedInTests =
    [
        "opensearch-skills", "opensearch-flow-framework", "opensearch-search-relevance", "opensearch-security-analytics",
        "opensearch-alerting", "opensearch-anomaly-detection", "opensearch-index-management", "opensearch-reports-scheduler",
        "opensearch-notifications", "opensearch-notifications-core", "opensearch-observability", "opensearch-ltr",
        "opensearch-sql", "opensearch-geospatial", "opensearch-asynchronous-search", "opensearch-cross-cluster-replication",
        "opensearch-performance-analyzer", "opensearch-ubi", "query-insights", "opensearch-system-templates",
        "opensearch-security", "opensearch-custom-codecs"
    ];

    public ConnectionStringManager AddOpensearch(bool withDashboard = true, bool withDataVolume = true, bool? isProxied = null)
    {
        var dockerfileContext = Path.Combine(builder.AppHostDirectory, "Dockerfiles", "opensearch");

        OpensearchResource = builder
            .AddDockerfile(Constants.OpensearchContainer, dockerfileContext)
            .WithImage("onlyoffice-opensearch")
            .WithBuildArg("OPENSEARCH_VERSION", Constants.OpensearchVersion)
            .WithHttpEndpoint(port: HostPorts.Of(Constants.OpensearchPort), targetPort: Constants.OpensearchPort, name: "http", isProxied: isProxied)
            .WithEnvironment("DISABLE_INSTALL_DEMO_CONFIG", "true")
            .WithEnvironment("discovery.type", "single-node")
            .WithMemoryLimit(ContainerMemoryExtensions.OpensearchLimit);

        // Only the test runs go without the volume. Their image keeps only the plugins the services call, under a tag of
        // its own, so the image of a development stand with its data and its dashboard stays the full distribution: the
        // 22 others held 56 MB of live heap, 60 MB of metaspace and 40 threads at rest (123 against 67 MB of heap, 3.5.0
        // with a 512 MB heap, measured 2026-12-21). The security plugin goes with them, and so does its setting, which a
        // node without the plugin refuses to start with.
        OpensearchResource = withDataVolume
            ? OpensearchResource
                .WithImageTag(Constants.OpensearchVersion)
                .WithEnvironment("plugins.security.disabled", "true")
            : OpensearchResource
                .WithImageTag($"{Constants.OpensearchVersion}-tests")
                .WithBuildArg("REMOVE_PLUGINS", string.Join(' ', _opensearchPluginsUnusedInTests));

        // The test runs share the host with the whole stack, and the container has no CPU limit, so OpenSearch sized its
        // thread pools and the JVM its GC threads by all the processors of the host (24 on the machine measured). The
        // OpenSearch documentation sets node.processors for such a node; ActiveProcessorCount sets the count the JVM
        // reports, which node.processors defaults to and the GC uses too. Four processors match the four lanes of the
        // index events. MALLOC_ARENA_MAX bounds the glibc arenas of the native code. Measured at rest on the 3.5.0-tests
        // image, 512 MB heap, 2026-12-21: four processors 60 -> 42 threads, GC memory 79 -> 51 MB, RSS 894 -> 866 MB;
        // two arenas RSS 894 -> 850 MB.
        OpensearchResource = withDataVolume
            ? OpensearchResource
                .WithEnvironment("OPENSEARCH_JAVA_OPTS", ContainerMemoryExtensions.OpensearchJavaOptions)
            : OpensearchResource
                .WithEnvironment("OPENSEARCH_JAVA_OPTS", $"{ContainerMemoryExtensions.OpensearchJavaOptions} -XX:ActiveProcessorCount=4")
                .WithEnvironment("MALLOC_ARENA_MAX", "2");

        if (!withDataVolume)
        {
            // The test runs index thousands of entries within seconds, and the breaker
            // counts the garbage the JVM has not collected yet: at 486 MB of the 512 MB heap OpenSearch answered 429, so
            // the index lost entries and a form report its responses (167 refusals in one run of 13 test classes,
            // 2026-12-20). Without the real usage only the memory the requests reserve is counted.
            OpensearchResource = OpensearchResource
                .WithEnvironment("indices.breaker.total.use_real_memory", "false");
        }

        if (withDataVolume)
        {
            OpensearchResource = OpensearchResource
                .WithVolume("docspace-opensearch-data", "/usr/share/opensearch/data");
        }

        if (withDashboard && DevTools)
        {
            builder.AddContainer("opensearch-dashboard", "opensearchproject/opensearch-dashboards", "2")
                .WithHttpEndpoint(targetPort: 5601)
                .WithEnvironment("OPENSEARCH_HOSTS", $"http://{Constants.OpensearchContainer}:{Constants.OpensearchPort.ToString()}")
                .WithEnvironment("DISABLE_SECURITY_DASHBOARDS_PLUGIN", "true");
        }

        return this;
    }

    /// <summary>
    /// A Nextcloud with one ready account, for the tests that connect a WebDAV storage to a room.
    /// It installs itself on first start from the environment below, and the mounted config turns
    /// off the brute-force and rate-limit protection: the credential tests send wrong passwords on
    /// purpose, and the throttling those trigger would otherwise outlast the portal's third-party
    /// request timeout.
    /// </summary>
    public ConnectionStringManager AddNextcloud()
    {
        var configPath = Path.Combine(builder.AppHostDirectory, "Dockerfiles", "nextcloud", "docspace.config.php");

        builder.AddContainer(Constants.NextcloudContainer, "nextcloud", Constants.NextcloudVersion)
            .WithHttpEndpoint(targetPort: 80, name: "http")
            .WithEnvironment("NEXTCLOUD_ADMIN_USER", Constants.NextcloudUser)
            .WithEnvironment("NEXTCLOUD_ADMIN_PASSWORD", Constants.NextcloudPassword)
            .WithEnvironment("SQLITE_DATABASE", "nextcloud")
            .WithEnvironment("NEXTCLOUD_TRUSTED_DOMAINS", $"localhost 127.0.0.1 {Constants.HostDockerInternal}")
            // The image copies /usr/src/nextcloud/config/*.config.php into the live config on install.
            .WithBindMount(configPath, "/usr/src/nextcloud/config/docspace.config.php", isReadOnly: true)
            .WithHttpHealthCheck("/status.php");

        return this;
    }

    public ConnectionStringManager AddMailPit()
    {
        // --max: MailPit keeps 500 messages by default and prunes every minute. A full letter-test
        // sweep delivers a couple of thousand, so the default would drop letters mid-run.
        MailResource = builder.AddMailPit("mailpit")
            .WithArgs("--smtp-disable-rdns", "--max", "10000");

        return this;
    }

    /// <summary>
    /// Switches the services to the test webhook settings in <see cref="AddBaseConfig{T}"/>: a blacklist the
    /// receiver of the webhook tests passes (a WireMock in the test process, on
    /// <see cref="Constants.WebhookReceiverHost"/>) and short retry intervals.
    /// </summary>
    public ConnectionStringManager UseWebhookTestSettings()
    {
        WebhookTestSettings = true;

        return this;
    }

    /// <summary>
    /// Keeps the stack's Redis and RabbitMQ for its containers (the identity services cannot start without them) and
    /// gives them to no .NET service: each runs as it does with <c>Redis:Enabled</c> and <c>RabbitMQ:Enabled</c> off.
    /// </summary>
    public ConnectionStringManager KeepBrokersFromServices()
    {
        BrokersForContainersOnly = true;

        return this;
    }

    /// <summary>
    /// Gives every service the billing, accounting and docscloud addresses in <see cref="AddBaseConfig{T}"/>, in place
    /// of the ones in <c>buildtools/config/appsettings.json</c>, so a test run never depends on that file - a
    /// developer's copy may point at a real payment service. Without <paramref name="stubUrl"/> the services get no
    /// address and report the tariff service as not configured.
    /// </summary>
    public ConnectionStringManager UsePaymentServices(string? stubUrl = null)
    {
        PaymentServicesUrl = stubUrl ?? string.Empty;

        return this;
    }

    public ConnectionStringManager AddApiTest()
    {
        var docspaceOwnerEmail = builder.Configuration["OWNER_EMAIL"] ?? "test@example.com";
        var coreMachineKey = builder.Configuration["core:machinekey"] ?? "test-machine-key";

        var playwrightTestsPath = Path.Combine(basePath, "tests", "api-tests");

        var currentBugId = builder.Configuration["BUG_ID"];

        ApiTestResource = builder
            .AddJavaScriptApp("tests-api", playwrightTestsPath, "test")
            .WithNpm()
            .WithEnvironment("MACHINEKEY", coreMachineKey)
            .WithEnvironment("PKEY", "PKEY")
            .WithEnvironment("LOCAL_PORTAL_DOMAIN", $"127.0.0.1:{HostPorts.Of(Constants.AppHostPort).ToString(CultureInfo.InvariantCulture)}")
            .WithEnvironment("DOCSPACE_OWNER_EMAIL", docspaceOwnerEmail)
            .WithExplicitStart();

        if (!string.IsNullOrEmpty(currentBugId))
        {
            ApiTestResource.WithArgs("--", "--grep", $"BUG {currentBugId}");
        }

        ApiTestResource.WithCommand(
            name: "run-ui",
            displayName: "Run UI",
            executeCommand: async context =>
            {
                var commandService = context.Services
                    .GetRequiredService<ResourceCommandService>();

                ApiTestResource
                    .WithHttpEndpoint(Constants.PlaywrightUiPort, Constants.PlaywrightUiPort, "playwright-ui", isProxied: false)
                    .WithArgs("--", "--ui", "--ui-host", "0.0.0.0", "--ui-port", Constants.PlaywrightUiPort.ToString());

                await commandService.ExecuteCommandAsync(
                    resourceId: context.ResourceName,
                    commandName: "resource-start",
                    cancellationToken: context.CancellationToken);

                return CommandResults.Success();
            },
            commandOptions: new CommandOptions
            {
                IconName = "TestBeaker",
                IconVariant = IconVariant.Filled,
                Description = "Restart tests with a specific BUG ID filter"
            }
        );

        ApiTestResource.WithCommand(
            name: "run-with-bug-id",
            displayName: "Run with BUG ID",
            executeCommand: async context =>
            {
                var interactionService = context.Services.GetRequiredService<IInteractionService>();
                var commandService = context.Services.GetRequiredService<ResourceCommandService>();

                var result = await interactionService.PromptInputAsync(
                    title: "Enter BUG ID",
                    message : "Provide the BUG ID to run specific tests (e.g., 12345)",
                    input: new InteractionInput
                    {
                        InputType = InputType.Text,
                        Name = "BUG ID",
                        Placeholder = "Enter BUG ID number",
                        Value = currentBugId ?? ""
                    },
                    cancellationToken: context.CancellationToken);

                if (result.Canceled)
                {
                    return CommandResults.Success();
                }

                var bugId = result.Data.Value?.Trim();

                await commandService.ExecuteCommandAsync(
                    resourceId: context.ResourceName,
                    commandName: "stop",
                    cancellationToken: context.CancellationToken);

                await Task.Delay(500, context.CancellationToken);

                ApiTestResource
                    .WithArgs(c=> c.Args.Clear());

                if (!string.IsNullOrEmpty(bugId))
                {
                    ApiTestResource.WithArgs("run", "test", "--", "--grep", $"BUG {bugId}");
                }
                else
                {
                    ApiTestResource.WithArgs("run", "test");
                }

                await commandService.ExecuteCommandAsync(
                    resourceId: context.ResourceName,
                    commandName: "resource-start",
                    cancellationToken: context.CancellationToken);

                return CommandResults.Success();
            },
            commandOptions: new CommandOptions
            {
                IconName = "TestBeaker",
                IconVariant = IconVariant.Filled,
                Description = "Restart tests with a specific BUG ID filter"
            });

        _parameters = new Dictionary<string, string>
        {
            { "web:autotest:secret-email", docspaceOwnerEmail },
            { "core:machinekey", coreMachineKey },
            { "auth:allowskip:default", true.ToString() },
            { "auth:allowskip:registerportal", true.ToString() }
        };

        return this;
    }

    public ConnectionStringManager AllowPortalRegistration()
    {
        var docspaceOwnerEmail = builder.Configuration["OWNER_EMAIL"] ?? "test@example.com";

        _parameters ??= new Dictionary<string, string>();
        _parameters["auth:allowskip:registerportal"] = true.ToString();

        // Treat the test owner address as an autotest email so that ApiSystem skips
        // registration rate-limiting and recaptcha when every test creates its own portal.
        _parameters["web:autotest:secret-email"] = docspaceOwnerEmail;

        return this;
    }

    public ConnectionStringManager AddE2ETest()
    {
        var docspaceOwnerEmail = builder.Configuration["OWNER_EMAIL"] ?? "test@example.com";
        var coreMachineKey = builder.Configuration["core:machinekey"] ?? "test-machine-key";

        var playwrightTestsPath = Path.Combine(basePath, "tests", "e2e-tests");

        E2ETestResource = builder
            .AddJavaScriptApp("tests-e2e", playwrightTestsPath, "testUI")
            .WithNpm()
            .WithEnvironment("MACHINEKEY", coreMachineKey)
            .WithEnvironment("PKEY", "PKEY")
            .WithEnvironment("LOCAL_PORTAL_DOMAIN", $"127.0.0.1:{HostPorts.Of(Constants.AppHostPort).ToString(CultureInfo.InvariantCulture)}")
            .WithEnvironment("DOCSPACE_OWNER_EMAIL", docspaceOwnerEmail)
            .WithArgs("--", "--ui", "--ui-host", "0.0.0.0", "--ui-port", Constants.E2ETestsUiPort.ToString())
            .WithExplicitStart();

        _parameters = new Dictionary<string, string>
        {
            { "web:autotest:secret-email", docspaceOwnerEmail },
            { "core:machinekey", coreMachineKey },
            { "auth:allowskip:default", true.ToString() },
            { "auth:allowskip:registerportal", true.ToString() }
        };

        return this;
    }

    public string GetOtelCollectorEndpoint(bool isDocker) => isDocker
        ? $"http://{Constants.OtelCollectorContainer}:{Constants.OtelCollectorGrpcPort}"
        : $"http://localhost:{HostPorts.Of(Constants.OtelCollectorGrpcPort)}";

    public void AddWaitFor<T>(
        IResourceBuilder<T> resourceBuilder,
        bool includeMigrate = true,
        bool includeRabbitMq = true,
        bool includeRedis = true,
        bool includeEditors = false,
        bool includeOpensearch = true,
        bool includeMailPit = false,
        bool includeFormsPostgres = true
        )  where T : IResourceWithWaitSupport
    {
        if (includeFormsPostgres && FormsPostgresResource != null)
        {
            resourceBuilder.WaitFor(FormsPostgresResource);
        }

        if (includeMigrate && MigrateResource != null)
        {
            resourceBuilder.WaitForCompletion(MigrateResource);
        }

        if (includeMigrate && SchemaDumpResource != null)
        {
            resourceBuilder.WaitForCompletion(SchemaDumpResource);
        }

        if (includeRabbitMq && RabbitMqResource != null)
        {
            resourceBuilder.WaitFor(RabbitMqResource);
        }

        if (includeRedis && RedisResource != null)
        {
            resourceBuilder.WaitFor(RedisResource);
        }

        if (includeEditors && EditorResource != null)
        {
            resourceBuilder.WaitFor(EditorResource);
        }

        if (includeOpensearch && OpensearchResource != null)
        {
            resourceBuilder.WaitFor(OpensearchResource);
        }

        if (includeMailPit && MailResource != null)
        {
            resourceBuilder.WaitFor(MailResource);
        }

        if (OtelCollectorResource != null)
        {
            resourceBuilder.WaitFor(OtelCollectorResource);
        }

        ApiTestResource?.WaitFor((IResourceBuilder<IResource>)resourceBuilder);
    }

    public void AddBaseConfig<T>(IResourceBuilder<T> resourceBuilder, bool isDocker) where T : IResourceWithEnvironment, IResourceWithWaitSupport, IResourceWithEndpoints
    {
        resourceBuilder.WithHttpHealthCheck("/health");

        resourceBuilder
            .WithEnvironment("openTelemetry:enable", "true")
            .WithEnvironment("files:docservice:url:portal", SubstituteLocalhost("http://localhost") + ":" + HostPorts.Of(Constants.AppHostPort).ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("files:docservice:url:public", $"http://localhost:{HostPorts.Of(Constants.AppHostPort).ToString(CultureInfo.InvariantCulture)}/ds-vpath")
            // The editors' admin panel is served by the editors container at /admin, reachable only through the proxy.
            .WithEnvironment("externalresources:adminpanel:default:domain", $"http://localhost:{HostPorts.Of(Constants.AppHostPort).ToString(CultureInfo.InvariantCulture)}/ds-vpath/admin");

        if (MySqlDatabaseResource != null)
        {
            // Aspire hands out the bare container connection string (server, port, user, password, database), so
            // MySqlConnector ran with its defaults here while production (buildtools/config/appsettings.json) runs
            // with explicit pool options. The default that matters is ConnectionReset=true: a COM_RESET_CONNECTION
            // round trip on every pool checkout - measured at 1.7 ms x ~21 queries per Files request (2026-09-11).
            // Same env var WithReference would set, so the services read it from the same config key.
            // The provider goes with it: buildtools/config of a stand on PostgreSQL names Npgsql.
            resourceBuilder
                .WithEnvironment("ConnectionStrings__default:connectionString",
                    ReferenceExpression.Create($"{MySqlDatabaseResource.Resource};{MySqlPoolOptions}"))
                .WithEnvironment("ConnectionStrings__default:providerName", "MySql.Data.MySqlClient");
        }

        if (MainPostgresDatabaseResource != null)
        {
            // buildtools/config names the MySQL provider for this entry: the provider decides which EF provider and
            // which model sections the services take (InstallerOptionsAction).
            resourceBuilder
                .WithEnvironment("ConnectionStrings__default:connectionString",
                    ReferenceExpression.Create($"{MainPostgresDatabaseResource.Resource};{PostgresPoolOptions}"))
                .WithEnvironment("ConnectionStrings__default:providerName", "Npgsql");
        }

        if (FormsAdminConnectionString != null)
        {
            // The whole entry, over whatever buildtools/config says: the services look a connection string up by its
            // name, and buildtools ships this entry with an empty one.
            resourceBuilder
                .WithEnvironment("ConnectionStrings__formsAdmin:name", "formsAdmin")
                .WithEnvironment("ConnectionStrings__formsAdmin:connectionString", FormsAdminConnectionString)
                .WithEnvironment("ConnectionStrings__formsAdmin:providerName", "Npgsql");
        }

        if (MailResource != null)
        {
            resourceBuilder
                .WithReference(MailResource)
                .WithEnvironment("core:notify:postman", "mailpit");
        }

        if (WebhookTestSettings)
        {
            // Only for the tests: the official image of the document server does not carry the crypto library, and without
            // it no private room can be created. They drive the save callback themselves and need no real editor.
            // An encrypted file could not really be edited on this stack.
            resourceBuilder.WithEnvironment("files:docservice:encryption-assume-supported", "true");

            // 2 retries instead of 6: the tests of an address that does not answer wait for all of them, 26 to 47
            // seconds with 6 (measured 2026-12-18)
            resourceBuilder.WithEnvironment("files:docservice:try", "2");

            // a blacklist the receiver passes (Constants.WebhookTestBlacklist), only for the services that reach the
            // receiver: it replaces the default list for every UrlValidator caller of a service, not only for webhooks
            if (Constants.WebhookTestBlacklistServices.Contains(resourceBuilder.Resource.Name))
            {
                var blacklist = Constants.WebhookTestBlacklist;

                for (var i = 0; i < blacklist.Count; i++)
                {
                    resourceBuilder.WithEnvironment($"webhooks:blacklist:{i}", blacklist[i]);
                }
            }

            // Retries due at once rather than after minutes to hours, so the tests can watch a delivery being
            // retried and given up on: four attempts in all. The sender notices a due retry only on its next poll, so
            // it polls more often as well.
            resourceBuilder.WithEnvironment("webhooks:pollPeriod", Constants.WebhookTestPollPeriod.ToString());

            for (var i = 0; i < Constants.WebhookTestRetryCount; i++)
            {
                resourceBuilder.WithEnvironment(
                    $"webhooks:retryIntervals:{i}", Constants.WebhookTestRetryInterval.ToString());
            }

            // An attempt gives up on a silent target after 12 seconds rather than 30, so the test of a body that
            // arrives after the limit waits that much less. It stays above the 9-second answer the slowest stubbed
            // receiver gives (WebhookDeliveryStateTests), which has to arrive within the limit
            resourceBuilder.WithEnvironment(
                "webhooks:requestTimeout", Constants.WebhookTestRequestTimeout.ToString());
        }

        if (PaymentServicesUrl == string.Empty)
        {
            resourceBuilder
                .WithEnvironment("core:payment:url", string.Empty)
                .WithEnvironment("core:accounting:url", string.Empty)
                .WithEnvironment("core:docscloud:url", string.Empty);
        }
        else if (PaymentServicesUrl != null)
        {
            var key = Constants.PaymentStubKey;
            var secret = Constants.PaymentStubSecret;

            resourceBuilder
                .WithEnvironment("core:payment:url", PaymentServicesUrl + Constants.PaymentStubBillingPath)
                .WithEnvironment("core:payment:key", key)
                .WithEnvironment("core:payment:secret", secret)
                .WithEnvironment("core:payment:region", Constants.PaymentStubRegion)
                .WithEnvironment("core:payment:defaultquota", Constants.PaymentStubDefaultQuota.ToString(CultureInfo.InvariantCulture))
                .WithEnvironment("core:accounting:url", PaymentServicesUrl + Constants.PaymentStubAccountingPath)
                .WithEnvironment("core:accounting:key", key)
                .WithEnvironment("core:accounting:secret", secret)
                // An array is overridden index by index: a buildtools/config that lists more currencies keeps the
                // ones after the first, so a test never relies on a currency being unsupported - it sends "XXX".
                .WithEnvironment("core:accounting:currencies:0", "USD")
                // the wallet poller of Web.Studio runs every few seconds rather than every minute, so a test of what
                // it does to a portal waits seconds for its next run
                .WithEnvironment("core:accounting:topupperiod", Constants.PaymentStubTopUpPeriod.ToString())
                // the renewal service likewise, and with it how long before the due date a subscription is renewed
                // (core:accounting:renewadvance falls back to the period)
                .WithEnvironment("core:accounting:renewperiod", Constants.PaymentStubRenewPeriod.ToString())
                .WithEnvironment("core:docscloud:url", PaymentServicesUrl + Constants.PaymentStubDocsCloudPath)
                .WithEnvironment("core:docscloud:key", key)
                .WithEnvironment("core:docscloud:secret", secret);
        }

        if (isDocker)
        {
            resourceBuilder.WithEnvironment("files:docservice:url:internal", $"http://{Constants.EditorsContainer}");
        }
        else
        {
            // The router is published on IPv4 only, and Windows tries ::1 first for "localhost": each new connection of a
            // service to the document server by the public address waited 2 s for the refusal (measured 2026-12-20).
            resourceBuilder.WithEnvironment("files:docservice:url:internal",
                $"http://{IPAddress.Loopback.ToString()}:{HostPorts.Of(Constants.AppHostPort).ToString(CultureInfo.InvariantCulture)}/ds-vpath");
        }

        if (RabbitMqResource != null && !BrokersForContainersOnly)
        {
            resourceBuilder
                .WithEnvironment("RabbitMQ:Hostname", () => RabbitMqUri != null ? isDocker ? $"{SubstituteLocalhost(RabbitMqUri.Host)}" : RabbitMqUri.Host : "")
                .WithEnvironment("RabbitMQ:Port", () => RabbitMqUri != null ? $"{RabbitMqUri.Port}" : "")
                .WithEnvironment("RabbitMQ:UserName", () => RabbitMqUri != null ? $"{RabbitMqUri.UserInfo.Split(':')[0]}" : "")
                .WithEnvironment("RabbitMQ:Password", () => RabbitMqUri != null ? $"{RabbitMqUri.UserInfo.Split(':')[1]}" : "")
                .WithEnvironment("RabbitMQ:VirtualHost", () => RabbitMqUri != null ? $"{RabbitMqUri.PathAndQuery}" : "");
        }
        else
        {
            resourceBuilder.WithEnvironment("RabbitMQ:Enabled", "false");
        }

        if (RedisResource != null && !BrokersForContainersOnly)
        {
            resourceBuilder
                .WithEnvironment("Redis:Hosts:0:Host", () => (isDocker ? SubstituteLocalhost(Redis?.Host) : Redis?.Host) ?? string.Empty)
                .WithEnvironment("Redis:Hosts:0:Port", () => Redis?.Port ?? string.Empty);

            if (RedisDatabase is { } database)
            {
                resourceBuilder.WithEnvironment("Redis:Database", database.ToString(CultureInfo.InvariantCulture));
            }

            if (!string.IsNullOrEmpty(Redis?.Password))
            {
                resourceBuilder.WithEnvironment("Redis:Password", () => Redis?.Password ?? string.Empty);
            }
        }
        else
        {
            resourceBuilder.WithEnvironment("Redis:Enabled", "false");
        }

        if (OpensearchResource != null)
        {
            resourceBuilder
                .WithEnvironment("elastic:Scheme", () => "http")
                // 127.0.0.1, not localhost: Windows tries ::1 first, the port Docker publishes listens on IPv4
                // only, and every new connection to the index waited ~2 s for that refusal.
                .WithEnvironment("elastic:Host", () => (isDocker ? Constants.OpensearchContainer : IPAddress.Loopback.ToString()))
                .WithEnvironment("elastic:Port", () => (isDocker ? Constants.OpensearchPort : HostPorts.Of(Constants.OpensearchPort)).ToString(CultureInfo.InvariantCulture))
                .WithEnvironment("elastic:Threads", () => "1")
                // Goes with the 512 MiB OpenSearch heap - see ContainerMemoryExtensions.
                .WithEnvironment("elastic:MaxContentLength", ContainerMemoryExtensions.IndexerMaxContentLength.ToString());
        }

        if (_parameters != null)
        {
            foreach (var parameter in _parameters)
            {
                resourceBuilder.WithEnvironment(parameter.Key, parameter.Value);
            }
        }
    }

    public void AddIdentityEnv(IResourceBuilder<ContainerResource>  resourceBuilder)
    {
        resourceBuilder
            .WithEnvironment("JAVA_TOOL_OPTIONS", ContainerMemoryExtensions.IdentityJavaOptions)
            .WithMemoryLimit(ContainerMemoryExtensions.IdentityLimit);

        if (MainDatabaseOnPostgreSql)
        {
            // The driver and the Hibernate dialect follow the URL. stringtype=unspecified lets the server type the
            // string parameters by their columns: sent as varchar, a comparison with a citext column is resolved as
            // text = text, which ignores the citext index and the letter case that the MySQL collations ignore, and
            // a string bound to a uuid column (audit_events.user_id, login_events.user_id) fails.
            resourceBuilder
                .WithEnvironment("JDBC_PROTOCOL", "postgresql")
                .WithEnvironment("JDBC_PARAMETERS", "stringtype=unspecified")
                .WithEnvironment("JDBC_URL", () => MainPostgresConnectionStringBuilder != null
                    ? $"{SubstituteLocalhost(PostgresValue("Host"))}:{PostgresValue("Port")}"
                    : string.Empty)
                .WithEnvironment("JDBC_DATABASE", () => PostgresValue("Database"))
                .WithEnvironment("JDBC_USER_NAME", () => PostgresValue("Username"))
                .WithEnvironment("JDBC_PASSWORD", () => PostgresValue("Password"));
        }
        else
        {
            resourceBuilder
                .WithEnvironment("JDBC_URL", () => MySqlConnectionStringBuilder != null ? $"{SubstituteLocalhost(MySqlConnectionStringBuilder.Server)}:{MySqlConnectionStringBuilder.Port}" : string.Empty)
                .WithEnvironment("JDBC_DATABASE", () => MySqlConnectionStringBuilder?.Database ?? string.Empty)
                .WithEnvironment("JDBC_USER_NAME", () => MySqlConnectionStringBuilder?.UserID ?? string.Empty)
                .WithEnvironment("JDBC_PASSWORD", () => MySqlConnectionStringBuilder?.Password ?? string.Empty);
        }

        resourceBuilder
            .WithEnvironment("RABBIT_HOST", () => RabbitMqUri != null ? $"{SubstituteLocalhost(RabbitMqUri.Host)}" : string.Empty)
            .WithEnvironment("RABBIT_URI", () => RabbitMqUri != null ? $"{SubstituteLocalhost(RabbitMqUri.ToString())}" : string.Empty);

        resourceBuilder
            .WithEnvironment("REDIS_HOST", () => SubstituteLocalhost(Redis?.Host) ?? string.Empty)
            .WithEnvironment("REDIS_PORT", () => Redis?.Port ?? string.Empty);

        if (!string.IsNullOrEmpty(Redis?.Password))
        {
            resourceBuilder.WithEnvironment("REDIS_PASSWORD", () => Redis?.Password ?? string.Empty);
        }

        AddWaitFor(resourceBuilder, includeFormsPostgres: false);
    }

    private string PostgresValue(string key) =>
        MainPostgresConnectionStringBuilder != null && MainPostgresConnectionStringBuilder.TryGetValue(key, out var value)
            ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
            : string.Empty;

    /// <summary>An address of this machine as a container reaches it: the loopback, by name or by its IPv4 address, becomes the host's name.</summary>
    public static string? SubstituteLocalhost(string? host) => host?
        .Replace(KnownHostNames.Localhost, KnownHostNames.DockerDesktopHostBridge)
        .Replace("127.0.0.1", KnownHostNames.DockerDesktopHostBridge);
}

internal static class EditorsResourceBuilderExtensions
{
    // Snapshot property DCP fills with the runtime's container id (the dashboard's KnownProperties.Container.Id,
    // which the hosting package does not expose).
    private const string ContainerIdProperty = "container.id";

    // The container's env var is fixed at creation, so a value set through the dashboard's "Set parameter" reaches
    // the Admin Panel only through this command (or a restart of the container).
    public static IResourceBuilder<ContainerResource> WithResetAdminPasswordCommand(
        this IResourceBuilder<ContainerResource> builder,
        IResourceBuilder<ParameterResource> password,
        string containerRuntime)
    {
        builder.WithCommand(
            name: "reset-admin-password",
            displayName: "Reset admin password",
            executeCommand: context => OnResetAdminPasswordAsync(password.Resource, containerRuntime, context),
            commandOptions: new CommandOptions
            {
                UpdateState = context => context.ResourceSnapshot.State?.Text == KnownResourceStates.Running
                    ? ResourceCommandState.Enabled
                    : ResourceCommandState.Disabled,
                Description = "Apply the current editors-admin-password parameter to the editors' Admin Panel",
                ConfirmationMessage = "Set the Admin Panel password to the current value of editors-admin-password?",
                IconName = "Key",
                IconVariant = IconVariant.Regular
            });

        return builder;
    }

    private static async Task<ExecuteCommandResult> OnResetAdminPasswordAsync(
        ParameterResource password,
        string containerRuntime,
        ExecuteCommandContext context)
    {
        var notifications = context.Services.GetRequiredService<ResourceNotificationService>();
        if (!notifications.TryGetCurrentState(context.ResourceName, out var resourceEvent) ||
            resourceEvent.Snapshot.Properties.FirstOrDefault(p => p.Name == ContainerIdProperty)?.Value is not string containerId)
        {
            return CommandResults.Failure($"The container of '{context.ResourceName}' is not running.");
        }

        var value = await password.GetValueAsync(context.CancellationToken);
        if (string.IsNullOrEmpty(value))
        {
            return CommandResults.Failure($"The '{password.Name}' parameter has no value.");
        }

        // The password goes in through stdin, never through the command line, and the CLI reads it from a file
        // only the container sees for the duration of the call.
        var psi = new ProcessStartInfo
        {
            FileName = containerRuntime,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in new[]
                 {
                     "exec", "-i", containerId, "bash", "-c",
                     "f=$(mktemp) && chmod 644 \"$f\" && cat > \"$f\" && " +
                     "documentserver-admin reset-admin-password --password-file \"$f\" </dev/null; rc=$?; rm -f \"$f\"; exit $rc"
                 })
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi);
        if (process is null)
        {
            return CommandResults.Failure($"Could not start '{containerRuntime}'.");
        }

        await process.StandardInput.WriteAsync(value);
        process.StandardInput.Close();

        var stdout = process.StandardOutput.ReadToEndAsync(context.CancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(context.CancellationToken);
        await process.WaitForExitAsync(context.CancellationToken);

        return process.ExitCode == 0
            ? CommandResults.Success()
            : CommandResults.Failure(((await stderr).Trim() + Environment.NewLine + (await stdout).Trim()).Trim());
    }
}

internal static class RedisResourceBuilderExtensions
{
    public static IResourceBuilder<RedisResource> WithClearCommand(
        this IResourceBuilder<RedisResource> builder)
    {
        var commandOptions = new CommandOptions
        {
            UpdateState = OnUpdateResourceState,
            IconName = "AnimalRabbitOff",
            IconVariant = IconVariant.Filled
        };

        builder.WithCommand(
            name: "clear-cache",
            displayName: "Clear Cache",
            executeCommand: context => OnRunClearCacheCommandAsync(builder, context),
            commandOptions: commandOptions);

        return builder;
    }

    private static async Task<ExecuteCommandResult> OnRunClearCacheCommandAsync(
        IResourceBuilder<RedisResource> builder,
        ExecuteCommandContext context)
    {
        var connectionString = await builder.Resource.GetConnectionStringAsync() ??
                               throw new InvalidOperationException(
                                   $"Unable to get the '{context.ResourceName}' connection string.");

        await using var connection = await ConnectionMultiplexer.ConnectAsync(connectionString, options => options.AllowAdmin = true);
        var database = connection.GetDatabase();
        await database.ExecuteAsync("FLUSHALL");

        return CommandResults.Success();
    }

    private static ResourceCommandState OnUpdateResourceState(
        UpdateCommandStateContext context)
    {
        var logger = context.Services.GetRequiredService<ILogger<Program>>();
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Updating resource state: {ResourceSnapshot}",
                context.ResourceSnapshot);
        }

        return context.ResourceSnapshot.HealthStatus is HealthStatus.Healthy
            ? ResourceCommandState.Enabled
            : ResourceCommandState.Disabled;
    }
}
