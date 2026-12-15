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

namespace ASC.Files.Core.Data;

/// <summary>
/// Gives out the ids of new files. A file id is unique in the installation, across tenants, and the table has no
/// counter of its own: a new id is the highest stored one plus one.
/// </summary>
/// <remarks>
/// The allocator takes the lock once per block of ids instead of once per saved file. A block is reserved by a row of
/// the files table that carries the last id of the block under the tenant of the installation-wide settings
/// (<see cref="MarkTenantId"/>, the readers of the table that name no tenant are listed at
/// <see cref="FilesDbContext.DeleteFileIdMarksAsync"/>). Whoever reads the highest id of the table after the row is
/// written (a save of an earlier version of the server, a restore from a backup) gets an id above every block already
/// given out. The ids of a block that were not used when the process stopped are skipped.
/// <para>
/// What the row does not cover. A reader of the highest id that holds no lock <see cref="LockKey"/> (the restore of
/// a portal) and reads between a reservation's own read and its row gets the first ids of that block, as it got the
/// id of a save in that position before blocks existed; here a block of ids is at stake instead of one. Processes
/// whose locks do not reach each other (separate services with the lock kept in the memory of each) are held apart
/// only by the primary key of the row, which needs the same <see cref="BlockSizeKey"/> in all of them and holds for
/// one reservation of the other process: its next reservation removes the row a late writer would have met.
/// </para>
/// <para>
/// A block is kept in the memory of the process, so a database put in place of the one it was reserved in (the
/// restore of a whole installation) makes it worthless: the restore's signal to clear the caches drops the block.
/// </para>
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

    /// <summary>
    /// How long a caller waits for the callers before it, the time one of them may wait for <see cref="LockKey"/>:
    /// when that lock cannot be taken, the callers waiting behind the first fail with it and not one after another.
    /// The value is the wait the lock provider has by default; <see cref="LockTimeoutKey"/> raises both.
    /// </summary>
    internal static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The wait for a lock the lock provider is configured with, from 30 seconds (it takes nothing shorter) to an
    /// hour here. Example: <c>"core": { "lock": { "minTimeout": "00:01:00" } }</c>.
    /// </summary>
    public const string LockTimeoutKey = "core:lock:minTimeout";

    private static readonly TimeSpan _maxGateTimeout = TimeSpan.FromHours(1);

    internal static TimeSpan ReadGateTimeout(IConfiguration configuration, ILogger logger)
    {
        return configuration.ReadInterval(LockTimeoutKey, GateTimeout, GateTimeout, _maxGateTimeout, logger);
    }

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<int, Task<int>> _reserve;
    private readonly int _blockSize;
    private readonly TimeSpan _gateTimeout = GateTimeout;
    private int _next = 1;
    private int _last;
    private int _dropBlock;

    internal int BlockSize => _blockSize;

    public FileIdAllocator(
        IDbContextFactory<FilesDbContext> dbContextFactory,
        IDistributedLockProvider distributedLockProvider,
        IConfiguration configuration,
        ILogger<FileIdAllocator> logger,
        ICacheNotify<AscCacheItem> clearCacheNotify = null)
    {
        _blockSize = configuration.ReadInt(BlockSizeKey, DefaultBlockSize, MinBlockSize, MaxBlockSize, logger);
        _gateTimeout = ReadGateTimeout(configuration, logger);
        _reserve = count => ReserveAsync(dbContextFactory, distributedLockProvider, logger, count);

        // the signal AscCacheNotify.ClearCacheAsync sends: a restore sends it after it has replaced the data
        clearCacheNotify?.Subscribe(_ => DropBlock(), CacheNotifyAction.Any);
    }

    internal FileIdAllocator(int blockSize, Func<int, Task<int>> reserve, TimeSpan? gateTimeout = null)
    {
        _blockSize = Math.Clamp(blockSize, MinBlockSize, MaxBlockSize);
        _reserve = reserve;
        _gateTimeout = gateTimeout ?? GateTimeout;
    }

    /// <summary>
    /// Gives up the ids of the current block that are not handed out yet: the next caller reserves a new block from
    /// the highest id the table has then.
    /// </summary>
    internal void DropBlock()
    {
        Interlocked.Exchange(ref _dropBlock, 1);
    }

    /// <summary>
    /// Returns an id no other caller gets. Call it before taking <see cref="LockKey"/>: a reservation takes that lock.
    /// </summary>
    public async Task<int> NextAsync()
    {
        var waited = Stopwatch.GetTimestamp();
        if (!await _gate.WaitAsync(_gateTimeout))
        {
            // the caller that holds the gate is waiting for the lock of a reservation: this one fails as that one will
            throw new DistributedLockException(LockStatus.NotAcquired, LockKey, (long)Stopwatch.GetElapsedTime(waited).TotalMilliseconds);
        }

        try
        {
            if (Interlocked.Exchange(ref _dropBlock, 0) == 1)
            {
                _last = 0;
                _next = 1;
            }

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
