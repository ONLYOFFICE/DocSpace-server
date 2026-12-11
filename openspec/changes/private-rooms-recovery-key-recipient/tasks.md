# Tasks

Branch `feature/private-rooms-organization-key` from `release/v4.1.0`, paired with the branch of the same name in
`../client`. The server goes one step ahead: the shapes land first, without logic, so that the client team can check
them through CodeGraph and write its mocks; the logic follows. Every landed shape is recorded in the status table of
the coordination page (task, commit, what changed in the shapes). A shape that changes after it landed is written on
the contract page first, with the date, and then changed in code.

New tests go to `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey/`. They call the new routes and read the new
fields over raw HTTP, with a comment that says why, until the SDK is regenerated (`.claude/rules/tests.md`, "Endpoints
the SDK does not expose"). No artifact, comment, commit message or test name of this change describes a weakness of
released code: they state the target behaviour only.

## 1. Shapes without logic

- [x] 1.1 Agree the open questions of design.md with the client team on the contract page and write the answers into
  design.md and the delta before task 1.2. Verify: every open question has an answer or the word "default" with a date
- [x] 1.2 Add the three routes with their request and response models, XML docs and Swagger responses, and no logic:
  `POST privacyroom/recoveryKey` (`createRecoveryKey`), `PUT files/access` (`setEncryptionInfoBatch`),
  `POST files/access/own` (`getOwnEncryptionInfoBatch`). Each answers 403 when the installation is not self-hosted and
  an empty result of its shape otherwise. Verify: the build of `ASC.Files` passes, and on the running stack each route
  is reached under its address and `PUT files/{fileId}/access` still answers as before
- [x] 1.3 Add `alreadyWrittenUserIds` to the answer of `setEncryptionInfo`, always an empty list, and the optional
  `recoveryKey` (`id`, `publicKey`, `state`) to the answer of `getFilesSettings`, never set. Verify: the build passes and
  `PrivateRoomFileKeysTests.cs` and the suites of `07_Settings/SharingDefaults` stay green
- [x] 1.4 Add the notifier method for `s:change-recovery-key` to the quota socket notifier with its Node route in
  `common/ASC.Socket.IO/app/controllers/files.js` and its emit in `app/hubs/files.js`, not called yet. Verify: the socket
  service starts and `PrivateLinkSocketTests.cs::ThePortalSettingForTheLinks_ReachesTheQuotaRoom_WithItsValue` stays green
- [x] 1.5 `codegraph sync`, then record the landing on the coordination page: the commit, the routes, the operationIds
  and the fields. Verify: the status rows of the three server tasks read "shapes landed" with the commit

## 2. The recovery key and its settings field

- [x] 2.1 Add the settings record of the recovery key (`id`, `publicKey`, `state`) and its creation: portal owner only,
  self-hosted only, one key per portal under a lock, an `id` that no user, group, share subject, link key or file key
  row holds. Check how a saved settings record reaches the other instances; if a caller can miss a new key for a
  time, name that window in the delta before going on. Verify: the tests of 2.3
- [x] 2.2 Report the key as `recoveryKey` in `getFilesSettings` to signed-in callers only, and send
  `s:change-recovery-key` with `id` and `state` after the save, awaited, its failure logged and not returned. Verify: the
  tests of 2.4 and 2.5
- [x] 2.3 Integration tests for "The portal owner creates the recovery key" and "The public key of the recovery key has a
  fixed size": `RecoveryKeyCreateTests.cs` (owner 201 with `id`, `publicKey`, `state`; DocSpace admin, user and guest
  403; second key 409 with the first one kept; anonymous 401) and `RecoveryKeyValidationTests.cs` (31 and 33 bytes, not
  base64, padded with spaces, empty, missing: 400 each, and 32 bytes accepted). Verify: green, and proven red with
  `prove-red.sh`; the size test is red under `--mutate` one byte on each side
- [x] 2.4 Integration tests for "The recovery key is reported with the file settings": `RecoveryKeySettingsTests.cs`
  (no field without a key; a user and a guest read the created key; a visitor of a link who is not signed in gets no
  field; every other field of the answer equals the answer before the key). Verify: green and proven red
- [x] 2.5 Integration test for "Creating the recovery key is announced": `RecoveryKeySocketTests.cs` (a member's
  client gets the event with `id` and `state` and no `publicKey`; a refused creation sends none), polled on a deadline.
  Verify: green and proven red
- [x] 2.6 Tests for "The recovery key exists only on a self-hosted installation", creation and settings part:
  `RecoveryKeySaasTests.cs` on a SaaS stack (`AspireHostFixture.Standalone` false; today only
  `web/ASC.Web.Api.Billing.Tests` has such a fixture). The portal owner gets 403 and `getFilesSettings` has no field.
  If the Files routes cannot be reached from a SaaS stack, this task stays unticked with the reason. Verify: green and
  proven red
- [x] 2.8 Add the audit actions `RecoveryKeyCreated` and `RecoveryKeyWrapsStored` with their texts and their mapping
  in the audit trail (product, module, action type), outside the tracked actions of the file history, and record
  `RecoveryKeyCreated` on a successful creation. Integration test for the scenarios "Key created" and "Creation refused"
  of "The recovery key leaves a record in the audit trail": `RecoveryKeyAuditTests.cs` (audit rows polled on a
  deadline). Verify: green and proven red; both actions appear in `getAuditTrailMappers`
- [x] 2.7 Record on the coordination page that the creation and the settings field hold logic, with the commit

## 3. The recovery key as a recipient

- [x] 3.1 In the file key write, take the entry for the active recovery key out before the read check, check its
  format (canonical base64, 102 bytes, version byte 3, the caller's id as the maker's id) before any write, insert
  its row only when absent, and return `alreadyWrittenUserIds`. Leave it out of the recipients of `FileKeysSet`.
  Verify: the tests of 3.3 and 3.4
- [x] 3.2 Refuse the id of the recovery key as the `linkId` of a new link, in the link check and under the lock of the
  link id. Verify: the tests of 3.6
- [x] 3.3 Integration tests for "The recovery key is a recipient of file keys" and "A wrap for the recovery key has a
  fixed format": `RecoveryKeyRecipientTests.cs` (first wrap; a second wrap is reported in `alreadyWrittenUserIds`
  while the member's entry of the same request is stored; two writers at once; without a key the id is skipped; a Read
  member and an archived room get 403 and store nothing) and `RecoveryKeyWrapFormatTests.cs` (102 bytes of version 3
  stored; version 2 refused with 400 and the member's entry of the same request not stored; 101 and 103 bytes; the
  maker's id of another member; not base64; empty; a member's entry of any version stored as before). Verify: green
  and proven red; the length and version tests are red under `--mutate` one step on each side
- [x] 3.4 Integration tests for "The wrap for the recovery key does not follow its writer", "The recovery key is not
  listed as a member or a link" and "A wrap for the recovery key is not a file key event":
  `RecoveryKeyWrapLifetimeTests.cs` (writer removed, writer disabled and deleted, access cleared),
  `RecoveryKeyListsTests.cs` (`getUserKeysForRoom`, `getEncryptionAccess`, `getRoomMissingFileKeys` with and without the
  id in `userIds`, `getEncryptionInfo`) and `RecoveryKeyEventTests.cs` (no `FileKeysSet` for the recovery key alone; one
  event naming the member alone in a mixed request; audit rows polled on a deadline). Verify: green and proven red
- [ ] 3.5 Extend `RecoveryKeySaasTests.cs`: on SaaS an entry with an unknown id is returned in `skippedUserIds` and
  `alreadyWrittenUserIds` is empty. Verify: green; unticked with the reason if 2.6 is blocked
  Blocked (2026-12-11): the SaaS stack of `ASC.Web.Api.Billing.Tests` has no document server that can work with
  encrypted files, so a private room cannot be created there (`createRoom` answers 403) and no file key can be written.
  The recovery branch is not reached on SaaS by construction: `RecoveryKeyManager.GetAsync` returns no key there.
- [x] 3.6 "A link of a private item takes an id of its own" (modified): add
  `PrivateLinkIdTests.cs::NewLink_WithTheIdOfTheRecoveryKey_IsRefusedAndKeepsItsWraps` and
  `PrivateLinkIdTests.cs::RevokeLink_WithTheIdOfTheRecoveryKey_KeepsItsWraps` next to
  `PrivateLinkIdTests.cs::NewLink_WithAUsersId_IsRefusedAndKeepsTheUsersFileKeys`,
  `PrivateLinkIdTests.cs::NewLink_WithTheIdOfAnotherItemsLink_IsRefusedAndKeepsThatLink`,
  `PrivateLinkIdTests.cs::RevokeLink_WithAUsersId_KeepsTheUsersFileKeys` and
  `PrivateLinkIdTests.cs::RevokeLink_WithTheIdOfAnotherItemsLink_KeepsThatLinksKeys`, which stay as they are.
  `verification.md` of `private-rooms` has no row for this requirement yet: add one that cites all six by name.
  Verify: the class is green and the two new tests are proven red
- [x] 3.7 "Issuing file keys" (modified): update the tests its TEST-CONFIRMED rows cite so that they also assert an empty
  `alreadyWrittenUserIds`: `PrivateRoomFileKeysTests.cs::WriteKeys_ARecipientWhoCannotRead_IsSkippedAndTheOthersAreStored`,
  `PrivateRoomFileKeysTests.cs::WriteKeys_EveryRecipientGone_StoresNothingAndRecordsNothing`,
  `PrivateRoomFileKeysTests.cs::WriteKeys_IsRecordedInTheFileHistory`,
  `PrivateRoomFileKeysMembershipTests.cs::KeyForAnAccountThatDoesNotExist_IsSkipped_AndNothingIsStored` and
  `PrivateRoomFileKeysMembershipTests.cs::KeyForAnAccountOutsideTheFilesRoom_IsSkipped_AndNothingIsStored`. The other
  tests of those rows assert refusals and do not change:
  `PrivateRoomFileKeysMembershipTests.cs::RemovedMember_CanNeitherReadNorIssueFileKeys`,
  `PrivateRoomFileKeysMembershipTests.cs::ChangingAMembersRole_ChangesWhatTheyMayIssue_AndARefusalStoresNothing`,
  `PrivateRoomFileKeysMembershipTests.cs::MemberOfOneRoom_CannotReadOrIssueKeysForAFileInAnother`,
  `PrivateRoomFileKeysMembershipTests.cs::FileOfAnArchivedPrivateRoom_CanBeReadButNoKeyCanBeIssued`. Update the two rows
  of `verification.md`. Verify: both classes green
- [x] 3.9 Record `RecoveryKeyWrapsStored` once per call of `setEncryptionInfo` that stored a wrap for the recovery key,
  with the id of the key and 1 file. Extend `RecoveryKeyAuditTests.cs` with the scenarios "One wrap stored", "Nothing
  stored" and "Together with a member". Verify: green and proven red
- [x] 3.8 Record on the coordination page that the write holds logic, with the commit, so that the client team can run
  the released client against the branch

## 4. Batch routes

- [x] 4.1 `PUT files/access`: the shape checks first (1 to 200 items, numeric ids, no file named twice), then each item
  through the single-file logic with its refusal caught into `error`. Verify: the tests of 4.3
- [x] 4.2 `POST files/access/own`: at most 200 numeric ids, a repeated id once, each file through the read check of
  `getEncryptionInfo`, the caller's rows only. Verify: the tests of 4.4
- [x] 4.3 Integration tests for "File keys of several files are written in one call" and "The batch write is limited to
  200 files": `FileKeysBatchWriteTests.cs` (files of two rooms; one refused file with `error` 403 and the other stored;
  an archived room; the recovery key in a batch, already written and of another version; anonymous 401) and
  `FileKeysBatchWriteLimitsTests.cs` (200 and 201 items, an empty list, a file named twice, an id that is not a number,
  an empty body). Verify: green and proven red; the limit test is red under `--mutate` one step on each side
- [x] 4.4 Integration tests for "A caller reads their own file keys of several files" and "The batch read is limited to
  200 files": `FileKeysBatchReadTests.cs` (own keys of two files and nobody else's; a readable file without a key for
  the caller; a file of another room with `error` 403; anonymous 401) and `FileKeysBatchReadLimitsTests.cs` (200 and 201
  ids, an empty list, an id named twice, an id that is not a number, no `fileIds`). Verify: green and proven red; the
  limit test is red under `--mutate` one step on each side
- [x] 4.5 Extend `RecoveryKeySaasTests.cs`: both batch routes answer 403 on SaaS and store nothing. Verify: green;
  unticked with the reason if 2.6 is blocked
- [x] 4.7 Record one `RecoveryKeyWrapsStored` for a whole call of `PUT files/access`, with the number of files a wrap
  for the recovery key was stored for. Extend `RecoveryKeyAuditTests.cs` with the scenario "Batch of three files".
  Verify: green and proven red
- [x] 4.6 Record on the coordination page that the batch routes hold logic, with the commit

## 5. Documents and gate

- [x] 5.1 Re-emit the OpenAPI documents (`generate-sdk`, stage A) and check that the difference of this change is the
  three operations, `alreadyWrittenUserIds` and `recoveryKey`, and nothing of an existing operation. Verify: the diff of
  `files_2.0.json` filtered to these names
  Done 2026-12-11: the change adds the three operations, `alreadyWrittenUserIds` and `recoveryKey` and no change to
  an existing operation. It also showed `RecoveryKeyState` published under its C# name; the schema filter now publishes
  the JSON name. The documents are not committed: they lag `release/v4.1.0`, and the regular regeneration emits them.
- [x] 5.2 Run `openspec validate --specs --no-interactive` and
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec private-rooms`, and
  `python .claude/skills/review-branch/scan.py --worktree` for the requirement lengths. The script does not know the new
  operations until the SDK is regenerated, so this task is checked against the list: `createRecoveryKey` is called by
  `RecoveryKeyCreateTests.cs`, `setEncryptionInfoBatch` by `FileKeysBatchWriteTests.cs`, `getOwnEncryptionInfoBatch` by
  `FileKeysBatchReadTests.cs` (raw HTTP), and `setEncryptionInfo` and `getFilesSettings` by the tests of 3.3 and 2.4
  Done 2026-12-11: specs valid; the scan reports no long requirement; the coverage script does not know the new
  operations yet, and the tests of the list call each of them.
- [x] 5.3 Run the suites of `08_Private` and `07_Settings` on a portal that never creates a recovery key and compare
  with the run before the change. Verify: no test other than those of 3.7 needed an edit

## Workflow follow-up

- Regenerate `sdk/docspace-api-spec` and the SDKs with the next regular regeneration, then move the tests of
  `08_Private/RecoveryKey` from raw HTTP to the SDK.
- The load measurement of the plan fixes the batch limit; a new value changes the two limit requirements and their tests.
- Archive together with the client change of the same name.
  Done 2026-12-11: no existing test of `08_Private` or `07_Settings` other than those of 3.7 was edited. A full run had
  17 failures (1241 cases). Run alone, 12 fail again, and each of them also fails on the base of the stage
  (`abc9af0ec9`); the other 5 pass alone. None is caused by this change.
