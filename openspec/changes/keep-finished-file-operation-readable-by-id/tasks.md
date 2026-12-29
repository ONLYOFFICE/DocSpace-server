# Tasks

## 1. Keep the result

- [x] 1.1 Write the unit tests in `common/Tests/ASC.Core.Common.Tests/FileOperationResultsTests.cs`, and see red those that show the defect (the others guard behaviour that stays): a second read by id returns the ended operation; a list without id carries it once, also after a read by id; another owner reads nothing; a cancel of an ended operation removes record and mark; an operation not to be reported is removed by the read; the final state published again after a read is not listed twice; two caches over one distributed level agree on the mark
- [x] 1.2 Add the "reported" mark to `DistributedTaskQueue` (set, read, removed in `DequeueTask`, kept as long as the record) and verify with its unit tests, with and without a distributed level
- [x] 1.3 Change `FileOperationsManagerHolder.GetOperationResults` as in design decisions 1-4 and verify that the tests of 1.1 are green
- [x] 1.4 Unit test that the cleaner (`DistributedTaskQueueService`) drops an ended, already reported record after the queue's lifetime, and that it is gone by id and in the list
- [x] 1.5 Reword the comments that say the read removes the record (`LeftAfterCancel`, `KeepsRecordWhenCancelled`, `OnCompleted`, `IsTooBusy`, the comment in `DeleteRoom`), and those of the tests, the load tool and the AI chat service that say a finished operation is reported once and dropped; verify by searching the files for the old wording
- [x] 1.6 Report a cancelled or failed job as finished with an error (design decision 5), with a unit test seen red
- [x] 1.7 After the merge of the release's queue (its cleaner removes an expired record in `DistributedTaskQueue.RemoveExpiredTask`, not through `DequeueTask`): remove the mark there too, with the unit test `FileOperationResultsTests.cs::CleanUp_EndedOperationThatWasRead_RemovesItsMarkWithTheRecord` seen red
- [x] 1.8 Take the error of a failed job that set none from `FilesCommonResource.ErrorMessage_OperationFailed`, a text in each language of the resource file, read in the UI culture of the read; unit tests `FileOperationResultsTests.cs::GetOperationResults_FailedJobWithoutAnError_ReportsTheTextOfTheReadersLanguage, FailedJobText_IsTranslatedInEveryLanguageOfTheResourceFile` seen red

## 2. API texts

- [x] 2.1 Update the remarks of `GetOperationStatuses`, `GetOperationStatusesByType` and `TerminateTasks`, and the 200 text "not yet read"; verify that the build gives no new warning
- [x] 2.2 Correct the other texts that said the record is kept until it is read once: `deleteAfter` of `DeleteBatchRequestDto`, `DeleteVersionBatchRequestDto`, `BatchRequestDto` and `DeleteRoomRequest`, `finished` of `FileOperationDto`, and the remarks of `DeleteRoom`; verify that the build gives no new warning
- [x] 2.3 Say in the `deleteAfter` texts that the kept record is readable by its id for a limited time, and in the one of `DeleteRoomRequest` which deletion reads the field: `DeleteBatchRequestDto`, `DeleteVersionBatchRequestDto`, `BatchRequestDto`, `DeleteFileRequest`, `DeleteFolderRequest`, `ArchiveRoomRequest`, `DeleteRoomRequest`; verify that the build gives no new warning

## 3. Integration tests of the requirements

- [x] 3.1 "Long-running operations": rename and change `OperationStatusLifecycleTests.cs::GetOperationStatuses_FinishedRecord_IsHandedOutOnceAndThenDropped` (now `GetOperationStatuses_FinishedRecordReadByItsId_LeavesTheListAndStaysReadableByItsId`) to read by id, find the list empty and read by id again; keep `GetOperationStatuses_AnswerToStart_AlsoCarriesEarlierFinishedRecordsOnceAndNewOperationComesLast`, `GetOperationStatuses_DeleteAfterTrue_NeverReportsTheFinishedOperation` and `OperationStatusListingTests.cs::GetOperationStatusesByType_EachKind_ReturnsOnlyItsOwnRecordAndHandsOutOnlyThatOne` green
- [x] 3.2 "Reading a finished operation again by its id": a test for each scenario (repeated read, listed first, by kind, dropped after the keeping time, terminated after its end, `deleteAfter`, another account)
- [x] 3.3 "Cancelling an operation": change `OperationsStatusesTestBase.cs::WaitUntilGone`, which waits for an empty answer by id, and its callers in `TerminateTasksTests.cs`; keep `TerminateRunningOperationsTests.cs::TerminateTasks_SameOperationTwice_IsHarmlessSecondCallReturnsEmptyAndNothingChanges` green
- [x] 3.4 Check the other suites for helpers that poll by id until the answer is empty, and change those found; list them in the commit message
- [x] 3.5 Update the rows of "Long-running operations" and "Cancelling an operation" in `openspec/specs/file-operations/verification.md` and add rows for the new requirement, each citing `File.cs::Method`

## 4. Checks

- [x] 4.1 Prove all new tests once (`prove-red.sh`), then run `ASC.Core.Common.Tests` and the Files folder `06_Operations`; compare failures with the known ones of the release
- [ ] 4.2 Repeat the run with the proxy that holds back the answers with a result; no operation may be lost. Not done on the final code: the run was made before the merge of the release's queue and before the fixes of the hand-over check
- [ ] 4.3 Measure the listing without id and the start of an operation under load, with and without the change; record the numbers in the commit message. Not done on the final code: the earlier measurement was made before the merge of the release's queue, and its numbers are not recorded
- [x] 4.4 Correct the texts of the load suite (`tests/stress-tests`: README "Lost operations", header of `src/lib/ops.ts`) in its own repository
- [x] 4.5 Run `openspec validate --specs --no-interactive` and `scan.py --worktree --gate`
- [ ] 4.6 Run `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec file-operations` (the change adds no operationId). Not done on the final code: the script needs the `sdk/docspace-api-spec` submodule, which the checkout the checks ran in does not have

## 5. Hand-over check

- [x] 5.1 Read the marks of a list together before the loop and write a mark once (`DistributedTaskQueue.GetReported`, `MarkReported`), with the unit tests `FileOperationResultsTests.cs::GetOperationResults_ListOfEndedOperations_AsksForTheirMarksTogether, GetOperationResults_EndedOperationReadByIdAgain_WritesItsMarkOnce` seen red
- [x] 5.2 Decide the mark on what the answer calls finished, with `FileOperationResultsTests.cs::GetOperationResults_JobSetItsEndBeforeTheQueueWroteTheFinalStatus_IsListedOnce` seen red, and keep such an operation in the answer of a cancel (`DistributedTaskQueueKeysTests.cs::LeftAfterCancel_OperationToldToStopWhoseJobHasSetItsEnd_IsInTheAnswer`, red by a mutation)
- [x] 5.3 Remove the mark after the cancel notification in `DequeueTask` and in the cleaner, with `FileOperationResultsTests.cs::DequeueTask_EndedOperationThatWasRead_CancelsBeforeItRemovesTheMark` seen red and `CleanUp_EndedOperationThatWasRead_CancelsBeforeItRemovesTheMark` red by a mutation
- [x] 5.4 Keep the mark as a shared value of the cache (`CacheExtention.SetSharedAsync`, `TryGetSharedAsync`, `RemoveSharedAsync`); `FileOperationResultsTests.cs::GetOperationResults_ReadByAnotherProcess_IsNotListedAgainThere` stays green
- [x] 5.5 Correct the texts: the remarks and the property texts (no handler behaviour on a property, no number that holds for one kind only), the requirement texts of the delta, the design and this list
