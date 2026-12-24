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

namespace ASC.Data.Backup.Core.Log;
internal static partial class RestorePortalTaskLogger
{
    [LoggerMessage(LogLevel.Debug, "begin restore portal")]
    public static partial void DebugBeginRestorePortal(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "begin restore data")]
    public static partial void DebugBeginRestoreData(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "end restore data")]
    public static partial void DebugEndRestoreData(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "clear cache")]
    public static partial void DebugClearCache(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "refresh license")]
    public static partial void DebugRefreshLicense(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "end restore portal")]
    public static partial void DebugEndRestorePortal(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "begin restore storage")]
    public static partial void DebugBeginRestoreStorage(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "end restore storage")]
    public static partial void DebugEndRestoreStorage(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Debug, "Restore from {fileName}")]
    public static partial void DebugRestoreFrom(this ILogger<RestorePortalTask> logger, string fileName);

    [LoggerMessage(LogLevel.Error, "RunJob")]
    public static partial void ErrorRunJob(this ILogger<RestorePortalTask> logger, Exception exception);

    [LoggerMessage(LogLevel.Debug, "webhook deliveries unscheduled after the dump restore: {count}")]
    public static partial void DebugClearWebhookSchedule(this ILogger<RestorePortalTask> logger, int count);

    [LoggerMessage(LogLevel.Warning, "can't unschedule the webhook deliveries after the dump restore")]
    public static partial void WarningCantClearWebhookSchedule(this ILogger<RestorePortalTask> logger, Exception exception);

    [LoggerMessage(LogLevel.Error, "the dump holds MySQL statements, which PostgreSQL cannot run; a dump taken on PostgreSQL restores on PostgreSQL")]
    public static partial void ErrorMySqlDumpOnPostgreSql(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Error, "the dump holds rows, which only PostgreSQL restores")]
    public static partial void ErrorDumpOfRowsOnMySql(this ILogger<RestorePortalTask> logger);

    [LoggerMessage(LogLevel.Error, "the dump was taken on {source} and restores only on a database of that kind, not on {target}")]
    public static partial void ErrorDumpOfOtherDatabase(this ILogger<RestorePortalTask> logger, string source, string target);

    [LoggerMessage(LogLevel.Error, "the archive lacks page {page} of the table {table} that its manifest names")]
    public static partial void ErrorDumpPageMissing(this ILogger<RestorePortalTask> logger, string table, int page);

    [LoggerMessage(LogLevel.Error, "the dump was taken after migrations this database has not applied: {migrations}")]
    public static partial void ErrorDumpOfNewerVersion(this ILogger<RestorePortalTask> logger, string migrations);

    [LoggerMessage(LogLevel.Error, "the dump was taken before migrations this database has applied: {migrations}; restore it with the server version it was taken on, then update")]
    public static partial void ErrorDumpOfOlderVersion(this ILogger<RestorePortalTask> logger, string migrations);

    [LoggerMessage(LogLevel.Warning, "the dump holds the table {table}, which this database does not have; its rows are left out")]
    public static partial void WarningDumpTableNotInDatabase(this ILogger<RestorePortalTask> logger, string table);

    [LoggerMessage(LogLevel.Warning, "the dump holds columns of the table {table} which this database does not have; their values are left out: {columns}")]
    public static partial void WarningDumpColumnsNotInDatabase(this ILogger<RestorePortalTask> logger, string table, string columns);

    [LoggerMessage(LogLevel.Warning, "the progress of the restore was not reported; the restore goes on")]
    public static partial void WarningProgressNotReported(this ILogger<RestorePortalTask> logger, Exception exception);

    [LoggerMessage(LogLevel.Debug, "restoring a dump of rows taken on {source}: {count} tables")]
    public static partial void DebugRestoreNeutralDump(this ILogger<RestorePortalTask> logger, string source, int count);

    [LoggerMessage(LogLevel.Warning, "the restored rows break the foreign key {key}; it stays in place unchecked")]
    public static partial void WarningDumpBreaksForeignKey(this ILogger<RestorePortalTask> logger, string key);

    [LoggerMessage(LogLevel.Warning, "can't restore file ({module}:{path})")]
    public static partial void WarningCantRestoreFile(this ILogger<RestorePortalTask> logger, string module, string path, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The storage module {module} of the archive is not configured, its files are skipped")]
    public static partial void WarningStorageModuleNotConfigured(this ILogger<RestorePortalTask> logger, string module);

    [LoggerMessage(LogLevel.Warning, "the memory cache was not cleared after the restore failed")]
    public static partial void WarningCacheNotCleared(this ILogger<RestorePortalTask> logger, Exception exception);
}