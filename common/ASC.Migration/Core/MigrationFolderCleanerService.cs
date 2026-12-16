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

namespace ASC.Migration.Core;

/// <summary>
/// Deletes the upload folders of the data import that nothing can reach any more: the archive of an import that was
/// never finished and the tree a parse unpacked next to it.
/// </summary>
/// <remarks>
/// The path of an upload folder is kept only in the cache, for <see cref="MigrationOperation.MigrationFolderLifetime"/>,
/// and everything else that deletes the folder (a new upload, a cancel, a clear, the end of an import) takes the path
/// from there. So the folders are looked up on the disk, not by a list of portals: a portal that was removed leaves its
/// folder behind too.
/// </remarks>
[Singleton]
public class MigrationFolderCleanerService(
    ILogger<MigrationFolderCleanerService> logger,
    IServiceScopeFactory scopeFactory,
    StorageFactoryConfig storageFactoryConfig,
    PathUtils pathUtils)
    : ActivePassiveBackgroundService<MigrationFolderCleanerService>(logger, scopeFactory)
{
    private const string TenantPlaceholder = "{0}";

    // a folder that may not be read is an error to log, not one to skip in silence
    private static readonly EnumerationOptions _enumerationOptions = new() { AttributesToSkip = FileAttributes.None, IgnoreInaccessible = false };

    /// <summary>
    /// The age an upload folder is deleted at, counted from its last write time: the start of the upload, a file added
    /// to the folder or the mark of a job that uses it (<see cref="MigrationOperation.KeepMigrationFolder"/>). Past
    /// <see cref="MigrationOperation.MigrationFolderLifetime"/> no new job gets the path of the folder, and a running
    /// one marks it every <see cref="MigrationOperation.MigrationFolderMarkInterval"/>; the rest is a margin for clocks
    /// that differ.
    /// </summary>
    public static readonly TimeSpan AbandonedAfter = MigrationOperation.MigrationFolderLifetime * 2;

    protected override TimeSpan ExecuteTaskPeriod { get; set; } = TimeSpan.FromDays(1);

    protected override Task ExecuteTaskAsync(CancellationToken stoppingToken)
    {
        Clean(DateTime.UtcNow, stoppingToken);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Deletes the upload folders last written to <see cref="AbandonedAfter"/> or longer before
    /// <paramref name="utcNow"/>. A folder that cannot be read or deleted is logged and left for a later pass; the
    /// others are still deleted.
    /// </summary>
    public void Clean(DateTime utcNow, CancellationToken cancellationToken)
    {
        var deleted = 0;

        try
        {
            foreach (var path in FindFolders(cancellationToken))
            {
                try
                {
                    if (utcNow - Directory.GetLastWriteTimeUtc(path) < AbandonedAfter)
                    {
                        continue;
                    }

                    Directory.Delete(path, true);
                    deleted++;
                }
                catch (DirectoryNotFoundException)
                {
                    // a cancel, a clear or a new upload has deleted it in the meantime
                }
                catch (Exception e)
                {
                    logger.WarningFolderNotDeleted(path, e);
                }
            }
        }
        finally
        {
            if (deleted > 0)
            {
                logger.InfoFoldersDeleted(deleted);
            }
        }
    }

    private IEnumerable<string> FindFolders(CancellationToken cancellationToken)
    {
        var template = GetPathTemplate();
        var placeholder = template.IndexOf(TenantPlaceholder, StringComparison.Ordinal);
        var root = template[..placeholder];
        var tail = template[(placeholder + TenantPlaceholder.Length)..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

        // the folder of a portal is three levels deep, 00/00/01 (TenantPath)
        foreach (var portal in GetDirectories(root).SelectMany(d => GetDirectories(d)).SelectMany(d => GetDirectories(d)))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var tenantPath = Path.GetRelativePath(root, portal).Replace(Path.DirectorySeparatorChar, '/');

            if (!TenantPath.TryGetTenant(tenantPath, out var tenantId) || TenantPath.CreatePath(tenantId) != tenantPath)
            {
                continue;
            }

            // looked up by name in the listing of its parent: a check that it exists also says no when the folder of the
            // portal may not be read, and that is to be logged
            var modules = tail.Aggregate((IEnumerable<string>)[portal], (parents, name) => parents.SelectMany(p => GetDirectories(p, name)));

            foreach (var folder in modules.SelectMany(m => GetDirectories(m)))
            {
                yield return folder;
            }
        }
    }

    /// <summary>
    /// The path of the upload folders with <c>{0}</c> in the place of the portal, resolved as <see cref="DiscDataStore"/>
    /// resolves it for one portal.
    /// </summary>
    private string GetPathTemplate()
    {
        var storage = storageFactoryConfig.GetStorage("current");
        var module = storage.GetModuleElement(MigrationOperation.StorageModule);
        var path = pathUtils.ResolvePhysicalPath(module.Path, storage.GetHandler(module.Type).GetProperties());

        return path.Contains(TenantPlaceholder) ? path : Path.Combine(path, TenantPlaceholder);
    }

    /// <summary>
    /// The folders in <paramref name="path"/>, or the one called <paramref name="name"/>; none when the path is not
    /// there, or cannot be read, which is logged: one portal's folder does not stop the pass over the others.
    /// </summary>
    private string[] GetDirectories(string path, string name = "*")
    {
        try
        {
            return Directory.GetDirectories(path, name, _enumerationOptions);
        }
        catch (DirectoryNotFoundException)
        {
            // nothing was ever stored here, or deleted in the meantime
            return [];
        }
        catch (Exception e)
        {
            logger.WarningFolderNotRead(path, e);
            return [];
        }
    }
}

internal static partial class MigrationFolderCleanerServiceLogger
{
    [LoggerMessage(LogLevel.Information, "Deleted {count} abandoned upload folders of the data import")]
    public static partial void InfoFoldersDeleted(this ILogger<MigrationFolderCleanerService> logger, int count);

    [LoggerMessage(LogLevel.Warning, "The abandoned upload folder {path} of the data import was not deleted")]
    public static partial void WarningFolderNotDeleted(this ILogger<MigrationFolderCleanerService> logger, string path, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The folder {path} was not searched for abandoned uploads of the data import")]
    public static partial void WarningFolderNotRead(this ILogger<MigrationFolderCleanerService> logger, string path, Exception exception);
}
