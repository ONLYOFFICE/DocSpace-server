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
/// Which record of a "Knowledge room from a room" job holds the account: a job that is queued or running does, a
/// finished one does not, and neither does a record that no worker accepted within the accept window or one of an
/// accepted job that was silent for the silence window. Which record the status shows and how, whether a job runs when
/// its turn comes, the values of the windows, and which file of the room a failed copy left there.
/// </summary>
public class KnowledgeBaseWorkerTests
{
    private const string CopyComment = "Copy";
    private static readonly DateTime _now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid _userId = Guid.NewGuid();

    [Theory]
    [InlineData(DistributedTaskStatus.Created)]
    [InlineData(DistributedTaskStatus.Running)]
    [InlineData(DistributedTaskStatus.Completed)]
    [InlineData(DistributedTaskStatus.Canceled)]
    [InlineData(DistributedTaskStatus.Failted)]
    public void IsInProgress_FinishedJob_IsNot(DistributedTaskStatus status)
    {
        KnowledgeBaseWorker.IsInProgress(true, status, _now, _now).Should().BeFalse();
    }

    [Fact]
    public void IsInProgress_RecordAWorkerAccepted_IsUntilItIsSilentForTheSilenceWindow()
    {
        var published = _now - KnowledgeBaseWorker.SilenceWindow;

        KnowledgeBaseWorker.IsInProgress(false, DistributedTaskStatus.Running, _now, _now).Should().BeTrue();
        KnowledgeBaseWorker.IsInProgress(false, DistributedTaskStatus.Running, published, _now).Should().BeTrue("a record silent for exactly the window still holds the account");
        KnowledgeBaseWorker.IsInProgress(false, DistributedTaskStatus.Running, published.AddTicks(-1), _now).Should().BeFalse("a worker that stopped leaves such a record, and it must not hold the account");
    }

    [Theory]
    [InlineData(DistributedTaskStatus.Completed)]
    [InlineData(DistributedTaskStatus.Canceled)]
    [InlineData(DistributedTaskStatus.Failted)]
    public void IsInProgress_EndedJobWhoseRecordIsNotMarkedCompleted_IsNot(DistributedTaskStatus status)
    {
        KnowledgeBaseWorker.IsInProgress(false, status, _now, _now).Should().BeFalse();
    }

    [Fact]
    public void IsInProgress_RecordNotAcceptedYet_IsUntilTheAcceptWindowEnds()
    {
        var published = _now - KnowledgeBaseWorker.AcceptWindow;

        KnowledgeBaseWorker.IsInProgress(false, DistributedTaskStatus.Created, _now, _now).Should().BeTrue();
        KnowledgeBaseWorker.IsInProgress(false, DistributedTaskStatus.Created, published, _now).Should().BeTrue("a record of exactly the window is still waited for");
        KnowledgeBaseWorker.IsInProgress(false, DistributedTaskStatus.Created, published.AddTicks(-1), _now).Should().BeFalse("no worker took it within the window, so it no longer holds the account");
    }

    [Fact]
    public void Windows_AreShorterThanTheTimeTheQueueKeepsARecord()
    {
        KnowledgeBaseWorker.AcceptWindow.Should().BeLessThan(KnowledgeBaseWorker.SilenceWindow);
        KnowledgeBaseWorker.SilenceWindow.TotalSeconds.Should().BeLessThan(CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds);
    }

    [Fact]
    public void Windows_HaveTheirDocumentedValues()
    {
        KnowledgeBaseWorker.AcceptWindow.Should().Be(TimeSpan.FromMinutes(1));
        KnowledgeBaseWorker.SilenceWindow.Should().Be(TimeSpan.FromMinutes(10));
        KnowledgeBaseWorker.HeartbeatInterval.Should().Be(TimeSpan.FromMinutes(1));
        CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds.Should().Be(3600);
        KnowledgeBaseWorker.HeartbeatInterval.Should().BeLessThan(KnowledgeBaseWorker.SilenceWindow, "a job that only beats keeps the account");
    }

    [Fact]
    public void SelectAccountJob_JobWaitingBehindARunningJobOfItsWorker_IsInProgress()
    {
        var waiting = Record(DistributedTaskStatus.Running, _now.AddMinutes(-30), instanceId: 7);
        var runningJob = Record(DistributedTaskStatus.Running, _now.AddMinutes(-1), instanceId: 7, userId: Guid.NewGuid());

        var job = KnowledgeBaseWorker.SelectAccountJob([waiting, runningJob], 1, _userId, _now);

        job.Record.Should().BeSameAs(waiting);
        job.InProgress.Should().BeTrue("the worker that holds the job publishes the job before it");
    }

    [Fact]
    public void SelectAccountJob_SilentJob_IsNotKeptByAnotherWorkerOrAnEndedJob()
    {
        var silent = Record(DistributedTaskStatus.Running, _now.AddMinutes(-30), instanceId: 7);
        var otherWorker = Record(DistributedTaskStatus.Running, _now, instanceId: 8, userId: Guid.NewGuid());
        var ended = Record(DistributedTaskStatus.Running, _now, instanceId: 7, userId: Guid.NewGuid());
        ended.IsCompleted = true;

        KnowledgeBaseWorker.SelectAccountJob([silent, otherWorker, ended], 1, _userId, _now).InProgress.Should().BeFalse();
    }

    [Fact]
    public void SelectAccountJob_RecordNotAccepted_IsNotKeptByItsWorker()
    {
        var notAccepted = Record(DistributedTaskStatus.Created, _now.AddMinutes(-5), instanceId: 7);
        var runningJob = Record(DistributedTaskStatus.Running, _now, instanceId: 7, userId: Guid.NewGuid());

        KnowledgeBaseWorker.SelectAccountJob([notAccepted, runningJob], 1, _userId, _now).InProgress.Should().BeFalse();
    }

    [Fact]
    public void SelectAccountJob_JobInProgress_ComesFirst_ThenTheLatestStart()
    {
        var ended = Record(DistributedTaskStatus.Completed, _now, requestedOn: _now);
        ended.IsCompleted = true;
        var running = Record(DistributedTaskStatus.Running, _now, requestedOn: _now.AddMinutes(-5));
        var older = Record(DistributedTaskStatus.Completed, _now, requestedOn: _now.AddMinutes(-10));
        older.IsCompleted = true;

        KnowledgeBaseWorker.SelectAccountJob([ended, running, older], 1, _userId, _now).Record.Should().BeSameAs(running);
        KnowledgeBaseWorker.SelectAccountJob([older, ended], 1, _userId, _now).Record.Should().BeSameAs(ended, "the latest start wins, whichever record was published last");
    }

    [Fact]
    public void SelectAccountJob_RecordsOfOtherAccounts_AreNotTheCallers()
    {
        var otherUser = Record(DistributedTaskStatus.Running, _now, userId: Guid.NewGuid());
        var otherTenant = Record(DistributedTaskStatus.Running, _now, tenantId: 2);

        KnowledgeBaseWorker.SelectAccountJob([otherUser, otherTenant], 1, _userId, _now).Should().BeNull();
    }

    [Fact]
    public void DecideStart_LaterStartOfTheAccount_ReplacesTheJob()
    {
        var later = Record(DistributedTaskStatus.Created, _now, requestedOn: _now.AddSeconds(1));

        KnowledgeBaseWorker.DecideStart(true, _now, [later]).Should().Be(KnowledgeBaseJobStart.Replaced);
        KnowledgeBaseWorker.DecideStart(false, _now, [later]).Should().Be(KnowledgeBaseJobStart.Replaced);
    }

    [Fact]
    public void DecideStart_NoLaterStart_RunsWithItsRecordAndIsDroppedWithout()
    {
        var earlier = Record(DistributedTaskStatus.Completed, _now, requestedOn: _now.AddSeconds(-1));

        KnowledgeBaseWorker.DecideStart(true, _now, [earlier]).Should().Be(KnowledgeBaseJobStart.Run);
        KnowledgeBaseWorker.DecideStart(false, _now, [earlier]).Should().Be(KnowledgeBaseJobStart.Dropped);
        KnowledgeBaseWorker.DecideStart(true, _now, []).Should().Be(KnowledgeBaseJobStart.Run);
        KnowledgeBaseWorker.DecideStart(true, _now, [Record(DistributedTaskStatus.Created, _now, requestedOn: _now)]).Should().Be(KnowledgeBaseJobStart.Run, "only a later start replaces the job");
    }

    [Fact]
    public void ToAnswer_JobNeitherEndedNorInProgress_IsAnsweredAsStopped_WithoutChangingTheRecord()
    {
        var record = Record(DistributedTaskStatus.Running, _now.AddHours(-1));

        var answer = KnowledgeBaseWorker.ToAnswer(new KnowledgeBaseJob(record, false), "stopped");

        answer.Should().NotBeSameAs(record);
        answer.IsCompleted.Should().BeTrue();
        answer.Status.Should().Be(DistributedTaskStatus.Failted);
        answer.Error.Should().Be("stopped");
        answer.Id.Should().Be(record.Id);
        answer.RoomId.Should().Be(record.RoomId);
        record.IsCompleted.Should().BeFalse("the record is the cached object of the queue");
    }

    [Fact]
    public void ToAnswer_StoppedJobWithAnErrorOfItsOwn_KeepsIt()
    {
        var record = Record(DistributedTaskStatus.Running, _now.AddHours(-1));
        record.Exception = new InvalidOperationException("own");

        KnowledgeBaseWorker.ToAnswer(new KnowledgeBaseJob(record, false), "stopped").Error.Should().Be("own");
    }

    [Fact]
    public void ToAnswer_JobInProgressOrEnded_IsItsRecord()
    {
        var running = Record(DistributedTaskStatus.Running, _now);
        var ended = Record(DistributedTaskStatus.Completed, _now.AddHours(-1));
        ended.IsCompleted = true;

        KnowledgeBaseWorker.ToAnswer(new KnowledgeBaseJob(running, true), "stopped").Should().BeSameAs(running);
        KnowledgeBaseWorker.ToAnswer(new KnowledgeBaseJob(ended, false), "stopped").Should().BeSameAs(ended);
        KnowledgeBaseWorker.ToAnswer(null, "stopped").Should().BeNull();
    }

    [Fact]
    public void SavedByFailedCopies_CopyFileSavedDuringTheFailedCopy_IsTheJobs()
    {
        var failed = new KnowledgeBaseFailedCopy(100, _now, _now.AddSeconds(5));

        CreateKnowledgeBaseOperation.SavedByFailedCopies(
                [RoomFile(10, _now), RoomFile(12, _now.AddSeconds(2))], [10], [failed], CopyComment)
            .Should().Equal(12);
    }

    [Fact]
    public void SavedByFailedCopies_FileTheJobRecorded_IsNotFoundAgain()
    {
        var failed = new KnowledgeBaseFailedCopy(100, _now, _now.AddSeconds(5));

        CreateKnowledgeBaseOperation.SavedByFailedCopies([RoomFile(10, _now.AddSeconds(1))], [10], [failed], CopyComment)
            .Should().BeEmpty("a copy that failed before its file was saved leaves nothing");
        CreateKnowledgeBaseOperation.SavedByFailedCopies([], [], [failed], CopyComment).Should().BeEmpty();
    }

    [Fact]
    public void SavedByFailedCopies_FileSomeoneUploaded_IsNotTheJobs()
    {
        var failed = new KnowledgeBaseFailedCopy(100, _now, _now.AddSeconds(5));

        CreateKnowledgeBaseOperation.SavedByFailedCopies([RoomFile(12, _now.AddSeconds(2), comment: "Uploaded")], [], [failed], CopyComment)
            .Should().BeEmpty("only the copy call marks a file as a copy");
        CreateKnowledgeBaseOperation.SavedByFailedCopies([RoomFile(12, _now.AddSeconds(2), length: 101)], [], [failed], CopyComment)
            .Should().BeEmpty("a copy has the length of its source");
        CreateKnowledgeBaseOperation.SavedByFailedCopies([RoomFile(12, _now.AddSeconds(2))], [], [], CopyComment)
            .Should().BeEmpty("no copy failed");
    }

    [Fact]
    public void SavedByFailedCopies_FileSavedOutsideTheFailedCopy_IsNotTheJobs()
    {
        var failed = new KnowledgeBaseFailedCopy(100, _now, _now.AddSeconds(5));

        CreateKnowledgeBaseOperation.SavedByFailedCopies(
                [RoomFile(12, _now.AddTicks(-1)), RoomFile(13, _now.AddSeconds(5).AddTicks(1))], [], [failed], CopyComment)
            .Should().BeEmpty();
        CreateKnowledgeBaseOperation.SavedByFailedCopies(
                [RoomFile(12, _now), RoomFile(13, _now.AddSeconds(5))], [], [failed], CopyComment)
            .Should().Equal(12, 13);
    }

    [Fact]
    public void PlanRollback_RoomWithOnlyTheJobsFiles_DeletesThemAndTheRoom()
    {
        var unresolved = new KnowledgeBaseFailedCopy(100, _now, _now.AddSeconds(5));

        var (toDelete, keepRoom) = CreateKnowledgeBaseOperation.PlanRollback(
            [RoomFile(10, _now), RoomFile(12, _now.AddSeconds(1))], [10], [unresolved], CopyComment, hasFolders: false);

        toDelete.Should().BeEquivalentTo([10, 12]);
        keepRoom.Should().BeFalse();
    }

    [Fact]
    public void PlanRollback_FileSomeoneElseUploaded_StaysWithTheRoom()
    {
        var (toDelete, keepRoom) = CreateKnowledgeBaseOperation.PlanRollback(
            [RoomFile(10, _now), RoomFile(12, _now.AddSeconds(1), comment: "Uploaded")], [10], [], CopyComment, hasFolders: false);

        toDelete.Should().Equal(10);
        keepRoom.Should().BeTrue();
    }

    [Fact]
    public void PlanRollback_FolderInTheRoom_KeepsTheRoom()
    {
        var (toDelete, keepRoom) = CreateKnowledgeBaseOperation.PlanRollback([RoomFile(10, _now)], [10], [], CopyComment, hasFolders: true);

        toDelete.Should().Equal(10);
        keepRoom.Should().BeTrue();
    }

    private static KnowledgeBaseRoomFile RoomFile(int id, DateTime createOn, string comment = CopyComment, long length = 100)
    {
        return new KnowledgeBaseRoomFile(id, comment, length, createOn);
    }

    private static CreateKnowledgeBaseOperation Record(
        DistributedTaskStatus status,
        DateTime lastModifiedOn,
        int instanceId = 1,
        Guid? userId = null,
        int tenantId = 1,
        DateTime? requestedOn = null)
    {
        return new CreateKnowledgeBaseOperation
        {
            TenantId = tenantId,
            UserId = userId ?? _userId,
            Status = status,
            LastModifiedOn = lastModifiedOn,
            InstanceId = instanceId,
            RequestedOn = requestedOn ?? lastModifiedOn,
            RoomId = 5
        };
    }
}
