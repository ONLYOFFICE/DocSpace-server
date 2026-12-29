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

using System.Extensions;
using System.Globalization;

namespace ASC.Migration.Core;

[Transient]
public class MigrationOperation : DistributedTaskProgress
{
    private string _migratorName;
    private Guid _userId;

    public int TenantId { get; set; }
    public MigrationApiInfo MigrationApiInfo { get; set; }
    public List<string> ImportedUsers { get; set; }
    public string LogName { get; set; }

    private readonly ILogger<MigrationOperation> _logger;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IFusionCache _hybridCache;

    public MigrationOperation()
    {

    }

    public MigrationOperation(ILogger<MigrationOperation> logger,
        IServiceScopeFactory serviceScopeFactory,
        IFusionCache hybridCache)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _hybridCache = hybridCache;
    }


    public void InitParse(int tenantId, Guid userId, string migratorName)
    {
        TenantId = tenantId;
        _migratorName = migratorName;
        _userId = userId;
        MigrationApiInfo = new MigrationApiInfo { Operation = OperationType.Parse.ToStringLowerFast() };
    }

    public void InitMigrate(int tenantId, Guid userId, MigrationApiInfo migrationApiInfo)
    {
        TenantId = tenantId;
        MigrationApiInfo = migrationApiInfo;
        _migratorName = migrationApiInfo.MigratorName;
        _userId = userId;

        // the caller sends the result of the parse back, and a cancel stops the jobs whose operation is a parse
        MigrationApiInfo.Operation = OperationType.Migration.ToStringLowerFast();
    }

    protected override async Task DoJob()
    {
        var clearMigrationFolder = false;
        string folder = null;
        Migrator migrator = null;

        await using var scope = _serviceScopeFactory.CreateAsyncScope();
        var tenantManager = scope.ServiceProvider.GetRequiredService<TenantManager>();
        var securityContext = scope.ServiceProvider.GetRequiredService<SecurityContext>();
        var migrationCore = scope.ServiceProvider.GetRequiredService<MigrationCore>();

        try
        {
            var onlyParse = MigrationApiInfo.Operation == OperationType.Parse.ToStringLowerFast();
            var copyInfo = MigrationApiInfo.Clone();
            CustomSynchronizationContext.CreateContext();

            var tenant = await tenantManager.SetCurrentTenantAsync(TenantId);
            await securityContext.AuthenticateMeWithoutCookieAsync(_userId);

            // the portal holds one job at a time, so no log written before this one can be read any more
            await scope.ServiceProvider.GetRequiredService<MigrationLogger>().DeleteLogsAsync(TenantId);

            var culture = tenant.GetCulture();
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            // an unknown name, or an import whose parse result names no migrator, finds none
            migrator = migrationCore.GetMigrator(_migratorName);
            if (migrator == null)
            {
                throw new ItemNotFoundException(MigrationResource.MigrationNotFoundException);
            }

            migrator.OnProgressUpdateAsync = Migrator_OnProgressUpdateAsync;

            var key = GetMigrationFolderCacheKey(TenantId);
            folder = await _hybridCache.GetOrDefaultAsync<string>(key);
            await using var folderMark = KeepMigrationFolder(folder, MigrationFolderMarkInterval, _logger);
            await migrator.InitAsync(folder, onlyParse ? OperationType.Parse : OperationType.Migration, CancellationToken);

            var tenantQuota = await tenantManager.GetTenantQuotaAsync(TenantId);
            var maxTotalSize = tenantQuota?.MaxTotalSize ?? long.MaxValue;

            if (maxTotalSize > 0 && maxTotalSize != long.MaxValue)
            {
                var sourceFiles = onlyParse
                    ? []
                    : migrator.MigrationInfo.Files.Select(x=>Path.Combine(folder, x));

                var size = Directory
                    .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                    .Where(x => !sourceFiles.Contains(x))
                    .Sum(file => new FileInfo(file).Length);

                if (size > maxTotalSize)
                {
                    throw new Exception(MigrationResource.LargeBackup);
                }
            }

            // The check above sees only the compressed upload, so the migrator also bounds what it unpacks.
            var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
            migrator.MaxExtractedSize = GetMaxExtractedSize(configuration, maxTotalSize, _logger);
            migrator.MaxExtractedEntries = GetMaxExtractedEntries(configuration, _logger);

            await migrator.ParseAsync(onlyParse);
            if (!onlyParse)
            {
                await migrator.MigrateAsync(copyInfo);
                clearMigrationFolder =  true;
            }
        }
        catch (Exception e)
        {
            Exception = e is DirectoryNotFoundException ? new Exception(FilesCommonResource.ErrorMessage_FileNotFound) : e;
            clearMigrationFolder =  true;
            _logger.ErrorWithException(e);
            if (migrator is { MigrationInfo: not null })
            {
                MigrationApiInfo = migrator.MigrationInfo.ToApiInfo();
            }
        }
        finally
        {
            if (migrator != null)
            {
                ImportedUsers = migrator.GetGuidImportedUsers();

                // the portal no longer holds a cancelled job (MigrationWorker.GetJob), so no call could read its log
                if (!CancellationToken.IsCancellationRequested)
                {
                    LogName = migrator.GetLogName();
                    await migrator.SaveLogAsync();
                }

                await migrator.DisposeAsync();
            }
            if (!CancellationToken.IsCancellationRequested)
            {
                IsCompleted = true;
                await PublishChanges();
            }
            if (clearMigrationFolder || CancellationToken.IsCancellationRequested)
            {
                ClearMigrationFolder(folder);
            }
        }

        async Task Migrator_OnProgressUpdateAsync(double arg1, string arg2)
        {
            Percentage = arg1;
            if (migrator is { MigrationInfo: not null })
            {
                MigrationApiInfo = migrator.MigrationInfo.ToApiInfo();
            }

            // the cancel has removed the record: a progress would put it back as that of a running job
            if (!CancellationToken.IsCancellationRequested)
            {
                await PublishChanges();
            }
        }
    }

    /// <summary>
    /// The ceiling on what an uploaded backup may unpack to when <c>migration:maxExtractedSize</c> is not configured.
    /// A portal whose quota sets no limit (an unlimited plan, standalone) would otherwise have none, and a backup of a
    /// few megabytes that unpacks to hundreds of gigabytes would fill the disk the service shares with every portal.
    /// </summary>
    public const long DefaultMaxExtractedSize = 100L * 1024 * 1024 * 1024;

    /// <summary>The lowest <c>migration:maxExtractedSize</c> accepted: 1 MB, below it no real backup unpacks.</summary>
    public const long MinMaxExtractedSize = 1024L * 1024;

    /// <summary>The highest <c>migration:maxExtractedSize</c> accepted: 1 PB, so the ceiling stays finite.</summary>
    public const long MaxMaxExtractedSize = 1024L * 1024 * 1024 * 1024 * 1024;

    /// <summary>
    /// The most bytes the uploaded backup may unpack to: the tenant quota, capped by <c>migration:maxExtractedSize</c>.
    /// The setting is in bytes, 1 MB to 1 PB, for example <c>"107374182400"</c> for 100 GB; unset, it is
    /// <see cref="DefaultMaxExtractedSize"/>. The ceiling cannot be switched off: an unreadable value gives the
    /// default and 0, a negative or an out-of-range value the nearest bound, each with a warning. A quota of zero or
    /// less sets no limit of its own, so the ceiling alone applies and the result is never zero or less.
    /// </summary>
    public static long GetMaxExtractedSize(IConfiguration configuration, long maxTotalSize, ILogger logger)
    {
        var maxExtractedSize = configuration.ReadLong("migration:maxExtractedSize", DefaultMaxExtractedSize, MinMaxExtractedSize, MaxMaxExtractedSize, logger);
        return maxTotalSize > 0 ? Math.Min(maxExtractedSize, maxTotalSize) : maxExtractedSize;
    }

    /// <summary>
    /// The most entries an uploaded backup may hold when <c>migration:maxExtractedEntries</c> is not configured.
    /// </summary>
    public const long DefaultMaxExtractedEntries = 1_000_000;

    /// <summary>The highest <c>migration:maxExtractedEntries</c> accepted, so the ceiling stays finite.</summary>
    public const long MaxMaxExtractedEntries = 100_000_000;

    /// <summary>
    /// The most entries - files, folders, links - the uploaded backup may hold: <c>migration:maxExtractedEntries</c>,
    /// 1 to 100 000 000, for example <c>"1000000"</c>; unset, it is <see cref="DefaultMaxExtractedEntries"/>. The
    /// ceiling cannot be switched off: an unreadable value gives the default and 0, a negative or an out-of-range value
    /// the nearest bound, each with a warning.
    /// </summary>
    public static long GetMaxExtractedEntries(IConfiguration configuration, ILogger logger)
    {
        return configuration.ReadLong("migration:maxExtractedEntries", DefaultMaxExtractedEntries, 1, MaxMaxExtractedEntries, logger);
    }

    /// <summary>The storage module, on the disk of the installation, that holds the upload folders.</summary>
    public const string StorageModule = "migration";

    /// <summary>
    /// How long the path of an upload folder is kept, from the start of the upload. Nothing finds the folder by its
    /// portal after that, so <see cref="MigrationFolderCleanerService"/> deletes it.
    /// </summary>
    public static readonly TimeSpan MigrationFolderLifetime = TimeSpan.FromDays(1);

    /// <summary>How often a job marks its upload folder as used (<see cref="KeepMigrationFolder"/>).</summary>
    public static readonly TimeSpan MigrationFolderMarkInterval = TimeSpan.FromHours(1);

    /// <summary>
    /// Marks the upload folder as used, at once and then every <paramref name="interval"/> until the result is
    /// disposed: sets its last write time, by which <see cref="MigrationFolderCleanerService"/> tells an abandoned
    /// folder. The mark is on the disk and not looked up in the queue of the jobs: the list of the queue is kept for a
    /// day from its last change, so a job that runs longer may be missing from it. Dispose the result with
    /// <c>await using</c>: that waits for a mark that is being set, so none is set while the job deletes the folder.
    /// </summary>
    public static Timer KeepMigrationFolder(string folder, TimeSpan interval, ILogger logger)
    {
        Mark();

        return new Timer(_ => Mark(), null, interval, interval);

        void Mark()
        {
            try
            {
                // not there: nothing was uploaded, or a cancel or a new upload has deleted it under the job
                if (Directory.Exists(folder))
                {
                    Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow);
                }
            }
            catch (Exception e)
            {
                logger.WarningFolderNotMarked(folder, e);
            }
        }
    }

    public static string GetMigrationFolderCacheKey(int tenantId)
    {
        return $"migrationFolder_{tenantId}";
    }

    public static async Task ClearMigrationFolder(IServiceProvider serviceProvider, int tenantId)
    {
        var hybridCache = serviceProvider.GetService<IFusionCache>();
        var key = GetMigrationFolderCacheKey(tenantId);
        var path = await hybridCache.GetOrDefaultAsync<string>(key);
        ClearMigrationFolder(path);
    }

    public static void ClearMigrationFolder(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        _ = Task.Factory.StartNew(() =>
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        });
    }
}

internal static partial class MigrationOperationLogger
{
    [LoggerMessage(LogLevel.Warning, "The upload folder {path} of the data import was not marked as used")]
    public static partial void WarningFolderNotMarked(this ILogger logger, string path, Exception exception);
}
