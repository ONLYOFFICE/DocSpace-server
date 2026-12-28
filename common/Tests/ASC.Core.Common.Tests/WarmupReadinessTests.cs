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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The readiness of a service host during its warm-up, over HTTP, with the registration and the endpoints of the
/// services: <c>/ready</c> waits for the warm-up tasks and for no other background task, <c>/health</c> does not wait.
/// </summary>
[Trait("Category", "Hosting")]
public class WarmupReadinessTests
{
    private const string ReadyPath = "/ready";
    private const string HealthPath = "/health";
    private const string CreateFilePath = "/api/2.0/files/@my/file";

    private static readonly TimeSpan _hostTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Ready_WarmupRuns_Answers503UntilItEnds()
    {
        var warmup = new PendingWarmupTask();
        await using var host = await RunningHost.StartAsync(services => services.AddSingleton<IStartupTask>(warmup));

        (await host.GetStatusAsync(ReadyPath)).Should().Be(HttpStatusCode.ServiceUnavailable);
        (await host.GetStatusAsync(HealthPath)).Should().Be(HttpStatusCode.OK, "a container must not be restarted because it warms up");
        host.HealthCheckErrors.Should().BeEmpty("a warm-up is a part of every start");

        warmup.End.SetResult();

        await host.WaitUntilReadyAsync();
    }

    [Fact]
    public async Task Ready_OtherTaskRuns_DoesNotWaitForIt()
    {
        await using var host = await RunningHost.StartAsync(services => services.AddSingleton<IStartupTask>(new PendingTask()));

        await host.WaitUntilReadyAsync();
    }

    [Fact]
    public async Task Ready_WarmupFails_ServiceBecomesReady()
    {
        var warmup = new PendingWarmupTask();
        await using var host = await RunningHost.StartAsync(services => services.AddSingleton<IStartupTask>(warmup));

        warmup.End.SetException(new InvalidOperationException("the warm-up failed"));

        await host.WaitUntilReadyAsync();
    }

    [Fact]
    public async Task Ready_AwaitedTaskTimesOut_ServiceStartsAndBecomesReady()
    {
        await using var host = await RunningHost.StartAsync(services => services.AddSingleton<IStartupTask>(new TimedOutTask()));

        await host.WaitUntilReadyAsync();

        host.Log.Should().ContainSingle(entry => entry.Level == LogLevel.Error && entry.Message.Contains(nameof(TimedOutTask)));
    }

    [Fact]
    public async Task Ready_WarmupHangs_ServiceBecomesReadyAtTheLimitAndNamesTheTask()
    {
        await using var host = await RunningHost.StartAsync(services => services
            .AddSingleton(new WarmupState { Limit = TimeSpan.FromMilliseconds(200) })
            .AddSingleton<IStartupTask>(new PendingWarmupTask()));

        await host.WaitUntilReadyAsync();

        host.Log.Should().ContainSingle(entry => entry.Level == LogLevel.Warning && entry.Message.Contains(nameof(PendingWarmupTask)));
    }

    [Fact]
    public async Task Ready_ServiceStopsDuringTheWarmup_DoesNotReportReady()
    {
        var state = new WarmupState();
        var warmup = new PendingWarmupTask();
        await using var host = await RunningHost.StartAsync(services => services.AddSingleton(state).AddSingleton<IStartupTask>(warmup));
        host.Stopping.Register(() => warmup.End.SetResult());

        await host.StopAsync();
        // nothing awaits the task that reports the readiness, so a late report needs the time to show up
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        state.IsReady.Should().BeFalse();
        host.Log.Should().NotContain(entry => entry.Message.Contains("reports ready"));
    }

    [Fact]
    public async Task Ready_CheckOfTheServicesFails_Answers503AndLogsIt()
    {
        await using var host = await RunningHost.StartAsync(services => services
            .AddHealthChecks()
            .AddCheck("database", () => HealthCheckResult.Unhealthy(), tags: ["services"]));

        (await host.GetStatusAsync(ReadyPath)).Should().Be(HttpStatusCode.ServiceUnavailable);
        host.HealthCheckErrors.Should().Contain(message => message.Contains("database"));
    }

    [Fact]
    public async Task Ready_PipelineFails_StillAnswersTheStateOfTheService()
    {
        var warmup = new PendingWarmupTask();
        await using var host = await RunningHost.StartAsync(
            services => services.AddSingleton<IStartupTask>(warmup),
            app => app.Use((HttpContext _, RequestDelegate _) => throw new InvalidOperationException("no database, no portal")));

        (await host.GetStatusAsync(ReadyPath)).Should().Be(HttpStatusCode.ServiceUnavailable);

        warmup.End.SetResult();

        await host.WaitUntilReadyAsync();
    }

    [Fact]
    public async Task Ready_CheckIgnoresTheCancellation_Answers503AtItsTimeout()
    {
        await using var host = await RunningHost.StartAsync(services => services
            .AddHealthChecks()
            .Add(new HealthCheckRegistration("deaf", _ => new TimeLimitedHealthCheck(new DeafCheck()), null, ["services"], TimeSpan.FromMilliseconds(200))));

        var status = await host.GetStatusAsync(ReadyPath).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        status.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData(HealthPath)]
    [InlineData(ReadyPath)]
    public async Task HealthEndpoint_ProbeGivesUpBeforeTheCheckEnds_LogsTheFailedChecks(string path)
    {
        var deaf = new DeafCheck();
        var databaseStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = await RunningHost.StartAsync(services => services
            // a check still queued when the probe gives up is cancelled with the whole report: only those the test waits for may run
            .Configure<HealthCheckServiceOptions>(options => options.Registrations.Clear())
            .AddHealthChecks()
            .Add(new HealthCheckRegistration("deaf", _ => new TimeLimitedHealthCheck(deaf), null, ["services"], _hostTimeout * 2))
            .AddCheck("database", () =>
            {
                databaseStarted.TrySetResult();

                return HealthCheckResult.Unhealthy();
            }, tags: ["services"]));
        using var probe = new CancellationTokenSource();

        var answer = host.Client.GetAsync(path, probe.Token);
        await Task.WhenAll(deaf.Started.Task, databaseStarted.Task).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);
        await probe.CancelAsync();

        await FluentActions.Awaiting(() => answer).Should().ThrowAsync<OperationCanceledException>();
        await WaitUntilAsync(() => Task.FromResult(host.HealthCheckErrors.Any(message => message.Contains("deaf"))), "the log must name the check without an answer");
        await WaitUntilAsync(() => Task.FromResult(host.HealthCheckErrors.Any(message => message.Contains("database"))), "the results of the other checks must not be lost");
    }

    [Fact]
    public void AddCustomHealthCheck_RedisIsConfigured_ItsCheckIsTimeLimited()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:0:name"] = "default",
                ["ConnectionStrings:0:connectionString"] = "none",
                ["Redis:Hosts:0:Host"] = "127.0.0.1"
            })
            .Build();
        using var provider = new ServiceCollection().AddCustomHealthCheck(configuration).BuildServiceProvider();

        var registration = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.Single(r => r.Name == "redis");

        registration.Factory(provider).Should().BeOfType<TimeLimitedHealthCheck>();
        registration.Timeout.Should().Be(TimeSpan.FromSeconds(15), "without a timeout nothing ends the check early");
    }

    /// <summary>
    /// Characterization of the real check and client: the reason for <see cref="TimeLimitedHealthCheck"/>. The timeouts
    /// are shorter than those of buildtools/config/redis.json.
    /// </summary>
    [Fact]
    public async Task RedisHealthCheck_RedisIsNotThere_IgnoresTheCancellationWithoutTheTimeLimit()
    {
        var configuration = new RedisConfiguration
        {
            Hosts = [new RedisHost { Host = "127.0.0.1", Port = 1 }],
            ConnectTimeout = 1000,
            SyncTimeout = 10_000,
            ConnectRetry = 2,
            Database = 0,
            PoolSize = 1
        };
        await using var connection = await ConnectionMultiplexer.ConnectAsync(configuration.ConfigurationOptions);
        var check = new RedisHealthCheck(connection);
        var context = new HealthCheckContext { Registration = new HealthCheckRegistration("redis", check, null, null) };
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        var unlimited = check.CheckHealthAsync(context, cancellation.Token);
        var limited = await new TimeLimitedHealthCheck(check).CheckHealthAsync(context, cancellation.Token);

        limited.Status.Should().Be(HealthStatus.Unhealthy);
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        unlimited.IsCompleted.Should().BeFalse("the check goes on after its cancellation");
    }

    [Fact]
    public async Task WarmupFileCreation_NothingItNeedsIsThere_StillSendsItsRequestWithoutCredentials()
    {
        var request = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = await RunningHost.StartAsync(
            services => services.AddHttpClient().AddStartupTask<WarmupFileCreationStartupTask>(),
            app => app.MapPost(CreateFilePath, (HttpContext context) =>
            {
                request.TrySetResult(context.Request.Headers.Authorization.ToString() + context.Request.Headers.Cookie);
                return Results.Unauthorized();
            }));

        (await request.Task.WaitAsync(_hostTimeout, TestContext.Current.CancellationToken)).Should().BeEmpty();
        await host.WaitUntilReadyAsync();
        host.Log.Should().NotContain(entry => entry.Message.Contains("request failed"), "the refusal is the answer it expects");
    }

    [Fact]
    public async Task WarmupFileCreation_RequestIsNotRefusedAsUnauthenticated_LogsThatItFailed()
    {
        await using var host = await RunningHost.StartAsync(services => services.AddHttpClient().AddStartupTask<WarmupFileCreationStartupTask>());

        await host.WaitUntilReadyAsync();

        host.Log.Should().ContainSingle(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("request failed"), "nothing answers the path with 401");
    }

    [Fact]
    public async Task WarmupFileCreation_NoPlainHttpAddress_LogsThatTheRequestFailed()
    {
        await using var host = await RunningHost.StartAsync(services => services
            .AddHttpClient()
            .AddSingleton<IStartupTask>(provider => ActivatorUtilities.CreateInstance<WarmupFileCreationStartupTask>(provider, new ServerWithoutAddress())));

        await host.WaitUntilReadyAsync();

        host.Log.Should().ContainSingle(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("request failed"));
    }

    [Fact]
    public async Task WarmupFileCreation_SignsInOutsideTheContextOfTheHost()
    {
        var hostContext = new ContextProbe();
        var warmupContext = new ContextProbe();
        await using var host = await RunningHost.StartAsync(services => services
            .AddSingleton<IStartupTask>(hostContext)
            .AddStartupTask<WarmupFileCreationStartupTask>()
            .AddHttpClient("customHttpClientNoCookie").ConfigurePrimaryHttpMessageHandler(() => warmupContext));

        await host.WaitUntilReadyAsync();

        hostContext.Seen.Should().NotBeNull("the hosted services and the queued jobs inherit it");
        warmupContext.Seen.Should().NotBeNull().And.NotBeSameAs(hostContext.Seen);
    }

    private sealed class ContextProbe : HttpMessageHandler, IStartupTask
    {
        public CustomSynchronizationContext? Seen { get; private set; }

        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            Seen = CustomSynchronizationContext.CurrentContext;

            return Task.CompletedTask;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await ExecuteAsync(cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string because)
    {
        var start = TimeProvider.System.GetTimestamp();
        while (!await condition())
        {
            TimeProvider.System.GetElapsedTime(start).Should().BeLessThan(_hostTimeout, because);
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    private sealed class DeafCheck : IHealthCheck
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();

            return new TaskCompletionSource<HealthCheckResult>().Task;
        }
    }

    private sealed class ServerWithoutAddress : IServer
    {
        public IFeatureCollection Features { get; } = new FeatureCollection();

        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Dispose()
        {
        }
    }

    private sealed class TimedOutTask : IStartupTask
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default) => throw new TaskCanceledException("a call of the task timed out");
    }

    private sealed class PendingWarmupTask : PendingTask, IWarmupStartupTask;

    private class PendingTask : IStartupTaskNotAwaitable
    {
        public TaskCompletionSource End { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task ExecuteAsync(CancellationToken cancellationToken = default) => End.Task;
    }

    private sealed class RunningHost(WebApplication app, Task run, HttpClient client, RecordingLoggerProvider logs) : IAsyncDisposable
    {
        public IEnumerable<(LogLevel Level, string Message, string Category)> Log => logs.Entries;

        public IEnumerable<string> HealthCheckErrors => Log
            .Where(entry => entry is { Category: "ASC.Api.HealthChecks", Level: LogLevel.Error })
            .Select(entry => entry.Message);

        public static async Task<RunningHost> StartAsync(Action<IServiceCollection> configure, Action<WebApplication>? map = null)
        {
            var logs = new RecordingLoggerProvider();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders().AddProvider(logs);

            // a connection string of no known provider: the registration adds no check of a database then
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:0:name"] = "default", ["ConnectionStrings:0:connectionString"] = "none" })
                .Build();

            BackgroundServiceFaultWatch.AddBackgroundServiceFaultWatch(builder.Services);
            builder.Services.AddCustomHealthCheck(configuration);
            configure(builder.Services);

            var app = builder.Build();
            app.MapServiceHealthChecks();
            map?.Invoke(app);

            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            app.Lifetime.ApplicationStarted.Register(() => started.SetResult());
            var run = app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken);
            await await Task.WhenAny(run, started.Task).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

            return new RunningHost(app, run, new HttpClient { BaseAddress = new Uri(app.Urls.Single()) }, logs);
        }

        public CancellationToken Stopping => app.Lifetime.ApplicationStopping;

        public HttpClient Client => client;

        public async Task<HttpStatusCode> GetStatusAsync(string path)
        {
            using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

            return response.StatusCode;
        }

        public Task WaitUntilReadyAsync()
        {
            return WaitUntilAsync(async () => await GetStatusAsync(ReadyPath) == HttpStatusCode.OK, "the service must become ready");
        }

        public async Task StopAsync()
        {
            // the end of the run disposes the host
            if (!run.IsCompleted)
            {
                app.Lifetime.StopApplication();
            }

            await run.WaitAsync(_hostTimeout);
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await StopAsync();
        }
    }
}
