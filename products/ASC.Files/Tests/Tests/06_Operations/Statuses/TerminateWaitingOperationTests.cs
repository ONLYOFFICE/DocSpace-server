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

/// <summary>
/// Not run in parallel: a test that takes every thread of an operation queue would hold up the operations of every
/// other class, and theirs would take the threads it counts on.
/// </summary>
[CollectionDefinition(nameof(FullOperationQueueCollection), DisableParallelization = true)]
public class FullOperationQueueCollection;

/// <summary>
/// <c>PUT /api/2.0/files/fileops/terminate/{id}</c> on an operation that still waits because every thread of its queue
/// is taken. The operations that run are in <see cref="TerminateRunningOperationsTests"/>.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
[Collection(nameof(FullOperationQueueCollection))]
public class TerminateWaitingOperationTests(
    AspireAppFixture fixture)
    : OperationFlowTestBase(fixture)
{
    /// <summary>
    /// The threads of the copy queue in the test stack: <c>FileMoveCopyOperation</c> in
    /// <c>_integrationTestQueueThreads</c> of the AppHost's <c>ProjectConfigurator</c>.
    /// </summary>
    private const int CopyThreads = 20;

    /// <summary>
    /// Files of the folder the blocking copies take: enough for none of them to end before the test has cancelled the
    /// waiting copy. They are cancelled as well, so they are not copied to the end.
    /// </summary>
    private const int BlockingFiles = 200;

    /// <remarks>
    /// The queue used to cancel only a task one of its threads had taken: the cancel of a waiting copy was dropped, and
    /// the copy ran whole once a thread was free. The queue now ends a waiting operation itself, with a cancelled token
    /// and outside its threads. Bug 86174 (F16 of the file-operations spec).
    /// </remarks>
    [Fact]
    [Trait("Bug", "86174")]
    public async Task TerminateTasks_CopyWaitsForAThread_EndsCanceledWhileTheThreadsAreTakenAndCopiesNothing()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var (blockingFolderId, _) = await Seed(myDocs, "Autotest Terminate Blocking", BlockingFiles);
        var (folderId, fileIds) = await Seed(myDocs, "Autotest Terminate Waiting", 5);
        var room = await CreateCustomRoom("Autotest Terminate Waiting Room");
        var destinations = await Task.WhenAll(
            Enumerable.Range(0, CopyThreads + 1).Select(n => CreateFolder($"Autotest Terminate Destination {n}", myDocs)));

        FileOperationDto record;
        List<FileOperationDto> copiesAfter;
        string queuedBeforeId;

        try
        {
            await Task.WhenAll(destinations.Select(d => StartCopyOfFolder(blockingFolderId, d.Id)));

            var blocking = await PollUntilThreadsAreTaken();
            blocking.Count(IsUnderWay).Should().Be(CopyThreads, "premise: every thread is taken");
            queuedBeforeId = blocking.Should().ContainSingle(o => !IsUnderWay(o), "premise: one more copy waits").Subject.Id;

            var started = await StartCopyOfFolder(folderId, room.Id);
            var waitingId = started.Should().ContainSingle(o => blocking.TrueForAll(b => b.Id != o.Id)).Subject.Id;

            var waiting = await PollOperation(waitingId, o => o.Status == DistributedTaskStatus.Running);
            waiting.Should().NotBeNull();
            waiting!.Status.Should().Be(DistributedTaskStatus.Running, "premise: the worker has queued the copy");
            waiting.Progress.Should().Be(0);

            // Act
            await Terminate(waitingId);
            record = await FinishedRecord(waitingId);
            copiesAfter = await GetStatusesByType(FileOperationType.Copy);
        }
        finally
        {
            await Terminate(string.Empty);
        }

        // Assert
        record.Status.Should().Be(DistributedTaskStatus.Canceled);
        record.Error.Should().NotBeNullOrEmpty("the cancellation is reported in error");

        copiesAfter.Count(IsUnderWay).Should().Be(CopyThreads, "no thread was free for the cancelled copy");
        copiesAfter.Should().ContainSingle(o => !IsUnderWay(o)).Which.Id.Should().Be(queuedBeforeId, "the copy queued before it still waits");

        await ExpectNothingRunning();
        (await Settled(() => CountFiles(room.Id))).Should().Be(0, "the copy does not run once the threads are free either");
        (await CountFiles(folderId)).Should().Be(fileIds.Count);
    }

    private static bool IsUnderWay(FileOperationDto operation)
    {
        return !operation.Finished && operation.Progress > 0;
    }

    /// <summary>
    /// Polls the caller's copies until as many are under way as the queue has threads; returns the last list read.
    /// </summary>
    private async Task<List<FileOperationDto>> PollUntilThreadsAreTaken()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var copies = await GetStatusesByType(FileOperationType.Copy);

            if (copies.Count(IsUnderWay) >= CopyThreads || DateTime.UtcNow >= deadline)
            {
                return copies;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
