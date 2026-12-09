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
/// <c>BackgroundServiceFaultWatch</c> and <c>RunWithTasksAsync</c>, which exits with code 1 after a background service stopped the
/// host, on a real <see cref="IHost"/> with its default <see cref="BackgroundServiceExceptionBehavior.StopHost"/>: the host stops
/// on the failure itself, rethrows it from RunAsync and StopAsync (.NET 11) and leaves the exit code alone, a service that fails only during a requested stop is not reported, and
/// the stopped callbacks run before the host lifetime stops, which the Windows exit path rests on. The tests that read the
/// process-wide <see cref="Environment.ExitCode"/> stay in this one class, so that they never run in parallel.
/// </summary>
[Trait("Category", "Hosting")]
public class BackgroundServiceFaultWatchTests
{
    private static readonly TimeSpan _hostTimeout = TimeSpan.FromSeconds(30);

    private static IHost CreateHost(Action<IServiceCollection> configure)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        BackgroundServiceFaultWatch.AddBackgroundServiceFaultWatch(builder.Services);
        configure(builder.Services);

        return builder.Build();
    }

    private static WebApplication CreateWebApplication(Action<IServiceCollection> configure, bool registerWatch = true)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        if (registerWatch)
        {
            BackgroundServiceFaultWatch.AddBackgroundServiceFaultWatch(builder.Services);
        }

        configure(builder.Services);

        return builder.Build();
    }

    // from .NET 11 on, RunAsync and StopAsync rethrow the failure of the background service that ended faulted or canceled
    private static async Task<Exception> RunUntilTheServiceFailsAsync(IHost host, string message)
    {
        // taken before the run: RunAsync disposes the container
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();
        var run = () => host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        var thrown = (await run.Should().ThrowAsync<Exception>()).Which;
        thrown.Message.Should().Be(message);
        watch.IsBackgroundServiceFailure(thrown).Should().BeTrue();

        return thrown;
    }

    [Fact]
    public async Task RunWithTasksAsync_BackgroundServiceFails_SetsExitCodeOne()
    {
        var exitCodeBefore = Environment.ExitCode;
        try
        {
            var app = CreateWebApplication(services => services.AddHostedService<FailingAfterStartService>());

            await app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

            Environment.ExitCode.Should().Be(1);
        }
        finally
        {
            Environment.ExitCode = exitCodeBefore;
        }
    }

    [Fact]
    public async Task RunWithTasksAsync_RequestedStop_LeavesTheExitCodeAlone()
    {
        var exitCodeBefore = Environment.ExitCode;
        try
        {
            var app = CreateWebApplication(services => services.AddHostedService<FailingOnStopService>());
            app.Lifetime.ApplicationStarted.Register(app.Lifetime.StopApplication);

            await app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

            Environment.ExitCode.Should().Be(exitCodeBefore);
        }
        finally
        {
            Environment.ExitCode = exitCodeBefore;
        }
    }

    [Fact]
    public async Task RunWithTasksAsync_WatchNotRegistered_ThrowsBeforeTheHostStarts()
    {
        var app = CreateWebApplication(_ => { }, registerWatch: false);

        var run = () => app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        (await run.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be(
            "BackgroundServiceFaultWatch is not registered: call ConfigureDefault on the host builder, or AddBackgroundServiceFaultWatch on its services, before the host is built.");
        app.Lifetime.ApplicationStarted.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task ServiceThrowsItsOwnCancellation_HostStopsAndTheServiceIsReported()
    {
        using var host = CreateHost(services => services.AddHostedService<SelfCancelingService>());
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();

        var thrown = await RunUntilTheServiceFailsAsync(host, "a call of the service timed out");

        thrown.Should().BeOfType<TaskCanceledException>();

        watch.FaultedServices.Should().Equal(typeof(SelfCancelingService).ToString());
    }

    [Fact]
    public async Task StopAsync_StoppedCallbacksRunBeforeTheHostLifetimeStops()
    {
        var order = new ConcurrentQueue<string>();
        using var host = CreateHost(services => services.AddSingleton<IHostLifetime>(new RecordingLifetime(order)));
        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(() => order.Enqueue("stopped callback"));

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        order.Should().Equal("stopped callback", "lifetime stop");
    }

    [Fact]
    public async Task BackgroundServiceFails_HostStopsWithoutAnExitCodeAndTheServiceIsReported()
    {
        var exitCodeBefore = Environment.ExitCode;
        using var host = CreateHost(services =>
        {
            services.AddHostedService<RunningService>();
            services.AddHostedService<FailingService>();
        });
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();

        await RunUntilTheServiceFailsAsync(host, "background service failed");

        watch.StoppedByFault.Should().BeTrue();
        watch.FaultedServices.Should().Equal(typeof(FailingService).ToString());
        Environment.ExitCode.Should().Be(exitCodeBefore);
    }

    [Fact]
    public async Task RequestedStop_ServiceFailsWhileStopping_IsNotReported()
    {
        using var host = CreateHost(services => services.AddHostedService<FailingOnStopService>());
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();

        await host.StartAsync(TestContext.Current.CancellationToken);
        var stop = () => host.StopAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);
        // a canceled ExecuteTask (the stop came first) has no failure of its own for the host to rethrow
        var thrown = await Record.ExceptionAsync(stop);

        // the service ends faulted, or canceled when the stop came before its ExecuteAsync began; the watch would count either
        host.Services.GetServices<IHostedService>().OfType<FailingOnStopService>().Single().ExecuteTask!
            .Should().Match<Task>(task => task.IsFaulted || task.IsCanceled);
        if (thrown is not null)
        {
            watch.IsBackgroundServiceFailure(thrown).Should().BeTrue();
        }

        watch.StoppedByFault.Should().BeFalse();
        watch.FaultedServices.Should().BeEmpty();
    }

    [Fact]
    public async Task RequestedStopWhileStarting_ServiceFailsOnTheStartLinkCancellation_IsNotReported()
    {
        using var host = CreateHost(services => services.AddHostedService<FailingOnStopService>());
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();
        var service = host.Services.GetServices<IHostedService>().OfType<FailingOnStopService>().Single();
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
        // the started callbacks run inside the host's start, while its start token is still linked to ApplicationStopping
        lifetime.ApplicationStarted.Register(() =>
        {
            service.Entered.Task.Wait(_hostTimeout, TestContext.Current.CancellationToken);
            lifetime.StopApplication();
        });

        await RunUntilTheServiceFailsAsync(host, "background service failed while stopping");

        service.ExecuteTask!.IsFaulted.Should().BeTrue();
        watch.StoppedByFault.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_BackgroundServiceFails_ThrowsTheServiceException()
    {
        using var host = CreateHost(services => services.AddHostedService<FailingService>());
        var service = host.Services.GetServices<IHostedService>().OfType<FailingService>().Single();

        var run = () => host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        (await run.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(service.ExecuteTask!.Exception!.InnerException);
    }

    [Fact]
    public async Task RunAsync_TwoBackgroundServicesFail_ThrowsAnAggregateThatIsAServiceFailure()
    {
        using var host = CreateHost(services =>
        {
            services.AddHostedService<FailingService>();
            services.AddHostedService<SecondFailingService>();
        });
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();

        var run = () => host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        var thrown = (await run.Should().ThrowAsync<AggregateException>()).Which;
        thrown.InnerExceptions.Select(e => e.Message).Should().BeEquivalentTo("background service failed", "second background service failed");
        watch.IsBackgroundServiceFailure(thrown).Should().BeTrue();
    }

    [Fact]
    public void IsBackgroundServiceFailure_AnotherException_IsFalse()
    {
        using var host = CreateHost(_ => { });
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();

        watch.IsBackgroundServiceFailure(new InvalidOperationException("background service failed")).Should().BeFalse();
        watch.IsBackgroundServiceFailure(new AggregateException()).Should().BeFalse();
    }

    [Fact]
    public async Task RunWithTasksAsync_HostedServiceStopFails_ThrowsItsException()
    {
        var app = CreateWebApplication(services => services.AddHostedService<ThrowingOnStopHostedService>());
        app.Lifetime.ApplicationStarted.Register(app.Lifetime.StopApplication);

        var run = () => app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        (await run.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be("hosted service stop failed");
    }

    [Fact]
    public void ConfigureDefault_RegistersTheWatchAsAHostedService()
    {
        using var host = new HostBuilder().ConfigureDefault().Build();

        host.Services.GetServices<IHostedService>().Should().ContainSingle(service => service is BackgroundServiceFaultWatch)
            .Which.Should().BeSameAs(host.Services.GetRequiredService<BackgroundServiceFaultWatch>());
    }

    // characterization: the watch registers its stopping callback after the host linked its start token to ApplicationStopping, and
    // reads the services first only because a token runs its callbacks in the reverse order of registration
    [Fact]
    public void CancellationToken_Cancel_RunsTheCallbacksInTheReverseOrderOfRegistration()
    {
        using var source = new CancellationTokenSource();
        var order = new List<string>();
        source.Token.Register(() => order.Add("first registered"));
        source.Token.Register(() => order.Add("second registered"));

        source.Cancel();

        order.Should().Equal("second registered", "first registered");
    }

    [Fact]
    public void FlushAndExit_FlushThrows_RunsTheNextFlushShutsLoggingDownAndExits()
    {
        var steps = new List<string>();
        var logger = new RecordingLogger();

        BackgroundServiceFaultWatch.FlushAndExit(logger,
            [() => { steps.Add("tracer"); throw new InvalidOperationException("tracer flush failed"); }, () => steps.Add("meter")],
            () => steps.Add("logging"), () => steps.Add("exit"));

        steps.Should().Equal("tracer", "meter", "logging", "exit");
        logger.Errors.Should().ContainSingle().Which.Message.Should().Be("tracer flush failed");
    }

    // characterization: the tracer and meter providers flush through these SDK calls, which catch a failing processor or exporter themselves; the catch in FlushAndExit guards the rest of a flush step, such as resolving the provider
    [Fact]
    public void OpenTelemetryFlush_ProcessorOrExporterThrows_ReturnsFalseWithoutThrowing()
    {
        using var processor = new ThrowingProcessor();
        var exporter = new ThrowingMetricExporter();
        using var reader = new OpenTelemetry.Metrics.PeriodicExportingMetricReader(exporter, int.MaxValue);

        var flushProcessor = () => processor.ForceFlush(1000);
        var collectMetrics = () => reader.Collect(1000);

        flushProcessor.Should().NotThrow().Which.Should().BeFalse();
        collectMetrics.Should().NotThrow().Which.Should().BeFalse();
        processor.Flushes.Should().Be(1);
        exporter.Exports.Should().Be(1);
    }

    [Fact]
    public async Task OnHostStopped_FaultUnderWindowsService_FlushesTheRegisteredProvidersThenShutsLoggingDownAndExits()
    {
        using var processor = new CountingProcessor();
        var exporter = new CountingMetricExporter();
        using var tracerProvider = BuildTracerProvider(processor);
        using var meterProvider = BuildMeterProvider(exporter);
        var steps = new List<string>();
        var logger = new RecordingLogger();
        using var host = CreateHost(services =>
        {
            services.AddSingleton(tracerProvider);
            services.AddSingleton(meterProvider);
            services.AddHostedService<FailingService>();
        });
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();
        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(() => watch.OnHostStopped(host.Services, logger,
            isWindowsService: true, () => steps.Add($"logging after {processor.Flushes} trace and {exporter.Exports} metric flushes"), () => steps.Add("exit")));

        await RunUntilTheServiceFailsAsync(host, "background service failed");

        steps.Should().Equal("logging after 1 trace and 1 metric flushes", "exit");
        logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Critical)
            .Which.Message.Should().Contain(typeof(FailingService).ToString());
    }

    [Fact]
    public async Task OnHostStopped_FaultOutsideWindowsService_LogsWithoutFlushOrExit()
    {
        using var processor = new CountingProcessor();
        using var tracerProvider = BuildTracerProvider(processor);
        var steps = new List<string>();
        var logger = new RecordingLogger();
        using var host = CreateHost(services =>
        {
            services.AddSingleton(tracerProvider);
            services.AddHostedService<FailingService>();
        });
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();
        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(() => watch.OnHostStopped(host.Services, logger,
            isWindowsService: false, () => steps.Add("logging"), () => steps.Add("exit")));

        await RunUntilTheServiceFailsAsync(host, "background service failed");

        steps.Should().BeEmpty();
        processor.Flushes.Should().Be(0);
        logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Critical);
    }

    [Fact]
    public async Task OnHostStopped_RequestedStop_DoesNothing()
    {
        var steps = new List<string>();
        var logger = new RecordingLogger();
        using var host = CreateHost(services => services.AddHostedService<RunningService>());
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
        lifetime.ApplicationStarted.Register(lifetime.StopApplication);
        lifetime.ApplicationStopped.Register(() => watch.OnHostStopped(host.Services, logger, isWindowsService: true,
            () => steps.Add("logging"), () => steps.Add("exit")));

        await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        steps.Should().BeEmpty();
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task OnHostStopped_CriticalLogThrowsUnderWindowsService_StillFlushesShutsLoggingDownAndExits()
    {
        using var processor = new CountingProcessor();
        using var tracerProvider = BuildTracerProvider(processor);
        var steps = new List<string>();
        Exception? thrown = null;
        using var host = CreateHost(services =>
        {
            services.AddSingleton(tracerProvider);
            services.AddHostedService<FailingService>();
        });
        var watch = host.Services.GetRequiredService<BackgroundServiceFaultWatch>();
        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(() =>
        {
            try
            {
                watch.OnHostStopped(host.Services, new ThrowingLogger(LogLevel.Critical), isWindowsService: true,
                    () => steps.Add($"logging after {processor.Flushes} trace flushes"), () => steps.Add("exit"));
            }
            catch (Exception e)
            {
                thrown = e;
            }
        });

        await RunUntilTheServiceFailsAsync(host, "background service failed");

        steps.Should().Equal("logging after 1 trace flushes", "exit");
        thrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be("Critical log failed");
    }

    [Fact]
    public void FlushAndExit_FlushErrorLogThrows_RunsTheNextFlushShutsLoggingDownAndExits()
    {
        var steps = new List<string>();

        var flushAndExit = () => BackgroundServiceFaultWatch.FlushAndExit(new ThrowingLogger(LogLevel.Error),
            [() => throw new InvalidOperationException("tracer flush failed"), () => steps.Add("meter")], () => steps.Add("logging"), () => steps.Add("exit"));

        flushAndExit.Should().NotThrow();
        steps.Should().Equal("meter", "logging", "exit");
    }

    [Fact]
    public void FlushAndExit_LoggingShutdownThrows_StillExits()
    {
        var exited = false;

        var flushAndExit = () => BackgroundServiceFaultWatch.FlushAndExit(NullLogger.Instance, [],
            () => throw new InvalidOperationException("logging shutdown failed"), () => exited = true);

        flushAndExit.Should().Throw<InvalidOperationException>();
        exited.Should().BeTrue();
    }

    // the OpenTelemetry instrumentation packages define builder extension classes of the same names, so the SDK ones are reached by reflection
    private static OpenTelemetry.Trace.TracerProvider BuildTracerProvider(OpenTelemetry.BaseProcessor<System.Diagnostics.Activity> processor)
    {
        var extensions = typeof(OpenTelemetry.Sdk).Assembly.GetType("OpenTelemetry.Trace.TracerProviderBuilderExtensions", throwOnError: true)!;
        var builder = OpenTelemetry.Sdk.CreateTracerProviderBuilder();
        extensions.GetMethod("AddProcessor", [typeof(OpenTelemetry.Trace.TracerProviderBuilder), typeof(OpenTelemetry.BaseProcessor<System.Diagnostics.Activity>)])!
            .Invoke(null, [builder, processor]);

        return (OpenTelemetry.Trace.TracerProvider)extensions.GetMethod("Build", [typeof(OpenTelemetry.Trace.TracerProviderBuilder)])!.Invoke(null, [builder])!;
    }

    private static OpenTelemetry.Metrics.MeterProvider BuildMeterProvider(OpenTelemetry.BaseExporter<OpenTelemetry.Metrics.Metric> exporter)
    {
        var extensions = typeof(OpenTelemetry.Sdk).Assembly.GetType("OpenTelemetry.Metrics.MeterProviderBuilderExtensions", throwOnError: true)!;
        var builder = OpenTelemetry.Sdk.CreateMeterProviderBuilder();
        extensions.GetMethod("AddReader", [typeof(OpenTelemetry.Metrics.MeterProviderBuilder), typeof(OpenTelemetry.Metrics.MetricReader)])!
            .Invoke(null, [builder, new OpenTelemetry.Metrics.PeriodicExportingMetricReader(exporter, int.MaxValue)]);

        return (OpenTelemetry.Metrics.MeterProvider)extensions.GetMethod("Build", [typeof(OpenTelemetry.Metrics.MeterProviderBuilder)])!.Invoke(null, [builder])!;
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IEnumerable<Exception> Errors => Entries.Where(entry => entry is { Level: LogLevel.Error, Exception: not null }).Select(entry => entry.Exception!);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Entries)
            {
                Entries.Add((logLevel, formatter(state, exception), exception));
            }
        }
    }

    private sealed class ThrowingLogger(LogLevel failingLevel) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == failingLevel)
            {
                throw new InvalidOperationException($"{logLevel} log failed");
            }
        }
    }

    private sealed class CountingProcessor : OpenTelemetry.BaseProcessor<System.Diagnostics.Activity>
    {
        public int Flushes { get; private set; }

        protected override bool OnForceFlush(int timeoutMilliseconds)
        {
            Flushes++;

            return true;
        }
    }

    private sealed class CountingMetricExporter : OpenTelemetry.BaseExporter<OpenTelemetry.Metrics.Metric>
    {
        public int Exports { get; private set; }

        public override OpenTelemetry.ExportResult Export(in OpenTelemetry.Batch<OpenTelemetry.Metrics.Metric> batch)
        {
            Exports++;

            return OpenTelemetry.ExportResult.Success;
        }
    }

    private sealed class ThrowingProcessor : OpenTelemetry.BaseProcessor<System.Diagnostics.Activity>
    {
        public int Flushes { get; private set; }

        protected override bool OnForceFlush(int timeoutMilliseconds)
        {
            Flushes++;

            throw new InvalidOperationException("trace exporter failed");
        }
    }

    private sealed class ThrowingMetricExporter : OpenTelemetry.BaseExporter<OpenTelemetry.Metrics.Metric>
    {
        public int Exports { get; private set; }

        public override OpenTelemetry.ExportResult Export(in OpenTelemetry.Batch<OpenTelemetry.Metrics.Metric> batch)
        {
            Exports++;

            throw new InvalidOperationException("metric exporter failed");
        }
    }

    private sealed class RunningService : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private sealed class FailingService : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();

            throw new InvalidOperationException("background service failed");
        }
    }

    // fails only once the host has started, so that the failure cannot cancel the Kestrel start
    private sealed class SecondFailingService : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();
            throw new InvalidOperationException("second background service failed");
        }
    }

    private sealed class ThrowingOnStopHostedService : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("hosted service stop failed");
    }

    private sealed class FailingAfterStartService(IHostApplicationLifetime lifetime) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
            {
                await started.Task.WaitAsync(stoppingToken);
            }

            throw new InvalidOperationException("background service failed");
        }
    }

    private sealed class SelfCancelingService : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();

            throw new TaskCanceledException("a call of the service timed out");
        }
    }

    private sealed class RecordingLifetime(ConcurrentQueue<string> order) : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken)
        {
            order.Enqueue("lifetime stop");

            return Task.CompletedTask;
        }
    }

    private sealed class FailingOnStopService : BackgroundService
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            Entered.TrySetResult();

            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                throw new InvalidOperationException("background service failed while stopping");
            }
        }
    }
}
