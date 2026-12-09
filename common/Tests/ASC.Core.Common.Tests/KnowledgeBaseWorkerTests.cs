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
/// accepted job that was silent for the silence window. And which file of the room a failed copy left there.
/// </summary>
public class KnowledgeBaseWorkerTests
{
    private static readonly DateTime _now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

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
    public void NotRecorded_FileSavedByAFailedCopy_IsTheOneTheJobDidNotRecord()
    {
        CreateKnowledgeBaseOperation.NotRecorded([10, 11, 12], [10, 11]).Should().Equal(12);
        CreateKnowledgeBaseOperation.NotRecorded([10, 11], [10, 11]).Should().BeEmpty("a copy that failed before its file was saved leaves nothing");
        CreateKnowledgeBaseOperation.NotRecorded([], []).Should().BeEmpty();
    }
}
