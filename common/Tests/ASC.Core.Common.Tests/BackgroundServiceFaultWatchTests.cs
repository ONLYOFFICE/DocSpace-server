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
/// on the failure itself and leaves the exit code alone, a service that fails only during a requested stop is not reported, and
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
        configure(builder.Services);

        return builder.Build();
    }

    private static WebApplication CreateWebApplication(Action<IServiceCollection> configure)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        configure(builder.Services);

        return builder.Build();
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
    public async Task ServiceThrowsItsOwnCancellation_HostStopsAndTheServiceIsReported()
    {
        using var host = CreateHost(services => services.AddHostedService<SelfCancelingService>());
        var watch = BackgroundServiceFaultWatch.Start(host.Services);

        await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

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
        var watch = BackgroundServiceFaultWatch.Start(host.Services);

        await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        watch.StoppedByFault.Should().BeTrue();
        watch.FaultedServices.Should().Equal(typeof(FailingService).ToString());
        Environment.ExitCode.Should().Be(exitCodeBefore);
    }

    [Fact]
    public async Task RequestedStop_ServiceFailsWhileStopping_IsNotReported()
    {
        using var host = CreateHost(services => services.AddHostedService<FailingOnStopService>());
        var watch = BackgroundServiceFaultWatch.Start(host.Services);

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken).WaitAsync(_hostTimeout, TestContext.Current.CancellationToken);

        host.Services.GetServices<IHostedService>().OfType<FailingOnStopService>().Single().ExecuteTask!.IsFaulted.Should().BeTrue();
        watch.StoppedByFault.Should().BeFalse();
        watch.FaultedServices.Should().BeEmpty();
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
    public void FlushAndExit_LoggingShutdownThrows_StillExits()
    {
        var exited = false;

        var flushAndExit = () => BackgroundServiceFaultWatch.FlushAndExit(NullLogger.Instance, [],
            () => throw new InvalidOperationException("logging shutdown failed"), () => exited = true);

        flushAndExit.Should().Throw<InvalidOperationException>();
        exited.Should().BeTrue();
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<Exception> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error && exception is not null)
            {
                Errors.Add(exception);
            }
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
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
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
