# Tasks

Branch `feature/private-rooms-organization-key`, paired with the branch of the same name in `../client`. The first
group brings the base in, settles the open questions and completes rules of stage 3a. The shapes of the new routes
(group 2) land without logic, so that the client team can read them through CodeGraph and write its mocks; group 2
may land as soon as 1.1 and 1.2 are done. Groups 3, 4 and 5 depend on nothing but group 2 and may land in any
order; group 6 needs the checks of 5.1. A shape that must differ from the contract page is written into its
journal first, then changed in code. No artifact, comment, commit message or test name of this change describes a
weakness of released code: they state the target behaviour only.

How this stage checks its work:

- **"Verify" names the narrowest command that can fail for the task**, a test class by filter, and nothing wider:
  - `IT <Class>` is `dotnet test products/ASC.Files/Tests/ASC.Files.Tests.csproj --no-build -- --filter-class "*<Class>"`
    against the stand that is started once per session;
  - `UT <Class>` is `dotnet test common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj -- --filter-class "*<Class>"`
    and needs no stand: pure logic (a rule, a limit, an order of steps) is tested there;
  - `SAAS <Class>` is `dotnet test web/ASC.Web.Api.Billing.Tests/ASC.Web.Api.Billing.Tests.csproj --no-build -- --filter-class "*<Class>"`;
  - `VALIDATE` is `OPENSPEC_TELEMETRY=0 npx -y @fission-ai/openspec@2.3.0 validate private-rooms-recovery-key-succession --strict`,
    the only check of a task that changes documents alone.
  Each runs through the `test-runner` agent.
- **Wide runs appear once**, in group 7: the suites of `08_Private` and `07_Settings` on a portal without a key and
  the SaaS stack. A task does not run them. A test known to fail on the base is compared with "Tests failing on the base" of design.md,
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

## 1. First: the base, the agreements and the rules of stage 3a

- [x] 1.1 Merge the current `release/v4.1.0` into the branch (done by the team, not by an agent session), run
  `codegraph sync`, check every statement of "Found with CodeGraph" of design.md against the merged code and write the
  date there. Record in design.md, "Tests failing on the base", the tests of `08_Private` and `07_Settings` that fail
  on the merged base. Verify: the build of `ASC.Files` passes; `VALIDATE`
- [x] 1.2 Agree the open questions of design.md with the client team on the contract page (names, one file per call
  for the own file key, 4096 bytes and 50 files for the header read, the roles of a successor and the statuses of
  its refusals, the field of the settings answer, `date` of a key pair) and write the answers into design.md and the delta before task 2.1.
  Verify: `VALIDATE`
- [x] 1.3 Add the attribute of decision 3, which reads the scheme of the request through
  `HttpContext.AuthenticateAsync()`, admits `Cookies` and answers 403 to any other, and put it on the routes of
  stage 3a: `POST` and `PUT privacyroom/recoveryKey`, both routes of the list, the coverage summary and the five
  routes under `recoveryKey/users/{userId}`. Integration tests for "The routes of the recovery key take a browser
  session only": `RecoverySessionOnlyTests.cs`, one test per handler (`ASessionCookie_IsServed`,
  `ASessionTokenInTheHeader_IsServed`, `BasicAuthentication_Is403`, `AnOAuthToken_Is403`,
  `AnApiKeyOfARecoveryAdministrator_Is403`), each over every route, and `TheRoutesOfAMember_TakeAnApiKey`. Verify:
  `IT RecoverySessionOnlyTests`, then `IT RecoveryAccessTests`; proven red with
  `AnApiKeyOfARecoveryAdministrator_Is403`
- [x] 1.4 Confirm through CodeGraph what `EncryptionKeyPairDtoHelper.ParseKeys` does with a stored key set it cannot
  read, and write it into decision 1. Then answer 409 from the wraps and the write of recovery while the user holds
  no readable key pair. Integration tests for "Recovery needs a key pair of the user":
  `RecoveryNeedsKeyPairTests.cs` (the scenarios of the requirement; a stored key set of the test database made
  unreadable for the second case). Verify: `IT RecoveryNeedsKeyPairTests`, then `IT RecoveryWrapsTests` and
  `IT RecoveryWriteTests`; proven red with `AUserWithoutAKeyPair_Is409_AndNothingIsHandedOutOrStored`
- [x] 1.5 Store the events of the recovery key in the call (decision 2), in the messaging system and its two
  callers: add the actions to the set stored in the call; add to `MessageService` an awaited send with a
  description and references that returns the id of the stored record, and no id for a message that was not
  stored; add to `FilesMessageService` an awaited path to it; make the recovery key manager await it, answer the
  wraps of recovery after the record is stored and with 500 when it got no id. Unit tests in
  `common/Tests/ASC.Core.Common.Tests`: `RecoveryAuditOrderTests.cs::AnEventThatIsNotStored_HandsNothingOut` (the
  store made to fail) and `AnActionOfTheKey_IsStoredInTheCall` (every action of the requirement is in the set).
  Integration tests for "The events of the recovery key are saved before the answer":
  `RecoveryAuditTests.cs::TheEventIsThere_WhenTheCallAnswers`, read once with no polling. The tests of "Recovery is
  recorded in the audit trail and nowhere else" and of the three events of the key stay as they are. Verify:
  `UT RecoveryAuditOrderTests`, then `IT RecoveryAuditTests` and `IT RecoveryKeyAuditTests`; the first unit test is
  proven red
- [x] 1.6 Shorten the stored list on the group references read from the store (decision 5); the check of a caller
  keeps its read. Integration test for "A recovery administrator is an active DocSpace admin":
  `RecoveryAdminsStandingTests.cs::TheListIsShortened_OnWhatTheStoreHolds`. Verify:
  `IT RecoveryAdminsStandingTests`
- [x] 1.7 Add the 401 tests the recovery routes of stage 3a lack, each to its existing class and changing no
  requirement: `RecoveryFilesTests.cs::Anonymous_Gets401` (both lists), `RecoveryWrapsTests.cs::Anonymous_Gets401`,
  `RecoveryUserKeysTests.cs::Anonymous_Gets401`, `RecoveryWriteTests.cs::Anonymous_Gets401`. Verify: `IT` of each of
  the four classes
- [x] 1.8 Reword one sentence of
  `openspec/changes/archive/2026-12-17-private-rooms-recovery-key-restore/design.md`, the risk about a stored key
  replaced by a delete and an insert, so that it states the behaviour that is kept and nothing else. No other file
  outside this change is edited by the stage. Verify:
  `OPENSPEC_TELEMETRY=0 npx -y @fission-ai/openspec@2.3.0 validate --all --strict`
- [x] 1.9 Report `date` of each pair in `GET privacyroom/recoveryKey/users/{userId}/keys` (decision 25). "The
  public keys of the user to recover" (modified): the tests of `RecoveryUserKeysTests.cs` that its row of
  `verification.md` cites keep their names; add `RecoveryUserKeysTests.cs::EachPair_CarriesTheDateTheUserReads` and
  rewrite the row. Then write the log entry of the group on the stage page. Verify: `IT RecoveryUserKeysTests`

## 2. Shapes without logic

- [x] 2.1 Add the eight routes with their request and response models, XML docs and Swagger responses, and no
  logic: `DELETE files/{fileId}/access/own`, `GET privacyroom/recoveryKey/rooms`,
  `PUT privacyroom/recoveryKey/rooms/{roomId}/members`, `PUT .../rooms/{roomId}/owner`,
  `GET .../rooms/{roomId}/wraps`, `POST .../rooms/{roomId}/headers`, `DELETE .../rooms/{roomId}/wraps`,
  `PUT privacyroom/recoveryKey/verified`, with the operationIds of decision 27. Each answers 403 when the
  installation is not self-hosted and an empty result of its shape otherwise. Add `passwordHash` to the request
  model of `PUT privacyroom/recoveryKey/admins` and to the body of the deletion of wraps (read and not checked yet), `isRecoveryAdmin` to the settings answer
  and `verifiedOn` to the coverage summary (neither set yet), after their shapes are in the journal of the contract
  page. Add the actions `RoomUserAddedByOrganization`, `RecoveryKeyRoomOwnerAssigned`, `RecoveryKeyHeadersRead`,
  `RecoveryKeyWrapsDeleted` and `RecoveryKeyVerified` with their texts and their mapping in the audit trail, not
  recorded yet. Tests for "The routes of the succession stage answer 403 where the recovery key does not exist":
  `RecoveryKeySaasTests.cs::TheRoutesOfTheSuccessionStage_Are403ForThePortalOwner` and the eight routes added to
  `AStoredKeyRecord_ChangesNothingOnSaas`. Verify: the build of `ASC.Files` passes; `SAAS RecoveryKeySaasTests`,
  proven red with the first test; `IT RecoveryKeyAuditTests` for the mappers
- [x] 2.2 `codegraph sync`, then write the log entry of the group on the stage page: shapes landed and the commit

## 3. Who manages the key and the list

- [x] 3.1 Lower the limit to 4 in the pure function of the list, counted after repeats and the owner's id are
  dropped, and keep a longer stored list readable (decision 9). "The list of recovery administrators is bounded" (modified): the tests its row of
  `verification.md` cites, `RecoveryAdminsListTests.cs::AHundredIdsAreTaken_AndAHundredAndOneAreRefused` and
  `RecoveryAdminsTests.cs::AHundredIds_AreTaken_AndAHundredAndOne_AreRefused`, are renamed to
  `FourIdsAreTaken_AndFiveAreRefused` and `FourIds_AreTaken_AndFive_AreRefused` with the new numbers; add `RecoveryAdminsTests.cs::FiveIdsAsSent_WithTheOwnerOrARepeat_AreTaken`,
  `RecoveryAdminsListTests.cs::ALongerListStoredEarlier_IsRead_AndOnlyAShorterOneIsSaved` (the record written into
  the test database) and rewrite the row. Verify: `UT RecoveryAdminsTests`, `IT RecoveryAdminsListTests`; the limit
  red under `--mutate` one step on each side
- [x] 3.2 Write the check of decision 7, the portal owner or a recovery administrator as stored with the caller's
  own password, in its order, with the two exceptions of its own for a refused password and for blocked attempts,
  the second caught before the refusal of the sign-in. Integration tests for "A refused password has refusals of
  its own": `RecoveryPasswordRefusalTypesTests.cs` (the key; the list joins with 3.3, the deletion with 6.3). Use the check in the creation and the replacement of
  the key. Integration tests for the
  new scenarios: `RecoveryKeyManagersTests.cs` (a listed administrator creates and replaces; the owner's password
  in the call of an administrator; an administrator off the list; the attempts of one caller do not block another).
  "The portal owner creates the recovery key", "The portal owner replaces a recovery key that has no wraps" and
  "Creating and replacing the recovery key need the owner's password" (modified, renamed): the tests their rows
  cite keep their names (`RecoveryKeyCreateTests.cs::Owner_CreatesTheKey_WithAnIdTheServerIssued`,
  `SomebodyElse_IsRefused_AndNoKeyIsCreated`, `RecoveryKeyPasswordTests.cs::ARightPassword_CreatesTheKey`,
  `AWrongPassword_Is403_AndChangesNothing`, `RecoveryKeyReplaceTests.cs::AKeyWithoutWraps_IsReplacedUnderANewId`,
  `SomebodyElse_IsRefused_AndTheKeyIsKept`); the "somebody else" of the two refusal tests becomes a DocSpace admin
  outside the list; rewrite the three rows under the new names of the requirements. Verify:
  `IT RecoveryKeyManagersTests`, then `IT RecoveryKeyCreateTests`, `IT RecoveryKeyReplaceTests` and
  `IT RecoveryKeyPasswordTests`; proven red with `AnAdministratorWithTheOwnersPassword_Is403`
- [x] 3.3 Open `PUT privacyroom/recoveryKey/admins` to the same callers with `passwordHash`, and take the key out
  of both routes of the list (decision 8). "The portal owner keeps the list of recovery administrators" (modified,
  renamed), "Reading the list of recovery administrators" and "A recovery administrator is an active DocSpace
  admin" (modified): the tests their rows cite (`RecoveryAdminsListTests.cs::TheOwner_SetsTheList_AndReadsItBack`,
  `AListedAdministrator_ReadsTheList`, `RecoveryAdminsStandingTests.cs::ADemotedAdministrator_IsNotListedAnyMore`)
  keep their names and send the password through the helper they share;
  `RecoveryAdminsListTests.cs::SomebodyElse_CannotChangeTheList` loses its case of a listed administrator; add
  `RecoveryAdminsListTests.cs::AListedAdministrator_ChangesTheList`, `AnAdministratorWhoLeavesTheList_Is403Afterwards`,
  `APortalWithoutAKey_TakesAndReadsTheList`, the case of the list in `RecoveryPasswordRefusalTypesTests.cs`, and
  `RecoveryAdminsPasswordTests.cs` (wrong, missing, right; the order
  with a list that is refused); rewrite the rows. Verify: `IT RecoveryAdminsListTests`,
  `IT RecoveryAdminsPasswordTests`, then `IT RecoveryAdminsStandingTests` and `IT RecoveryAdminsEventTests`; proven
  red with `SomebodyElse_CannotChangeTheList` and with `RecoveryAdminsPasswordTests.cs::AWrongPassword_Is403_AndTheListStays`
- [x] 3.4 Report `isRecoveryAdmin` in the settings answer to a listed administrator while the portal has no key
  (decision 10). "The recovery key is reported with the file settings" (modified): the tests its row cites stay as
  they are (`RecoveryKeySettingsTests.cs::PortalWithoutAKey_HasNoField`,
  `ACreatedKey_IsReportedToEverySignedInCaller`, `AVisitorOfALink_WhoIsNotSignedIn_GetsNoField`,
  `EveryOtherField_IsTheSameAsBeforeTheKey`, `OnlyARecoveryAdministrator_ReadsIsRecoveryAdminTrue`); add, for it
  and for "A listed recovery administrator learns the role before a key exists",
  `RecoveryKeySettingsTests.cs::AListedAdministrator_ReadsTheRoleBeforeTheKey_AndNobodyElseDoes` and
  `APortalWithoutAList_HasNeitherField`, and `RecoveryKeySaasTests.cs::AStoredList_ReportsNoRoleOnSaas`; rewrite the
  row. Verify: `IT RecoveryKeySettingsTests`, `SAAS RecoveryKeySaasTests`; proven red with the first new test. Then
  the log entry of the group: the client of this branch must send the password with a list

## 4. Missing file keys by current pairs

- [x] 4.1 Add a precompiled query of its own for the encrypted current files of a room for which a user holds no
  row of a current pair (decision 12; `.claude/rules/ef-compiled-queries.md`): the key ids and the flag for an
  unreadable set as parameters, ids only. Only the report's call for a user goes to it:
  `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync` and `GetFileIdsWithKeyAsync` are not edited, so the entries
  for links, the owner change and the reassignment answer as before. "Missing file keys of a room" (modified): the tests its rows cite stay as they are
  (`PrivateRoomFileKeysTests.cs::Missing_NamesTheFileOfTheListedUser_UntilTheKeyIsWritten`,
  `Missing_WithoutUsers_CoversTheMembersOfTheRoom`, `Missing_PlainFile_IsNotReported`,
  `Missing_SomebodyOutsideThePortal_IsNotReported`); add, for it and for "A file key made for a former key pair is
  missing", `MissingKeysCurrentPairTests.cs` (the scenarios of both; the link and the owner change unchanged; the
  query log of one call as the proof that the files of the room are not read, its numbers written into design.md)
  and `RecoveryKeySaasTests.cs::AKeyOfAFormerPair_IsReportedMissing_OnSaas`; rewrite the rows. Verify:
  `IT MissingKeysCurrentPairTests`, then `IT PrivateRoomFileKeysTests`, `IT PrivateRoomPlanningAndTypesTests` and
  `IT PrivateRoomMembershipKeySetTests`; `SAAS RecoveryKeySaasTests`
- [x] 4.2 Logic of `DELETE files/{fileId}/access/own` (decision 13). Integration tests for "A user removes their
  own file key": `OwnFileKeyDeleteTests.cs`. Verify: `IT OwnFileKeyDeleteTests`, proven red with
  `SomebodyOutsideTheRoom_Is403_AndEveryKeyStays` and with `OnlyTheCallersKeyIsDeleted`. Then the log entry of the
  group: the report changed on the branch, and the commit

## 5. Successor and rooms without an owner

- [x] 5.1 Split the common checks (decision 14) so that a route without a user calls the part up to the key and the
  room; the routes of stage 3a keep their order. Logic of `GET privacyroom/recoveryKey/rooms` (decision 15): a precompiled query of its own, ordered by the room
  id, after an id and limited, and one for the total; the coverage summary keeps its query and its paging, which
  `IT RecoveryKeyCoverageTests` shows. Integration tests for "The room routes of the recovery key admit recovery administrators
  only" and "The private rooms of the portal are listed to a recovery administrator":
  `RecoveryRoomRoutesAccessTests.cs` (on the list route; the room refusals on the route of 5.2 when it lands) and
  `RecoveryRoomsListTests.cs`. "Membership decides who sees a private room" (modified): the tests its row cites
  stay as they are (`PrivateRoomSectionTests.cs::AdminOutsideTheRoom_DoesNotSeeItInTheSection`,
  `Member_SeesTheRoomInTheSectionAndNotInRooms`,
  `PrivateRoomVisibilityTests.cs::GetRoomsFolder_DocSpaceAdminNotAMember_MustNotSeePrivateRoom`,
  `GetRoomsFolder_OwnerNotAMember_MustNotSeePrivateRoom`,
  `RecoveryKeyCoverageTests.cs::OwnerOutsideTheRoom_ReadsItsTitleInTheSummary_AndNothingElseOfIt`,
  `AdminOutsideTheRoom_Gets403_AndNoRoomIsNamed`,
  `RecoveryFilesTests.cs::AnAdministratorOutsideTheRoom_ReadsItsTitle_AndNothingElseOfIt`); add
  `RecoveryRoomsListTests.cs::AnAdministratorOutsideTheRooms_ReadsTheirTitles_AndNothingElseOfThem` and rewrite the
  row. Verify: `IT RecoveryRoomRoutesAccessTests`, `IT RecoveryRoomsListTests`, then `IT RecoveryAccessTests`;
  proven red with `ADocSpaceAdminOutsideTheList_Is403`; the page limit red under `--mutate` one step on each side
- [x] 5.2 Read through CodeGraph what `FileStorageService.SetAceObjectAsync` does after the access write returns
  and write into decision 16 what an addition keeps. Then: logic of
  `PUT privacyroom/recoveryKey/rooms/{roomId}/members` through the access write with the parameter that waives the
  caller's right, the 400 and 409 of the route before it, and no change in `FileSecurity`. Integration tests for "A
  recovery administrator adds a member to a private room" and "Who can be added to a private room by the
  organization": `RecoveryMemberAddTests.cs` and `RecoveryMemberAddRefusalsTests.cs`. Verify: both classes, then
  `IT PrivateRoomInviteTests` and `IT PrivateRoomMemberChangesTests` for the write they share; proven red with
  `AUserWithoutAPersonalKey_IsRefused_AndTheRoomHasNoNewMember`, with `TheFiveRefusals_AreToldApart` and with
  `ADocSpaceAdminOutsideTheList_CannotAddAMember`
- [x] 5.3 Record `RoomUserAddedByOrganization` for the addition, track it in the history with an interpreter of
  its own, and queue the letter to the acting owner: the notify action, the method of the notify client and the two
  texts in the default culture of `FilesPatternResource`, in their alphabetical place, with the designer
  (decision 17; `.claude/skills/notify-emails`). Integration tests for "A member added by the organization is shown
  in the room's history" and "The owner of the room gets a letter about a member added by the organization":
  `RecoveryMemberHistoryTests.cs` (the action is saved in the call, as task 1.5 saves the events of the key, and
  read once with no polling) and
  `RecoveryMemberLetterTests.cs` (first find through CodeGraph how an existing test reads a queued letter; when none
  does, the letter is pinned by a unit test of its recipient and tags and the row of `verification.md` says so). "Actions that
  produce a history entry" (`history-and-audit`, modified): the tests its rows cite stay as they are
  (`EntryHistoryRulesTests.cs::GetFileHistory_UntrackedAction_IsNotShown`, the tests of
  `FolderHistoryMembershipTests.cs`, `FolderHistoryQueryTests.cs::GetFolderHistory_Sequence_AfterInviteRoleChangeAndRemoval`);
  add `RecoveryMemberHistoryTests.cs::TheRoomHistory_HoldsTheAddition_AndNoInvitation` to the row of the member
  actions. Verify: `IT RecoveryMemberHistoryTests`, `IT RecoveryMemberLetterTests`, then
  `IT FolderHistoryMembershipTests`
- [x] 5.4 Pin with the first test of this task, `RecoveryOwnerAssignTests.cs::AFormerOwnerDisabledOrRemoved_GetsNoRecord_AndTheEventNamesTheirId`,
  what decision 19 says of a former owner whose account is disabled or removed. Then: logic of
  `PUT privacyroom/recoveryKey/rooms/{roomId}/owner` and the event `RecoveryKeyRoomOwnerAssigned`. Integration
  tests for "A recovery administrator assigns an owner to a room without one" and "Assigning an owner is recorded":
  `RecoveryOwnerAssignTests.cs`. Verify: `IT RecoveryOwnerAssignTests`, then `IT PrivateRoomFileKeysTests` for the
  owner change they share; proven red with `ARoomWithAnActingOwner_Is422_AndTheOwnerStays`, with `SomebodyOutsideTheRoom_Is400` and with
  `ANewOwnerWithoutTheKeys_Is409`
- [x] 5.5 Run the folder of the recovery key once for the group
  (`--filter-namespace "*08_Private.RecoveryKey*"`, or the classes of this stage if the folder has no namespace of its
  own), then write the log entry of the group: logic landed and the commit

## 6. Verification of wraps

- [x] 6.1 Logic of `GET privacyroom/recoveryKey/rooms/{roomId}/wraps` (decision 21): a precompiled query paged
  after a file id, the maker read from the stored wrap. Integration tests for "The wraps of a room are read in
  pages": `RecoveryRoomWrapsTests.cs`. Verify: `IT RecoveryRoomWrapsTests`; proven red with
  `AFileOfAnotherRoom_IsNotListed`; the page limit red under `--mutate` one step on each side
- [x] 6.2 Logic of `POST .../rooms/{roomId}/headers` (decision 22): the files of the room that hold a wrap in one
  query, the bytes with the ranged read of the data access, the route itself reading at most 4096 bytes and disposing the stream, the event `RecoveryKeyHeadersRead` stored
  before the answer. `RecoveryHeadersTests.cs::AFileLongerThanTheHeader_OnDiskStorage_GivesExactly4096Bytes` runs on
  the disk storage of the stand. Integration tests
  for "Header bytes of files that have a wrap" and "The header read is limited to 50 files":
  `RecoveryHeadersTests.cs` and `RecoveryHeadersLimitsTests.cs`. Verify: both classes; proven red with
  `AFileWithoutAWrap_IsNotServed` and with `AFileOfAnotherRoom_IsNotServed`; the limit of 50 and the size of 4096 red
  under `--mutate` one step on each side
- [x] 6.3 Logic of `DELETE .../rooms/{roomId}/wraps` under the lock of the key, after the caller's password, with the event
  `RecoveryKeyWrapsDeleted` and the two refusals of the password that carry a type of their own (decision 23). Integration tests for "A recovery administrator deletes wraps of the recovery key" and "Deleting
  wraps needs the caller's password": `RecoveryWrapsDeleteTests.cs`, `RecoveryWrapsDeletePasswordTests.cs`, and
  `RecoveryKeyReplaceRaceTests.cs::ADeletionOfTheLastWrap_AndAReplacement_LeaveNoWrapUnderAFormerId`. Verify:
  `IT RecoveryWrapsDeleteTests`, `IT RecoveryKeyReplaceRaceTests`; proven red with
  `AWrapOfAnotherRoom_IsKept`, with `TheKeysOfTheMembers_AreKept` and with
  `RecoveryWrapsDeletePasswordTests.cs::AWrongPassword_Is403_AndTheWrapStays`
  and with `RecoveryPasswordRefusalTypesTests.cs::OnTheDeletion_APasswordRefusal_AndARoomRefusal_AreToldApart`; the limit red under `--mutate`
- [x] 6.4 Logic of `PUT privacyroom/recoveryKey/verified` and `verifiedOn` in the coverage summary and the room
  list (decision 24) and the event `RecoveryKeyVerified`; the events of the header read and of the deletion landed
  with 6.2 and 6.3, and this task adds the test class of all three. Integration tests for "The time of a finished verification is stored and reported" and "Verification is recorded
  in the audit trail": `RecoveryVerifiedTests.cs` and `RecoveryVerificationAuditTests.cs`. "Coverage of the portal
  by the recovery key" is not modified; its row of `verification.md` gains
  `RecoveryVerifiedTests.cs::TheSummary_ReportsTheTime_AndANewKeyStartsWithoutIt`. Verify:
  `IT RecoveryVerifiedTests`, `IT RecoveryVerificationAuditTests`, then `IT RecoveryKeyCoverageTests`; proven red
  with `AnotherKeysId_Is409_AndStoresNothing`
- [x] 6.5 Put the attribute of task 1.3 on the seven routes of this stage under `privacyroom/recoveryKey` and add
  them to `RecoverySessionOnlyTests.cs`; `DELETE files/{fileId}/access/own` stays open to an API key and joins the
  case of the routes that do. Verify: `IT RecoverySessionOnlyTests`
- [x] 6.6 Run the folder of the recovery key once for the group, then write the log entry of the group: logic
  landed and the commit

## 7. Closing: wide runs, documents and gate

- [x] 7.1 Run once the suites of `08_Private` and `07_Settings` on a portal that never creates a recovery key and
  names no recovery administrator, and the SaaS suite, and compare with the same suites on the merged base of task 1.1,
  whose failures it writes into "Tests failing on the base" first. Verify: no test
  outside `08_Private/RecoveryKey` and the classes this change names needed an edit; the totals and the date are
  written into design.md
- [x] 7.2 Re-emit the OpenAPI documents (`generate-sdk`, stage A) and check that the difference of this change is
  the eight operations, their schemas, `passwordHash` in the request of `setRecoveryKeyAdmins`, `isRecoveryAdmin` in
  the settings, `verifiedOn` in the coverage summary, `date` in the keys of a user to recover, `passwordHash` in the deletion of
  wraps, the five actions, and nothing removed. Verify: the diff of
  `files_2.0.json` filtered to these names, written into design.md; the documents are not committed
- [x] 7.3 Fill "Hand-over" of design.md: the commits, the limits as they are in the code, the refusals of each
  route in their order, and what a mock has to mirror; write one log entry on the stage page that points to it.
  Verify: `VALIDATE`
- [x] 7.4 Run the client of `release/v4.1.0` against the branch together with the client team, on a portal without
  a recovery key: a member starts over with a new key pair and the report names them for the files issued earlier.
  Two device states of the room's owner: a device that never pinned the member's former key writes the keys with
  no change of its code; a device that pinned it writes them after its user accepts the new key, and not before.
  The report is empty after each. The client team confirms that no request of the re-wrap names a recipient twice,
  which the single write answers with 400; upload,
  invitation, link creation and owner change work as before, and no new request is sent. When the report is not
  empty after the write, stop and put it to the developer. Verify: the result with the date is in design.md
- [x] 7.5 Run the stage on a joint stand with the client team, as one acceptance of the stage: the owner names an
  administrator on a portal without a key, who creates the key, adds a colleague and replaces a key without wraps;
  a successor is added to a room with an acting owner, gets the keys and opens a file, and the room shows the entry
  and its owner gets the letter; a room whose owner was removed gets an owner; a verification pass finds a wrap
  made with another key, deletes it after the confirmation and stores its time. One log entry on the stage page
  when the run starts (which stand, and that the order of steps is in design.md) and one when it ends, with the
  result; the steps and their results go to "Closing runs" of design.md. Verify: the result with the date and the
  versions of the stand is in design.md
- [x] 7.6 Run `openspec validate --specs --no-interactive`,
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec private-rooms`, the same
  with `--spec history-and-audit`, and `python .claude/skills/review-branch/scan.py --worktree` for the requirement
  lengths. The script does not know the new operations until the SDK is regenerated, so this task is checked
  against the list: `deleteOwnEncryptionInfo` is called by `OwnFileKeyDeleteTests.cs`, `getRecoveryKeyRooms` by
  `RecoveryRoomsListTests.cs`, `addRecoveryRoomMember` by `RecoveryMemberAddTests.cs`, `setRecoveryRoomOwner` by
  `RecoveryOwnerAssignTests.cs`, `getRecoveryKeyRoomWraps` by `RecoveryRoomWrapsTests.cs`,
  `getRecoveryKeyFileHeaders` by `RecoveryHeadersTests.cs`, `deleteRecoveryKeyWraps` by
  `RecoveryWrapsDeleteTests.cs`, `setRecoveryKeyVerified` by `RecoveryVerifiedTests.cs` (raw HTTP), and
  `getRecoveryUserKeys` by `RecoveryUserKeysTests.cs`, `createRecoveryKey` and `replaceRecoveryKey` by `RecoveryKeyManagersTests.cs`, `getRecoveryKeyAdmins` and
  `setRecoveryKeyAdmins` by `RecoveryAdminsListTests.cs`, `getFilesSettings` by `RecoveryKeySettingsTests.cs`,
  `getRoomMissingFileKeys` by `MissingKeysCurrentPairTests.cs`, `getFolderHistory` by
  `RecoveryMemberHistoryTests.cs`, `getRecoveryKeyCoverage` by `RecoveryVerifiedTests.cs`
- [ ] 7.7 Close the stage: every task above ticked or moved to the follow-up with its reason, 7.4 and 7.5 recorded
  as passed. Verify:
  `OPENSPEC_TELEMETRY=0 npx -y @fission-ai/openspec@2.3.0 validate --all --strict`

## Workflow follow-up

- Regenerate `sdk/docspace-api-spec` and the SDKs with the next regular regeneration, then move the tests of
  `08_Private/RecoveryKey` from raw HTTP to the SDK.
- The 29 localized files of `FilesPatternResource` get the two texts of the letter from the translators; until
  then a letter in such a culture is sent in the default one.
- The 29 localized files of `AuditReportResource` get the 11 texts of the audit events of the recovery key from the
  translators; until then the audit trail shows them in the default culture.
- Archive together with the client change of the same name. The branch is not merged into `release/v4.1.0` by this
  stage: it is merged once, after the last stage of the plan, and a fresh `release/v4.1.0` is merged into the branch
  at the start of each stage (task 1.1).
