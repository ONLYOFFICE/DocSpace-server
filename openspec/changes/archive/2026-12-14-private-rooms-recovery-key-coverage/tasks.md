# Tasks

Branch `feature/private-rooms-organization-key`, paired with the branch of the same name in `../client`. The first
group brings the base in and completes the rules of stage 1. The shapes of the new routes (group 2) land without logic,
so that the client team can check them through CodeGraph and write its mocks; group 2 may land as soon as 1.1 and 1.2
are done. Every landed shape is recorded in the status table of the coordination page (task, commit, what changed in
the shapes). A shape that changes after it landed is written on the contract page first, with the date, and then
changed in code.

New tests go to `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey/`. They call the new routes over raw HTTP, with
a comment that says why, until the SDK is regenerated (`.claude/rules/tests.md`, "Endpoints the SDK does not expose").
No artifact, comment, commit message or test name of this change describes a weakness of released code: they state the
target behaviour only.

## 1. First: the base and the rules of stage 1

- [x] 1.1 Merge the current `release/v4.1.0` into the branch (done by the team, not by an agent session), run
  `codegraph sync`, and check every statement of the section "Found with CodeGraph" of design.md against the merged
  code. Verify: the build of `ASC.Files` passes, the suites of `08_Private` are as green as before the merge, and
  design.md names the date of the check
- [x] 1.2 Agree the open questions of design.md with the client team on the contract page and write the answers into
  design.md and the delta before task 2.1. Verify: every open question has an answer or the word "default" with a date
- [x] 1.3 Read the recovery key record from the store in the file key write, in the link id check and under the lock
  of the link id; the batch write reads it once per call. `getFilesSettings` keeps the cached read. "Another instance
  learns of a new recovery key within its cache time" (modified): add
  `RecoveryKeyStoreReadTests.cs::AKeyStoredBehindACachedAnswer_IsAppliedByTheWriteAndTheLinkCheck` (the test puts the
  settings row into the database after the instance cached the answer without a key) next to
  `RecoveryKeySettingsTests.cs::ACreatedKey_IsReportedToEverySignedInCaller`, which stays as it is, and rewrite the row
  of `verification.md` to cite both. Verify: green and proven red with `prove-red.sh`
- [x] 1.4 Keep the wraps of the recovery key when the key material of a link is deleted by its id. Integration tests
  for "Deleting the key material of a link keeps the wraps of the recovery key":
  `PrivateLinkIdTests.cs::RevokeLink_OfACoveredFile_KeepsTheWrapOfTheRecoveryKey` and
  `PrivateLinkIdTests.cs::RevokeLink_WhoseShareRecordHoldsTheIdOfTheRecoveryKey_KeepsItsWraps` (the test prepares the
  share record in the database). Verify: green and the second proven red
- [x] 1.5 Refuse a public key whose X25519 exchange gives the all-zero value in the creation, after the size check;
  decide between the fixed set of such encodings and a library, and write the choice into design.md (decision 6).
  Integration tests for "The public key of the recovery key gives a usable exchange", creation part:
  `RecoveryKeyValidationTests.cs::APublicKeyWithAnAllZeroExchange_Is400_AndCreatesNothing` (one case per value of the
  set, the 32 zero bytes and the value one among them) and
  `RecoveryKeyValidationTests.cs::ThePublicKeyOfAGeneratedPair_IsAccepted`. Verify: green and proven red
- [x] 1.6 Demand `publicKeyId` equal to the key's `id` for an entry for the recovery key, with the format check and
  before any write. Integration tests for "An entry for the recovery key names the key in publicKeyId":
  `RecoveryKeyWrapFormatTests.cs::AnotherPublicKeyId_Is400_AndTheMembersEntryOfTheRequestIsNotStored` (another id, the
  empty id, no field) and `FileKeysBatchWriteTests.cs::AnotherPublicKeyIdInABatch_RefusesItsItemAlone`. The tests of
  `08_Private/RecoveryKey` that write a wrap send the key's `id` there; change the helper they share, not each test.
  Verify: green and proven red
- [x] 1.7 Limit `keys` of one item of `PUT files/access` to 500 entries, and catch a failure of the data access of an
  item into `error` 500 with a fixed message, logged, the loop going on; the single-file route answers 500 for it.
  Integration tests for "An item of the batch write holds at most 500 keys":
  `FileKeysBatchWriteLimitsTests.cs::FiveHundredKeysInAnItem_AreAnswered_AndFiveHundredAndOne_RefuseTheItemAlone` and
  `FileKeysBatchWriteLimitsTests.cs::AnItemWithoutKeys_IsAnsweredWithEmptyLists`; for "A batch item that fails outside
  its checks carries error 500": `FileKeysBatchWriteTests.cs::AStoreFailureForOneFile_Is500ForItsItem_AndTheOthersAreStored`.
  Say in this task how the test makes the store fail for one item; if the integration stack cannot, the row of
  `verification.md` is CODE-ONLY for that scenario and the task says so. Verify: green and proven red; the limit test is
  red under `--mutate` one step on each side. Done: the test creates a trigger on `files_file_keys` in the test database
  that refuses each new row of the second file, and drops it after the test; the stack can make the store fail, so no
  row is CODE-ONLY. The write wraps every failure of its reads, writes and lock, whatever its type; MySQL has no
  trigger on a read, so the test reaches the wrapping of a write only
- [x] 1.8 Add the ids of the files to the description of `RecoveryKeyWrapsStored`, for the single write and for the
  batch. "The recovery key leaves a record in the audit trail" (modified): update
  `RecoveryKeyAuditTests.cs::OneWrapStored_IsRecordedOnce_NamingTheMemberTheKeyAndOneFile` and
  `RecoveryKeyAuditTests.cs::ABatchOfThreeFiles_IsRecordedOnce_WithThreeFiles` to assert the ids, and add
  `RecoveryKeyAuditTests.cs::ABatchWithAFileAlreadyCovered_NamesTheStoredFileAlone`. The other tests the row cites
  stay as they are: `RecoveryKeyAuditTests.cs::KeyCreated_IsRecordedOnce_NamingTheOwnerAndTheKey`,
  `RecoveryKeyAuditTests.cs::CreationRefused_RecordsNothing`, `RecoveryKeyAuditTests.cs::BothActions_AreAuditTrailMappers`,
  `RecoveryKeyAuditTests.cs::NothingStored_RecordsNothing`,
  `RecoveryKeyAuditTests.cs::TogetherWithAMember_RecordsBothEvents`. Update the row of `verification.md`. Verify: the
  class is green and the changed tests are proven red
- [x] 1.9 Close task 3.5 of stage 1 with a test on the SaaS stack: with a recovery key record already in the portal's
  settings (the test prepares the row in the database), `getFilesSettings` has no `recoveryKey` and the three routes of
  stage 1 answer 403: `RecoveryKeySaasTests.cs::AStoredKeyRecord_ChangesNothingOnSaas`. Rewrite the row of
  `verification.md` for "The recovery key exists only on a self-hosted installation" so that it cites the three tests
  by name and says what stays unverified (the file key write, for which the SaaS stack has no private room). Verify:
  green and proven red
- [x] 1.10 Record on the coordination page that the rules of stage 1 are completed, with the commits, and note for the
  client team the refusals that are new for a caller: `publicKeyId`, the limit of `keys`, `error` 500

## 2. Shapes without logic

- [x] 2.1 Add the five routes with their request and response models, XML docs and Swagger responses, and no logic:
  `PUT privacyroom/recoveryKey` (`replaceRecoveryKey`), `GET privacyroom/{roomId}/recoveryKey/missing`
  (`getRoomRecoveryKeyMissingFiles`), `GET privacyroom/recoveryKey/coverage` (`getRecoveryKeyCoverage`, each room of its answer with `title`), `GET` and
  `PUT privacyroom/recoveryKey/pin` (`getRecoveryKeyPin`, `setRecoveryKeyPin`). Each answers 403 when the installation
  is not self-hosted and an empty result of its shape otherwise. Verify: the build of `ASC.Files` passes, and on the
  running stack each route is reached under its address while `POST privacyroom/recoveryKey`,
  `GET privacyroom/{roomId}/access/missing` and `GET privacyroom/keys` still answer as before
- [x] 2.2 Add the audit action `RecoveryKeyReplaced` with its text and its mapping in the audit trail (product,
  module, action type), outside the tracked actions of the file history, not recorded yet. Verify: the action appears
  in `getAuditTrailMappers`
- [x] 2.3 `codegraph sync`, then record the landing on the coordination page: the commit, the routes, the operationIds
  and the fields. Verify: the status rows of the server tasks of this stage read "shapes landed" with the commit

## 3. Replacing a key that has no wraps

- [x] 3.1 `PUT privacyroom/recoveryKey`: portal owner only, self-hosted only, under the lock of the creation; 404
  without a key, 400 for a public key of another shape or with an all-zero exchange, 200 with the current record and
  no other effect for a public key equal to the current one, 409 when a file key row exists under the current `id`;
  then a record with a new `id` by the rules of the creation, the check and the save under the lock under which a wrap
  for the key is stored (3.2). Verify: the tests of 3.3
- [x] 3.2 In the file key write, store a wrap for the key under the lock of the replacement, after reading the record
  from the store under that lock; when the `id` is no longer the current one, store nothing, return the id in
  `skippedUserIds` and leave the file out of `RecoveryKeyWrapsStored` (decision 3). Verify: the tests of 3.4
- [x] 3.3 Integration tests for "The portal owner replaces a recovery key that has no wraps" and the replacement part
  of "The public key of the recovery key gives a usable exchange": `RecoveryKeyReplaceTests.cs` (a key without wraps:
  200 with a new `id`, and the settings report it; a key with a wrap: 409 and the former key kept; no key: 404; the
  same public key: 200 with the same `id`, with and without wraps, no announcement and no audit record; 31 and 33
  bytes, not base64, empty, missing and 32 zero bytes: 400 each; DocSpace admin, user and guest: 403; anonymous: 401).
  Verify: green and proven red
- [x] 3.4 Integration tests for "No wrap stays under the id of a replaced key": `RecoveryKeyReplaceRaceTests.cs`
  (`AWriteUnderTheFormerId_AfterTheReplacement_IsSkipped`: 200, the former `id` in `skippedUserIds`, nothing in
  `alreadyWrittenUserIds`, no row under it; `AWriteWhileTheKeyIsReplaced_WaitsForIt_AndSkipsTheFormerId`, single
  write and batch: a trigger of the test database holds the save of the new record, the write comes meanwhile and is
  answered with the former `id` in `skippedUserIds`, and no row is under it). Verify: green and proven red with the
  lock of 3.2 taken out
- [x] 3.5 Send `s:change-recovery-key` with the new `id` and `state` after the replacement, awaited, its failure logged
  and not returned, and record `RecoveryKeyReplaced` with the former and the new `id`. Integration tests for "Replacing
  the recovery key is announced and recorded": `RecoveryKeySocketTests.cs::AReplacedKey_ReachesAMembersClient_WithItsNewId`,
  `RecoveryKeySocketTests.cs::ARefusedReplacement_SendsNoEvent` and
  `RecoveryKeyAuditTests.cs::KeyReplaced_IsRecordedOnce_NamingTheOwnerAndBothIds`,
  `RecoveryKeyAuditTests.cs::ReplacementRefused_RecordsNothing`, events and audit rows polled on a deadline. Verify:
  green and proven red
- [x] 3.6 Record on the coordination page that the replacement holds logic, with the commit

## 4. The report of a room

- [x] 4.1 `GET privacyroom/{roomId}/recoveryKey/missing`: the checks of decision 12 in their order, then one
  precompiled query (`.claude/rules/ef-compiled-queries.md`) for the encrypted current files of the room at any depth
  that have a row of the caller and none under the current `id`, greater than `afterFileId`, ascending, one row more
  than `count`. Verify: the tests of 4.2 and 4.3, and the query plan uses the key of the file keys table for both
  lookups. The query plan was read during the load measurement on 2026-12-14, on the stand of 7.2,
  for an equivalent hand-written query: both lookups are single-row lookups by the key of the file keys table, and the
  files of the room are sorted by id before the limit
- [x] 4.2 Integration tests for "Files of a room without a wrap for the recovery key" and "Who may ask for the files
  without a wrap": `RecoveryKeyMissingFilesTests.cs` (two files, one in a subfolder, then one covered; a file the
  caller holds no key for; an unencrypted file; a portal without a key: empty and `hasMore` false) and
  `RecoveryKeyMissingFilesAccessTests.cs` (Content creator 200; Read member, non-member, DocSpace admin outside the
  room and the owner on an archived room 403; a room that is not private and a folder inside a room 400; an unknown
  room 404; anonymous 401). Verify: green and proven red
- [x] 4.3 Integration tests for "The report of files without a wrap is read in pages":
  `RecoveryKeyMissingFilesPagingTests.cs` (two pages of three files; the files of the first page covered before the
  second is asked; `count` 1000 and 1001; `count` 0 and -1, `afterFileId` -1, a value that is not a number; no
  parameters). Verify: green and proven red; the limit test is red under `--mutate` one step on each side
- [x] 4.4 Check that `getRoomMissingFileKeys` answers as before on a portal with a recovery key and files without a
  wrap: `RecoveryKeyListsTests.cs::TheMissingKeysOfARoom_DoNotNameTheRecoveryKey_EvenWhenAsked` stays green unchanged.
  Verify: green
- [x] 4.5 Record on the coordination page that the report holds logic, with the commit

## 5. The coverage summary

- [x] 5.1 `GET privacyroom/recoveryKey/coverage`: portal owner only, 404 without a key, the two totals over the
  encrypted current files of every private room, and the rooms that have uncovered files in ascending order of
  `roomId` with `title`, `archived`, `ownerId` and `ownerRemoved`, `count` from `startIndex`; precompiled queries. The
  title is read by the summary's own query for the portal owner, a member of the room or not; no room listing and no
  other route changes. Verify: the tests of 5.2 and 5.4
- [x] 5.2 Integration tests for "Coverage of the portal by the recovery key" and "The rooms of the coverage summary are
  read in pages": `RecoveryKeyCoverageTests.cs` (two rooms, one covered: the totals and the one room with its `title`;
  a room the owner is not a member of, with its `title`; an archived room; DocSpace admin and a member 403; anonymous
  401; a portal without a key 404) and
  `RecoveryKeyCoveragePagingTests.cs` (the second page of three rooms with the totals of the first; `count` 100 and
  101; `count` 0 and -1, `startIndex` -1, a value that is not a number). Verify: green and proven red; the limit test
  is red under `--mutate` one step on each side
- [x] 5.4 "Membership decides who sees a private room" (modified): add
  `RecoveryKeyCoverageTests.cs::OwnerOutsideTheRoom_ReadsItsTitleInTheSummary_AndNothingElseOfIt` (the summary names the
  room with its `title`; the PrivateRooms area still does not list it to the owner; `getUserKeysForRoom` and the
  report of the room answer 403) and
  `RecoveryKeyCoverageTests.cs::AdminOutsideTheRoom_Gets403_AndNoRoomIsNamed`. The tests its row of `verification.md`
  cites stay as they are: `PrivateRoomSectionTests.cs::AdminOutsideTheRoom_DoesNotSeeItInTheSection`,
  `PrivateRoomSectionTests.cs::Member_SeesTheRoomInTheSectionAndNotInRooms`,
  `PrivateRoomVisibilityTests.cs::GetRoomsFolder_DocSpaceAdminNotAMember_MustNotSeePrivateRoom`,
  `PrivateRoomVisibilityTests.cs::GetRoomsFolder_OwnerNotAMember_MustNotSeePrivateRoom`. Rewrite the row to cite all
  six by name. Verify: the three classes are green and the two new tests are proven red
- [x] 5.3 Record on the coordination page that the summary holds logic, with the commit, so that the load measurement
  can start

## 6. The pin record

- [x] 6.1 Add the settings record of the pin, one field, kept per user, and the two routes: `PUT` checks canonical
  base64 of 1 to 1024 bytes, saves for the caller and answers 500 when the store refuses the save; `GET` reads the
  caller's record from the store, not from the cache. Verify: the tests of 6.3
- [x] 6.2 Delete the pin record where a user's file keys are deleted with their personal data. Verify: the test of 6.4
- [x] 6.3 Integration tests for "A user keeps a pin record for the recovery key" and "The pin record is an opaque value
  of a bounded size": `RecoveryKeyPinTests.cs` (stored, read, replaced; nothing stored; another user reads nothing of
  it; a guest stores and reads; with the `e2e-rooms` app off; on a portal without a key; anonymous 401) and
  `RecoveryKeyPinValidationTests.cs` (1 byte, 1024 and 1025 bytes; empty, missing, not base64, padded with spaces: 400
  each, the stored value kept). Verify: green and proven red; the size test is red under `--mutate` one byte on each
  side
- [x] 6.4 Integration test for "The pin record is deleted with its user":
  `RecoveryKeyPinTests.cs::ADeletedUser_LeavesNoPinRecord` (the settings row read from the database). Verify: green and
  proven red
- [x] 6.5 Tests for "The routes of the recovery key answer 403 where it does not exist":
  `RecoveryKeySaasTests.cs::TheRoutesOfTheCoverageStage_Are403ForThePortalOwner`, and extend
  `RecoveryKeySaasTests.cs::AStoredKeyRecord_ChangesNothingOnSaas` of task 1.9 with the five routes. Verify: green and
  proven red
- [x] 6.6 Record on the coordination page that the pin routes hold logic, with the commit
- [x] 6.7 Send `s:change-recovery-key-pin` to every connection of the caller after a stored pin record, without the
  value, in the user's private room, awaited and its failure logged (C# notifier and the route and emit of the socket
  service); a deletion of the pin record the store refuses fails the deletion of the personal data. Integration tests
  for "Storing a pin record is announced to the user's connections": `RecoveryKeyPinSocketTests.cs` (the user's
  connection gets it without a payload, another user's does not, a refused value sends none). Verify: green and proven
  red

## 7. Load measurement

Starts when 4.5 and 5.3 are recorded, before the client implements its pass. The stand, the numbers and the results
are recorded on the coordination page, not in the repository.

- [x] 7.1 Write the stand on the coordination page together with the client team before measuring: the numbers of
  rooms, files and users. At least: one room of 1 000 files, one of 20 000 and one of 100 000, with subfolders; 50
  private rooms; several users at once. Verify: the page holds the numbers with a date
- [x] 7.2 Fill the stand. The filling script stays out of the product code and out of the test suites. Verify: the
  coverage summary of the stand reports the numbers of 7.1
- [x] 7.3 Measure on the server: the report of a room page by page at `count` 200 and 1000 on each room size, the
  coverage summary, `POST files/access/own` and `PUT files/access` at 200 files with one wrap for the key per file,
  alone and with several users at once; note the time per call, the queries per call and the load of the database.
  Verify: the coordination page holds the table of results
- [x] 7.6 Measure on the same stand, on the rooms of 1 000, 20 000 and 100 000 files, the existing report of missing
  member keys (`getRoomMissingFileKeys`, without `userIds` and with one user) and the check of the new owner in
  `changeFileOwner` for a room, which reads the same files of the room: the time per call and the memory of the files service
  during the call. This is a measurement of existing routes under the load of the stand; their code is not changed in
  this stage. If the numbers call for work, a separate task outside this change is opened and named on the
  coordination page. Verify: the coordination page holds the numbers with a date, and the task if one was opened. Done:
  the numbers are on the page with 2026-12-14; no task was opened (the developer's decision: the team works on the
  tasks of the recovery key only)
- [x] 7.4 Decide with the client team from 7.3 and from the client's measurement of the encryption in the browser:
  the size of a batch, the size of a report page, the pauses, the limit of `keys`, and the number of files above which
  the pass starts by a button and not in the background. Verify: the coordination page holds each value with its date.
  Done on 2026-12-14: a batch of 200 files, a report page of 1000 ids, no pauses, 500 entries of `keys`; no button,
  the client shows a pass that has work in its existing operations panel; the coverage summary keeps its paging in
  memory
- [x] 7.5 Write the decided limits into the delta and the code where they differ from the provisional ones: "The batch
  write is limited to 200 files" and "The batch read is limited to 200 files" (each then becomes a modified requirement
  of this change, with the task to update the tests its row of `verification.md` cites,
  `FileKeysBatchWriteLimitsTests.cs::TwoHundredItems_AreAnswered_OneEach`,
  `FileKeysBatchWriteLimitsTests.cs::TwoHundredAndOneItems_Are400_AndStoreNothing`,
  `FileKeysBatchReadLimitsTests.cs::TwoHundredIds_AreAnswered_OneEach` and
  `FileKeysBatchReadLimitsTests.cs::TwoHundredAndOneIds_Are400`), "An item of the batch write holds at most 500 keys",
  "The report of files without a wrap is read in pages" and "The rooms of the coverage summary are read in pages".
  Verify: every limit of the delta equals its constant and its boundary test; if no value changed, this task says so
  with the date. No value changed (2026-12-14): 200 (`FilesControllerCommon.BatchLimit`), 1000
  (`GetRoomRecoveryKeyMissingFilesRequestDto.MaxCount`), 500 (`FilesControllerCommon.BatchItemKeysLimit`) and 100
  (`GetRecoveryKeyCoverageRequestDto.MaxCount`) stay, each with its boundary test

## 8. Documents and gate

- [x] 8.1 Re-emit the OpenAPI documents (`generate-sdk`, stage A) and check that the difference of this change is the
  five operations and nothing of an existing operation. Verify: the diff of `files_2.0.json` filtered to these names.
  Done on 2026-12-14, `files_2.0.json` emitted at the base of the stage (`f7204f0fed`) and at the head, compared, not
  committed (the documents follow the regular regeneration): the five operations and their nine schemas are added;
  nothing is removed; the operations of stage 1 the stage completes (`createRecoveryKey`, `setEncryptionInfo`,
  `setEncryptionInfoBatch`) and `AccessRequestKeyDto`, `CreateRecoveryKeyRequestDto`, `FileKeysBatchErrorDto` and
  `FileKeysBatchWrittenDto` changed their texts only, with the same response codes and fields; `MessageAction` gained
  `RecoveryKeyReplaced`. No other operation of the document changed
- [x] 8.2 Run `openspec validate --specs --no-interactive` and
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec private-rooms`, and
  `python .claude/skills/review-branch/scan.py --worktree` for the requirement lengths. The script does not know the new
  operations until the SDK is regenerated, so this task is checked against the list: `replaceRecoveryKey` is called by
  `RecoveryKeyReplaceTests.cs`, `getRoomRecoveryKeyMissingFiles` by `RecoveryKeyMissingFilesTests.cs`,
  `getRecoveryKeyCoverage` by `RecoveryKeyCoverageTests.cs`, `getRecoveryKeyPin` and `setRecoveryKeyPin` by
  `RecoveryKeyPinTests.cs` (raw HTTP), and `createRecoveryKey`, `setEncryptionInfo`, `setEncryptionInfoBatch` and
  `getFilesSettings` by the tests of group 1
- [x] 8.3 Run the suites of `08_Private` and `07_Settings` on a portal that never creates a recovery key and compare
  with the run before the change. Verify: no test outside `08_Private/RecoveryKey` and `PrivateLinkIdTests.cs` needed
  an edit. Done on 2026-12-14: 1 329 of 1 337 passed; the 8 that failed (three of `QuotaEnforcementTests`, the
  webhook probe of `PrivateRoomCreateTests`, two presigned addresses through the stand's host, the owner's own id in
  `PrivateRoomInviteTests` and the twice-sent changes of `PrivateRoomMemberChangesTests`) failed on the base of the
  stages as well. Outside those two places only `PrivacyRoomTestBase.cs` changed: a helper for the replacement
- [x] 8.4 Run the client of stage 1 against the branch together with the client team: it sends none of the new
  requests and its existing suites pass. Verify: the result is on the coordination page. Done on 2026-12-14 by the
  client team on the developer's stand (server `095a38daae`, the client of `release/v4.1.0`): upload, preview,
  invitation, a link with a password work as before, no new request is sent and no wrap for the key is written; the
  same client opens the files the client of the branch covered
- [x] 8.5 Write the hand-over note for the client team on the coordination page: the routes and field names as they are
  in the code, the commits, the limits of 7.4, the refusals of each route, and what a mock has to mirror. Verify: the
  log of the page holds the entry
- [x] 8.7 Check the document editor together with the client team, on a stand the developer provides whose Document
  Server carries the encryption library. On a portal with a recovery key in `state` `active`: create a file in a
  private room, open it in the editor, edit it, save it and open it again. Then the same on a portal without a
  recovery key. This is an acceptance condition of the stage: it is not closed without it. Verify: the coordination
  page holds the result of both runs with the date and the versions of the stand. Done on 2026-12-14 by the client
  team on the developer's stand (server `095a38daae`, Document Server 10.0.5.14 with the encryption library 2.2.0):
  on the portal with the key the created file got its wrap for the key, was edited, saved and opened again; on a
  portal without a key, registered for the check, the same steps work as before the change and no request names
  the recovery key
- [x] 8.6 Close the stage: every task above ticked or moved to the follow-up with its reason, the editor check of 8.7
  recorded as passed, the status table of the coordination page complete. Verify: `openspec validate --all --strict`
  passes. Done on 2026-12-14: every task above is ticked, 8.7 passed, the status table is complete, and the
  validation passes for 38 of 38 items

## Workflow follow-up

- Regenerate `sdk/docspace-api-spec` and the SDKs with the next regular regeneration, then move the tests of
  `08_Private/RecoveryKey` from raw HTTP to the SDK.
- Archive together with the client change of the same name. The stage ends with the archive: the branch is merged
  into `release/v4.1.0` once, after the last stage of the plan, and a fresh `release/v4.1.0` is merged into the branch
  at the start of each stage (task 1.1).
