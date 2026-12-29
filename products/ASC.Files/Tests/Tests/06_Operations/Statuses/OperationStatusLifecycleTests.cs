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
/// <c>GET /api/2.0/files/fileops</c> while operations run: the record of a started operation is Created (or already
/// Running, once the worker has accepted it) at progress 0, moves through Running with progress that only grows and ends Completed at 100; a finished record
/// is listed once (by any read, or by the answer to the next start of the same group) and stays readable by its id until
/// the clean-up drops it (<see cref="OperationRecordLifetimeTests"/>); <c>deleteAfter=true</c> never reports it. Kinds listed together and account isolation are in
/// <see cref="OperationStatusListingTests"/>.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "Files")]
public class OperationStatusLifecycleTests(
    AspireAppFixture fixture)
    : OperationFlowTestBase(fixture)
{
    /// <remarks>
    /// The start answer is read after the task is published as Created, while the worker that takes it over through the
    /// event bus marks it Running as soon as it accepts it. Which of the two the answer shows depends on how fast that
    /// hand-over is, so both are accepted; what has to hold either way is that nothing is done yet.
    /// </remarks>
    [Fact]
    public async Task GetOperationStatuses_StartedOperation_IsAtZeroThenCompletedAtHundredWithSameIdAndNoError()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Status Shape.docx", myDocs);
        var room = await CreateCustomRoom("Autotest Status Shape Room");

        // Act
        var started = Started(await StartCopyOfFile(file.Id, room.Id), FileOperationType.Copy);

        // Assert
        started.Id.Should().MatchRegex("^[0-9a-f-]{36}$");
        started.Status.Should().BeOneOf(DistributedTaskStatus.Created, DistributedTaskStatus.Running);
        started.Progress.Should().Be(0);
        started.Processed.Should().Be("0");
        started.Error.Should().BeNullOrEmpty();
        started.Finished.Should().BeFalse();

        var done = await FinishedRecord(started.Id);

        done.Id.Should().Be(started.Id);
        done.Operation.Should().Be(FileOperationType.Copy);
        done.Status.Should().Be(DistributedTaskStatus.Completed);
        done.Progress.Should().Be(100);
        done.Processed.Should().Be("1");
        done.Error.Should().BeNullOrEmpty();
        done.Files.Should().HaveCount(1);
        done.Url.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task GetOperationStatuses_LongCopy_RunsWithGrowingProgressAndProcessedRepeatedReadsChangeNothingAndEndsAtHundred()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var (folderId, _) = await Seed(myDocs, "Autotest Status Timeline", LongFiles);
        var room = await CreateCustomRoom("Autotest Status Timeline Room");
        var op = Started(await StartCopyOfFolder(folderId, room.Id), FileOperationType.Copy);

        // Act
        var samples = new List<FileOperationDto>();
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (DateTime.UtcNow < deadline)
        {
            // two reads in a row: the second must not differ in identity or lose the record
            var first = (await GetStatuses(op.Id)).Find(o => o.Id == op.Id);

            if (first is null)
            {
                break;
            }

            samples.Add(first);

            if (first.Finished)
            {
                break;
            }

            var second = (await GetStatuses(op.Id)).Find(o => o.Id == op.Id);

            if (second is not null)
            {
                second.Id.Should().Be(first.Id);

                // a finished record ends the loop with this read
                if (second.Finished)
                {
                    samples.Add(second);
                    break;
                }
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        // Assert
        var running = samples.FindAll(s => !s.Finished);
        running.Count.Should().BeGreaterThan(1);
        running.Should().Contain(s => s.Progress > 0 && s.Progress < 100, "an intermediate progress was observed");

        // a read that comes before a worker took the operation shows the record as the start answer does: Created at 0
        running.Should().OnlyContain(s => s.Id == op.Id && string.IsNullOrEmpty(s.Error)
            && (s.Status == DistributedTaskStatus.Running || (s.Status == DistributedTaskStatus.Created && s.Progress == 0)));
        running.Should().Contain(s => s.Status == DistributedTaskStatus.Running);

        for (var i = 1; i < samples.Count; i++)
        {
            samples[i].Progress.Should().BeGreaterThanOrEqualTo(samples[i - 1].Progress);
            long.Parse(samples[i].Processed, CultureInfo.InvariantCulture)
                .Should().BeGreaterThanOrEqualTo(long.Parse(samples[i - 1].Processed, CultureInfo.InvariantCulture));
        }

        var last = samples[^1];
        last.Finished.Should().BeTrue();
        last.Progress.Should().Be(100);
        last.Status.Should().Be(DistributedTaskStatus.Completed);
        last.Error.Should().BeNullOrEmpty();
        (await CountFiles(room.Id)).Should().Be(LongFiles);
    }

    [Fact]
    public async Task GetOperationStatuses_FinishedRecordReadByItsId_LeavesTheListAndStaysReadableByItsId()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Status Once.docx", myDocs);
        var room = await CreateCustomRoom("Autotest Status Once Room");
        var op = Started(await StartCopyOfFile(file.Id, room.Id), FileOperationType.Copy);

        // Act
        var handedOut = await FinishedRecord(op.Id);

        // Assert
        handedOut.Finished.Should().BeTrue();
        (await GetStatuses()).Should().BeEmpty();
        (await GetStatuses(op.Id)).Should().ContainSingle().Which.Should().BeEquivalentTo(handedOut,
            // the job reports its end a moment before the queue sets the status
            options => options.Excluding(o => o.Status));
        (await GetStatusesByType(FileOperationType.Copy, op.Id)).Should().ContainSingle().Which.Id.Should().Be(op.Id);
        (await GetStatusesByType(FileOperationType.Delete, op.Id)).Should().BeEmpty();
        (await CountFiles(room.Id)).Should().Be(1);
    }

    [Fact]
    public async Task GetOperationStatuses_FinishedRecordListedFirst_IsReadableByItsIdUntilItIsTerminated()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Status Listed First.docx", myDocs);
        var room = await CreateCustomRoom("Autotest Status Listed First Room");
        var op = Started(await StartCopyOfFile(file.Id, room.Id), FileOperationType.Copy);
        await ExpectNothingRunning();

        // Act
        var byId = await GetStatuses(op.Id);
        var terminated = await Terminate(op.Id);

        // Assert
        byId.Should().ContainSingle().Which.Finished.Should().BeTrue();
        terminated.Should().BeEmpty();
        (await GetStatuses(op.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task GetOperationStatuses_FinishedRecordOfTheOwner_IsNotReadByAnotherAccount()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Status Foreign.docx", myDocs);
        var room = await CreateCustomRoom("Autotest Status Foreign Room");
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        var op = Started(await StartCopyOfFile(file.Id, room.Id), FileOperationType.Copy);
        await FinishedRecord(op.Id);

        // Act
        await _filesClient.Authenticate(admin);
        var foreign = await GetStatuses(op.Id);

        // Assert
        foreign.Should().BeEmpty();
        await _filesClient.Authenticate(Owner);
        (await GetStatuses(op.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task GetOperationStatuses_DeleteAfterTrue_NeverReportsTheFinishedOperation()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Status DeleteAfter.docx", myDocs);
        var room = await CreateCustomRoom("Autotest Status DeleteAfter Room");

        // Act
        var op = Started(await StartCopyOfFile(file.Id, room.Id, deleteAfter: true), FileOperationType.Copy);

        // Assert: the work is done when the file is there; the record must never have been kept
        (await WaitForCount(() => CountFiles(room.Id), 1)).Should().Be(1);
        await ExpectNothingRunning();
        (await GetStatuses()).Should().BeEmpty();
        (await GetStatuses(op.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task GetOperationStatuses_AnswerToStart_AlsoCarriesEarlierFinishedRecordsOnceAndNewOperationComesLast()
    {
        // Arrange
        var myDocs = await GetUserFolderIdAsync(Owner);
        var room = await CreateCustomRoom("Autotest Status Handout Room");
        var first = await CreateFile("Autotest Status Handout One.docx", myDocs);
        var second = await CreateFile("Autotest Status Handout Two.docx", myDocs);
        var one = Started(await StartCopyOfFile(first.Id, room.Id), FileOperationType.Copy);

        // wait for the first copy to land without reading its record
        (await WaitForCount(() => CountFiles(room.Id), 1)).Should().Be(1);

        // Act
        var answer = await StartCopyOfFile(second.Id, room.Id);

        // Assert
        answer.Count.Should().BeGreaterThanOrEqualTo(2);
        answer.Find(o => o.Id == one.Id)?.Finished.Should().BeTrue();
        var fresh = Started(answer, FileOperationType.Copy);
        fresh.Id.Should().NotBe(one.Id);
        answer[^1].Id.Should().Be(fresh.Id);

        // the earlier record was carried by that answer and is not listed again
        await FinishedRecord(fresh.Id);
        (await GetStatuses()).Should().BeEmpty();
        (await GetStatuses(one.Id)).Should().ContainSingle().Which.Finished.Should().BeTrue();
    }
}
