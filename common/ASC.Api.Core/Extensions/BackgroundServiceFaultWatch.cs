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

namespace ASC.Api.Core.Extensions;

/// <summary>
/// Tells whether the host stopped because a background service failed: under the default
/// <see cref="BackgroundServiceExceptionBehavior.StopHost"/> the host then stops, and from .NET 11 on its <c>RunAsync</c> rethrows the
/// failure (<see cref="IsBackgroundServiceFailure"/>).
/// </summary>
/// <remarks>
/// Registered by <see cref="HostBuilderExtension.ConfigureDefault"/> through <see cref="AddBackgroundServiceFaultWatch"/>.
/// </remarks>
public sealed class BackgroundServiceFaultWatch(IServiceProvider services, IHostApplicationLifetime applicationLifetime) : IHostedLifecycleService
{
    private volatile IReadOnlyList<string> _faultedServices = [];

    // taken when the host starts: RunAsync disposes the container before it rethrows a failure that IsBackgroundServiceFailure is asked about
    private volatile IReadOnlyList<BackgroundService> _backgroundServices = [];

    /// <summary>
    /// The background services that had already failed when the host began to stop; empty until then.
    /// </summary>
    public IReadOnlyList<string> FaultedServices => _faultedServices;

    public bool StoppedByFault => _faultedServices.Count > 0;

    // The host links its start token to ApplicationStopping before it calls StartingAsync, and the background services' stopping tokens
    // to that start token, so a stop requested while the host starts cancels them through that link. A token runs its callbacks in the
    // reverse order of registration, so this callback, registered after the link, reads the services before the link cancels them.
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        _backgroundServices = services.GetServices<IHostedService>().OfType<BackgroundService>().ToList();

        // read when stopping begins, as a failure after a requested stop did not stop the host; a canceled task counts, as the host stops on an OperationCanceledException the service threw itself
        applicationLifetime.ApplicationStopping.Register(() =>
        {
            _faultedServices = _backgroundServices
                .Where(service => service.ExecuteTask is { IsFaulted: true } or { IsCanceled: true })
                .Select(service => service.GetType().ToString())
                .ToList();
        });

        return Task.CompletedTask;
    }

    /// <summary>
    /// Whether <paramref name="exception"/> is the failure of the background services that ended faulted or canceled, as the host
    /// rethrows it: from .NET 11 on, <c>RunAsync</c>, <c>StopAsync</c> and <c>WaitForShutdownAsync</c> fault with the exception of such a
    /// service, or with an <see cref="AggregateException"/> of them when several failed.
    /// </summary>
    public bool IsBackgroundServiceFailure(Exception exception)
    {
        var ended = _backgroundServices
            .Select(service => service.ExecuteTask)
            .Where(task => task is { IsFaulted: true } or { IsCanceled: true })
            .ToList();

        IReadOnlyCollection<Exception> thrown = exception is AggregateException aggregate ? aggregate.InnerExceptions : [exception];

        // a faulted service is matched by its own exception object; a canceled task holds none, so its cancellation is matched by type
        return thrown.Count > 0 && thrown.All(e => ended.Any(task => task!.IsFaulted
            ? task.Exception!.InnerExceptions.Contains(e)
            : e is OperationCanceledException));
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Registers the watch as a singleton and as a hosted service of the host.
    /// </summary>
    public static IServiceCollection AddBackgroundServiceFaultWatch(IServiceCollection serviceCollection)
    {
        serviceCollection.TryAddSingleton<BackgroundServiceFaultWatch>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<BackgroundServiceFaultWatch>());

        return serviceCollection;
    }

    /// <summary>
    /// The watch <see cref="AddBackgroundServiceFaultWatch"/> registered in <paramref name="services"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The watch is not registered.</exception>
    public static BackgroundServiceFaultWatch GetRegistered(IServiceProvider services)
    {
        // no fallback to a watch created here: its stopping callback would be registered before the host starts and run after the host
        // cancelled the services, so a stop requested while the host starts would be reported as a fault
        return services.GetService<BackgroundServiceFaultWatch>() ?? throw new InvalidOperationException(
            $"{nameof(BackgroundServiceFaultWatch)} is not registered: call ConfigureDefault on the host builder, or " +
            $"{nameof(AddBackgroundServiceFaultWatch)} on its services, before the host is built.");
    }

    /// <summary>
    /// Call from <see cref="IHostApplicationLifetime.ApplicationStopped"/>: if a background service failure stopped the host, logs the failed
    /// services as Critical and, under a Windows service, flushes the telemetry providers registered in <paramref name="services"/>, then
    /// runs <paramref name="shutdownLogging"/> and <paramref name="exit"/> through <see cref="FlushAndExit"/>, also when the Critical log throws.
    /// </summary>
    public void OnHostStopped(IServiceProvider services, ILogger logger, bool isWindowsService, System.Action shutdownLogging, System.Action exit)
    {
        if (!StoppedByFault)
        {
            return;
        }

        if (!isWindowsService)
        {
            logger.CriticalBackgroundServiceStoppedHost(string.Join(", ", FaultedServices));

            return;
        }

        try
        {
            logger.CriticalBackgroundServiceStoppedHost(string.Join(", ", FaultedServices));
        }
        finally
        {
            FlushTelemetryAndExit(services, logger, shutdownLogging, exit);
        }
    }

    // the container is not disposed yet when the stopped callbacks run, so the exporters are flushed here, each with a 5000 ms timeout; the logging shutdown writes the Critical line
    private static void FlushTelemetryAndExit(IServiceProvider services, ILogger logger, System.Action shutdownLogging, System.Action exit)
    {
        FlushAndExit(logger,
        [
            () =>
            {
                var tracerProvider = services.GetService<OpenTelemetry.Trace.TracerProvider>();
                if (tracerProvider is not null)
                {
                    OpenTelemetry.Trace.TracerProviderExtensions.ForceFlush(tracerProvider, 5000);
                }
            },
            () =>
            {
                var meterProvider = services.GetService<OpenTelemetry.Metrics.MeterProvider>();
                if (meterProvider is not null)
                {
                    OpenTelemetry.Metrics.MeterProviderExtensions.ForceFlush(meterProvider, 5000);
                }
            }
        ], shutdownLogging, exit);
    }

    /// <summary>
    /// Runs every flush, then <paramref name="shutdownLogging"/>, then <paramref name="exit"/>.
    /// </summary>
    /// <remarks>
    /// A flush that throws is logged as an error, and the next flush runs even if that error log throws too;
    /// <paramref name="exit"/> runs even if <paramref name="shutdownLogging"/> throws.
    /// </remarks>
    public static void FlushAndExit(ILogger logger, IEnumerable<System.Action> flushes, System.Action shutdownLogging, System.Action exit)
    {
        try
        {
            foreach (var flush in flushes)
            {
                try
                {
                    flush();
                }
                catch (Exception e)
                {
                    try
                    {
                        logger.ErrorTelemetryFlushBeforeExitFailed(e);
                    }
                    catch
                    {
                        // the logging itself is failing, so the flush failure cannot be reported; the remaining flushes and the exit still run
                    }
                }
            }

            shutdownLogging();
        }
        finally
        {
            exit();
        }
    }
}
