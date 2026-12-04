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
/// <see cref="BackgroundServiceExceptionBehavior.StopHost"/> the host then stops as cleanly as on a requested stop.
/// </summary>
public sealed class BackgroundServiceFaultWatch
{
    private volatile IReadOnlyList<string> _faultedServices = [];

    private BackgroundServiceFaultWatch()
    {
    }

    /// <summary>
    /// The background services that had already failed when the host began to stop; empty until then.
    /// </summary>
    public IReadOnlyList<string> FaultedServices => _faultedServices;

    public bool StoppedByFault => _faultedServices.Count > 0;

    /// <summary>
    /// Starts watching the host the <paramref name="services"/> belong to; call it before the host runs.
    /// </summary>
    public static BackgroundServiceFaultWatch Start(IServiceProvider services)
    {
        var watch = new BackgroundServiceFaultWatch();
        var applicationLifetime = services.GetRequiredService<IHostApplicationLifetime>();

        // read when stopping begins, as a failure after a requested stop did not stop the host; a canceled task counts, as the host stops on an OperationCanceledException the service threw itself
        applicationLifetime.ApplicationStopping.Register(() =>
        {
            watch._faultedServices = services.GetServices<IHostedService>()
                .OfType<BackgroundService>()
                .Where(service => service.ExecuteTask is { IsFaulted: true } or { IsCanceled: true })
                .Select(service => service.GetType().ToString())
                .ToList();
        });

        return watch;
    }

    /// <summary>
    /// Runs every flush, then <paramref name="shutdownLogging"/>, then <paramref name="exit"/>; a step that throws skips none of the later ones.
    /// </summary>
    /// <remarks>A flush that throws is logged; an exception of <paramref name="shutdownLogging"/> reaches the caller after <paramref name="exit"/>.</remarks>
    public static void FlushAndExit(ILogger logger, IEnumerable<System.Action> flushes, System.Action shutdownLogging, System.Action exit)
    {
        foreach (var flush in flushes)
        {
            try
            {
                flush();
            }
            catch (Exception e)
            {
                logger.ErrorTelemetryFlushBeforeExitFailed(e);
            }
        }

        try
        {
            shutdownLogging();
        }
        finally
        {
            exit();
        }
    }
}
