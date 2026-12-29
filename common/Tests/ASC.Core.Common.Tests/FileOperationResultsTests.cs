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
/// What an owner reads of an operation that has ended: by its id the result is there on every read until the queue's
/// clean-up drops the record, so an answer lost on its way costs nothing; the list without an id carries it once. Real
/// queue and holder over a real FusionCache.
/// </summary>
public sealed class FileOperationResultsTests : IDisposable
{
    private const string FailedTextKey = "ErrorMessage_OperationFailed";

    private readonly FusionCache _cache = ServiceHybridCache.Create();
    private readonly Guid _owner = Guid.NewGuid();

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Theory]
    [InlineData(DistributedTaskStatus.Completed)]
    [InlineData(DistributedTaskStatus.Canceled)]
    [InlineData(DistributedTaskStatus.Failted)]
    public async Task GetOperationResults_EndedOperationReadByIdAgain_CarriesTheSameResult(DistributedTaskStatus status)
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory, status);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);

        var first = await holder.GetOperationResults(_owner, operation.Id);
        var second = await holder.GetOperationResults(_owner, operation.Id);

        first.Should().ContainSingle().Which.Should().BeEquivalentTo(new { operation.Id, Status = status, Progress = 100, Finished = true, Result = "result" });
        second.Should().BeEquivalentTo(first);
    }

    [Theory]
    [InlineData(DistributedTaskStatus.Canceled, "")]
    [InlineData(DistributedTaskStatus.Failted, "")]
    [InlineData(DistributedTaskStatus.Failted, "reason")]
    public async Task GetOperationResults_JobStoppedBeforeItSetItsEnd_IsFinishedWithAnError(DistributedTaskStatus status, string error)
    {
        // a download that is cancelled or throws leaves its own finished flag down, and may have no error
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = new FileDownloadOperation { Owner = _owner, Hold = true, Status = status, Err = error };
        await factory.CreateQueue<FileDownloadOperation>().PublishTask(operation);

        var result = (await DistributedTaskQueueKeysTests.CreateHolder(factory).GetOperationResults(_owner, operation.Id)).Should().ContainSingle().Subject;

        result.Finished.Should().BeTrue("a client polls by the id until then");
        result.Error.Should().NotBeNullOrEmpty("an empty error reads as a success");
        if (error.Length > 0)
        {
            result.Error.Should().Be(error);
        }
    }

    [Fact]
    public async Task GetOperationResults_CompletedOperation_HasNoError()
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory);

        (await DistributedTaskQueueKeysTests.CreateHolder(factory).GetOperationResults(_owner, operation.Id))
            .Should().ContainSingle().Which.Error.Should().BeNullOrEmpty();
    }

    [Theory]
    [InlineData("ru")]
    [InlineData("de")]
    public async Task GetOperationResults_FailedJobWithoutAnError_ReportsTheTextOfTheReadersLanguage(string cultureName)
    {
        // the text is taken at the read, in the UI culture of the thread that reads; the web client shows the error
        // of an operation to the user as it is
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = new FileDownloadOperation { Owner = _owner, Hold = true, Status = DistributedTaskStatus.Failted };
        await factory.CreateQueue<FileDownloadOperation>().PublishTask(operation);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);

        FileOperationResult result;
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = culture;
        try
        {
            result = (await holder.GetOperationResults(_owner, operation.Id)).Should().ContainSingle().Subject;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        var translated = FilesCommonResource.ResourceManager.GetString(FailedTextKey, culture);
        result.Error.Should().Be(translated);
        translated.Should().NotBeNullOrEmpty().And.NotBe(FilesCommonResource.ResourceManager.GetString(FailedTextKey, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void FailedJobText_IsTranslatedInEveryLanguageOfTheResourceFile()
    {
        // each language of the resource file has a text of its own; an empty one would read as a success
        var cultures = Directory.GetDirectories(AppContext.BaseDirectory)
            .Where(d => File.Exists(Path.Combine(d, "ASC.Files.Core.resources.dll")))
            .Select(d => CultureInfo.GetCultureInfo(Path.GetFileName(d)))
            .ToList();
        var neutral = FilesCommonResource.ResourceManager.GetString(FailedTextKey, CultureInfo.InvariantCulture);

        neutral.Should().NotBeNullOrEmpty();
        cultures.Should().NotBeEmpty();
        cultures.Where(c => string.IsNullOrEmpty(FilesCommonResource.ResourceManager.GetResourceSet(c, true, false)?.GetString(FailedTextKey)))
            .Select(c => c.Name).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetOperationResults_EndedOperationReadOnce_IsNotListedAgainButIsReadById(bool firstById)
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);

        (await holder.GetOperationResults(_owner, firstById ? operation.Id : null)).Should().ContainSingle();

        (await holder.GetOperationResults(_owner)).Should().BeEmpty();
        (await holder.GetOperationResults(_owner, operation.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task GetOperationResults_ReadByAnotherProcess_IsNotListedAgainThere()
    {
        // two API processes: each has its own memory level, both share the distributed one
        var distributed = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var cacheOfFirst = DistributedTaskQueueKeysTests.CreateCacheOver(distributed);
        using var cacheOfSecond = DistributedTaskQueueKeysTests.CreateCacheOver(distributed);
        var factoryOfFirst = DistributedTaskQueueKeysTests.CreateFactory(cacheOfFirst);
        var operation = await PublishEnded(factoryOfFirst);
        var second = DistributedTaskQueueKeysTests.CreateHolder(DistributedTaskQueueKeysTests.CreateFactory(cacheOfSecond));

        (await DistributedTaskQueueKeysTests.CreateHolder(factoryOfFirst).GetOperationResults(_owner)).Should().ContainSingle();

        (await second.GetOperationResults(_owner)).Should().BeEmpty();
        (await second.GetOperationResults(_owner, operation.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task GetOperationResults_WorkerPublishesTheEndAgainAfterTheRead_IsNotListedAgain()
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);
        await holder.GetOperationResults(_owner);

        await factory.CreateQueue<FileDownloadOperation>().PublishTask(operation);

        (await holder.GetOperationResults(_owner)).Should().BeEmpty();
    }

    [Fact]
    public async Task GetOperationResults_RunningOperation_IsListedOnEveryRead()
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        await factory.CreateQueue<FileDownloadOperation>().PublishTask(new FileDownloadOperation { Owner = _owner, Hold = true, Status = DistributedTaskStatus.Running });
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);

        await holder.GetOperationResults(_owner);

        (await holder.GetOperationResults(_owner)).Should().ContainSingle();
    }

    [Fact]
    public async Task GetOperationResults_AnotherOwner_ReadsNothingAndTakesNothing()
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);

        (await holder.GetOperationResults(Guid.NewGuid(), operation.Id)).Should().BeEmpty();
        (await holder.GetOperationResults(Guid.NewGuid())).Should().BeEmpty();

        (await holder.GetOperationResults(_owner)).Should().ContainSingle();
    }

    [Fact]
    public async Task GetOperationResults_EndedOperationNotToBeReported_IsRemovedByTheRead()
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory, hold: false);

        (await DistributedTaskQueueKeysTests.CreateHolder(factory).GetOperationResults(_owner, operation.Id)).Should().BeEmpty();

        (await factory.CreateQueue<FileDownloadOperation>().PeekTask(operation.Id)).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelOperations_EndedOperation_IsGoneByIdAndFromTheList(bool readBefore)
    {
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);
        if (readBefore)
        {
            await holder.GetOperationResults(_owner, operation.Id);
        }

        (await holder.CancelOperations(_owner, operation.Id)).Should().BeEmpty();

        (await holder.GetOperationResults(_owner, operation.Id)).Should().BeEmpty();
        (await holder.GetOperationResults(_owner)).Should().BeEmpty();
    }

    [Fact]
    public async Task CleanUp_EndedOperationThatWasRead_DropsItAfterTheLifetimeOfTheQueue()
    {
        // a lifetime of 0: the first pass of the clean-up, 10 seconds after the start, finds the record too old
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var operation = await PublishEnded(factory);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);
        await holder.GetOperationResults(_owner, operation.Id);
        await using var provider = new ServiceCollection().AddSingleton<ASC.Common.Threading.IDistributedTaskQueueFactory>(factory).BuildServiceProvider();
        using var cleaner = new ASC.Common.Threading.DistributedTaskQueueService<FileDownloadOperation>(
            provider,
            System.Threading.Channels.Channel.CreateUnbounded<FileDownloadOperation>().Reader,
            new InMemoryLockProvider(),
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueueService<FileDownloadOperation>>.Instance);

        await cleaner.StartAsync(TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while ((await holder.GetOperationResults(_owner, operation.Id)).Count > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        await cleaner.StopAsync(TestContext.Current.CancellationToken);

        (await holder.GetOperationResults(_owner, operation.Id)).Should().BeEmpty();
        (await holder.GetOperationResults(_owner)).Should().BeEmpty();
    }

    [Fact]
    public async Task CleanUp_EndedOperationThatWasRead_RemovesItsMarkWithTheRecord()
    {
        // the cleaner removes an expired record on a path of its own, not through DequeueTask
        await using var running = await RunningTaskQueue<FileDownloadOperation>.StartAsync(maxThreadsCount: 1, timeUntilUnregisterInSeconds: 1);
        var operation = new FileDownloadOperation { Owner = _owner, Hold = true, Finish = true, Result = "result", Status = DistributedTaskStatus.Completed };
        await running.Queue.PublishTask(operation);
        await running.Queue.MarkReported(operation.Id);
        await Task.Delay(TimeSpan.FromMilliseconds(1200), TestContext.Current.CancellationToken);

        await running.Worker.RemoveExpiredRecords(running.Queue, TestContext.Current.CancellationToken);

        (await running.Queue.PeekTask(operation.Id)).Should().BeNull();
        (await running.Queue.IsReported(operation.Id)).Should().BeFalse("the mark goes with the record, as it does in DequeueTask");
    }

    [Fact]
    public async Task GetOperationResults_JobSetItsEndBeforeTheQueueWroteTheFinalStatus_IsListedOnce()
    {
        // the job publishes its own end first; the queue writes the final status over the record after it
        var factory = DistributedTaskQueueKeysTests.CreateFactory(_cache);
        var queue = factory.CreateQueue<FileDownloadOperation>();
        var operation = new FileDownloadOperation { Owner = _owner, Hold = true, Finish = true, Result = "result", Status = DistributedTaskStatus.Running };
        await queue.PublishTask(operation);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);

        (await holder.GetOperationResults(_owner)).Should().ContainSingle().Which.Finished.Should().BeTrue();
        operation.Status = DistributedTaskStatus.Completed;
        await queue.PublishTask(operation);

        (await holder.GetOperationResults(_owner)).Should().BeEmpty("the answer that said it had finished was its listing");
        (await holder.GetOperationResults(_owner, operation.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task GetOperationResults_EndedOperationReadByIdAgain_WritesItsMarkOnce()
    {
        // a client that repeats its poll must not cost a write of the mark on each
        var distributed = new RecordingDistributedCache();
        using var cache = DistributedTaskQueueKeysTests.CreateCacheOver(distributed);
        var factory = DistributedTaskQueueKeysTests.CreateFactory(cache);
        var operation = await PublishEnded(factory);
        var holder = DistributedTaskQueueKeysTests.CreateHolder(factory);

        for (var i = 0; i < 3; i++)
        {
            (await holder.GetOperationResults(_owner, operation.Id)).Should().ContainSingle();
        }

        distributed.Calls.Count(c => c == "set mark").Should().Be(1);
    }

    [Fact]
    public async Task GetOperationResults_ListOfEndedOperations_AsksForTheirMarksTogether()
    {
        // one read of a mark per ended operation, each awaited before the next, grows with the list
        var distributed = new RecordingDistributedCache { MarkReadsToAnswerTogether = 3 };
        using var cache = DistributedTaskQueueKeysTests.CreateCacheOver(distributed);
        var factory = DistributedTaskQueueKeysTests.CreateFactory(cache);
        for (var i = 0; i < 3; i++)
        {
            await PublishEnded(factory);
        }

        (await DistributedTaskQueueKeysTests.CreateHolder(factory).GetOperationResults(_owner)).Should().HaveCount(3);

        distributed.MarkReadsAnsweredOneByOne.Should().BeFalse("the marks of the ended operations are asked for in one step, not one by one");
    }

    [Fact]
    public async Task DequeueTask_EndedOperationThatWasRead_CancelsBeforeItRemovesTheMark()
    {
        // the cancel of the task does not wait for the mark: the mark matters only to the list of file operations
        var distributed = new RecordingDistributedCache();
        using var cache = DistributedTaskQueueKeysTests.CreateCacheOver(distributed);
        var queue = CreateQueueThatRecordsItsCancels(cache, distributed);
        var operation = new FileDownloadOperation { Owner = _owner, Hold = true, Finish = true, Status = DistributedTaskStatus.Completed };
        await queue.PublishTask(operation);
        await queue.MarkReported(operation.Id);
        distributed.Calls.Clear();

        await queue.DequeueTask(operation.Id);

        distributed.Calls.Where(c => c is "remove record" or "cancel" or "remove mark").Should().Equal("remove record", "cancel", "remove mark");
    }

    [Fact]
    public async Task CleanUp_EndedOperationThatWasRead_CancelsBeforeItRemovesTheMark()
    {
        // the cleaner's own removal keeps the order of DequeueTask
        var distributed = new RecordingDistributedCache();
        using var cache = DistributedTaskQueueKeysTests.CreateCacheOver(distributed);
        var queue = CreateQueueThatRecordsItsCancels(cache, distributed);
        // a lifetime that is over for every record, so that the pass below takes this one
        queue.TimeUntilUnregisterInSeconds = -1;
        var operation = new FileDownloadOperation { Owner = _owner, Hold = true, Finish = true, Status = DistributedTaskStatus.Completed };
        await queue.PublishTask(operation);
        await queue.MarkReported(operation.Id);
        await using var provider = new ServiceCollection().BuildServiceProvider();
        using var cleaner = new ASC.Common.Threading.DistributedTaskQueueService<FileDownloadOperation>(
            provider,
            System.Threading.Channels.Channel.CreateUnbounded<FileDownloadOperation>().Reader,
            new InMemoryLockProvider(),
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueueService<FileDownloadOperation>>.Instance);
        distributed.Calls.Clear();

        await cleaner.RemoveExpiredRecords(queue, TestContext.Current.CancellationToken);

        distributed.Calls.Where(c => c is "remove record" or "cancel" or "remove mark").Should().Equal("remove record", "cancel", "remove mark");
    }

    /// <summary>A queue over <paramref name="cache"/> whose cancel messages are written down among the calls of <paramref name="distributed"/>.</summary>
    private static ASC.Common.Threading.DistributedTaskQueue<FileDownloadOperation> CreateQueueThatRecordsItsCancels(FusionCache cache, RecordingDistributedCache distributed)
    {
        var notify = new MemoryCacheNotify<DistributedTaskCancelation>();
        notify.Subscribe(_ => distributed.Calls.Enqueue("cancel"), CacheNotifyAction.Remove);

        return new ASC.Common.Threading.DistributedTaskQueue<FileDownloadOperation>(
            System.Threading.Channels.Channel.CreateUnbounded<FileDownloadOperation>().Writer,
            notify,
            cache,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueue<FileDownloadOperation>>.Instance,
            new InMemoryLockProvider())
        {
            Name = "order-test"
        };
    }

    private async Task<FileDownloadOperation> PublishEnded(DefaultDistributedTaskQueueFactory factory, DistributedTaskStatus status = DistributedTaskStatus.Completed, bool hold = true)
    {
        var operation = new FileDownloadOperation { Owner = _owner, Hold = hold, Finish = true, Result = "result", Status = status };
        await factory.CreateQueue<FileDownloadOperation>().PublishTask(operation);

        return operation;
    }

    /// <summary>
    /// A distributed level that writes down what is asked of it, a mark apart from a record, and that can hold the
    /// reads of marks back until a number of them wait at once.
    /// </summary>
    private sealed class RecordingDistributedCache : IDistributedCache
    {
        private static readonly TimeSpan _patience = TimeSpan.FromSeconds(3);

        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));
        private readonly TaskCompletionSource _together = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _markReads;

        public ConcurrentQueue<string> Calls { get; } = new();

        /// <summary>How many reads of marks are answered only once all of them wait; 0 answers each at once.</summary>
        public int MarkReadsToAnswerTogether { get; init; }

        /// <summary>Whether a read of a mark waited for the others in vain: they came one after another.</summary>
        public bool MarkReadsAnsweredOneByOne { get; private set; }

        public byte[]? Get(string key)
        {
            return _inner.Get(key);
        }

        public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            Calls.Enqueue("get " + KindOf(key));

            if (MarkReadsToAnswerTogether > 0 && KindOf(key) == "mark")
            {
                if (Interlocked.Increment(ref _markReads) >= MarkReadsToAnswerTogether)
                {
                    _together.TrySetResult();
                }

                if (await Task.WhenAny(_together.Task, Task.Delay(_patience, token)) != _together.Task)
                {
                    MarkReadsAnsweredOneByOne = true;
                    _together.TrySetResult();
                }
            }

            return await _inner.GetAsync(key, token);
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            Calls.Enqueue("set " + KindOf(key));

            return _inner.SetAsync(key, value, options, token);
        }

        public void Refresh(string key)
        {
            _inner.Refresh(key);
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            return _inner.RefreshAsync(key, token);
        }

        public void Remove(string key)
        {
            _inner.Remove(key);
        }

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            Calls.Enqueue("remove " + KindOf(key));

            return _inner.RemoveAsync(key, token);
        }

        private static string KindOf(string key)
        {
            return key.Contains("reported", StringComparison.Ordinal) ? "mark" : "record";
        }
    }
}
