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

namespace ASC.Files.Tests.Tests._06_Operations.Statuses;

/// <summary>Runs its classes alone: a test here takes every thread of the copy and move queue, which all portals of the run share.</summary>
[CollectionDefinition(nameof(CopyQueueCollection), DisableParallelization = true)]
public class CopyQueueCollection;

/// <summary>
/// <c>PUT /api/2.0/files/fileops/terminate/{id}</c> on a copy that still waits in the queue for a free thread. The test
/// takes every thread of the shared copy and move queue, so the class runs alone and copies of other classes do not queue
/// behind it.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
[SlowClass]
[Collection(nameof(CopyQueueCollection))]
public class TerminateQueuedCopyTests(
    AspireAppFixture fixture)
    : OperationFlowTestBase(fixture)
{
    /// <remarks>
    /// F16: a cancel that arrived while the copy still waited for a free worker thread used to be dropped
    /// (<c>DistributedTaskQueueService</c> cancelled only a task one of its threads had taken), so the copy ran to its
    /// end once a thread freed up. The queue now ends a waiting copy itself, with a cancelled token. The test makes that wait certain instead of hoping for a busy queue: every thread of
    /// the copy queue is first taken by a long copy of the test's own, the copy under test is started and cancelled
    /// behind them, and only then are the long copies cancelled to free the threads. The long copies are cancelled in a
    /// <c>finally</c>, so a failed assertion does not leave them running.
    /// </remarks>
    [Fact]
    [Trait("Bug", "86174")]
    public async Task TerminateTasks_CopyWaitingForAFreeThread_DoesNotRunAfterTheCancel()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var (folderId, _) = await Seed(myDocs, "Autotest Terminate Queued", 40);
        var room = await CreateCustomRoom("Autotest Terminate Queued Room");
        var (blockerSource, _) = await Seed(myDocs, "Autotest Terminate Blocker", BlockerFiles);
        var blockers = new List<string>();
        var slowestTake = TimeSpan.Zero;

        try
        {
            for (var i = 0; i < CopyQueueThreads; i++)
            {
                var dest = await CreateFolder($"Autotest Terminate Blocker Dest {i}", myDocs);
                var blocker = Started(await StartCopyOfFolder(blockerSource, dest.Id), FileOperationType.Copy);
                blockers.Add(blocker.Id);
                var started = DateTime.UtcNow;
                var taken = await PollOperation(blocker.Id, o => o.Progress > 0);
                slowestTake = TimeSpan.FromTicks(Math.Max(slowestTake.Ticks, (DateTime.UtcNow - started).Ticks));
                taken.Should().NotBeNull();
                taken!.Finished.Should().BeFalse("a long copy holds its thread while the next one is started");
                taken.Progress.Should().BeGreaterThan(0, "a thread has taken the long copy");
            }

            var opId = Started(await StartCopyOfFolder(folderId, room.Id), FileOperationType.Copy).Id;

            // premise: no thread takes the copy, watched twice as long as the slowest long copy took to show progress;
            // more threads than CopyQueueThreads fail here
            var window = Math.Max(MinTakenWindowSeconds, (int)Math.Ceiling(2 * slowestTake.TotalSeconds));
            var waiting = await PollOperation(opId, o => o.Progress > 0, window);
            waiting.Should().NotBeNull();
            waiting!.Progress.Should().Be(0, "every thread of the copy queue is taken by a long copy");
            waiting.Finished.Should().BeFalse("every thread of the copy queue is taken by a long copy");

            // Act
            await Terminate(opId);

            // premise: every thread was still taken when the cancel arrived, so the copy was waiting in the queue
            var running = (await GetStatuses()).FindAll(o => blockers.Contains(o.Id) && !o.Finished);
            running.Should().HaveCount(CopyQueueThreads, "the cancel has to reach a copy that no thread has taken yet");
        }
        finally
        {
            foreach (var blocker in blockers)
            {
                await Terminate(blocker);
            }
        }

        // markers: one copy per thread, started in a row, so each thread gets one behind its share of the queue (the queue hands copies to its threads in turn, and the class runs alone); once all have landed, a cancelled copy still in the queue has run before them. Its record does not tell: it can be gone while the copy still waits or runs
        var (_, markerFiles) = await Seed(myDocs, "Autotest Terminate Markers", CopyQueueThreads);
        var markerDest = await CreateFolder("Autotest Terminate Markers Dest", myDocs);

        foreach (var markerFile in markerFiles)
        {
            await StartCopyOfFile(markerFile, markerDest.Id);
        }

        (await WaitForCount(() => CountFiles(markerDest.Id), CopyQueueThreads, MarkersTimeoutSeconds)).Should().Be(
            CopyQueueThreads, "every marker has to land before the files of the cancelled copy are counted");

        // Assert
        var copied = await CountFiles(room.Id);
        copied.Should().BeLessThan(40, "the copy was cancelled before any thread took it");
        (await CountFiles(folderId)).Should().Be(40);
    }

    /// <summary>The threads of the copy queue in the test stack: <c>core:queue:FileMoveCopyOperation:maxThreadsCount</c> in <c>ProjectConfigurator</c>.</summary>
    private const int CopyQueueThreads = 20;

    /// <summary>Enough files for a copy to hold its thread while the other long copies are started one by one.</summary>
    private const int BlockerFiles = 600;

    /// <summary>How long the markers may take: a freed thread first ends the long copy it held and the copies queued before the marker.</summary>
    private const int MarkersTimeoutSeconds = 90;

    /// <summary>The shortest watch of the copy under test for a thread taking it.</summary>
    private const int MinTakenWindowSeconds = 2;
}
