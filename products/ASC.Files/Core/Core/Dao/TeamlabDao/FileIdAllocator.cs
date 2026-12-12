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

namespace ASC.Files.Core.Data;

/// <summary>
/// Gives out the ids of new files. A file id is unique in the installation, across tenants, and the table has no
/// counter of its own: a new id is the highest stored one plus one.
/// </summary>
/// <remarks>
/// The allocator takes the lock once per block of ids instead of once per saved file. A block is reserved by a row of
/// the files table that carries the last id of the block under the tenant of the installation-wide settings, which no
/// listing reads. Whoever reads the highest id of the table (a save of an earlier version of the server, a restore
/// from a backup) therefore gets an id above every block already given out. The ids of a block that were not used
/// when the process stopped are skipped.
/// </remarks>
[Singleton]
public sealed class FileIdAllocator : IDisposable
{
    /// <summary>The lock a reservation is made under. Earlier versions of the server hold it for a whole save.</summary>
    public const string LockKey = "file";

    /// <summary>The tenant of the rows that reserve blocks: the tenant of the installation-wide settings.</summary>
    public const int MarkTenantId = -1;

    /// <summary>
    /// How many ids one reservation takes, from 1 to 1024, 16 when not set. With 1 every new file takes the lock.
    /// Example: <c>"files": { "fileId": { "blockSize": 16 } }</c>.
    /// </summary>
    public const string BlockSizeKey = "files:fileId:blockSize";

    private const int DefaultBlockSize = 16;
    private const int MinBlockSize = 1;
    private const int MaxBlockSize = 1024;
    internal const int ReserveAttempts = 3;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<int, Task<int>> _reserve;
    private readonly int _blockSize;
    private int _next = 1;
    private int _last;

    internal int BlockSize => _blockSize;

    public FileIdAllocator(
        IDbContextFactory<FilesDbContext> dbContextFactory,
        IDistributedLockProvider distributedLockProvider,
        IConfiguration configuration,
        ILogger<FileIdAllocator> logger)
    {
        _blockSize = configuration.ReadInt(BlockSizeKey, DefaultBlockSize, MinBlockSize, MaxBlockSize, logger);
        _reserve = count => ReserveAsync(dbContextFactory, distributedLockProvider, logger, count);
    }

    internal FileIdAllocator(int blockSize, Func<int, Task<int>> reserve)
    {
        _blockSize = Math.Clamp(blockSize, MinBlockSize, MaxBlockSize);
        _reserve = reserve;
    }

    /// <summary>
    /// Returns an id no other caller gets. Call it before taking <see cref="LockKey"/>: a reservation takes that lock.
    /// </summary>
    public async Task<int> NextAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_next > _last)
            {
                // a failed reservation leaves the block empty, so the next caller reserves again
                var last = await _reserve(_blockSize);

                _next = FirstOfBlock(last, _blockSize);
                _last = last;
            }

            return _next++;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }

    /// <summary>The last id of a block of <paramref name="count"/> ids taken above <paramref name="highestId"/>.</summary>
    internal static int LastOfBlock(int highestId, int count)
    {
        return checked(highestId + count);
    }

    /// <summary>The first id of the block of <paramref name="count"/> ids that ends with <paramref name="last"/>.</summary>
    internal static int FirstOfBlock(int last, int count)
    {
        return last - count + 1;
    }

    private static async Task<int> ReserveAsync(
        IDbContextFactory<FilesDbContext> dbContextFactory,
        IDistributedLockProvider distributedLockProvider,
        ILogger logger,
        int count)
    {
        await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKey))
        {
            return await RepeatOnDuplicateKeyAsync(() => ReserveUnderLockAsync(dbContextFactory, logger, count));
        }
    }

    /// <summary>
    /// Repeats a reservation whose row another process has already written: its lock does not reach this process (a
    /// lock kept in the memory of each process, a lock that ran out). The repeat reads the highest id again, above
    /// that row. Any other failure, and a collision on the last attempt, reaches the caller.
    /// </summary>
    internal static async Task<int> RepeatOnDuplicateKeyAsync(Func<Task<int>> reserve)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await reserve();
            }
            catch (DbUpdateException e) when (attempt < ReserveAttempts && MetadataDao.IsDuplicateKey(e))
            {
                // dropped on purpose: the row of another process took the id, the next attempt reserves above it
            }
        }
    }

    private static async Task<int> ReserveUnderLockAsync(IDbContextFactory<FilesDbContext> dbContextFactory, ILogger logger, int count)
    {
        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync();

        var last = LastOfBlock(await filesDbContext.FileMaxIdAsync(), count);
        var now = DateTime.UtcNow;

        await filesDbContext.Files.AddAsync(new DbFile
        {
            TenantId = MarkTenantId,
            Id = last,
            Version = 1,
            VersionGroup = 1,
            Title = string.Empty,
            CreateBy = Guid.Empty,
            CreateOn = now,
            ModifiedBy = Guid.Empty,
            ModifiedOn = now,
            ThumbnailStatus = Thumbnail.NotRequired
        });

        await filesDbContext.SaveChangesAsync();

        try
        {
            // the row just written stands for every earlier reservation
            await filesDbContext.DeleteFileIdMarksAsync(last);
        }
        catch (Exception e)
        {
            // the block is reserved all the same; the next reservation removes the rows left here
            logger.WarningDeleteFileIdMarks(last, e);
        }

        return last;
    }
}
