# Design

## Context

The base is the branch after the archive of `private-rooms-recovery-key-lifecycle` and the merge of `release/v4.1.0` at
`607debd156`. The client half of the change is in `../client` under the same name (`8249a3d44c4`); its "Server as asked" is
what this half answers.

Read in the code on 2026-12-22, after the archive:

- `RecoveryKeyManager.ReplaceAsync` refuses while `HasFileKeyInPrivateRoomsAsync` finds a wrap, deletes the wraps left
  under the current id, and saves a new record whose `FormerKeys` holds the key before it. `SaveNewAsync` stores no time of
  creation. All of it runs under the lock of the key, the one under which `RecoveryKeyWraps.StoreAsync` stores a wrap.
- `FormerRecoveryKey` holds `Id`, `PublicKey`, `RetiredOn` and `Reason`. The ids are reserved: no link takes one, and the
  revocation of a link deletes nothing under one. The member's write skips an id that is not the active key's.
- A wrap is a row of `files_file_keys` under the id of the key. The table has two indexes: the primary key (portal, file,
  recipient) and (portal, recipient).
- "Needs recovery" is decided in five queries by the same condition, no row of the user under a key id of the current set:
  `RecoveryRoomsAsync` (twice), `RecoveryFilesAsync`, `RecoveryWrapsAsync`, `RecoveryTargetsAsync`, and by the write in
  `DeleteFileKeyUnlessUnderAsync`.
- `FilesWithoutCurrentKeyAsync` serves the members' own list of missing keys. It does not change: a member's app decides
  what it issues.
- A file key is 102 bytes in base64, 136 characters. The sender of an issued key and the maker of a wrap are 16 bytes from
  offset 38. The bytes 39 to 53 are the characters 52 to 71 of the text (counted from 0), whole.

## Goals / Non-Goals

Goals: a file prepared before a change of the key has a wrap at every moment until the portal owner deletes the former
ones; any call can be repeated; an open change is seen in the settings by those who can end it. No change of the database
schema.

Non-goals: more than two keys with wraps, recovery with the former key, a bulk replacement of issued keys, a record of who
trusts which key.

## Decisions

1. **A change is open while a wrap of the former key is stored.** Nothing else records it: the former key is the last item of
   `FormerKeys`, and one `EXISTS` over (portal, recipient) says whether it has wraps. A key replaced without wraps never
   opens a change. A replacement and `disable` ask it under the lock of the key and answer 409, so no third key gets wraps.
   Rejected: a state in the settings record, which can disagree with the table after a deletion that broke off.
2. **Any wrap keeps the change open, also one of a file outside the private rooms.** `ReplaceAsync` deletes nothing. The
   check and the deletion ask for the recipient alone, not for the room, so the answer to "is it finished" is the one the
   deletion gives. `formerKeyFiles` counts private rooms, as the summary does: it can be 0 while the change is open.
3. **`phraseMayBeKnown`** is the name of the mark, after `phraseConfirmed`: the 24 words are the recovery phrase in every
   name of the API. It is a member of `FormerRecoveryKey`, false in a record stored without it. A repeated call with the
   current `publicKey` returns before the mark is read.
4. **`createdOn`** is a new field of the settings record, set where a new record is made. A key stored before it has none, and
   the answer leaves it out: such keys exist on stands alone.
5. **`deletionDelay`** is a whole number of seconds: the configured delay is from 1 minute to 365 days.
6. **`formerKeys` lists every former key**, deleted ones included. It is a part of `recoveryKey`, so a portal without a key
   reports none of it; a client keeps a mark it has seen.
7. **The id of the key in the reads is optional**: a query field `keyId` of the wraps, a body field of the headers. Without
   it, or with the current id, nothing changes. The page stays at 200 wraps, a call for headers at 50 files. Any other id,
   or no open change, is 404: it is a key that serves nothing.
8. **`PUT …/rooms/{roomId}/wraps`** runs whole under the lock of the key: the id is compared once, the files are looked up in
   one query, each wrap is inserted by `AddFileKeyIfAbsentAsync`, so a wrap a member stored first stays and its item is 409.
   The format check is `IsWrapOf` with the caller as the maker. The former wrap is not touched. An item is decided in this
   order: no encrypted file of the room with a wrap for the former key 404, a wrap for the current key 409, the format 400.
   So a file with a wrap for the current key alone is 404: it is not a file to carry over. A call that stored a wrap sends
   the event of the coverage and, as every change of stored file keys, `s:change-room-file-keys`.
9. **Order of refusals.** `DELETE …/former`: the sign-in and the installation (403), the role (403), the body (400), the
   password (400, 403), no key (404), another `id` (409). `PUT …/rooms/{roomId}/wraps`: the refusals every route of a room has,
   in their order (sign-in, installation and role 403, app and key 404, the room 404 or 400), then the body (400) and another
   `id` (409). No password: it adds wraps and takes none.
10. **`DELETE …/former` is one statement**, as the deletion of a key: decision 8 of the lifecycle change measured 0.5 to
    1.2 s for 100 000 rows. In the measurement of decision 11 the statement took 0.1 s for 10 000 rows out of 100 000, and
    3.8 s for 50 000 out of 1 000 000, a table larger than the buffer pool. All rows go or none, so a call that breaks off
    leaves the change open and is repeated. The `id` of the last former key without a wrap answers 204 and records nothing:
    that is the call whose answer was lost.
11. **Issued keys are found by the text of the row.** The condition compares 20 characters of the stored base64, which hold 15
    of the 16 bytes of the sender, with the same characters of the former ids: `SUBSTRING`, which both databases have, with
    no decoding and no new column. Ids are random, so 15 bytes tell them apart; the column compares without case, which
    leaves more than enough. A row too short to hold the text matches nothing.

    Measured on 2026-12-22 in a MySQL 9.7 of its own with the options of the stand (buffer pool 128 MB): the schema of the
    branch, 50 private rooms, 4 567 and 47 541 rows issued with the former key. Milliseconds, the first run, then the range of
    five more; the first run of the list of the users and of the rooms of a user follows a restart of the database.

    | Query | 10 000 files, 100 000 rows | 50 000 files, 1 000 000 rows |
    |---|---|---|
    | List of the users, by the text | 104, then 62 to 67 | 777, then 803 to 858 |
    | The same, decoding each row | 121, then 64 to 67 | 1 000, then 850 to 1 051 |
    | Rooms of a user to recover, without the condition | 63, then 27 to 31 | 472, then 394 to 459 |
    | The same, with it | 65, then 27 to 28 | 389, then 350 to 395 |
    | Files of a room to recover, without the condition | 1, then 1 | 14, then 3 to 4 |
    | The same, with it | 1, then 1 | 9, then 3 to 4 |
    | Is a wrap of the former key stored (decision 1) | 1, then 0 | 1, then 0 |

    Both ways of the search found the same rows on 100 000 and on 1 000 000.

    So the condition is added to the queries that already read the row of one user and one file, where it costs nothing
    that can be measured, and the list of the users reads the rows of the portal once per call. That call is made by a
    recovery administrator, and only when the settings name a former key.
12. **The page of users is cut in memory.** The database groups by user; the active accounts are known from the user
    manager; the page is taken after both. The number of groups is at most the number of users.
13. **One condition for "needs recovery".** The former ids go into the five queries as a list of texts, empty on a portal
    without a former key, and into the write: `DeleteFileKeyUnlessUnderAsync` also deletes a row whose sender is in the
    list, in the transaction that inserts the new one. A row the user wrote meanwhile names another sender, is not deleted,
    and the insert meets it: 409.

    Three callers pass an empty list. The assignment of a room owner reads `RecoveryFilesAsync` to ask whether the new owner
    holds a key for a current pair of every file with a wrap, as its requirement says: an issued key is one, whoever issued
    it. It asks for the wraps of the current and of the former key, so a file that is not carried over yet counts. The members' own write (`StoreAcceptedFileKeysAsync`) keeps its rule of replacement. The
    write of wraps for the current key asks about wraps, which users make.

    The recovery write refuses an item whose key names a former key as its sender, with 409: stored, it would leave the file
    to recover. The former keys are those the call read at its start.
14. **Audit.** 5192 `RecoveryKeyRoomWrapsStored` (room, number, ids) and 5193 `RecoveryKeyFormerWrapsDeleted` (former id, number
    of wraps). `RecoveryKeyReplaced` gets the mark, the two read events the id of the key that was read, the current or the
    former one, as their third value.
15. **No letter about the end of a change**: only the portal owner ends it, and the letters go to the owner about what others
    did. The replacement keeps its letter.
16. **`formerKeyFiles` is counted by the queries of the coverage**: a second join in the totals, one more count per room in the
    page. A portal without a former key asks for an empty id, which no row has.

    Measured in task 3.3 on 2026-12-22 on the test stand with the setup of decision 10 of the lifecycle change: 10 rooms of
    10 000 files, nine of ten with a wrap, five calls each, never verified.

    | State | Coverage summary | Room list |
    |---|---|---|
    | The key was never replaced | 2.1 s the first call, then 1.1 to 1.2 s | 0.6 to 1.4 s |
    | Replaced, nothing carried over | 0.8 s | 0.4 to 0.5 s |
    | Half of the files carried over | 2.3 s the first call, then 1.4 s | 0.8 to 1.4 s |

    A page of 200 wraps of the former key took less than 0.1 s. Before this change the summary took 1.1 to 1.3 s and the
    list 0.8 to 1.0 s in the first state.

## Steps and failures

| Moment | What is stored | Next call |
|---|---|---|
| Replacement: the answer is lost | the new key, every former wrap | the same `publicKey` answers 200 with the new key |
| Replacement: the save fails | the key as before | 500, repeated |
| Member's write during the replacement | under the former id if it came first, else skipped | the pass of the client stores one for the new key |
| Administrator's write breaks off | the wraps inserted so far, all former ones | the read by the former id lists the rest |
| Member and administrator at once | one wrap for the current key | the other is told that there is one |
| Deletion breaks off | every former wrap: one statement | repeated |
| Deletion: the answer is lost | no former wrap | 204, nothing recorded twice |
| Deletion: the process stops before its event | no former wrap, no event | 204; no event names the deletion |
| Deletion during an administrator's write | the lock lets one finish first | after the deletion: 404 in the items |
| Recovery write: the user replaces the issued key first | the user's own key | 409 in the item |
| Recovery write: the key is replaced during the call | keys issued with the key that is now former | the files need recovery again once they have a wrap for the current key; keys issued with that one are then stored |

## Shapes for the client

Routes start with `/api/2.0/privacyroom/`. The logic of every route below is in place since group 4 of the tasks.

| Route | Request | Answer |
|---|---|---|
| `PUT recoveryKey` | `{ publicKey, passwordHash, phraseMayBeKnown? }` | as before |
| `recoveryKey` of `GET files/settings` | | `createdOn?`, `formerKeys?: [{ id, phraseMayBeKnown }]`; for a recovery administrator `deletionDelay`, `formerKey?: { id, publicKey, changedOn }` |
| `GET recoveryKey/rooms/{roomId}/wraps` | `?keyId=` | as before |
| `POST recoveryKey/rooms/{roomId}/headers` | `{ fileIds, keyId? }` | as before |
| `PUT recoveryKey/rooms/{roomId}/wraps` | `{ id, wraps: [{ fileId, privateKeyEnc }] }` | `[{ fileId, error?: { statusCode, message } }]` |
| `DELETE recoveryKey/former` | `{ id, passwordHash }` | 204 |
| `GET recoveryKey/former/users` | `?afterUserId=&count=` | `{ users: [{ userId, files }], hasMore }` |
| `GET recoveryKey/coverage`, `GET recoveryKey/rooms` | | `formerKeyFiles` at the top of the summary and in each room |

## Risks / Trade-offs

- [The owner never ends a change] → the key can be neither disabled nor replaced until then. The settings name the change to
  every recovery administrator, and the deletion needs no finished run.
- [A file key of another make holds the text of a former id at that place] → the file is listed for recovery once more, and the
  recovery replaces it. Nothing is lost.
- [Both reads of a room by the former id ask twice per file] → both are lookups by the primary key.
- [A user who was removed from a room and still holds a key there] → counted among the users, while the recovery of the user
  names only rooms they read. A removal deletes the keys, so the case is a deletion that failed.

## Open Questions

Settled on 2026-12-22 in the journal of the contract page:

1. Names: as above. They differ from the proposal in `phraseMayBeKnown`.
2. How issued keys are found: decision 11.
3. The id of the key in the reads and the page: decision 7.
4. Wraps outside the private rooms: decision 2.

## Tests failing on the base

The list of the previous change holds ("Tests failing on the base" in the design of
`2026-12-22-private-rooms-recovery-key-lifecycle`). The runs of tasks 6.1 and 6.2 are older than the merge of
`release/v4.1.0` at `dc4436ad18`. After the merge one more test fails, in the full run and in two of three runs of its class:
`PrivateRoomEditorTests::SaveCallback_OfAMemberWithTheFlag_GoesOnToDownloadTheFile`. It expects no answer for five seconds;
the save now answers in less. The test, `DocumentService` and `EntryManager` are those of the release; the release itself was
not run.

## Closing runs

### Wide runs (tasks 6.1 and 6.2)

On 2026-12-22 at `8bad1c75fb`, on portals the tests create without a key unless a test makes one. The parts are those of
"Tests failing on the base", the external links and the settings in one run, compared by name.

| Run | Tests | Failed | Against the base |
|---|---|---|---|
| `_08_Privacy.RecoveryKey` | 506 | 0 | none on the base either |
| `_08_Privacy.ExternalLinks` and `_07_Settings` | 611 | 6 | the same five, and one named below |
| `_08_Privacy`, the rest | 615 | 21 | the same 21 |
| `ASC.Web.Api.Billing.Tests`, whole | 588 | 7 | the same seven |
| `ASC.Core.Common.Tests`, whole | 3633 | 1 | the same one |
| `ASC.Notify.Tests`: `RecoveryKeyLettersTests` | 10 | 0 | none |

- The unit suite first ran beside the external links and the settings. In that run two more unit tests failed,
  `MemoryCacheClearBehaviourTests::ClearAndNotifyAsync_ProcessesOverOneRedis_ClearsTheirMemoryCachesAndLeavesTheDefaultOnes` and
  `SocketMultiNodeTests::Process_ThatStops_ClosesItsSocketsAtOnceAndDoesNotWaitForTheShutdownTimeout`, and so did
  `PrivateLinkLogTests::TheProof_TheHash_AndTheSealedKeys_NeverReachTheLogs_RefusedRequestsIncluded`, which could not open a
  packed log. Run apart, the suite and that test pass but for the failure of the base; the row of the unit suite is that run.
- `ASC.Web.slnx` and `ASC.Tests.slnx` build.

### Tests proven red (task 6.1)

`prove-red.sh --before` on 2026-12-22 at `8bad1c75fb` with the code named here taken away, in nine batches. A test in several
batches is red in each. The first series left one of 43 green: without the condition on private rooms
`TheFilesOfAnArchivedRoom_AreCounted_AndAFileOutsideThePrivateRoomsIsNot` passed, as its file outside the rooms is left out by
the condition on the section too. The test got a file in an ordinary room and is red without that condition. The tests are
green with the code: the runs above, and `RecoveryFormerUsersTests` again after its change, 11 of 11.

| Test | What was taken away |
|---|---|
| `RecoveryFormerWrapsDeleteTests::ARecoveryAdministrator_AndAMember_AreRefusedBeforeTheBody_AndTheWrapsStay` | the owner's check of the deletion: the one before the password and the one under the lock together, so the second is not proven by itself |
| `RecoveryKeyPasswordTests::TheDeletionOfFormerWraps_NeedsTheOwnersPassword` | the password of the deletion |
| `RecoveryFormerWrapsDeleteTests::AnotherId_AndNoId_AreRefused_AndTheWrapsStay` | the comparison of the id in the deletion |
| `RecoveryFormerWrapsDeleteTests::ARepeatedCall_AndAKeyReplacedWithoutWraps_Are204_AndRecordNothing` | the condition that wraps were deleted, for the event |
| `RecoveryKeySocketTests::TheDeletionOfFormerWraps_ReachesAMembersClientOnce_WithTheCurrentId` | the socket event of the deletion |
| `RecoveryKeyReplaceTests::WhileAWrapOfTheFormerKeyIsStored_AnotherKeyIs409_AndTheSamePublicKeyIs200` | the open change in the replacement |
| `RecoveryKeyDisableTests::WhileAWrapOfTheFormerKeyIsStored_Is409_AndTheKeyStaysActive` | the open change in `disable` |
| `RecoveryKeyReplaceTests::AWrapOfAFileOutsideTheRooms_StaysAfterTheReplacement_AndStopsTheNextOne` | the files outside the private rooms in the open change |
| `RecoveryKeySettingsTests::KeysReplacedWithoutWraps_AreNamedOldestFirst_AndNoChangeIsOpen` | the mark that the phrase may be known |
| `RecoveryWrapsStoreTests::AValueThatIsNoWrapOfTheFixedFormat_Is400` | the format of a stored wrap |
| `RecoveryWrapsStoreTests::AnotherKey_Is409ForTheCall_AndNothingIsStored` | the comparison of the key id in the store |
| `RecoveryWrapsStoreTests::TheCallersOfNoRight_AreRefusedBeforeTheBody_AndNothingIsStored` | the role check of the store: the one before the body and the one under the lock together, so the second is not proven by itself |
| `RecoveryWrapsStoreTests::AfterTheFormerWrapsWereDeleted_TheItemIs404` | the 404 of a file without a wrap of the former key |
| `RecoveryWrapsStoreLimitsTests::AFailureOfTheStore_IsThe500OfItsItem_AndTheOthersAreStoredAndRecorded` | the error of one item |
| `RecoveryFileKeysEventTests::WrapsAnAdministratorStores_TellThePortalOwner_AndTheRoom` | the socket event of the stored wraps |
| `RecoveryIssuedKeysTests::AKeyIssuedWithAnyFormerKey_NeedsRecovery` | the former keys before the last one |
| `RecoveryIssuedKeysTests::KeysIssuedWithTheFormerKey_PutTheirFilesToRecover_UntilTheUserStoresAnOwnOne` | the sender in the condition, in the queries of the files, the rooms and the wraps, one at a time |
| `RecoveryIssuedKeysTests::AKeyIssuedWithTheCurrentKey_TakesThePlaceOfTheIssuedOne_AndNeedsNoRecovery` | the sender in the condition, in the query of the targets and in the deletion of the issued key, one at a time |
| `RecoveryIssuedKeysTests::AnOwnKeyStoredDuringTheCall_IsKept_AndItsItemIs409` | the condition of the replacement of an issued key |
| `RecoveryIssuedKeysTests::AFailedStore_KeepsTheIssuedKey` | the transaction of that replacement |
| `RecoveryFormerWrapsReadTests::AKeyReplacedBeforeTheLastOne_Is404` | the open change in the choice of the served key |
| `RecoveryFormerWrapsReadTests::AnUnknownId_AndTheFormerIdAfterItsWrapsWereDeleted_Are404` | the same |
| `RecoveryFormerWrapsReadTests::ThePagesOfTheFormerKey_LeaveOutTheCoveredFiles` | the files with a current wrap, in the pages of the wraps |
| `RecoveryFormerWrapsReadTests::TheFormerId_ServesTheFilesThatRestOnItAlone_UntilNoneIsLeft` | the files with a current wrap, in the headers |
| `RecoveryFormerWrapsReadTests::TheEventOfARead_HoldsTheIdOfTheKeyThatWasRead` | the id of the served key in the audit event |
| `RecoveryRoomsListTests::FilesThatRestOnTheFormerKeyAlone_AreCountedInEachRoom` | the files with a current wrap, in the counters of the rooms |
| `RecoveryKeyCoverageTests::FilesThatRestOnTheFormerKeyAlone_AreCounted_UntilItsWrapsAreDeleted` | the files with a current wrap, in the totals |
| `RecoveryKeySettingsTests::DuringAChange_MembersReadTheFormerId_AndRecoveryAdministratorsTheFormerKey` | the short form of the key for members |
| `RecoveryFormerUsersTests::ADisabledUser_IsNotListed` | the condition on active users |
| `RecoveryFormerUsersTests::TheFilesOfAnArchivedRoom_AreCounted_AndAFileOutsideThePrivateRoomsIsNot` | the archive, and the condition on private rooms, one at a time |
| `RecoveryFormerUsersTests::TwoUsers_AreServedInPages_AscendingById` | the start of a page after the last user |
| `RecoveryFormerUsersTests::APage_IsFromOneToAHundred_AndEmptyOnAPortalWithoutAFormerKey` | the limit of a page: 99 and 101 in place of 100 |
| `RecoveryFormerUsersTests::AListedAdministrator_ReadsTheList_AndAnybodyElseIsRefused` | the role check of the list |
| `RecoveryKeySaasTests::TheRoutesOfTheRotationStage_Are403ForThePortalOwner` | the check that the installation is self-hosted |
| `RecoverySenderTextTests::TheText_IsTheOneAKeyOfTheSenderHolds` | the start of the text of the sender: 51 and 53 in place of 52; its length: 19 and 21 in place of 20 |

### Tests of the hand-over check

On 2026-12-22, after the fixes of the hand-over check, the same way in one batch: seven new or changed tests, all red.
`RecoveryKeyDisabledRoutesTests::EveryRouteThatNeedsAnActiveKey_Is404` ran once more after its message was changed to name
every route that answers something else. The folder `_08_Privacy.RecoveryKey` is green with the code, 510 of 510.

| Test | What was taken away |
|---|---|
| `RecoveryKeyReplaceRaceTests::ADeletionWhileTheKeyIsReplaced_WaitsForIt_AndTheFormerWrapStays` | the lock of the deletion of a room's wraps |
| `RecoveryFormerWrapsDeleteTests::AStoreDuringTheDeletion_WaitsForIt_AndItsItemIs404` | the lock of the store of wraps |
| `RecoveryWrapsDeleteTests::DuringAChange_OnlyTheWrapsOfTheCurrentKeyAreDeleted` | the limit of that deletion to the current key |
| `RecoveryWrapsStoreTests::WithTheAppOff_TheAnswerIs404_AndNothingIsStored` | the check of the app in the store |
| `RecoveryKeyDisabledRoutesTests::EveryRouteThatNeedsAnActiveKey_Is404` | the state of the key in the store and in the list of the users |
| `RecoveryFormerUsersTests::AUserOfADeletedKey_IsListedUnderTheKeyMadeAfterIt` | the deleted keys among the former ones |
| `RecoveryFormerWrapsReadTests::TheEventOfARead_HoldsTheIdOfTheKeyThatWasRead` | the order of the values in the audit event |

### Tests of the two refusals

On 2026-12-23, after the merge of the base, the same way in one batch: two new tests, both red. With the code:

| Run | Tests | Failed | Against the base |
|---|---|---|---|
| `_08_Privacy`, whole | 1338 | 24 | 21 of the base, the callback test above, and two named below |
| `ASC.Core.Common.Tests`, whole | 3745 | 1 | the same one |
| `_08_Privacy.RecoveryKey` after the fix of the two tests | 512 | 0 | none |

The two are `RecoveryOwnerAssignTests::AFormerOwnerDisabledOrRemoved_GetsNoRecord_AndTheEventNamesTheirId`, which read the
room history once although its entry goes over the event bus, and
`FileKeysReplaceRuleTests::TwoFirstWritesAtOnce_StoreOneKey_AndTheOtherAnswerNamesTheMember`, which held the first write for
four seconds. Both passed three runs of their classes alone. The first now polls, the second holds the write until the other
one has answered. `ASC.Web.slnx` and `ASC.Tests.slnx` build.

| Test | What was taken away |
|---|---|
| `RecoveryIssuedKeysTests::AKeyIssuedWithTheFormerKey_IsNotStoredAfterTheChange_AndItsItemIs409` | the sender check of the recovery write |
| `RecoveryOwnerAssignTests::DuringAChange_AFileThatRestsOnTheFormerKeyAlone_NeedsAKeyOfTheNewOwnerToo` | the wraps of the former key in the check of the new owner |

### OpenAPI (task 6.3)

`files_2.0.json` was emitted from the code at `8bad1c75fb` and compared with the committed one: no schema, property, parameter,
enum value or response code is removed. Two operations are gone from it, `files/@private` and `files/settings/external/private`,
which were renamed before this stage. The answers 400 and 500 of `setEncryptionInfo` stay and name no schema of the body any
more. The document is not committed.

The new operations are not in the committed document yet, so their tests call them over raw HTTP:

| Operation | Tests |
|---|---|
| `setRecoveryKeyRoomWraps` | `RecoveryWrapsStoreTests`, `RecoveryWrapsStoreLimitsTests`, `RecoveryFileKeysEventTests`, `RecoveryIssuedKeysTests` |
| `deleteFormerRecoveryKeyWraps` | `RecoveryFormerWrapsDeleteTests`, `RecoveryKeyPasswordTests`, `RecoveryKeySocketTests` |
| `getFormerRecoveryKeyUsers` | `RecoveryFormerUsersTests` |

All three are refused on a SaaS portal: `RecoveryKeySaasTests::TheRoutesOfTheRotationStage_Are403ForThePortalOwner`.

### Joint runs (task 6.4)

On 2026-12-23 on one self-hosted stand on the developer's machine: the server of this branch at `5f0d70af0b`, Document
Server 10.0.5.65 (a test build with the encryption library), Mailpit, `files:recoveryKey:deletionDelay` 10 minutes. Run by the
server session in the browser, without the client team, by users made for the run: the portal owner, A and B (recovery
administrators), R, S and Q (room admins), M, N and P (users). Letters were read in Mailpit, socket events in the pages of the
users, the stored entries and the audit events in the database. Requests and screenshots are kept outside the repository. No
recorded request of a page was answered with a 5xx.

#### The released client: passed

The client of `release/v4.1.0` at `a58a675957a`. None of the 369 and 510 requests recorded in the two runs names the recovery key.

1. A portal without a key: the owner created a room, uploaded two files, invited M and R and created a link with a password.
   M downloaded a file with the uploaded text. The owner made R the owner of the room and left it.
2. A portal with an open change: R created a room, uploaded two files, invited N and S and created a link with a password. N
   downloaded files of this room and one prepared before the change. R made S the owner and left; N opened the second file.

In both runs the new owner could not open the files after the former one had left. That was seen in the acceptance of the
former stage too and is not a part of this change.

#### The acceptance: passed

The client of the paired branch at `941cb30042a`. The numbers are those of "Приёмка этапа" of the contract page. The key was
changed three times: an ordinary change, one with the mark `phraseMayBeKnown`, and an ordinary one.

1. A changed a key with 7 wraps. The tab named both fingerprints and 7 files, `disable` answered 409, and
   `s:change-recovery-key` reached the open pages of the owner, R and N. A stopped the carrying over after the first of three
   rooms: 3 files were done, 4 left. The next run asked for the words again, read the other two rooms alone and did the rest.
2. In the second change R and S trusted the key as A started to carry over: every file got one wrap for the new key. In the third
   the requests of R and A for the same 4 files were held and let go together. A's were stored, R's answer named the key in
   `alreadyWrittenUserIds` for each file, and each file had one wrap for each of the two keys.
3. One wrap was spoiled in the database. It was not carried over, and the result named 1 file and its author, S.
4. The two files of an archived room were carried over in the same run.
5. In the third change S and Q trusted the new key, and their browsers prepared the 3 files of one room and, after Q had brought
   it back from the archive, the 2 of the other. No former words were entered for them.
6. M held 5 files issued with the first key. On a new device they were closed after the change, with "Request access again". A
   returned them from the list of the tab, the list became empty, and M trusted the new key on that device and opened a file.
7. R trusted the new key, and a file R uploaded got a wrap. S refused it, and a file S uploaded got none, which the coverage of
   the room showed; when S trusted the next key, it was prepared, and so was the file of the spoiled wrap. Q and P did not come
   until the third change and could open their files then.
8. After the change with the mark the files issued to M were closed in the client, in the SDK and in the editor, all three of
   which had opened them before. A returned them, and a document opened in the editor and the files in the client and the SDK.
9. The owner ended each change with the owner's password: 7, 7 and 9 wraps were deleted, the number the audit event names. In the
   first one a file with the spoiled wrap alone was left, and the dialog said so. After the first and the third change the key was
   disabled.

What the run showed besides the steps:

- The entry a user makes for themself in place of an issued one is stored only for a user who may store keys in the room. R, the
  owner of the room, got own entries and left the list at the first visit. For M, a viewer, the client sends the entry at every
  visit and the item is answered with 403; M stays on the list until an administrator returns the files again.
  Decided by the developer: the rule of the server stays, and the contract page says who gets an own entry: the users who may
  create files in the room. Nobody may in an archived one.
- For the client team: the list says that the files are closed whenever any former key has the mark, also for a user whose files
  were issued with a key without it and do open; the editor answers a closed file with "Something went wrong." and no reason; the
  current words entered as the former ones get the text that they do not belong to the key of this portal; a user who refused
  the new key is asked again each time the page is opened.

#### Suites after the merge of the base

On 2026-12-23 at `5f0d70af0b`. The failures are compared with "Tests failing on the base"; the merged base itself was not run.

| Run | Tests | Failed | Against the base |
|---|---|---|---|
| `ASC.Files.Tests`: `_07_Settings` | 440 | 4 | the same quota tests |
| `ASC.Web.Api.Billing.Tests`, whole | 588 | 7 | the same seven |
| `ASC.Notify.Tests`, whole | 5143 | 6 | not run on the base: all in `RoomLetterRecipientsTests`, marked `Category=Bug` |

### Checks of the change (task 6.5)

On 2026-12-23, over the commit that writes the joint runs: `openspec validate --all --strict` of version 2.3.0 passes, 39 of 39,
and `--specs`, 30 of 30. `api_test_coverage.py --spec private-rooms`: 66 operations, two not called, `getPrivateRoomsFolder` and
`privateRoomLinks`, which are not operations of this change; it reads the committed document, so the three new ones are in the
table above. `scan.py --worktree --gate` has no gate line, over this commit and over the whole branch.
