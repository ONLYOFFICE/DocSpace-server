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
/// The decisions of the queue of "Knowledge room from a room" jobs: when the account's job is in progress, which event
/// starts a job, the keys of an account, the values of the timings, and what a rollback takes back.
/// </summary>
public class KnowledgeBaseWorkerTests
{
    private const int TenantId = 7;
    private static readonly Guid _userId = Guid.NewGuid();

    private static CreateKnowledgeBaseOperation Record(bool isCompleted = false, DistributedTaskStatus status = DistributedTaskStatus.Created, string startId = "start")
    {
        return new CreateKnowledgeBaseOperation { IsCompleted = isCompleted, Status = status, StartId = startId };
    }

    [Fact]
    public void IsInProgress_NoRecordAndNoHeartbeat_IsNot()
    {
        KnowledgeBaseWorker.IsInProgress(null, heartbeatAlive: false).Should().BeFalse();
    }

    [Theory]
    [InlineData(DistributedTaskStatus.Created)]
    [InlineData(DistributedTaskStatus.Running)]
    public void IsInProgress_RecordNotEnded_Is(DistributedTaskStatus status)
    {
        KnowledgeBaseWorker.IsInProgress(Record(status: status), heartbeatAlive: false).Should().BeTrue();
    }

    [Theory]
    [InlineData(DistributedTaskStatus.Completed)]
    [InlineData(DistributedTaskStatus.Failted)]
    [InlineData(DistributedTaskStatus.Canceled)]
    public void IsInProgress_EndedRecordWithoutHeartbeat_IsNot(DistributedTaskStatus status)
    {
        KnowledgeBaseWorker.IsInProgress(Record(isCompleted: true, status: status), heartbeatAlive: false).Should().BeFalse();
    }

    [Fact]
    public void IsInProgress_HeartbeatOfARunningJob_KeepsTheAccountWhateverTheRecord()
    {
        KnowledgeBaseWorker.IsInProgress(null, heartbeatAlive: true).Should().BeTrue();
        KnowledgeBaseWorker.IsInProgress(Record(isCompleted: true, status: DistributedTaskStatus.Completed), heartbeatAlive: true).Should().BeTrue();
    }

    [Fact]
    public void IsToEnqueue_RecordOfTheStartNoWorkerTook_Is()
    {
        KnowledgeBaseWorker.IsToEnqueue(Record(), "start").Should().BeTrue();
    }

    [Fact]
    public void IsToEnqueue_RecordAWorkerTookOrThatEnded_IsNot()
    {
        KnowledgeBaseWorker.IsToEnqueue(Record(status: DistributedTaskStatus.Running), "start").Should().BeFalse();
        KnowledgeBaseWorker.IsToEnqueue(Record(isCompleted: true), "start").Should().BeFalse();
    }

    [Fact]
    public void IsToEnqueue_RecordOfAnotherStartOrNone_IsNot()
    {
        KnowledgeBaseWorker.IsToEnqueue(Record(startId: "later"), "start").Should().BeFalse();
        KnowledgeBaseWorker.IsToEnqueue(null, "start").Should().BeFalse();
    }

    [Fact]
    public void Keys_AreOnePerAccount()
    {
        var otherUser = Guid.NewGuid();

        foreach (var key in new Func<int, Guid, string>[] { KnowledgeBaseWorker.GetTaskId, KnowledgeBaseWorker.GetHeartbeatKey, KnowledgeBaseWorker.GetLockKey })
        {
            key(TenantId, _userId).Should().Be(key(TenantId, _userId));
            key(TenantId, _userId).Should().NotBe(key(TenantId + 1, _userId));
            key(TenantId, _userId).Should().NotBe(key(TenantId, otherUser));
        }

        KnowledgeBaseWorker.GetTaskId(TenantId, _userId).Should().NotBe(KnowledgeBaseWorker.GetHeartbeatKey(TenantId, _userId));
        KnowledgeBaseWorker.GetLockKey(TenantId, _userId).Should().NotBe(KnowledgeBaseWorker.GetHeartbeatKey(TenantId, _userId));
    }

    [Fact]
    public void Timings_HaveTheirDocumentedValues()
    {
        KnowledgeBaseWorker.HeartbeatTimeout.Should().Be(TimeSpan.FromMinutes(3));
        KnowledgeBaseWorker.HeartbeatPulse.Should().Be(TimeSpan.FromMinutes(1));
        CreateKnowledgeBaseOperation.ProgressInterval.Should().Be(TimeSpan.FromSeconds(10));
        CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds.Should().Be(60);
    }

    [Fact]
    public void Timings_KeepTheHeartbeatAndTheRecordOfARunningJob()
    {
        KnowledgeBaseWorker.HeartbeatPulse.Should().BeLessThan(KnowledgeBaseWorker.HeartbeatTimeout);
        CreateKnowledgeBaseOperation.ProgressInterval.Should().BeLessThan(TimeSpan.FromSeconds(CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds));
    }

    [Theory]
    [InlineData(59, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void IsLive_RecordPublishedWithinTheTimeTheQueueKeepsIt_Is(int secondsAgo, bool live)
    {
        var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var record = new CreateKnowledgeBaseOperation { LastModifiedOn = now.AddSeconds(-secondsAgo) };

        KnowledgeBaseWorker.IsLive(record, now).Should().Be(live);
    }

    [Fact]
    public void IsLive_NoRecord_IsNot()
    {
        KnowledgeBaseWorker.IsLive(null, DateTime.UtcNow).Should().BeFalse();
    }

    [Fact]
    public void RefusedBeforeCopying_ErrorWithoutAStep_Is()
    {
        CreateKnowledgeBaseOperation.RefusedBeforeCopying(0, "refused").Should().BeTrue();
    }

    [Fact]
    public void RefusedBeforeCopying_StepMadeOrNoError_IsNot()
    {
        // the check of each file makes a step for a file it refuses
        CreateKnowledgeBaseOperation.RefusedBeforeCopying(1, "refused").Should().BeFalse();
        CreateKnowledgeBaseOperation.RefusedBeforeCopying(0, null).Should().BeFalse();
        CreateKnowledgeBaseOperation.RefusedBeforeCopying(0, "").Should().BeFalse();
    }

    [Fact]
    public void CopyChunkSize_HasItsDocumentedValue()
    {
        CreateKnowledgeBaseOperation.CopyChunkSize.Should().Be(100);
    }

    [Fact]
    public void ParseCopiedIds_ResultOfACopy_IsItsFileIdsInOrder()
    {
        CreateKnowledgeBaseOperation.ParseCopiedIds("file_12:file_5:").Should().Equal(12, 5);
    }

    [Fact]
    public void ParseCopiedIds_FoldersAndBrokenParts_AreLeftOut()
    {
        CreateKnowledgeBaseOperation.ParseCopiedIds("folder_3:file_x:file_:file_8").Should().Equal(8);
        CreateKnowledgeBaseOperation.ParseCopiedIds("").Should().BeEmpty();
        CreateKnowledgeBaseOperation.ParseCopiedIds(null).Should().BeEmpty();
    }

    [Fact]
    public void PlanRollback_RoomWithOnlyTheJobsCopies_GoesWithThem()
    {
        var (copies, foreign) = CreateKnowledgeBaseOperation.PlanRollback([1, 2], [1, 2], hasFolders: false);

        copies.Should().Equal(1, 2);
        foreign.Should().BeFalse();
    }

    [Fact]
    public void PlanRollback_FileSomeoneElseAdded_KeepsTheRoom()
    {
        var (copies, foreign) = CreateKnowledgeBaseOperation.PlanRollback([1, 2, 3], [1, 2], hasFolders: false);

        copies.Should().Equal(1, 2);
        foreign.Should().BeTrue();
    }

    [Fact]
    public void PlanRollback_FolderInTheRoom_KeepsTheRoom()
    {
        var (_, foreign) = CreateKnowledgeBaseOperation.PlanRollback([1], [1], hasFolders: true);

        foreign.Should().BeTrue();
    }

    [Fact]
    public void PlanRollback_ReportedIdNotInTheRoom_IsNeverTakenBack()
    {
        // a copy that stopped in the middle reports the ids of the source files it had copied
        var (copies, foreign) = CreateKnowledgeBaseOperation.PlanRollback([20, 21], [5, 6], hasFolders: false);

        copies.Should().BeEmpty();
        foreign.Should().BeTrue();
    }

    [Fact]
    public void PlanRollback_EmptyRoom_GoesWithoutCopies()
    {
        var (copies, foreign) = CreateKnowledgeBaseOperation.PlanRollback([], [5], hasFolders: false);

        copies.Should().BeEmpty();
        foreign.Should().BeFalse();
    }
}
