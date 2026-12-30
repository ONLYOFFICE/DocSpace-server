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

namespace ASC.Tests.Common.ApiFactories;

/// <summary>
/// Owns the shared Aspire application for the whole test assembly. It does NOT hold any
/// tenant-scoped HTTP clients: every test creates its own portal and its own client bundle through
/// <see cref="CreatePortalAsync"/>, so test classes can run in parallel without sharing tenant state.
/// </summary>
/// <remarks>
/// A suite derives from this once, names the services it needs in <see cref="Resources"/>, and builds
/// its own bundle in <see cref="CreateClients"/>. The derived type has to be concrete and non-generic,
/// because it is what <c>[assembly: AssemblyFixture(...)]</c> names.
/// </remarks>
public abstract class AspireHostFixture<TClients> : IAsyncLifetime where TClients : PortalClientsBase
{
    // Tenant.DefaultTenant — the tenant portal-independent settings are stored under.
    private const int DefaultTenantId = -1;

    /// <summary>
    /// Generous, because a cold run builds every project in the graph and pulls the container images on
    /// top of starting them. Bounded, because a container that dies on startup never reports any state
    /// at all and would otherwise hang the whole assembly instead of failing it.
    /// </summary>
    private static readonly TimeSpan _startUpBudget = TimeSpan.FromMinutes(15);

    private DistributedApplication _app = null!;
    private HttpClient _apiSystemClient = null!;
    private ApiSystemPortalApi _apiSystemPortalApi = null!;

    private readonly Dictionary<string, Uri> _baseAddresses = [];

    // Local and in whole seconds, like the dates in the log it is compared with.
    private readonly DateTime _startedAt = new(DateTime.Now.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond);

    // A single connection pool shared by every per-test HttpClient. The clients stay per-test (so
    // their Origin/Authorization default headers never collide across parallel tests), but they all
    // reuse this one handler, which avoids creating a short-lived connection pool per test and the
    // socket churn / TIME_WAIT exhaustion that comes with it.
    //
    // The links a portal returns carry its own host, <alias>.docspace.localhost (see SetBaseDomainAsync).
    // Windows does not resolve *.localhost, so the handler connects every such host to the loopback itself.
    // "localhost" goes there too: Windows tries ::1 first, and the ports Docker publishes (identity, OpenSearch)
    // listen on 127.0.0.1 only, so every new connection waited ~2 s for the refusal before falling back.
    private readonly SocketsHttpHandler _sharedHandler = new() { UseCookies = false, ConnectCallback = ConnectAsync };

    // The same, for a test that reads a redirect itself: the answer comes back with its Location instead of being followed.
    private readonly SocketsHttpHandler _noRedirectHandler = new() { UseCookies = false, AllowAutoRedirect = false, ConnectCallback = ConnectAsync };

    /// <summary>The base domain of the test portals: each one is <c>&lt;alias&gt;.docspace.localhost</c>.</summary>
    public const string BaseDomain = "docspace.localhost";

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        EndPoint endPoint = host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            ? new IPEndPoint(IPAddress.Loopback, context.DnsEndPoint.Port)
            : context.DnsEndPoint;

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

        try
        {
            await socket.ConnectAsync(endPoint, cancellationToken);

            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The services this suite needs on top of ApiSystem and WebApi, which are always started
    /// (portal registration and authentication). Names come from <see cref="ResourceNames"/>.
    /// </summary>
    protected abstract IEnumerable<string> Resources { get; }

    /// <summary>
    /// Services only some test classes of the suite need. They start with the stack and get their clients at once,
    /// but the run does not wait for them: a test that uses them calls <see cref="WaitForLazyResourcesAsync"/>, so the
    /// other classes start as soon as <see cref="Resources"/> are healthy.
    /// </summary>
    protected virtual IEnumerable<string> LazyResources => [];

    /// <summary>
    /// Services of <see cref="Resources"/> every test may need but the set-up and the warm-up do not: the run waits
    /// for them while those go on, not before. For a service that starts long after the rest of the stack.
    /// </summary>
    protected virtual IEnumerable<string> LateResources => [];

    /// <summary>
    /// Whether any test may need the router: the services themselves call through it, a deletion of a member the identity
    /// service and the AI chat its backends. The run then waits for it like for <see cref="LateResources"/>. The container
    /// is "healthy" as soon as it runs, before nginx listens, and until then it drops every connection.
    /// </summary>
    protected virtual bool NeedsRouter => false;

    private readonly Lock _routerLock = new();
    private Task? _routerUp;

    private readonly Lock _socketHubLock = new();
    private Task? _socketHubUp;

    private readonly Lock _lazyResourcesLock = new();
    private Task? _lazyResourcesHealthy;

    /// <summary>
    /// The AppHost launch profile this suite's stack is built from. The profile is where the resource
    /// graph is decided (the switch in <c>ASC.AppHost/Program.cs</c>), so a suite that needs a smaller
    /// graph than <c>integration-test</c> gets a profile of its own there rather than pruning the graph
    /// here — one mechanism for "what starts", not two.
    /// </summary>
    protected virtual string LaunchProfile => (Monolith, Cluster) switch
    {
        (true, true) => throw new InvalidOperationException($"{ServiceLogs.MonolithVariable} and {ServiceLogs.ClusterVariable} ask for different stacks: set one of them."),
        (true, _) => MonolithProfile,
        (_, true) => ClusterProfile,
        _ => "integration-test"
    };

    /// <summary>
    /// Whether this run asks for the Monolith stack: the environment variable <c>DOCSPACE_TEST_MONOLITH=true</c> of
    /// the test process. The stack runs the single-process host in place of the services and gives it no Redis and
    /// no RabbitMQ, as a single-server installation runs it; a suite with a profile of its own is not affected. A
    /// test that reads the services' Redis or their bus itself, or the router's CSP block, has nothing to talk to there.
    /// </summary>
    public static bool Monolith => ServiceLogs.MonolithRequested;

    /// <summary>
    /// Whether this run asks for the cluster stack: the environment variable <c>DOCSPACE_TEST_CLUSTER=true</c> of the test
    /// process. The stack runs the services as a cluster does, one Monolith per role, with Redis and RabbitMQ between
    /// them; a suite with a profile of its own is not affected.
    /// </summary>
    public static bool Cluster => ServiceLogs.ClusterRequested;

    /// <summary>Whether this suite runs on the Monolith stack: false for a suite with a profile of its own, whatever the variable says.</summary>
    public bool OnMonolithStack => LaunchProfile == MonolithProfile;

    private const string MonolithProfile = "integration-test-monolith";

    private const string ClusterProfile = "integration-test-cluster";

    // The roles that run each service on the cluster stack. The first one answers its HTTP requests.
    private static readonly Dictionary<string, string[]> _clusterRoles = new()
    {
        [ResourceNames.WebApi] = [AppHostConstants.ApiRole],
        [ResourceNames.People] = [AppHostConstants.ApiRole],
        [ResourceNames.Ai] = [AppHostConstants.ApiRole],
        [ResourceNames.Backup] = [AppHostConstants.ApiRole],
        [ResourceNames.WebStudio] = [AppHostConstants.ApiRole, AppHostConstants.SocketRole, AppHostConstants.WorkerRole],
        [ResourceNames.Files] = [AppHostConstants.FilesRole],
        [ResourceNames.AiWorker] = [AppHostConstants.FilesWorkerRole],
        [ResourceNames.BackupWorker] = [AppHostConstants.BackupWorkerRole]
    };

    // The services the Monolith runs in its one process.
    private static readonly HashSet<string> _monolithServices =
    [
        ResourceNames.ApiSystem, ResourceNames.WebApi, ResourceNames.Files, ResourceNames.People, ResourceNames.Ai,
        ResourceNames.AiWorker, ResourceNames.Backup, ResourceNames.BackupWorker, ResourceNames.WebStudio
    ];

    /// <summary>
    /// The resources that run <paramref name="resource"/> in this suite's stack: the Monolith for a service it hosts when
    /// the suite runs on the Monolith stack, the hosts of its roles on the cluster stack, the resource itself otherwise.
    /// The first one answers its HTTP requests.
    /// </summary>
    private string[] HostsOf(string resource)
    {
        if (LaunchProfile == ClusterProfile)
        {
            if (resource == ResourceNames.IdentityRegistration && !HasResource(resource))
            {
                return HostsOfRole(AppHostConstants.IdentityRole);
            }

            return _clusterRoles.TryGetValue(resource, out var roles) ? [.. roles.SelectMany(HostsOfRole)] : [resource];
        }

        if (!OnMonolithStack)
        {
            return [resource];
        }

        // The Monolith hosts the .NET identity service; the Java one (IDENTITY_JAVA=true) keeps its own containers.
        var hosted = _monolithServices.Contains(resource) || (resource == ResourceNames.IdentityRegistration && !HasResource(resource));

        return [hosted ? ResourceNames.Monolith : resource];
    }

    // The second copy last: the first host answers the requests, and RoleCopies sends every other one to the copy.
    private static string[] HostsOfRole(string role)
    {
        var host = AppHostConstants.RoleHost(role);

        return ServiceLogs.CopiedRoles.Contains(role) ? [host, host + AppHostConstants.SecondCopySuffix] : [host];
    }

    /// <summary>
    /// Whether the stack runs as a standalone installation (the default) or as SaaS. Standalone resolves the current
    /// tenant from the <c>Origin</c> header first, which scopes each test to its portal, but gives every portal the
    /// installation's one payment key. A SaaS stack gives each portal a key of its own; it resolves the tenant from
    /// the request host, so the clients send the portal as <c>Host</c> too, and it names the portals itself.
    /// </summary>
    protected virtual bool Standalone => true;

    /// <summary>
    /// Whether this suite's services run as containers (the AppHost's docker mode): see <see cref="IsDocker"/>.
    /// </summary>
    protected bool Docker => IsDocker(LaunchProfile);

    /// <summary>
    /// Whether a run of <paramref name="launchProfile"/> is in the docker mode: the <c>Docker</c> environment variable
    /// of the test process when it is set, otherwise the <c>Docker</c> value of the profile's
    /// <c>environmentVariables</c> in the AppHost's <c>launchSettings.json</c>, otherwise not - the order in which the
    /// AppHost would read them, where the testing builder adds a profile's values only for keys nothing else set. The
    /// fixture decides it before the AppHost starts, because it decides whether the run takes free ports
    /// (<see cref="HostPorts.UseFreePorts"/>) or the fixed ones, and hands the AppHost the value it decided by.
    /// </summary>
    public static bool IsDocker(string launchProfile)
    {
        var value = Environment.GetEnvironmentVariable("Docker");

        if (string.IsNullOrEmpty(value))
        {
            value = ReadLaunchProfileVariable(launchProfile, "Docker");
        }

        return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    // For the AppHost itself Aspire generates ProjectPath as the project directory.
    private static string? ReadLaunchProfileVariable(string launchProfile, string name)
    {
        var path = Path.Combine(Projects.ASC_AppHost.ProjectPath, "Properties", "launchSettings.json");

        if (!File.Exists(path))
        {
            return null;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        return document.RootElement.TryGetProperty("profiles", out var profiles)
               && profiles.TryGetProperty(launchProfile, out var profile)
               && profile.TryGetProperty("environmentVariables", out var variables)
               && variables.TryGetProperty(name, out var value)
               && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    /// <summary>Builds the suite's own client bundle for a freshly registered portal.</summary>
    protected abstract TClients CreateClients(PortalContext context);

    /// <summary>
    /// The stack is about to start. For whatever the services reach from the moment they come up and so has to
    /// answer before they do, such as a stub of an external service.
    /// </summary>
    protected virtual ValueTask OnStartingAsync()
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The app is up and portals can be registered, but no test has run yet. For whatever a suite has
    /// to stand up once against the running stack.
    /// </summary>
    protected virtual ValueTask OnStartedAsync()
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Runs before the app is torn down, so a suite can dispose what still holds handles into it.
    /// </summary>
    protected virtual ValueTask OnDisposingAsync()
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Runs once the services of the app have stopped. For what they call until then - a stub of an external service
    /// started in <see cref="OnStartingAsync"/> - so a service shutting down never meets a closed port, and its log
    /// has no connection errors a test run did not cause.
    /// </summary>
    protected virtual ValueTask OnStoppedAsync()
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Suite-specific warmup, run once against a throwaway portal whose owner is already signed in
    /// on <see cref="PortalClientsBase.WebApiHttpClient"/>. Touch whatever every test hits first.
    /// </summary>
    protected virtual ValueTask WarmUpAsync(TClients clients)
    {
        return ValueTask.CompletedTask;
    }

    public async ValueTask InitializeAsync()
    {
        // The first seconds of a run start hundreds of tests at once, and the thread pool adds threads slowly above
        // its minimum, the processor count. A server inside the test process (the webhook receiver) then did not answer
        // the portal's probe for 15 s, past the probe's 10 s timeout (measured from outside the process, 2026-12-19).
        ThreadPool.GetMinThreads(out var minWorkers, out var minCompletionPorts);
        ThreadPool.SetMinThreads(Math.Max(minWorkers, 256), Math.Max(minCompletionPorts, 256));

        ServiceLogs.OwnProfile = LaunchProfile is not ("integration-test" or MonolithProfile or ClusterProfile);

        // Before anything reads a port, the stubs of OnStartingAsync included: the listeners with a port of their own -
        // services, router, socket, published container ports, stubs - take a free one (HostPorts), the proxied
        // endpoints get one from DCP, so a run of another checkout or a development stack can run at the same time.
        // The AppHost runs in this process and reads the same table. Not in the docker mode, whose containers publish
        // their fixed ports: the AppHost is handed this decision (Docker below), so both sides read the same ports.
        var docker = Docker;

        if (!docker)
        {
            HostPorts.UseFreePorts();
        }

        await OnStartingAsync();

        // Before the AppHost is built: it reads the session variables of the IDE from this process.
        IdeSessions.Apply();

        // Start the Aspire AppHost with the suite's launch profile.
        // APP_HOSTING_STANDALONE=true makes the platform resolve the current tenant from the
        // Origin header first (see TenantManager.SetCurrentTenantAsync), which is how every test
        // is scoped to its own freshly registered portal; see Standalone for the SaaS stack.
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.ASC_AppHost>(
            [$"DOTNET_LAUNCH_PROFILE={LaunchProfile}", "SKIP_CLIENT=true", $"APP_HOSTING_STANDALONE={(Standalone ? "true" : "false")}",
             $"Docker={(docker ? "true" : "false")}", $"{AppHostConstants.ClusterCopiesKey}={string.Join(',', ServiceLogs.CopiedRoles)}"]);

        appHost.Configuration["DOTNET_DASHBOARD_OTLP_ENDPOINT_URL"] = "";
        appHost.Configuration["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL"] = "";

        _app = await appHost.BuildAsync();
        using var startUpTrace = StartUpTrace.Begin(_app);
        await _app.StartAsync();
        startUpTrace.Mark("app.started");

        // Wait for services to be healthy
        var resourceNotifications = _app.ResourceNotifications;
        var late = LateResources.ToList();
        var resources = new[] { ResourceNames.ApiSystem, ResourceNames.WebApi }.Union(Resources).Except(late).ToList();

        // Bounded: a resource that dies without ever reporting a state would otherwise leave the whole
        // assembly waiting forever instead of failing it.
        using var startUp = new CancellationTokenSource(_startUpBudget);

        async Task WaitHealthyAsync(List<string> waited)
        {
            try
            {
                await Task.WhenAll(waited.SelectMany(HostsOf).Distinct().Select(r => resourceNotifications.WaitForResourceHealthyAsync(r, WaitBehavior.StopOnResourceUnavailable, startUp.Token)));
            }
            catch (OperationCanceledException) when (startUp.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"The Aspire stack did not come up within {_startUpBudget.TotalMinutes} minutes. It was "
                    + $"waited on for: {string.Join(", ", waited)}. The log of whichever of them never "
                    + "went healthy is the one to read, not this.");
            }
        }

        // The late ones are waited for while the set-up and the warm-up below go on, and before the first test.
        var lateHealthy = Task.WhenAll(WaitHealthyAsync(late), NeedsRouter && Standalone ? WaitForRouterAsync() : Task.CompletedTask);

        try
        {
            await WaitHealthyAsync(resources);

            startUpTrace.Mark("resources.healthy");

            foreach (var resource in resources.Union(LazyResources))
            {
                _baseAddresses[resource] = ResolveBaseAddress(resource);
            }

            // A lazy Nextcloud counts too: its address is known once the stack runs, and the tests that use it wait for
            // it themselves before they read these settings.
            if (resources.Union(LazyResources).Contains(ResourceNames.Nextcloud))
            {
                PublishNextcloudSettings();
            }

            // A single ApiSystem client is enough: portal registration is tenant-agnostic and only
            // issues stateless POSTs, so it is safe to share across parallel tests.
            _apiSystemClient = CreateApiSystemClient();
            _apiSystemPortalApi = new ApiSystemPortalApi(_apiSystemClient, ApiSystemConfiguration);

            // Before the first request of the run — see the method for why the order matters.
            await DisableStartDocsAsync();

            await InitializePasswordSaltAsync();

            // A SaaS installation takes its base domain from the configuration; ApiSystem saves it for a server one only.
            if (Standalone)
            {
                await SetBaseDomainAsync();
            }

            await OnStartedAsync();

            // Warm up the full portal flow ONCE, serially, before any test runs. Without this, the moment
            // the host goes healthy every parallel test class fires portal/register simultaneously against
            // a completely cold system (JIT of the large registration flow, EF model init, first DB pool
            // open, cache population). That thundering herd of cold registrations contends heavily and can
            // stall. Paying those one-time costs once here keeps the parallel flood hitting warm code paths.
            await WarmUpAsync();

            startUpTrace.Mark("warmed.up");
        }
        catch
        {
            // the failure of the early wait or of the set-up is the one to report; the late wait is observed and dropped
            await lateHealthy.ContinueWith(_ => { }, TaskScheduler.Default);

            throw;
        }

        await lateHealthy;

        foreach (var resource in late)
        {
            _baseAddresses[resource] = ResolveBaseAddress(resource);
        }

        startUpTrace.Mark("late.healthy");
    }

    /// <summary>
    /// Exercises the same end-to-end path a test does (register a throwaway portal, authenticate its
    /// owner, plus whatever the suite adds) so all the cold, one-time code paths are warm before the
    /// parallel test run begins. Failures are non-fatal: warmup is an optimization, not a gate.
    /// </summary>
    private async Task WarmUpAsync()
    {
        try
        {
            await Timing.Measure("warmup.total", async () =>
            {
                using var clients = await CreatePortalAsync();

                await clients.WebApiHttpClient.Authenticate(clients.Owner);

                await WarmUpAsync(clients);
            });
        }
        catch (Exception e)
        {
            Timing.Write($"warmup.failed({e.GetType().Name}: {e.Message})", 0);
        }
    }

    /// <summary>
    /// Turns the sample documents ("start docs") off for every portal of the run.
    /// </summary>
    /// <remarks>
    /// On the first access to a My or Common folder, <c>Global.GetFolderIdAndProcessFirstVisitAsync</c>
    /// starts an unawaited task that copies ~2 MB of sample documents out of DocStore into the portal.
    /// The request does not wait for it, but every test registers its own portal, so that copying
    /// (storage writes, file rows, new-item marks, socket notifications) runs concurrently with the
    /// suite and races with anything that reads My right after registration. Nothing here depends on
    /// those documents.
    ///
    /// Written straight to the database rather than through <c>POST settings/rebranding/additional</c>:
    /// that endpoint demands the white-label permission, which a test portal — with no paid quota —
    /// does not have, so it answers 402. The row belongs to the DEFAULT tenant, which is where
    /// <c>SettingsManager.LoadForDefaultTenantAsync</c> reads it from, hence one row for the whole run.
    ///
    /// It has to happen before the first HTTP request: settings are cached for five minutes, and the
    /// cache is populated by the first reader (the password settings read right after this).
    ///
    /// The payload is what <c>AdditionalWhiteLabelSettings.GetDefault()</c> produces for the shipped
    /// <c>externalresources.json</c> — every domain there is non-empty, so every flag is true — with
    /// <c>StartDocsEnabled</c> flipped, so nothing but the sample documents changes.
    ///
    /// A failure is reported and left non-fatal: the suite still passes, just slower.
    /// </remarks>
    /// <summary>
    /// Gives the installation a base domain the way a server installation sets it: through ApiSystem
    /// <c>settings/save</c>, stored for tenant -1. The services keep <c>core:base-domain=localhost</c>, which is
    /// what switches the standalone mode on, but with only that every portal's domain is "localhost"
    /// (<c>Tenant.GetTenantDomain</c>): the links the server hands the document server (a docbuilder script, a
    /// file to convert, a callback) then led to the default portal and were refused there. With the base domain
    /// each portal is <c>&lt;alias&gt;.docspace.localhost</c> and those links reach the portal that signed them.
    /// On a server installation the call needs a DocSpace admin, so it is made as the owner of a portal of its own.
    /// </summary>
    private async Task SetBaseDomainAsync()
    {
        await Timing.Measure("basedomain.set", async () =>
        {
            using var clients = await CreatePortalAsync(TestContext.Current.CancellationToken);
            await clients.WebApiHttpClient.Authenticate(clients.Owner);

            using var apiSystem = CreateApiSystemClient(clients);

            await new ApiSystemSettingsApi(apiSystem, ApiSystemConfiguration).SaveApiSystemSettingsAsync(
                new SettingsModel(tenantId: DefaultTenantId, key: "BaseDomain", value: BaseDomain),
                TestContext.Current.CancellationToken);
        });
    }

    private async Task DisableStartDocsAsync()
    {
        // AdditionalWhiteLabelSettings.ID, as EF stores it in the varchar(64) key column.
        const string settingsId = "0108422f-c05d-488e-b271-30c4032494da";
        const string settingsData =
            """
            {"StartDocsEnabled":false,"HelpCenterEnabled":true,"FeedbackAndSupportEnabled":true,"UserForumEnabled":true,"VideoGuidesEnabled":true,"LicenseAgreementsEnabled":true}
            """;

        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await Timing.Measure("startdocs.disable", async () =>
            {
                var connectionString = await _app.GetConnectionStringAsync(ResourceNames.Database, cancellationToken)
                    ?? throw new InvalidOperationException($"No connection string for the '{ResourceNames.Database}' resource.");

                await using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);

                await using var command = connection.CreateCommand();

                command.CommandText =
                    """
                    INSERT INTO webstudio_settings (TenantID, ID, UserID, Data, last_modified)
                    VALUES (@tenantId, @id, @userId, @data, UTC_TIMESTAMP())
                    ON DUPLICATE KEY UPDATE Data = @data, last_modified = UTC_TIMESTAMP();
                    """;

                command.Parameters.AddWithValue("@tenantId", DefaultTenantId);
                command.Parameters.AddWithValue("@id", settingsId);
                command.Parameters.AddWithValue("@userId", Guid.Empty.ToString());
                command.Parameters.AddWithValue("@data", settingsData);

                await command.ExecuteNonQueryAsync(cancellationToken);
            });
        }
        catch (Exception e)
        {
            Timing.Write($"startdocs.disable.failed({e.GetType().Name}: {e.Message})", 0);
        }
    }

    /// <summary>
    /// Registers a brand-new portal and returns a fresh, self-contained client bundle bound to it
    /// (clients scoped via the <c>Origin</c> header, plus the portal's own owner).
    /// Each test owns its own bundle, which is what makes the tests safe to run in parallel.
    /// </summary>
    public Task<TClients> CreatePortalAsync(CancellationToken cancellationToken = default)
    {
        return CreatePortalAsync(null, cancellationToken);
    }

    /// <summary>
    /// Registers a brand-new portal like <see cref="CreatePortalAsync(CancellationToken)"/>, letting
    /// <paramref name="configure"/> change the registration first - e.g. drop the password, which leaves the
    /// first-run wizard of a server installation pending. The bundle's owner keeps the suite's credentials.
    /// </summary>
    public async Task<TClients> CreatePortalAsync(Action<TenantModel>? configure, CancellationToken cancellationToken = default)
    {
        // Lowercase, starts with a letter, 13 chars (> 6) — a valid portal alias and Origin host.
        var portalName = "t" + Guid.NewGuid().ToString("N")[..12];

        var model = new TenantModel
        {
            PortalName = portalName,
            FirstName = "Portal",
            LastName = "Owner",
            Email = Initializer.OwnerEmail,
            Password = Initializer.OwnerPassword,
            Language = "en-US",
            TimeZoneName = "UTC",
            SkipWelcome = true
        };

        configure?.Invoke(model);

        // The suite's own password goes as its hash, the way a client sends it: the server otherwise derives the same
        // hash for every portal of the run. A registration whose password the test changed or dropped goes as it is.
        if (model.Password == Initializer.OwnerPassword && model.PasswordHash is null)
        {
            model.PasswordHash = Initializer.GetClientPassword(Initializer.OwnerPassword);
            model.Password = null!;
        }

        var registration = await Timing.Measure("portal.register", () => RegisterPortalAsync(model, cancellationToken));

        // A SaaS ApiSystem ignores the requested name and picks one of its own.
        if (!Standalone)
        {
            portalName = registration.Tenant.PortalName;
        }

        // The owner Id is unique to this portal and comes straight from the registration response.
        var owner = new User(Initializer.OwnerEmail, Initializer.OwnerPassword)
        {
            Id = registration.Tenant.OwnerId,
            PasswordHash = Initializer.GetClientPassword(Initializer.OwnerPassword)
        };

        return CreateClients(new PortalContext(
            portalName, registration.Tenant.TenantId, owner, _baseAddresses, CreateRawClient,
            (baseAddress, origin) => CreateRawClient(baseAddress, origin, _noRedirectHandler)));
    }

    /// <summary>
    /// The configuration of the SDK clients of ASC.ApiSystem (<c>Api.APISystem</c>), which go over a client of
    /// <see cref="CreateApiSystemClient"/>.
    /// </summary>
    public Configuration ApiSystemConfiguration => new() { BasePath = _baseAddresses[ResourceNames.ApiSystem].ToString().TrimEnd('/') };

    /// <summary>
    /// An HTTP client of ASC.ApiSystem for its SDK clients. Without <paramref name="portal"/> it is anonymous; with
    /// it, it is bound to that portal and carries the sign-in of its Web.Api client (the <c>auth:portal</c>
    /// scheme), as the server-only methods (<c>portal/status</c>, <c>portal/remove</c>, <c>portal/get</c>) need.
    /// The caller disposes it.
    /// </summary>
    public HttpClient CreateApiSystemClient(PortalClientsBase? portal = null)
    {
        if (portal is null)
        {
            return CreateRawClient(_baseAddresses[ResourceNames.ApiSystem], origin: null);
        }

        var client = CreateRawClient(_baseAddresses[ResourceNames.ApiSystem], $"http://{portal.PortalName}");
        client.DefaultRequestHeaders.Authorization = portal.WebApiHttpClient.DefaultRequestHeaders.Authorization;

        return client;
    }

    /// <summary>
    /// Registers a new portal through the ASC.ApiSystem <c>portal/register</c> endpoint.
    /// </summary>
    public Task<PortalRegistrationResponseDto> RegisterPortalAsync(TenantModel model, CancellationToken cancellationToken = default)
    {
        return _apiSystemPortalApi.RegisterAsync(model, cancellationToken);
    }

    private async Task InitializePasswordSaltAsync()
    {
        // The password-hash salt is derived from the machine key and is identical for every portal,
        // so it is fetched once from the default tenant (no Origin header) and shared by all tests.
        var baseAddress = _baseAddresses[ResourceNames.WebApi];
        using var defaultClient = CreateRawClient(baseAddress, origin: null);

        var settingsApi = new CommonSettingsApi(
            defaultClient,
            new Configuration { BasePath = baseAddress.ToString().TrimEnd('/') });

        var settings = (await settingsApi.GetPortalSettingsAsync(
            withpassword: true,
            TestContext.Current.CancellationToken)).Response;

        Initializer.InitializePasswordHasher(settings.PasswordHash);
    }

    // The Monolith does not use the stack's broker: its event bus is in-process, so a test cannot listen to it or
    // publish on it.
    private void SkipWithoutBroker()
    {
        if (OnMonolithStack)
        {
            // xUnit's contract of a dynamic skip; Assert.Skip is in xunit.v3.assert, which this library does not reference
            throw new InvalidOperationException(DynamicSkipToken.Value + "the event bus of the Monolith stack is in-process: no broker to listen to or publish on");
        }
    }

    /// <summary>
    /// Starts listening on the stack's event bus for events of one type, named as the services name it (the type's
    /// name, e.g. <c>NotifyItemIntegrationEvent</c>). Start it before the call under test: it sees only what is
    /// published after it started.
    /// </summary>
    public async Task<EventBusProbe> ListenToEventBusAsync(string eventName, CancellationToken cancellationToken = default)
    {
        SkipWithoutBroker();

        return await EventBusProbe.StartAsync(await GetConnectionStringAsync(ResourceNames.Messaging, cancellationToken), eventName, cancellationToken);
    }

    /// <summary>
    /// Publishes an event on the stack's event bus as a service would, for a test of what a handler does with an event
    /// whose publisher the stack cannot reach (an LDAP synchronization). Everything else is tested through the API call
    /// that publishes the event.
    /// </summary>
    public async Task PublishToEventBusAsync(IntegrationEvent @event, CancellationToken cancellationToken = default)
    {
        SkipWithoutBroker();

        await EventBusProbe.PublishAsync(await GetConnectionStringAsync(ResourceNames.Messaging, cancellationToken), @event, cancellationToken);
    }

    /// <summary>
    /// Stops a service of the stack and waits until it has ended, for a test of what happens while the service is away.
    /// The test starts it again (<see cref="StartResourceAsync"/>) in a <c>finally</c>.
    /// </summary>
    public async Task StopResourceAsync(string resourceName, CancellationToken cancellationToken = default)
    {
        await RunCommandAsync(resourceName, KnownResourceCommands.StopCommand, cancellationToken);
        await _app.ResourceNotifications.WaitForResourceAsync(resourceName, KnownResourceStates.TerminalStates, cancellationToken);
    }

    /// <summary>Starts a service <see cref="StopResourceAsync"/> has stopped and waits until it is healthy.</summary>
    public async Task StartResourceAsync(string resourceName, CancellationToken cancellationToken = default)
    {
        await RunCommandAsync(resourceName, KnownResourceCommands.StartCommand, cancellationToken);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync(resourceName, cancellationToken);
    }

    private async Task RunCommandAsync(string resourceName, string command, CancellationToken cancellationToken)
    {
        var result = await _app.ResourceCommands.ExecuteCommandAsync(resourceName, command, cancellationToken);

        if (!result.Success)
        {
            throw new InvalidOperationException($"The command '{command}' of '{resourceName}' failed.");
        }
    }

    /// <summary>
    /// The connection string Aspire published for a resource — for a suite that talks to a container
    /// directly instead of through a service.
    /// </summary>
    protected async Task<string> GetConnectionStringAsync(string resourceName, CancellationToken cancellationToken = default)
    {
        return await _app.GetConnectionStringAsync(resourceName, cancellationToken)
            ?? throw new InvalidOperationException($"Aspire published no connection string for '{resourceName}'.");
    }

    /// <summary>
    /// An open connection to the stack's database, for a test that has to plant a row no API call
    /// writes any more — data left behind by an older release that the current code must still read —
    /// or to set or read a value the API does not expose; such a test says why next to the query.
    /// </summary>
    public async Task<MySqlConnection> OpenDatabaseAsync(CancellationToken cancellationToken = default)
    {
        var connection = new MySqlConnection(await GetConnectionStringAsync(ResourceNames.Database, cancellationToken));
        await connection.OpenAsync(cancellationToken);

        return connection;
    }

    /// <summary>Whether a statement holds the text; a text of digits only is matched as a whole number.</summary>
    internal static bool StatementHas(string statement, string text)
    {
        return text.All(char.IsAsciiDigit)
            ? Regex.IsMatch(statement, $@"(?<!\d){Regex.Escape(text)}(?!\d)")
            : statement.Contains(text);
    }

    /// <summary>
    /// Waits until a statement that contains each of <paramref name="texts"/> (a table, an id) waits for a row lock, for
    /// a test that plays a concurrent write with a transaction of its own. Throws when none does within 30 seconds.
    /// A text of digits only is matched as a whole number, so that the id 57 is not found in 1570; the statements of
    /// every portal of the database are read, so pass what tells the statement of the test apart. That the database
    /// lists a waiting statement this way is shown by <c>RowLockTests</c> of the backup suite.
    /// </summary>
    public async Task WaitForLockWaitAsync(string[] texts, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenDatabaseAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(trx_query, '') FROM information_schema.innodb_trx WHERE trx_state = 'LOCK WAIT'";

        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var waiting = new List<string>();

            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    waiting.Add(reader.GetString(0));
                }
            }

            if (waiting.Exists(query => Array.TrueForAll(texts, text => StatementHas(query, text))))
            {
                return;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException($"No statement with '{string.Join("', '", texts)}' waits for a lock; waiting: {string.Join(" | ", waiting)}");
            }

            // InnoDB refreshes this table only when nobody has read it for 0.1 second
            await Task.Delay(300, cancellationToken);
        }
    }

    /// <summary>
    /// Writes one AI model profile of the portal straight into <c>ai_integration_profiles</c> and returns its id: the
    /// integration-test stack has no AI gateway, and without a profile the portal refuses to create an AI project.
    /// Call it before anything asks whether the portal has a profile, since that answer is cached.
    /// </summary>
    public async Task<Guid> PlantAiProfileAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        var id = Guid.NewGuid();

        await using var connection = await OpenDatabaseAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO ai_integration_profiles (id, tenant_id, name, provider_type, base_url, model_id, created_at)
            VALUES (@id, @tenantId, 'test', 'openai', 'http://localhost', 'test-model', UTC_TIMESTAMP());
            """;

        command.Parameters.AddWithValue("@id", id.ToString());
        command.Parameters.AddWithValue("@tenantId", tenantId);

        await command.ExecuteNonQueryAsync(cancellationToken);

        return id;
    }

    /// <summary>
    /// Writes the embedding provider settings of the portal straight into <c>webstudio_settings</c>: the
    /// integration-test stack has no AI service to save them through, and without them the portal refuses to create
    /// a Knowledge room. The key is not a real one, so nothing indexes the files. Call it before anything reads the
    /// settings of the portal, since that answer is cached.
    /// </summary>
    public Task PlantVectorizationSettingsAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        return PlantSettingsAsync(tenantId, "b8a3d0b7-63b0-408c-8cb8-d0213ab3ef83", """{"ProviderType":1,"Key":"test","IsConfigured":true}""", cancellationToken);
    }

    /// <summary>
    /// Writes the web-search configuration of the portal straight into <c>webstudio_settings</c>: the stack of a suite
    /// may have no AI service to save it through, and without it the portal refuses to add a website to a Knowledge
    /// room. The AI chat service has no request for this provider, so no page is requested from the Internet. Call it
    /// before anything reads the settings of the portal, since that answer is cached.
    /// </summary>
    public Task PlantWebSearchSettingsAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        return PlantSettingsAsync(tenantId, "586c6a45-e13c-4d8a-a442-d5ea27e96d3e", """{"Provider":"stub-search"}""", cancellationToken);
    }

    private async Task PlantSettingsAsync(int tenantId, string settingsId, string data, CancellationToken cancellationToken)
    {
        await using var connection = await OpenDatabaseAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO webstudio_settings (TenantID, ID, UserID, Data, last_modified)
            VALUES (@tenantId, @id, @userId, @data, UTC_TIMESTAMP());
            """;

        command.Parameters.AddWithValue("@tenantId", tenantId);
        command.Parameters.AddWithValue("@id", settingsId);
        command.Parameters.AddWithValue("@userId", Guid.Empty.ToString());
        command.Parameters.AddWithValue("@data", data);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Whether the suite's launch profile starts the resource at all - the environment signal for a feature whose
    /// container only some profiles include (<see cref="ResourceNames.DocSpaceMcp"/>).
    /// </summary>
    public bool HasResource(string resourceName) =>
        _app.Services.GetRequiredService<DistributedApplicationModel>().Resources.Any(resource => resource.Name == resourceName);

    /// <summary>
    /// The identity (OAuth2) resources of the run, for a suite's <see cref="Resources"/> or <see cref="LazyResources"/>:
    /// the .NET service under the registration name, plus the authorization container when the AppHost starts the Java
    /// service (IDENTITY_JAVA=true).
    /// </summary>
    protected IEnumerable<string> IdentityResources =>
        HasResource(ResourceNames.IdentityAuthorization)
            ? [ResourceNames.IdentityRegistration, ResourceNames.IdentityAuthorization]
            : [ResourceNames.IdentityRegistration];

    /// <summary>
    /// A value of the AppHost configuration. The services read the same <c>buildtools/config</c>
    /// files, so a setting such as <c>core:machinekey</c> read here is the one they work with.
    /// </summary>
    public string GetAppHostSetting(string key)
    {
        return _app.Services.GetRequiredService<IConfiguration>()[key]
            ?? throw new InvalidOperationException($"The AppHost configuration has no '{key}'.");
    }

    /// <summary>
    /// One of a resource's named endpoints, as the host can reach it. Needed for anything that is not
    /// the default HTTP endpoint — MailPit, for instance, publishes both <c>smtp</c> and <c>http</c>,
    /// and Aspire gives each of them a random host port.
    /// </summary>
    protected Uri GetEndpoint(string resourceName, string endpointName)
    {
        return _app.GetEndpoint(resourceName, endpointName);
    }

    /// <summary>An <see cref="HttpClient"/> for a resource's named HTTP endpoint.</summary>
    protected HttpClient CreateHttpClient(string resourceName, string endpointName)
    {
        return _app.CreateHttpClient(resourceName, endpointName);
    }

    /// <summary>
    /// A client of the OpenSearch of the stack, for a test of how the engine itself behaves under what the index code
    /// rests on (sequence numbers, the attachment pipeline). What the API answers from the index is asserted through
    /// the API, not through this client.
    /// </summary>
    public HttpClient CreateSearchEngineClient()
    {
        return CreateHttpClient(AppHostConstants.OpensearchContainer, "http");
    }

    /// <summary>The router (OpenResty) of this run, the address a browser of the stand opens.</summary>
    public static Uri RouterAddress => new($"http://localhost:{HostPorts.Of(AppHostConstants.AppHostPort)}/");

    /// <summary>
    /// A client of the router that asks for the given portal as a browser opening one of its pages does: by the
    /// <c>Host</c> <c>&lt;alias&gt;.docspace.localhost</c>, with no <c>Origin</c>. It follows no redirect: what the
    /// router itself answers is what a test of it reads. Wait for the router first (<see cref="WaitForRouterAsync"/>).
    /// Server installations only: no SaaS profile starts a router.
    /// </summary>
    public HttpClient CreateRouterClient(string portalName)
    {
        if (!Standalone)
        {
            throw new InvalidOperationException("No SaaS profile starts a router.");
        }

        var client = new HttpClient(_noRedirectHandler, disposeHandler: false) { BaseAddress = RouterAddress };
        client.DefaultRequestHeaders.Host = $"{portalName}.{BaseDomain}";

        return client;
    }

    /// <summary>
    /// A client for a service a test drives directly, outside the portals — a third-party storage's own
    /// API, such as the Nextcloud provisioning API. It runs on the fixture's shared connection pool, so
    /// disposing it leaves the pool in place, and it sends no <c>Origin</c>.
    /// </summary>
    public HttpClient CreateExternalClient(Uri baseAddress)
    {
        return CreateRawClient(baseAddress, origin: null);
    }

    /// <summary>
    /// Hands the started Nextcloud to the tests the way the TypeScript suite is configured: through
    /// <c>NEXTCLOUD_URL</c> (the WebDAV root of the account), <c>NEXTCLOUD_LOGIN</c> and
    /// <c>NEXTCLOUD_PASSWORD</c>. Values already present in the environment win, so a run can still be
    /// pointed at a real Nextcloud from outside.
    /// </summary>
    private void PublishNextcloudSettings()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEXTCLOUD_URL")))
        {
            return;
        }

        var origin = _baseAddresses[ResourceNames.Nextcloud].ToString().TrimEnd('/');
        var user = ASC.AppHost.Configuration.Constants.NextcloudUser;

        Environment.SetEnvironmentVariable("NEXTCLOUD_URL", $"{origin}/remote.php/dav/files/{user}/");
        Environment.SetEnvironmentVariable("NEXTCLOUD_LOGIN", user);
        Environment.SetEnvironmentVariable("NEXTCLOUD_PASSWORD", ASC.AppHost.Configuration.Constants.NextcloudPassword);
    }

    /// <summary>
    /// Waits until every service of <see cref="LazyResources"/> is healthy. The first caller starts the wait and the
    /// others share it, so it costs the run once.
    /// </summary>
    public Task WaitForLazyResourcesAsync()
    {
        lock (_lazyResourcesLock)
        {
            return _lazyResourcesHealthy ??= WaitForLazyResourcesOnceAsync();
        }
    }

    private async Task WaitForLazyResourcesOnceAsync()
    {
        var resources = LazyResources.ToList();

        await WaitForHealthyAsync(resources);

        if (resources.Contains(ResourceNames.Nextcloud))
        {
            await WarmUpNextcloudAsync();
        }
    }

    /// <summary>
    /// Lists the account root once, so that no test pays for the first WebDAV request of a started Nextcloud: 290 ms
    /// against 35 to 80 ms for the next ones (measured on the stack's image, 2026-12-19). The health check asks
    /// <c>/status.php</c>, which loads none of that code. A failure is left to the tests.
    /// </summary>
    private async Task WarmUpNextcloudAsync()
    {
        try
        {
            var root = new Uri(Environment.GetEnvironmentVariable("NEXTCLOUD_URL")!);
            var credentials = $"{Environment.GetEnvironmentVariable("NEXTCLOUD_LOGIN")}:{Environment.GetEnvironmentVariable("NEXTCLOUD_PASSWORD")}";

            using var client = CreateExternalClient(root);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));

            using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), root);
            request.Headers.Add("Depth", "0");

            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        }
        catch (Exception e)
        {
            Timing.Write($"warmup.nextcloud.failed({e.GetType().Name}: {e.Message})", 0);
        }
    }

    private readonly Lock _documentServerLock = new();
    private Task? _documentServerReady;

    /// <summary>
    /// Waits until the document server has finished starting. Its container has no health check of its own, so the
    /// services start as soon as it runs, and its start has two halves: a first docservice and converter answer within
    /// a second, the fonts and caches are regenerated (~70 s, 2026-11-03), and then supervisor restarts both. A
    /// conversion in flight at that restart hangs and fails with the router's HTML error page, while the test that
    /// asked for it waits out its whole timeout for a file that never comes. The health check already answers in the
    /// first half, so the wait is on the line the restart logs; the health check after it only confirms the router
    /// reaches the new instance. The first caller starts the wait and the others share it, so it costs the run once.
    /// </summary>
    public Task WaitForDocumentServerAsync()
    {
        lock (_documentServerLock)
        {
            return _documentServerReady ??= WaitForDocumentServerStartAsync();
        }
    }

    /// <summary>What supervisor logs once the converter is back after the fonts were regenerated.</summary>
    private const string DocumentServerRestartedLine = "ds:converter: started";

    /// <summary>
    /// How long the restart line is waited for. An image that stops logging it must not stall the suite for the whole
    /// start-up budget: past this the health check alone decides.
    /// </summary>
    private static readonly TimeSpan _documentServerRestartBudget = TimeSpan.FromMinutes(4);

    private async Task WaitForDocumentServerStartAsync()
    {
        // Says at once that a container could not start; the waits below would go on for minutes.
        await WaitForHealthyAsync([ResourceNames.Editors, ASC.AppHost.Configuration.Constants.OpenRestyContainer]);

        await WaitForDocumentServerRestartAsync();
        await PollDocumentServerAsync();
    }

    private async Task WaitForDocumentServerRestartAsync()
    {
        using var restart = new CancellationTokenSource(_documentServerRestartBudget);
        var editors = _app.Services.GetRequiredService<DistributedApplicationModel>().Resources
            .Single(resource => resource.Name == ResourceNames.Editors);

        // An image built with the fonts in it (AddEditors) generates nothing at start and never restarts the converter.
        if (editors.Annotations.OfType<DockerfileBuildAnnotation>().Any())
        {
            return;
        }

        try
        {
            // The watch replays the lines logged before it started, so a server that is long up is seen at once.
            await foreach (var batch in _app.Services.GetRequiredService<ResourceLoggerService>().WatchAsync(editors).WithCancellation(restart.Token))
            {
                if (batch.Any(line => line.Content.Contains(DocumentServerRestartedLine, StringComparison.Ordinal)))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (restart.IsCancellationRequested)
        {
            // Not logged within the budget: fall through to the health check.
        }
    }

    /// <summary>
    /// Waits, once per run, until the router passes requests on to the services. A run starts without it unless
    /// the suite says it needs it (<see cref="NeedsRouter"/>): a test that sends a request through it waits. The probe is answered by People.
    /// </summary>
    public Task WaitForRouterAsync()
    {
        lock (_routerLock)
        {
            return _routerUp ??= PollRouterAsync();
        }
    }

    /// <summary>
    /// Waits, once per run, until Web.Studio is healthy: it serves the socket hub, and a suite may not have it among
    /// the <see cref="Resources"/> it starts with. The hub checks a connection itself, so no router is needed.
    /// </summary>
    public Task WaitForSocketHubAsync()
    {
        lock (_socketHubLock)
        {
            return _socketHubUp ??= WaitForHealthyAsync([ResourceNames.WebStudio]);
        }
    }

    private async Task PollRouterAsync()
    {
        // Says at once that the container could not start; the poll below would ask it for the whole start-up budget.
        await WaitForHealthyAsync([ASC.AppHost.Configuration.Constants.OpenRestyContainer]);

        using var startUp = new CancellationTokenSource(_startUpBudget);
        using var client = new HttpClient(_sharedHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };
        var probe = new Uri(RouterAddress, "api/2.0/people/@self");

        try
        {
            while (true)
            {
                try
                {
                    using var response = await client.GetAsync(probe, startUp.Token);

                    // Anonymous, so 401 is the answer of a service that was reached.
                    if ((int)response.StatusCode < 500)
                    {
                        return;
                    }
                }
                catch (Exception exception) when (!startUp.IsCancellationRequested && exception is HttpRequestException or TaskCanceledException)
                {
                    // Not up yet: the connection is refused or dropped until the container listens.
                }

                await Task.Delay(TimeSpan.FromMilliseconds(500), startUp.Token);
            }
        }
        catch (OperationCanceledException) when (startUp.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"The router did not answer {probe} within {_startUpBudget.TotalMinutes} minutes. The log of the "
                + "openresty container is the one to read.");
        }
    }

    private async Task PollDocumentServerAsync()
    {
        using var startUp = new CancellationTokenSource(_startUpBudget);
        using var client = new HttpClient(_sharedHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) };
        // The router port the services reach the document server through.
        var healthCheck = new Uri(RouterAddress, "ds-vpath/healthcheck");

        try
        {
            while (true)
            {
                try
                {
                    using var response = await client.GetAsync(healthCheck, startUp.Token);

                    if (response.IsSuccessStatusCode && (await response.Content.ReadAsStringAsync(startUp.Token)).Trim() == "true")
                    {
                        return;
                    }
                }
                catch (Exception exception) when (!startUp.IsCancellationRequested && exception is HttpRequestException or TaskCanceledException)
                {
                    // Not up yet: the router answers 502 or the connection is refused until the container listens.
                }

                await Task.Delay(TimeSpan.FromSeconds(2), startUp.Token);
            }
        }
        catch (OperationCanceledException) when (startUp.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"The document server did not answer {healthCheck} within {_startUpBudget.TotalMinutes} minutes. "
                + "The editors container's log is the one to read.");
        }
    }

    /// <summary>
    /// Waits until a service of this run, one of the <see cref="Resources"/>, answers <c>/ready</c> with 200: its warm-up
    /// has ended then. A run starts without waiting for that, because <c>/health</c> answers 200 during the warm-up.
    /// </summary>
    public async Task WaitUntilReadyAsync(string resourceName, CancellationToken cancellationToken)
    {
        using var client = CreateRawClient(_baseAddresses[resourceName], origin: null);
        var deadline = DateTime.UtcNow.Add(_startUpBudget);

        while (true)
        {
            using var response = await client.GetAsync("ready", cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException($"{resourceName} still answered /ready with {(int)response.StatusCode} after {_startUpBudget.TotalMinutes} minutes: {await response.Content.ReadAsStringAsync(cancellationToken)}");
            }

            await Task.Delay(500, cancellationToken);
        }
    }

    private async Task WaitForHealthyAsync(List<string> resources)
    {
        using var startUp = new CancellationTokenSource(_startUpBudget);

        try
        {
            // A resource that failed to start or exited ends the wait at once: it never becomes healthy.
            await Task.WhenAll(resources.SelectMany(HostsOf).Distinct().Select(r => _app.ResourceNotifications.WaitForResourceHealthyAsync(r, WaitBehavior.StopOnResourceUnavailable, startUp.Token)));
        }
        catch (OperationCanceledException) when (startUp.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"{string.Join(", ", resources)} did not come up within {_startUpBudget.TotalMinutes} minutes. The log "
                + "of whichever of them never went healthy is the one to read, not this.");
        }
    }

    private Uri ResolveBaseAddress(string resourceName)
    {
        using var baseClient = _app.CreateHttpClient(HostsOf(resourceName)[0]);
        return baseClient.BaseAddress!;
    }

    private HttpClient CreateRawClient(Uri baseAddress, string? origin) => CreateRawClient(baseAddress, origin, _sharedHandler);

    private HttpClient CreateRawClient(Uri baseAddress, string? origin, SocketsHttpHandler handler)
    {
        // disposeHandler: false — the shared connection pool outlives individual clients and is
        // disposed once with the fixture. Disposing a per-test client must NOT tear down the pool.
        var client = new HttpClient(RoleCopies.Over(RequestTrace.Over(handler), baseAddress), disposeHandler: false) { BaseAddress = baseAddress };

        if (!string.IsNullOrEmpty(origin))
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("Origin", origin);

            // A SaaS stack resolves the tenant from the request host; "localhost" is a portal of its own there.
            if (!Standalone)
            {
                client.DefaultRequestHeaders.Host = new Uri(origin).Host;
            }
        }

        return client;
    }

    public async ValueTask DisposeAsync()
    {
        RequestTrace.Flush();

        try
        {
            // First: what a suite stood up in OnStartedAsync can still hold handles into the running app.
            await OnDisposingAsync();
        }
        catch (Exception ex)
        {
            // Teardown must not mask the original test failure, but a broken suite-specific
            // disposal should still be visible instead of silently vanishing.
            await Console.Error.WriteLineAsync($"OnDisposingAsync failed for {GetType().Name}: {ex}");
        }

        _apiSystemClient.Dispose();

        // Teardown is a large, easily-overlooked share of a run's wall clock — it is Aspire/DCP
        // stopping every project process, and one service that ignores its shutdown token holds up
        // all of them. Measured separately so a regression there is visible instead of invisible.
        try
        {
            await Timing.Measure("teardown.stop", async () => await _app.StopAsync());
            await Timing.Measure("teardown.dispose", async () => await _app.DisposeAsync());
        }
        finally
        {
            // Also when stopping the stack fails: a stub left running would hold its port until the process ends.
            try
            {
                await OnStoppedAsync();
            }
            catch (Exception ex)
            {
                await Console.Error.WriteLineAsync($"OnStoppedAsync failed for {GetType().Name}: {ex}");
            }
        }

        _sharedHandler.Dispose();
        _noRedirectHandler.Dispose();

        // Only after the services are gone: while they run they hold handles inside the folder.
        // For the AppHost itself Aspire generates ProjectPath as the project *directory*.
        var cleanupFailure = await Timing.Measure("teardown.storage",
            () => TestArtifacts.DeleteStorageAsync(Projects.ASC_AppHost.ProjectPath));

        if (cleanupFailure is not null)
        {
            Timing.Write($"cleanup.failed({cleanupFailure.GetType().Name}: {cleanupFailure.Message})", 0);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// The notifications the socket hub dropped so far in this run, as "hub/method" with how many times. One sent before
    /// Web.Studio was up met no hub and is not among them. Nothing
    /// else would ever say so: the operation succeeds and the client stays stale. A suite asks from a test in a
    /// collection with <c>DisableParallelization</c>. A test of another such collection may run after it, and a
    /// notification refused by that test is not reported.
    /// It is a test and not a failure of this fixture's disposal, because that is reported once for every test run.
    /// </summary>
    public async Task<Dictionary<string, int>> FindSocketHubRefusalsAsync()
    {
        await WaitForSocketHubAsync();

        return await SocketHubRefusals.FindAsync(AppPaths.GetTestLogsDirectory(Projects.ASC_AppHost.ProjectPath), _startedAt);
    }

    /// <summary>The lines with the text that this run wrote to the main log of a service, named as its log is, such as <c>files</c>.</summary>
    public Task<List<string>> FindLogLinesAsync(string service, string text)
    {
        return ServiceLogs.FindLinesAsync(service, _startedAt, text);
    }

    /// <summary>Whether a log of the process that serves the hub (Web.Studio or the Monolith) holds the text in this run; its SQL and request logs are read too.</summary>
    public async Task<bool> WebStudioLogContainsAsync(string text)
    {
        foreach (var path in SocketHubRefusals.EnumerateLogs(AppPaths.GetTestLogsDirectory(Projects.ASC_AppHost.ProjectPath), _startedAt))
        {
            await foreach (var line in SocketHubRefusals.ReadLinesAsync(path))
            {
                if (line.Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
