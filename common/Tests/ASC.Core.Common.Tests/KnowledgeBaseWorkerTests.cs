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
/// The decisions of the queue of "Knowledge room from a room" jobs: which record an event starts a job for, which records
/// an account reads, the lock of a job, the values of the queue, what a rollback takes back, and the error of a job that fails before its own catch.
/// </summary>
public class KnowledgeBaseWorkerTests
{
    private const int TenantId = 7;
    private static readonly Guid _userId = Guid.NewGuid();

    private static CreateKnowledgeBaseOperation Record(bool isCompleted = false, DistributedTaskStatus status = DistributedTaskStatus.Created)
    {
        return new CreateKnowledgeBaseOperation { IsCompleted = isCompleted, Status = status };
    }

    private static CreateKnowledgeBaseOperation OwnRecord(int tenantId, Guid userId)
    {
        return new CreateKnowledgeBaseOperation { TenantId = tenantId, UserId = userId };
    }

    [Fact]
    public void IsToEnqueue_RecordNoWorkerTook_Is()
    {
        KnowledgeBaseWorker.IsToEnqueue(Record()).Should().BeTrue();
    }

    [Fact]
    public void IsToEnqueue_RecordAWorkerTookOrThatEndedOrNone_IsNot()
    {
        KnowledgeBaseWorker.IsToEnqueue(Record(status: DistributedTaskStatus.Running)).Should().BeFalse();
        KnowledgeBaseWorker.IsToEnqueue(Record(isCompleted: true)).Should().BeFalse();
        KnowledgeBaseWorker.IsToEnqueue(null).Should().BeFalse();
    }

    [Fact]
    public void IsOwn_RecordOfTheAccount_Is()
    {
        KnowledgeBaseWorker.IsOwn(OwnRecord(TenantId, _userId), TenantId, _userId).Should().BeTrue();
    }

    [Fact]
    public void IsOwn_RecordOfAnotherUserOrPortalOrNone_IsNot()
    {
        KnowledgeBaseWorker.IsOwn(OwnRecord(TenantId, Guid.NewGuid()), TenantId, _userId).Should().BeFalse();
        KnowledgeBaseWorker.IsOwn(OwnRecord(TenantId + 1, _userId), TenantId, _userId).Should().BeFalse();
        KnowledgeBaseWorker.IsOwn(null, TenantId, _userId).Should().BeFalse();
    }

    [Fact]
    public void LockKey_IsOnePerJob()
    {
        KnowledgeBaseWorker.GetLockKey("a").Should().Be(KnowledgeBaseWorker.GetLockKey("a"));
        KnowledgeBaseWorker.GetLockKey("a").Should().NotBe(KnowledgeBaseWorker.GetLockKey("b"));
    }

    [Fact]
    public void QueueValues_HaveTheirDocumentedValues()
    {
        CreateKnowledgeBaseOperation.ProgressInterval.Should().Be(TimeSpan.FromSeconds(10));
        CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds.Should().Be(660);
        CreateKnowledgeBaseOperation.MaxThreadsCount.Should().Be(5);
    }

    [Fact]
    public async Task RunJob_FailsBeforeItsOwnCatch_EndsWithTheError()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<TenantManager>(_ => throw new InvalidOperationException("no tenant manager"));
        await using var provider = services.BuildServiceProvider();

        var job = new CreateKnowledgeBaseOperation(provider);
        job.Init(TenantId, _userId, 1, "title", null);

        await job.RunJob(TestContext.Current.CancellationToken);

        job.IsCompleted.Should().BeTrue();
        job.Error.Should().Be("no tenant manager");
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
