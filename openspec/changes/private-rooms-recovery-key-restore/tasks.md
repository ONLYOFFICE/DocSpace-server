# Tasks

Branch `feature/private-rooms-organization-key`, paired with the branch of the same name in `../client`. The first
group brings the base in and completes rules of stages 1 and 2. The shapes of the new routes (group 2) land without
logic, so that the client team can read them through CodeGraph and write its mocks; group 2 may land as soon as 1.1
and 1.2 are done. A shape that must differ from the contract page is written into its journal first, then changed in
code. No artifact, comment, commit message or test name of this change describes a weakness of released code: they
state the target behaviour only.

How this stage checks its work:

- **"Verify" names the narrowest command that can fail for the task**, a test class by filter, and nothing wider:
  - `IT <Class>` is `dotnet test products/ASC.Files/Tests/ASC.Files.Tests.csproj --no-build -- --filter-class "*<Class>"`
    against the stand that is started once per session;
  - `UT <Class>` is `dotnet test common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj -- --filter-class "*<Class>"`
    and needs no stand: pure logic (a rule, a limit, an order of steps) is tested there;
  - `SAAS <Class>` is `dotnet test web/ASC.Web.Api.Billing.Tests/ASC.Web.Api.Billing.Tests.csproj --no-build -- --filter-class "*<Class>"`;
  - `VALIDATE` is `OPENSPEC_TELEMETRY=0 npx -y @fission-ai/openspec@2.3.0 validate private-rooms-recovery-key-restore --strict`,
    the only check of a task that changes documents alone.
  Each runs through the `test-runner` agent.
- **Wide runs appear once**, in group 6: the suites of `08_Private` and `07_Settings` on a portal without a key and
  the SaaS stack. A task does not run them. A test known to fail on the base is compared with the list of task 1.1,
  not run again.
- **"Proven red"** (`prove-red.sh`: break the code, see the test fail) is asked only for a refusal, a rights check, a
  lock or a check of key material, one mutation per requirement, and the task names the test. A limit adds
  `--mutate` one step on each side. Mappers, texts and shapes are not proven red.
- **No task records progress alone.** The task is ticked in the commit that holds its code. The note to the client
  team is one log entry on the stage page per group, at most 600 characters: what landed and the commit. Route and
  field names are read from the code at that commit, not copied into the entry. Measurements and summaries go to
  design.md.

New integration tests go to `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey/` and call the new routes over raw
HTTP, with a comment that says why, until the SDK is regenerated (`.claude/rules/tests.md`, "Endpoints the SDK does
not expose").

## 1. First: the base, the agreements and the rules of stages 1 and 2

- [x] 1.1 Merge the current `release/v4.1.0` into the branch (done by the team, not by an agent session), run
  `codegraph sync`, check every statement of "Found with CodeGraph" of design.md against the merged code and write the
  date there. Record in design.md the tests of `08_Private` and `07_Settings` that fail on the merged base. Verify:
  the build of `ASC.Files` passes; `VALIDATE`
- [x] 1.2 Agree the open questions of design.md with the client team on the contract page (names, the limit of
  `privateKeyEnc` from the longest value a released client writes, one call per room for the wraps, `refusedUserIds`)
  and write the answers into design.md and the delta before task 2.1. Verify: `VALIDATE`
- [x] 1.3 Keep the record and the event of a stored creation, replacement and wrap when the lock cannot be released
  afterwards (decision 1): first confirm through CodeGraph that an unreleased lock ends by itself, then move the order
  save, record, announce, release into one helper. Unit tests for "A stored change of the recovery key is recorded
  whatever follows": `RecoveryKeyChangeOrderTests.cs::AReleaseThatFails_StillRecordsAndAnswers` and
  `RecoveryKeyChangeOrderTests.cs::AFailedSave_RecordsNothing`. The integration tests of the three events stay as they
  are. Verify: `UT RecoveryKeyChangeOrderTests`, then `IT RecoveryKeyAuditTests`
- [x] 1.4 Delete the pin record of a deleted user on a self-hosted installation only. "The pin record is deleted with
  its user" (modified): `RecoveryKeyPinTests.cs::ADeletedUser_LeavesNoPinRecord` stays as it is; add
  `RecoveryKeySaasTests.cs::ADeletedUser_ReadsAndWritesNoPinRecord` and rewrite the row of `verification.md` to cite
  both. Verify: `IT RecoveryKeyPinTests`, `SAAS RecoveryKeySaasTests`
- [x] 1.5 Refuse with 400 a file key write that names a recipient twice, before anything is stored. Integration tests
  for "A recipient is named once in a file key write": `FileKeysRecipientOnceTests.cs` (a member twice, a link twice,
  the recovery key twice: 400 and nothing stored; in a batch the item alone). Verify: `IT FileKeysRecipientOnceTests`,
  proven red with `AMemberNamedTwice_Is400_AndNothingIsStored`
- [x] 1.6 Find through CodeGraph where a deleted file of a private room goes and write it into decision 4. Then: the
  replacement answers 409 only for a wrap of a file the coverage summary counts, and deletes the rows left under the
  former id under the lock. "The portal owner replaces a recovery key that has no wraps" (modified): the tests its row
  cites stay as they are (`RecoveryKeyReplaceTests.cs::AKeyWithoutWraps_IsReplacedUnderANewId`,
  `AKeyWithAWrap_Is409_AndTheFormerKeyIsKept`, `APortalWithoutAKey_Is404_AndGetsNoKey`,
  `TheSamePublicKey_Is200WithTheSameId_AndRecordsNothing`,
  `APublicKeyOfAnotherShape_OrWithAnAllZeroExchange_Is400_AndTheKeyIsKept`, `SomebodyElse_IsRefused_AndTheKeyIsKept`,
  `Anonymous_Gets401`); add `RecoveryKeyReplaceTests.cs::AWrapOfAFileOutsideTheRooms_DoesNotStopTheReplacement_AndIsDeleted`
  for it and for "A replacement deletes the wraps left under the former key", and rewrite the row. Verify:
  `IT RecoveryKeyReplaceTests`, then `IT RecoveryKeyReplaceRaceTests`; the 409 test is proven red
- [x] 1.7 Answer 404 from the coverage summary while the `e2e-rooms` app is off. "Coverage of the portal by the
  recovery key" (modified): the tests its row cites stay as they are
  (`RecoveryKeyCoverageTests.cs::TwoRooms_OneCovered_GiveTheTotals_AndTheOtherRoomAlone`,
  `AnArchivedRoom_IsMarked_AndStaysInTheTotals`, `OwnerOutsideTheRoom_ReadsItsTitleInTheSummary_AndNothingElseOfIt`,
  `AdminOutsideTheRoom_Gets403_AndNoRoomIsNamed`, `AMemberOfTheRoom_Gets403`, `APortalWithoutAKey_Gets404`,
  `Anonymous_Gets401`); add `RecoveryKeyCoverageTests.cs::WithTheAppOff_Is404_AndWithItOnAgainTheSummaryIsBack` and
  rewrite the row. Verify: `IT RecoveryKeyCoverageTests`, proven red with the new test
- [x] 1.8 Add the tests stages 1 and 2 still lack, each to its existing class, changing no requirement:
  `RecoveryKeyReplaceRaceTests.cs::AWrapBeingStored_WhenTheReplacementComes_Gives409` (the write first);
  `RecoveryKeyStoreReadTests.cs::ALinkIdEqualToTheKeysId_IsRefused_BeforeAnyWrapExists`;
  `RecoveryKeySaasTests.cs::ASingleFileWrite_WithAKeyRecordInTheSettings_HasNoRecoveryRecipient`;
  `RecoveryKeyWrapFormatTests.cs::AWrapMadeByTheClientLibrary_IsStored` (a fixture produced by the client team, its
  origin named in the test); `RecoveryKeyValidationTests.cs::Base64WithSpareBitsSet_Is400`. Verify: `IT` of each of
  the four classes and `SAAS RecoveryKeySaasTests`; the first, the second and the last are proven red
- [x] 1.9 Write the replacement rule as a pure function (decision 7) with unit tests for "Replacing the stored file
  key of another recipient": `FileKeyReplaceRuleTests.cs` (own key; a manager; a stored id outside the current set; a
  stored id inside it; an empty set; the all-zero id of a pair in the old format; a link and its own id). Verify:
  `UT FileKeyReplaceRuleTests`, proven red with `AStoredIdOfTheCurrentSet_IsNotReplacedByAnotherMember`
- [x] 1.10 Apply the rule in the file key write (decision 8): the stored rows of the named recipients in one
  precompiled query (`.claude/rules/ef-compiled-queries.md`), first keys by an insert that keeps a stored row, the
  manager check and the key sets only when another recipient's row exists, `refusedUserIds` in both answers
  (decision 9). Integration tests for "Replacing the stored file key of another recipient" and "The first file key of
  a recipient is written by whoever may add content": `FileKeysReplaceRuleTests.cs` (the scenarios of both, the two
  first writes at once with a trigger of the test database that holds the first insert, and the upload of a file with
  ten members as the measure of the added queries, its numbers written into design.md). "Issuing file keys"
  (modified): the tests its rows cite stay as they are
  (`PrivateRoomFileKeysTests.cs::WriteKeys_ARecipientWhoCannotRead_IsSkippedAndTheOthersAreStored`,
  `WriteKeys_EveryRecipientGone_StoresNothingAndRecordsNothing`, `WriteKeys_IsRecordedInTheFileHistory`,
  `PrivateRoomFileKeysMembershipTests.cs::RemovedMember_CanNeitherReadNorIssueFileKeys`,
  `ChangingAMembersRole_ChangesWhatTheyMayIssue_AndARefusalStoresNothing`,
  `MemberOfOneRoom_CannotReadOrIssueKeysForAFileInAnother`,
  `FileOfAnArchivedPrivateRoom_CanBeReadButNoKeyCanBeIssued`,
  `KeyForAnAccountThatDoesNotExist_IsSkipped_AndNothingIsStored`,
  `KeyForAnAccountOutsideTheFilesRoom_IsSkipped_AndNothingIsStored`); add
  `FileKeysReplaceRuleTests.cs::EveryEntryRefused_Is200_AndRecordsNothing` and rewrite both rows. Verify:
  `IT FileKeysReplaceRuleTests`, then `IT PrivateRoomFileKeysTests` and `IT PrivateRoomFileKeysMembershipTests`;
  proven red with `AContentCreator_DoesNotReplaceACurrentKeyOfAnotherMember` and with the two first writes at once
- [x] 1.11 Limit `privateKeyEnc` of a user or a link to the agreed size on both routes; the single write keeps no
  limit of entries (decision 10, the limit of 500 dropped by the developer on 2026-12-16). Add
  `FileKeysBatchWriteLimitsTests.cs::TheSingleCall_TakesFiveHundredAndOneEntries` and, for "A
  file key has a bounded size", `FileKeysSizeLimitTests.cs` (at and over the limit, empty and missing, in a batch);
  rewrite the row. Verify: `IT FileKeysBatchWriteLimitsTests`, `IT FileKeysSizeLimitTests`; the size limit red under
  `--mutate` one step on each side
- [x] 1.12 Add the SaaS case of the rule:
  `RecoveryKeySaasTests.cs::AContentCreator_DoesNotReplaceACurrentKeyOfAnotherMember_OnSaas`, if the SaaS stack can
  hold a private room; if it cannot, the row of `verification.md` says that the rule has no branch by installation
  (CODE-ONLY) and this task says so. Then write the log entry of the group on the stage page. Verify:
  `SAAS RecoveryKeySaasTests`

## 2. Shapes without logic

- [x] 2.1 Add the seven routes with their request and response models, XML docs and Swagger responses, and no logic:
  `GET` and `PUT privacyroom/recoveryKey/admins`, `GET privacyroom/recoveryKey/users/{userId}/rooms`,
  `GET .../rooms/{roomId}/files`, `POST .../rooms/{roomId}/wraps`, `GET .../users/{userId}/keys`,
  `PUT .../rooms/{roomId}/access`, with the operationIds of decision 21. Each answers 403 when the installation is not
  self-hosted and an empty result of its shape otherwise. Add `passwordHash` to the request models of `POST` and
  `PUT privacyroom/recoveryKey` (read and not checked yet) and `isRecoveryAdmin` to `RecoveryKeyDto` (not set yet),
  after their shapes are in the journal of the contract page. Add the audit actions `RecoveryKeyAdminsChanged`,
  `RecoveryKeyWrapsIssued` and `RecoveryKeyAccessRestored` with their texts and their mapping in the audit trail,
  outside the tracked actions of the file history, not recorded yet. Tests for "The routes of the restore stage answer
  403 where the recovery key does not exist": `RecoveryKeySaasTests.cs::TheRoutesOfTheRestoreStage_Are403ForThePortalOwner`
  and the seven routes added to `AStoredKeyRecord_ChangesNothingOnSaas`. Verify: the build of `ASC.Files` passes;
  `SAAS RecoveryKeySaasTests`, proven red with the first test; `IT RecoveryKeyAuditTests` for the mappers
- [x] 2.2 `codegraph sync`, then write the log entry of the group on the stage page: shapes landed and the commit

## 3. Password confirmation

The plan owner decided on 2026-12-14: the owner's password hash in the request (design.md, decision 14).

- [x] 3.1 Confirm through CodeGraph and write into decision 14: what the security record of an account holds when it
  signs in through a directory or a single sign-on, how `BruteForceLoginManager.AttemptAsync` treats a call without a
  captcha answer, and that `CustomHttpException` answers 422. When one
  of the three does not hold, stop and put it to the developer. Verify: `VALIDATE`. Done 2026-12-16: the first did
  not hold (every account holds a password); the developer dropped the 422, see decision 14
- [x] 3.2 Check `passwordHash` in `POST` and `PUT privacyroom/recoveryKey` in the order of decision 14, through
  `UserManager.GetUsersByPasswordHashAsync` and `BruteForceLoginManager.AttemptAsync` under the owner's id, a wrong
  password answered 403 and never 401. Integration tests for "Creating and replacing the recovery key need the
  owner's password": `RecoveryKeyPasswordTests.cs` (the scenarios of the requirement, each for the creation and for
  the replacement; the attempts read from the sign-in settings of the test portal, not written as a number). "The
  portal owner creates the recovery key" (modified): the tests its row of `verification.md` cites
  (`RecoveryKeyCreateTests.cs::Owner_CreatesTheKey_WithAnIdTheServerIssued`, `SomebodyElse_IsRefused_AndNoKeyIsCreated`,
  `SecondKey_Is409_AndTheFirstIsKept`, `TwoCreationsAtOnce_GiveOneKey_AndOne409`, `Anonymous_Gets401`) keep their names
  and send the password through the helper they share (`RecoveryKeyTestBase.cs`), as do the tests of the
  replacement; rewrite the row to cite them with `RecoveryKeyPasswordTests.cs::ARightPassword_CreatesTheKey`.
  Verify: `IT RecoveryKeyPasswordTests`, then `IT RecoveryKeyCreateTests` and `IT RecoveryKeyReplaceTests`; proven
  red with `AWrongPassword_Is403_AndChangesNothing`
- [x] 3.3 Write the log entry of the group on the stage page: the client of this branch must send the field

## 4. The list of recovery administrators

- [x] 4.1 Write "who is a recovery administrator now" as a pure function of the owner id, the stored list and a
  predicate "active DocSpace admin", and the normalisation of a sent list (once each, without the owner, at most
  100). Unit tests: `RecoveryAdminsTests.cs` (the owner; listed and active; listed and demoted; listed and disabled;
  not listed; 100 and 101 ids; an id twice; the owner in the list). Verify: `UT RecoveryAdminsTests`, proven red with
  `AListedUserWhoIsNoAdminNow_IsNoRecoveryAdministrator`; the limit red under `--mutate` one step on each side
- [x] 4.2 Add the settings record and the logic of both routes (decision 11): read past the cache, saved under the
  lock of the key, 404 without an active key, 400 for an id that is no active DocSpace admin. Integration tests for
  "The portal owner keeps the list of recovery administrators", "The list of recovery administrators is bounded" and
  "Reading the list of recovery administrators": `RecoveryAdminsListTests.cs`. Verify: `IT RecoveryAdminsListTests`,
  proven red with `SomebodyElse_CannotChangeTheList`
- [x] 4.3 Find through CodeGraph every path that deletes or disables an account or takes the DocSpace admin role
  away, and write the list into decision 12. Drop the id from the stored list on deletion and disabling at the places
  the decision names, and on the next read otherwise; when a path the files product does not see leaves the window of
  decision 12 wider than a read or a save of the list, stop and put it to the plan owner. Integration tests for "A recovery administrator is an active
  DocSpace admin": `RecoveryAdminsStandingTests.cs` (demoted, disabled and enabled again, promoted again after
  the list was read: the list read by the owner, and the stored record read from the database). Verify: `IT RecoveryAdminsStandingTests`, proven red with
  `ADemotedAdministrator_IsNotListedAnyMore`. Deletion has no test of its own: the API deletes only a disabled account, and disabling
  already drops the id.
- [x] 4.4 Record `RecoveryKeyAdminsChanged` and send `s:change-recovery-key-admins` to the connections of the owner
  and of each user gained or lost, awaited, its failure logged (the C# notifier, and the route and emit of the socket
  service). Integration tests for "Changing the list of recovery administrators is recorded and announced":
  `RecoveryAdminsEventTests.cs`, events and audit rows polled on a deadline. Verify: `IT RecoveryAdminsEventTests`
- [x] 4.5 Set `isRecoveryAdmin` in `recoveryKey` of `getFilesSettings` for the caller (decision 22), from the function
  of 4.1. "The recovery key is reported with the file settings" (modified): the tests its row of `verification.md`
  cites stay as they are (`RecoveryKeySettingsTests.cs::PortalWithoutAKey_HasNoField`,
  `ACreatedKey_IsReportedToEverySignedInCaller`, `AVisitorOfALink_WhoIsNotSignedIn_GetsNoField`,
  `EveryOtherField_IsTheSameAsBeforeTheKey`); add `RecoveryKeySettingsTests.cs::OnlyARecoveryAdministrator_ReadsIsRecoveryAdminTrue` and rewrite
  the row by name. Verify: `IT RecoveryKeySettingsTests`, proven red with the new test. Then the log entry of the
  group

## 5. The recovery routes

- [x] 5.1 Write the common checks of decision 15 in their order as one method of the recovery key manager that every
  recovery route calls, with no call of `FileSecurity` for the caller. Integration tests for "The recovery routes
  admit recovery administrators only": `RecoveryAccessTests.cs` (the scenarios of the requirement on the route of
  5.2; `NothingElseOpens_ToARecoveryAdministratorOutsideTheRoom`). The check that a demoted administrator is refused
  is the test of 4.3. Verify: `IT RecoveryAccessTests`, proven red with `ADocSpaceAdminOutsideTheList_Is403`
- [x] 5.2 Add the precompiled query of files that need recovery (decision 16): the current key ids of the user as a
  parameter, both lookups by the key of the file keys table, paged after a file id. Logic of
  `GET .../users/{userId}/rooms` and `GET .../rooms/{roomId}/files`. Integration tests for "Files that need recovery
  for a user", "Private rooms of a user that have files to recover" and "Files of a room to recover are read in
  pages": `RecoveryFilesTests.cs` and `RecoveryFilesPagingTests.cs`. "Membership decides who sees a private room"
  (modified): the tests its row cites stay as they are
  (`PrivateRoomSectionTests.cs::AdminOutsideTheRoom_DoesNotSeeItInTheSection`,
  `Member_SeesTheRoomInTheSectionAndNotInRooms`,
  `PrivateRoomVisibilityTests.cs::GetRoomsFolder_DocSpaceAdminNotAMember_MustNotSeePrivateRoom`,
  `GetRoomsFolder_OwnerNotAMember_MustNotSeePrivateRoom`,
  `RecoveryKeyCoverageTests.cs::OwnerOutsideTheRoom_ReadsItsTitleInTheSummary_AndNothingElseOfIt`,
  `AdminOutsideTheRoom_Gets403_AndNoRoomIsNamed`); add
  `RecoveryFilesTests.cs::AnAdministratorOutsideTheRoom_ReadsItsTitle_AndNothingElseOfIt` and rewrite the row to cite
  all seven. Verify: `IT RecoveryFilesTests`, `IT RecoveryFilesPagingTests`; both page limits red under `--mutate`
  one step on each side
- [x] 5.3 Logic of `POST .../rooms/{roomId}/wraps` and `GET .../users/{userId}/keys`. Integration tests for "Wraps
  of the recovery key are handed out for recovery" and "The public keys of the user to recover":
  `RecoveryWrapsTests.cs` and `RecoveryUserKeysTests.cs`. Verify: `IT RecoveryWrapsTests`, `IT RecoveryUserKeysTests`;
  proven red with `AFileOfAnotherRoom_IsNotServed`; the limit of 200 red under `--mutate`
- [x] 5.4 Logic of `PUT .../rooms/{roomId}/access` (decision 18): the checks of an item, the write with `SetFileKey`,
  `error` per item, 500 for a failure of the store. Integration tests for "A recovery administrator writes file keys
  for the user" and "The recovery write is limited to 200 files": `RecoveryWriteTests.cs` and
  `RecoveryWriteLimitsTests.cs`. Verify: `IT RecoveryWriteTests`, `IT RecoveryWriteLimitsTests`; proven red with
  `AFormerPublicKeyId_RefusesItsItemAlone`; the limit red under `--mutate`
- [x] 5.5 Record `RecoveryKeyWrapsIssued` and `RecoveryKeyAccessRestored`, one per call that served something,
  through the message service and not through the file messages. Integration tests for "Recovery is recorded in the
  audit trail and nowhere else": `RecoveryAuditTests.cs`, audit rows polled on a deadline, `getFileHistory` read for
  each file. Verify: `IT RecoveryAuditTests`
- [x] 5.6 Run the folder of the recovery key once for the group
  (`--filter-namespace "*08_Private.RecoveryKey*"`, or the classes of this stage if the folder has no namespace of its
  own), then write the log entry of the group: logic landed and the commit

## 6. Closing: wide runs, documents and gate

- [x] 6.1 Run once the suites of `08_Private` and `07_Settings` on a portal that never creates a recovery key, and
  the SaaS suite, and compare with the list of task 1.1. Verify: no test outside `08_Private/RecoveryKey` and the
  classes this change names needed an edit; the totals and the date are written into design.md
- [x] 6.2 Re-emit the OpenAPI documents (`generate-sdk`, stage A) and check that the difference of this change is the
  seven operations, their schemas, `refusedUserIds` in two answers, `passwordHash` in two requests, `isRecoveryAdmin`
  and nothing removed. Verify: the diff of
  `files_2.0.json` filtered to these names, written into design.md; the documents are not committed
- [x] 6.3 Fill "Hand-over" of design.md: the commits, the limits as they are in the code, the refusals of each route
  in their order, and what a mock has to mirror; write one log entry on the stage page that points to it. Verify:
  `VALIDATE`
- [ ] 6.4 Run the client of `release/v4.1.0` against the branch together with the client team: upload, invitation,
  the re-wrap for a member with a new key pair, link creation and owner change work as before, and no new request is
  sent. Verify: the result with the date is in design.md
  Blocked: the joint stand serves the client of the feature branch, not `release/v4.1.0`.
- [ ] 6.5 Check the document editor together with the client team on a stand whose Document Server carries the
  encryption library: a member who is not a manager of the room opens, edits and saves a file that other members hold
  keys for, and every member opens it again; the same on a portal without a recovery key. This is an acceptance
  condition of the stage. Verify: the result with the date and the versions of the stand is in design.md
  Blocked: the run with a recovery key is recorded in design.md (2026-12-17); the run without one needs a portal
  that has no key.
- [x] 6.6 Run `openspec validate --specs --no-interactive`,
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec private-rooms` and
  `python .claude/skills/review-branch/scan.py --worktree` for the requirement lengths. The script does not know the
  new operations until the SDK is regenerated, so this task is checked against the list: `getRecoveryKeyAdmins` and
  `setRecoveryKeyAdmins` are called by `RecoveryAdminsListTests.cs`, `getRecoveryRooms` and `getRecoveryFiles` by
  `RecoveryFilesTests.cs`, `getRecoveryWraps` by `RecoveryWrapsTests.cs`, `getRecoveryUserKeys` by
  `RecoveryUserKeysTests.cs`, `setRecoveryAccess` by `RecoveryWriteTests.cs` (raw HTTP), and `setEncryptionInfo`,
  `setEncryptionInfoBatch`, `replaceRecoveryKey` and `getRecoveryKeyCoverage` by the tests of group 1, `createRecoveryKey`
  by `RecoveryKeyPasswordTests.cs` and `getFilesSettings` by `RecoveryKeySettingsTests.cs`
- [ ] 6.7 Close the stage: every task above ticked or moved to the follow-up with its reason, 6.4 and 6.5 recorded as
  passed. Verify: `OPENSPEC_TELEMETRY=0 npx -y @fission-ai/openspec@2.3.0 validate --all --strict`

## Workflow follow-up

- Regenerate `sdk/docspace-api-spec` and the SDKs with the next regular regeneration, then move the tests of
  `08_Private/RecoveryKey` from raw HTTP to the SDK.
- Archive together with the client change of the same name. The branch is not merged into `release/v4.1.0` by this
  stage: it is merged once, after the last stage of the plan, and a fresh `release/v4.1.0` is merged into the branch
  at the start of each stage (task 1.1).
