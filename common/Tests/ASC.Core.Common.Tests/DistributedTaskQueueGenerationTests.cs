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
/// The cancel message names the enqueue it is meant for: ids are reused by later runs, so the id alone does not tell
/// a cancelled run from the one started after it. Two processes over one distributed level: the task is enqueued in
/// the first and cancelled in the second, which reads the record from the distributed level.
/// </summary>
public sealed class DistributedTaskQueueGenerationTests : IDisposable
{
    private const string TaskId = "1_user_report";

    private readonly MemoryDistributedCache _distributed = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly FusionCache _cacheOfEnqueue;
    private readonly FusionCache _cacheOfCancel;
    private readonly List<DistributedTaskCancelation> _sent = [];
    private readonly ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress> _queueOfEnqueue;
    private readonly ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress> _queueOfCancel;

    public DistributedTaskQueueGenerationTests()
    {
        _cacheOfEnqueue = ServiceHybridCache.Create(_distributed);
        _cacheOfCancel = ServiceHybridCache.Create(_distributed);

        var notify = new MemoryCacheNotify<DistributedTaskCancelation>();
        notify.Subscribe(_sent.Add, CacheNotifyAction.Remove);
        _queueOfEnqueue = CreateQueue(_cacheOfEnqueue, new MemoryCacheNotify<DistributedTaskCancelation>());
        _queueOfCancel = CreateQueue(_cacheOfCancel, notify);
    }

    public void Dispose()
    {
        _cacheOfEnqueue.Dispose();
        _cacheOfCancel.Dispose();
    }

    [Fact]
    public async Task DequeueTask_EnqueuedTask_TheMessageCarriesTheGenerationOfItsRecord()
    {
        var task = NewTask();
        await _queueOfEnqueue.EnqueueTask(task);

        await _queueOfCancel.DequeueTask(TaskId);

        task.Generation.Should().NotBeNullOrEmpty();
        _sent.Should().Equal(new DistributedTaskCancelation { Id = TaskId, Generation = task.Generation });
        (await _queueOfCancel.PeekTask(TaskId)).Should().BeNull();
    }

    [Fact]
    public async Task CancelTask_EnqueuedTask_TheMessageCarriesTheGenerationOfItsRecord()
    {
        var task = NewTask();
        await _queueOfEnqueue.EnqueueTask(task);

        await _queueOfCancel.CancelTask(TaskId);

        task.Generation.Should().NotBeNullOrEmpty();
        _sent.Should().Equal(new DistributedTaskCancelation { Id = TaskId, Generation = task.Generation, CancelRequested = true });
    }

    [Fact]
    public async Task EnqueueTask_TwiceUnderOneId_EachHasItsOwnGeneration()
    {
        await _queueOfEnqueue.EnqueueTask(NewTask());
        var first = (await _queueOfEnqueue.PeekTask(TaskId)).Generation;

        await _queueOfEnqueue.EnqueueTask(NewTask());
        var second = (await _queueOfEnqueue.PeekTask(TaskId)).Generation;

        first.Should().NotBeNullOrEmpty();
        second.Should().NotBeNullOrEmpty().And.NotBe(first);
    }

    [Fact]
    public async Task EnqueueTask_TheSameTaskAgain_GetsANewGeneration()
    {
        var task = NewTask();
        await _queueOfEnqueue.EnqueueTask(task);
        var first = task.Generation;

        await _queueOfEnqueue.EnqueueTask(task);

        task.Generation.Should().NotBeNullOrEmpty().And.NotBe(first);
    }

    [Fact]
    public async Task EnqueueTask_TheSameTaskAgain_ItStillPublishesItsRecord()
    {
        var task = NewTask();
        await _queueOfEnqueue.EnqueueTask(task);
        await _queueOfEnqueue.EnqueueTask(task);

        task.Percentage = 50;
        await task.PublishChanges();

        (await _queueOfCancel.PeekTask(TaskId)).Percentage.Should().Be(50);
    }

    [Fact]
    public async Task DequeueAndCancelTask_NoRecord_TheMessageHasNoGeneration()
    {
        await _queueOfCancel.DequeueTask(TaskId);
        await _queueOfCancel.CancelTask(TaskId);

        _sent.Should().Equal(new DistributedTaskCancelation { Id = TaskId }, new DistributedTaskCancelation { Id = TaskId, CancelRequested = true });
    }

    [Fact]
    public async Task CancelAndDequeueTask_TaskOnlyPublished_TheMessageHasNoGeneration()
    {
        await _queueOfEnqueue.PublishTask(NewTask());
        (await _queueOfCancel.PeekTask(TaskId)).Should().NotBeNull();

        await _queueOfCancel.CancelTask(TaskId);
        await _queueOfCancel.DequeueTask(TaskId);

        _sent.Should().Equal(new DistributedTaskCancelation { Id = TaskId, CancelRequested = true }, new DistributedTaskCancelation { Id = TaskId });
    }

    [Fact]
    public async Task PeekTask_RecordOfAnOlderNode_IsReadWithoutAGeneration()
    {
        var task = NewTask();
        task.Percentage = 50;
        await _queueOfEnqueue.EnqueueTask(task);
        await RemoveGenerationFromTheStoredRecordAsync();

        var record = await _queueOfCancel.PeekTask(TaskId);
        await _queueOfCancel.CancelTask(TaskId);

        record.Generation.Should().BeNull();
        record.Id.Should().Be(TaskId);
        record.Status.Should().Be(DistributedTaskStatus.Running);
        record.Percentage.Should().Be(50);
        _sent.Should().Equal(new DistributedTaskCancelation { Id = TaskId, CancelRequested = true });
    }

    [Fact]
    public void Cancelation_MessageOfAnOlderNode_IsReadWithoutAGeneration()
    {
        byte[] message = [0x0A, 4, .. "task"u8];

        BaseProtobufSerializer.Deserialize<DistributedTaskCancelation>(message).Should().Be(new DistributedTaskCancelation { Id = "task" });
    }

    [Fact]
    public void Cancelation_WithAGeneration_KeepsTheIdInFieldOneAndPutsTheGenerationInFieldTwo()
    {
        byte[] expected = [0x0A, 4, .. "task"u8, 0x12, 3, .. "run"u8];

        BaseProtobufSerializer.Serialize(new DistributedTaskCancelation { Id = "task", Generation = "run" }).Should().Equal(expected);
    }

    [Fact]
    public void Cancelation_OfAnExpiredRecord_SaysSoInFieldThree()
    {
        byte[] message = [0x0A, 4, .. "task"u8, 0x18, 1];
        var cancelation = new DistributedTaskCancelation { Id = "task", Expired = true };

        BaseProtobufSerializer.Serialize(cancelation).Should().Equal(message);
        BaseProtobufSerializer.Deserialize<DistributedTaskCancelation>(message).Should().Be(cancelation);
    }

    [Fact]
    public void Cancelation_OfACancelledTask_SaysSoInFieldFour()
    {
        byte[] message = [0x0A, 4, .. "task"u8, 0x20, 1];
        var cancelation = new DistributedTaskCancelation { Id = "task", CancelRequested = true };

        BaseProtobufSerializer.Serialize(cancelation).Should().Equal(message);
        BaseProtobufSerializer.Deserialize<DistributedTaskCancelation>(message).Should().Be(cancelation);
    }

    [Fact]
    public void Cancelation_OfACancelledTask_IsReadByANodeWithoutTheField()
    {
        var message = BaseProtobufSerializer.Serialize(new DistributedTaskCancelation { Id = "task", Generation = "run", CancelRequested = true });

        BaseProtobufSerializer.Deserialize<PreviousCancelation>(message).Should().Be(new PreviousCancelation { Id = "task", Generation = "run" });
    }

    /// <summary>
    /// Leaves the record at the distributed level as a version without the field writes it: without the property, not with a null.
    /// </summary>
    private async Task RemoveGenerationFromTheStoredRecordAsync()
    {
        var key = _queueOfEnqueue.Name + TaskId;
        var entry = JsonNode.Parse((await _distributed.GetAsync(key, TestContext.Current.CancellationToken))!)!;
        var record = entry.AsObject().Select(property => property.Value).OfType<JsonObject>().Single(value => value.ContainsKey("Generation"));
        record.Remove("Generation").Should().BeTrue();
        await _distributed.SetAsync(key, Encoding.UTF8.GetBytes(entry.ToJsonString()), TestContext.Current.CancellationToken);
    }

    /// <summary>The message as the previous version declares it.</summary>
    [ProtoContract]
    public record PreviousCancelation
    {
        [ProtoMember(1)]
        public string? Id { get; set; }

        [ProtoMember(2)]
        public string? Generation { get; set; }

        [ProtoMember(3)]
        public bool Expired { get; set; }
    }

    private static ASC.Common.Threading.DistributedTaskProgress NewTask()
    {
        return new ASC.Common.Threading.DistributedTaskProgress { Id = TaskId };
    }

    private static ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress> CreateQueue(FusionCache cache, MemoryCacheNotify<DistributedTaskCancelation> notify)
    {
        return new ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress>(
            Channel.CreateUnbounded<ASC.Common.Threading.DistributedTaskProgress>().Writer,
            notify,
            cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<ASC.Common.Threading.DistributedTaskProgress>>.Instance,
            new InMemoryLockProvider())
        {
            Name = "generation-test"
        };
    }
}
