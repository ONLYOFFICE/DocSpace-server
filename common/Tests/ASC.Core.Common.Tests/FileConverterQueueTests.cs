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
/// The queue of file conversions is one list in the cache that the API (it adds requests and hands results out) and
/// the converter (a pass of it takes seconds) both rewrite. The tests give each process a cache of its own over one
/// shared distributed level and no backplane, so the copy in the memory of a process stays as that process last saw it.
/// </summary>
public class FileConverterQueueTests
{
    private static readonly IServiceProvider _services = new ServiceCollection().BuildServiceProvider();
    private readonly InMemoryLockProvider _locks = new();

    [Fact]
    public async Task SaveChangesAsync_RequestAddedDuringThePass_KeepsIt()
    {
        // Arrange
        var distributed = CreateDistributedLevel();
        var api = CreateQueue(distributed);
        var converter = CreateQueue(distributed);
        await AddAsync(api, 1);

        // Act - the pass starts, a second request arrives, the pass ends
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        await AddAsync(api, 2);
        loaded[0].Progress = 50;
        await converter.SaveChangesAsync<int>(loaded, loaded);

        // Assert
        var stored = await ReadStoredAsync(distributed);
        stored.Select(FileId).Should().Equal(1, 2);
        stored[0].Progress.Should().Be(50);
    }

    [Fact]
    public async Task SaveChangesAsync_PassEmptiedTheQueue_ARequestOfAProcessThatLagsDoesNotBringTheEntryBack()
    {
        // Arrange - the memory of the process that takes requests still holds the entry the converter finishes
        var distributed = CreateDistributedLevel();
        var api = CreateQueue(distributed);
        var converter = CreateQueue(distributed);
        await AddAsync(api, 1);

        // Act - the pass drops its only entry, then a new request arrives
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        await converter.SaveChangesAsync<int>(loaded, []);
        await AddAsync(api, 2);

        // Assert
        (await ReadStoredAsync(distributed)).Select(FileId).Should().Equal(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveChangesAsync_LockOfTheQueueIsNotGiven_SavesTheStateOfThePassAllTheSame(bool redisIsGone)
    {
        // Arrange - the pass has stored its converted files by now; losing its state would run it again
        var distributed = CreateDistributedLevel();
        await AddAsync(CreateQueue(distributed), 1);
        var converter = CreateQueue(distributed, new RefusingLockProvider { RedisIsGone = redisIsGone });
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        loaded[0].Progress = 100;

        // Act
        await converter.SaveChangesAsync<int>(loaded, loaded);

        // Assert
        (await ReadStoredAsync(distributed)).Should().ContainSingle().Which.Progress.Should().Be(100);
    }

    [Fact]
    public async Task AddAsync_AnotherProcessAddedARequestMeanwhile_KeepsBoth()
    {
        // Arrange
        var distributed = CreateDistributedLevel();
        var first = CreateQueue(distributed);
        var second = CreateQueue(distributed);
        await AddAsync(first, 1);
        await AddAsync(second, 2);

        // Act - the memory of the first process still holds the list without the second request
        await AddAsync(first, 3);

        // Assert
        (await ReadStoredAsync(distributed)).Select(FileId).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task AddAsync_DistributedLevelCannotBeRead_KeepsTheRequestsThisProcessKnows()
    {
        // Arrange
        var distributed = CreateDistributedLevel();
        var api = CreateQueue(distributed);
        await AddAsync(api, 1);

        // Act
        distributed.FailReads = true;
        await AddAsync(api, 2);
        distributed.FailReads = false;

        // Assert
        (await ReadStoredAsync(distributed)).Select(FileId).Should().Equal(1, 2);
    }

    [Fact]
    public async Task GetStatusAsync_FinishedEntryReadFromTheDistributedLevel_IsHandedOutOnce()
    {
        // Arrange - the converter finished the request; the process that answers has not seen it yet
        var distributed = CreateDistributedLevel();
        await AddAsync(CreateQueue(distributed), 1);
        var converter = CreateQueue(distributed);
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        loaded[0].Progress = 100;
        await converter.SaveChangesAsync<int>(loaded, loaded);
        var request = new KeyValuePair<File<int>, bool>(CreateFile(1), true);

        // Act
        var handedOut = await CreateQueue(distributed).GetStatusAsync(request, null!);
        var again = await CreateQueue(distributed).GetStatusAsync(request, null!);

        // Assert
        handedOut.Should().NotBeNull();
        handedOut.Progress.Should().Be(100);
        again.Should().BeNull();
    }

    [Fact]
    public async Task GetStatusAsync_LockOfTheQueueIsNotGiven_HandsTheFinishedEntryOutAndRemovesIt()
    {
        // Arrange
        var distributed = CreateDistributedLevel();
        await AddAsync(CreateQueue(distributed), 1);
        var converter = CreateQueue(distributed);
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        loaded[0].Progress = 100;
        await converter.SaveChangesAsync<int>(loaded, loaded);
        var request = new KeyValuePair<File<int>, bool>(CreateFile(1), true);

        // Act
        var handedOut = await CreateQueue(distributed, new RefusingLockProvider()).GetStatusAsync(request, null!);

        // Assert
        handedOut.Should().NotBeNull();
        (await ReadStoredAsync(distributed)).Should().BeEmpty();
    }

    [Fact]
    public async Task GetAllTaskAsync_LockOfTheQueueIsNotGiven_RemovesTheFinishedEntryNobodyReadAllTheSame()
    {
        // Arrange - a finished entry nobody asked the status of for more than a minute
        var distributed = CreateDistributedLevel();
        var converter = CreateQueue(distributed);
        await AddAsync(converter, 1);
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        loaded[0].Processed = "1";
        loaded[0].Progress = 100;
        loaded[0].StopDateTime = DateTime.UtcNow.AddMinutes(-2);
        await converter.SaveChangesAsync<int>(loaded, loaded);

        // Act
        var listed = await CreateQueue(distributed, new RefusingLockProvider()).GetAllTaskAsync<int>();

        // Assert
        listed.Should().BeEmpty();
        (await ReadStoredAsync(distributed)).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveChangesAsync_LockRefusedPassAfterPass_WarnsWhenItStartsAndAgainAfterALockWasGiven()
    {
        // Arrange
        var locks = new RefusingLockProvider(_locks);
        var logger = new WarningCounter();
        var converter = CreateQueue(CreateDistributedLevel(), locks, logger);

        // Act, Assert - the converter passes once a second: one warning for the whole refusal
        await converter.SaveChangesAsync<int>([], []);
        await converter.SaveChangesAsync<int>([], []);
        await converter.SaveChangesAsync<int>([], []);
        logger.Warnings.Should().Be(1);

        locks.Refuse = false;
        await converter.SaveChangesAsync<int>([], []);
        logger.Warnings.Should().Be(1);

        locks.Refuse = true;
        await converter.SaveChangesAsync<int>([], []);
        await converter.SaveChangesAsync<int>([], []);
        logger.Warnings.Should().Be(2);
    }

    [Fact]
    public async Task GetAllTaskAsync_QueueEmptiedThenARequestFromAHostWhoseClockIsBehind_IsSeenByTheConverter()
    {
        // Arrange - the converter keeps the emptied queue in its memory; the notification of the API host, whose
        // clock is behind, is older than that copy and is ignored (BackplaneClockSkewBehaviourTests)
        var cluster = new ServiceCacheCluster(CreateDistributedLevel());
        var api = CreateQueue(cluster.CreateDefaultCache(TimeSpan.FromMinutes(-1)));
        var converter = CreateQueue(cluster.CreateDefaultCache());
        await AddAsync(api, 1);
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        await converter.SaveChangesAsync<int>(loaded, []);

        // Act
        await AddAsync(api, 2);
        var listed = await converter.GetAllTaskAsync<int>();

        // Assert
        listed.Select(FileId).Should().Equal(2);
    }

    [Fact]
    public async Task GetStatusAsync_ConverterHostClockIsBehind_AnswersTheProgressThePassSaved()
    {
        // Arrange - the API keeps the request it added in its memory; the notification of the converter host, whose
        // clock is behind, is older than that copy and is ignored
        var cluster = new ServiceCacheCluster(CreateDistributedLevel());
        var api = CreateQueue(cluster.CreateDefaultCache());
        var converter = CreateQueue(cluster.CreateDefaultCache(TimeSpan.FromMinutes(-1)));
        await AddAsync(api, 1);
        var loaded = (await converter.GetAllTaskAsync<int>()).ToList();
        loaded[0].Progress = 50;
        await converter.SaveChangesAsync<int>(loaded, loaded);

        // Act
        var status = await api.GetStatusAsync(new KeyValuePair<File<int>, bool>(CreateFile(1), true), null!);

        // Assert
        status.Should().NotBeNull();
        status.Progress.Should().Be(50);
    }

    [Fact]
    public void Merge_ResultHandedOutDuringThePass_IsNotBroughtBack()
    {
        var entry = CreateEntry(1, DateTime.UtcNow);

        FileConverterQueue.Merge([], [entry], [entry]).Should().BeEmpty();
    }

    [Fact]
    public void Merge_EntryDroppedByThePass_IsGone()
    {
        var dropped = CreateEntry(1, DateTime.UtcNow);
        var kept = CreateEntry(2, DateTime.UtcNow);

        FileConverterQueue.Merge([dropped, kept], [dropped, kept], [kept]).Should().Equal(kept);
    }

    [Fact]
    public void Merge_NewRequestForTheFileReplacedTheFinishedOne_KeepsTheNewRequest()
    {
        var asked = DateTime.UtcNow;
        var finished = CreateEntry(1, asked);
        var newRequest = CreateEntry(1, asked.AddSeconds(1));

        FileConverterQueue.Merge([newRequest], [finished], [finished]).Should().Equal(newRequest);
    }

    private FileConverterQueue CreateQueue(IDistributedCache distributed, IDistributedLockProvider? locks = null, ILogger<FileConverterQueue>? logger = null)
    {
        return CreateQueue(ServiceHybridCache.Create(distributed), locks, logger);
    }

    private FileConverterQueue CreateQueue(IFusionCache cache, IDistributedLockProvider? locks = null, ILogger<FileConverterQueue>? logger = null)
    {
        return new FileConverterQueue(cache, locks ?? _locks, logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<FileConverterQueue>.Instance);
    }

    /// <summary>
    /// A lock provider that gives no lock, as a Redis that does not answer in time.
    /// </summary>
    private sealed class RefusingLockProvider(IDistributedLockProvider? given = null) : IDistributedLockProvider
    {
        public bool Refuse { get; set; } = true;

        public bool RedisIsGone { get; init; }

        public Task<IDistributedLockHandle> TryAcquireFairLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            return TryAcquireLockAsync(resource, timeout, throwIfNotAcquired, cancellationToken);
        }

        public Task<IDistributedLockHandle> TryAcquireLockAsync(string resource, TimeSpan timeout = default, bool throwIfNotAcquired = true, CancellationToken cancellationToken = default)
        {
            return Refuse || given == null
                ? Task.FromException<IDistributedLockHandle>(RedisIsGone
                    ? new StackExchange.Redis.RedisConnectionException(StackExchange.Redis.ConnectionFailureType.UnableToConnect, StackExchange.Redis.CommandFlags.None, "no connection")
                    : new DistributedLockException(LockStatus.NotAcquired, resource, 0))
                : given.TryAcquireLockAsync(resource, timeout, throwIfNotAcquired, cancellationToken);
        }
    }

    private async Task<List<FileConverterOperationResult>> ReadStoredAsync(IDistributedCache distributed)
    {
        return (await CreateQueue(distributed).GetAllTaskAsync<int>()).ToList();
    }

    private static Task AddAsync(FileConverterQueue queue, int fileId)
    {
        return queue.AddAsync(CreateFile(fileId), null, "docx", 1, ASC.Core.Configuration.Constants.CoreSystem, false, "http://localhost/file", "http://localhost", false, new Dictionary<string, string>());
    }

    private static File<int> CreateFile(int fileId)
    {
        return new File<int>(_services) { Id = fileId };
    }

    private static FileConverterOperationResult CreateEntry(int fileId, DateTime asked)
    {
        return new FileConverterOperationResult
        {
            Source = System.Text.Json.JsonSerializer.Serialize(new { id = fileId, version = 1, updateIfExist = false }),
            TenantId = 1,
            StartDateTime = asked
        };
    }

    private static int FileId(FileConverterOperationResult entry)
    {
        using var source = System.Text.Json.JsonDocument.Parse(entry.Source);

        return source.RootElement.GetProperty("id").GetInt32();
    }

    private static SwitchableDistributedCache CreateDistributedLevel()
    {
        return new SwitchableDistributedCache(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
    }

    private sealed class WarningCounter : ILogger<FileConverterQueue>
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings++;
            }
        }
    }

    private sealed class SwitchableDistributedCache(IDistributedCache inner) : IDistributedCache
    {
        public bool FailReads { get; set; }

        public byte[]? Get(string key)
        {
            return FailReads ? throw new InvalidOperationException("The distributed level is down.") : inner.Get(key);
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            return FailReads ? throw new InvalidOperationException("The distributed level is down.") : inner.GetAsync(key, token);
        }

        public void Refresh(string key)
        {
            inner.Refresh(key);
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            return inner.RefreshAsync(key, token);
        }

        public void Remove(string key)
        {
            inner.Remove(key);
        }

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            return inner.RemoveAsync(key, token);
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            return inner.SetAsync(key, value, options, token);
        }
    }
}
