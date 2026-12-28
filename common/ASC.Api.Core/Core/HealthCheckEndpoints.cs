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

namespace ASC.Api.Core.Core;

/// <summary>
/// The health endpoints of a service host.
/// </summary>
public static class HealthCheckEndpoints
{
    /// <summary>
    /// Maps <c>/health</c> (every check), <c>/ready</c> (the checks tagged "services": may the service get requests)
    /// and <c>/liveness</c> (the process itself). A warm-up in progress is Degraded: <c>/health</c> answers it with
    /// 200, so that a container is not restarted while it warms up, and <c>/ready</c> with 503.
    /// Both skip the rest of the pipeline, where the lookup of the portal fails without the database.
    /// </summary>
    public static void MapServiceHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health", new HealthCheckOptions
        {
            Predicate = _ => true,
            ResponseWriter = WriteResponseAsync
        }).ShortCircuit();

        endpoints.MapHealthChecks("/ready", new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("services"),
            ResultStatusCodes = { [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable },
            ResponseWriter = WriteResponseAsync
        }).ShortCircuit();

        endpoints.MapHealthChecks("/liveness", new HealthCheckOptions { Predicate = r => r.Name.Contains("self") });
    }

    private static async Task WriteResponseAsync(HttpContext httpContext, HealthReport healthReport)
    {
        // every start warms up, and a probe asks every few seconds: a warm-up in progress is not a failure to log
        var failedEntries = healthReport.Entries
            .Where(e => e.Value.Status != HealthStatus.Healthy && !(e.Value.Status == HealthStatus.Degraded && e.Value.Tags.Contains("warmup")))
            .ToList();

        if (failedEntries.Count > 0)
        {
            var logger = httpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ASC.Api.HealthChecks");
            logger.ErrorHealthCheckFailed(healthReport.Status.ToString(), healthReport.TotalDuration.TotalMilliseconds);

            foreach (var entry in failedEntries)
            {
                logger.ErrorHealthCheckEntry(entry.Key,
                    entry.Value.Status.ToString(),
                    entry.Value.Duration.TotalMilliseconds,
                    entry.Value.Description);
            }
        }

        await UIResponseWriter.WriteHealthCheckUIResponse(httpContext, healthReport);
    }
}
