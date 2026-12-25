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

namespace ASC.Api.Core.Log;

internal static partial class HostExtensionLogger
{
    [LoggerMessage(LogLevel.Information, "Startup task {TaskName} completed in {ElapsedMs:F1} ms")]
    public static partial void InfoStartupTaskCompleted(this ILogger logger, string taskName, double elapsedMs);

    [LoggerMessage(LogLevel.Error, "Startup task {TaskName} failed")]
    public static partial void ErrorStartupTaskFailed(this ILogger logger, string taskName, Exception error);

    [LoggerMessage(LogLevel.Information, "All startup tasks completed in {ElapsedMs:F1} ms")]
    public static partial void InfoAllStartupTasksCompleted(this ILogger logger, double elapsedMs);

    [LoggerMessage(LogLevel.Information, "Warm-up completed in {ElapsedMs:F1} ms: the service reports ready")]
    public static partial void InfoWarmupCompleted(this ILogger logger, double elapsedMs);

    [LoggerMessage(LogLevel.Warning, "The service reports ready after {Limit} although the warm-up has not completed: {TaskNames}")]
    public static partial void WarnWarmupLimitReached(this ILogger logger, TimeSpan limit, string taskNames);

    [LoggerMessage(LogLevel.Critical, "The host stopped because background services failed: {services}")]
    public static partial void CriticalBackgroundServiceStoppedHost(this ILogger logger, string services);

    [LoggerMessage(LogLevel.Error, "Flushing the telemetry before the exit failed")]
    public static partial void ErrorTelemetryFlushBeforeExitFailed(this ILogger logger, Exception error);

    [LoggerMessage(LogLevel.Warning, "{VariableName} is set: running in OpenAPI document generation mode - " +
        "background services, startup tasks and Redis are disabled. Never set this variable for a real service")]
    public static partial void WarnDocumentGenerationForced(this ILogger logger, string variableName);

    [LoggerMessage(LogLevel.Information, "{ConfigurationKey} is off: the whole host is built on Autofac, not on the built-in container")]
    public static partial void InfoAutofacContainer(this ILogger logger, string configurationKey);
}
