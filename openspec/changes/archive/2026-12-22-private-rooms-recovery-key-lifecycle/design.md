# Design

## Context

The base is the branch after the archive of `private-rooms-recovery-key-succession` and the merge of a fresh
`release/v4.1.0`; both are task 1.1. The deltas of this change quote the main specs as they are after that archive, so
the change is validated against them only then.

Read in the code at `01ce4c03e0` on 2026-12-22 and again at `093fbb49b5`, after the merge and the archive, the same day:

- `RecoveryKeySettings` holds `Id`, `PublicKey`, `State`, `VerifiedOn`; `RecoveryKeyState` has `Active` alone. The record is
  one JSON value per portal. `SaveNewAsync` and `SetVerifiedAsync` write a whole new record.
- Every write of a wrap goes through `RecoveryKeyManager.StoreWrapIfCurrentAsync`, which reads the stored record under the
  lock of the key and asks for `State: Active` and the same `Id`. `ReplaceAsync` holds the same lock.
- Readers that ask for `State: Active`: `StoreWrapIfCurrentAsync`, `DemandRecoveryKeyAsync`, `SetVerifiedAsync`,
  `DeleteRoomWrapsAsync`, `GetRecoveryKeyMissingFilesAsync` in `EncryptionKeyPairDto.cs`, `HoldsRecoveryWrap` in
  `FileStorageService`. Readers that do not: `CreateAsync`, `ReplaceAsync`, `GetCoverageAsync`, `FilesSettingsDto`, `ShareLinkKeyDao.DeleteAsync`,
  `FileSharing` (two checks of a link id).

  | Reader | What it reads | Disabled key |
  |---|---|---|
  | `StoreWrapIfCurrentAsync`, `HoldsRecoveryWrap` | the active key | no wrap is stored, the id is in `skippedUserIds` |
  | `DemandRecoveryKeyAsync`, before every recovery and room route | the active key | 404 |
  | `DeleteRoomWrapsAsync` under the lock | the active key | 404 |
  | `SetVerifiedAsync` under the lock | the active key | 404, or 409 when it was disabled meanwhile |
  | `GetCoverageAsync` | the active key | 404 |
  | `GetRecoveryKeyMissingFilesAsync` | the active key | an empty page |
  | `CreateAsync` | the record | 409 |
  | `ReplaceAsync` | the key in any state | 409 |
  | `FilesSettingsDtoConverter` through `GetAsync` | the key in any state | reported with `state` `disabled` |
  | `ValidatePrivateLinksAsync`, `IsRecoveryKeyAsync`, `ShareLinkKeyDao.DeleteAsync` | the reserved ids | as for an active key |
- `IFileDao.DeleteFileKeysAsync(Guid)` deletes every file key stored under one id, in one statement.
- `CleanupLifetimeExpiredService` is an `ActivePassiveBackgroundService` of the Files worker with a period and a delay from
  the configuration; `DbSettingsManager.LoadOfAllTenantsAsync` reads one setting of every portal
  (`PortalRetentionJob` uses it).
- `UserManager` publishes `UserDisabledIntegrationEvent`; its handler is in the Files worker. The type of a user is changed
  by `UserController` of ASC.People, which references ASC.Files.Core, and by background code (reassignment, LDAP); each
  demotion passes `UserManager.RemoveUserFromGroupAsync`. The owner of a portal is changed by
  `OwnerController.UpdatePortalOwner` of `ASC.Web.Api`, which holds no code of Files.

## Goals / Non-Goals

Goals: a key can be disabled, enabled and deleted; nothing is deleted that can still be taken back; the summary serves
the people who run the key; the rules of stages 3a and 3b are complete. No change of the database schema.

Non-goals: replacing a key that has wraps, reading wraps of a former key, a list of former keys in any answer.

## Decisions

1. **The state lives in the settings record.** New fields: `DisabledBy`, `DisabledOn`, `DeletesOn`, `DeletionNoticeOn`,
   `WordsCheckedOn` and `FormerKeys`, a list of `Id`, `PublicKey`, `RetiredOn` and a reason (`Replaced`, `Deleted`). All
   times are UTC. A record without them reads as an active key. Every writer starts from the stored record and changes
   its own fields: one method makes the new record, so that a verification cannot lose the list of former keys. After a
   deletion `Id` is empty and `FormerKeys` stays; `ReadAsync` answers null for it as today, and the checks of a link id
   read the reserved ids by a method of their own.
2. **A disabled key is a key that is not `Active`.** The readers above that ask for the state need no change. Create and
   replace answer 409, the summary 404. Task 3.1 keeps the table of readers in this file complete.
3. **Order of refusals of the new routes**, as `POST privacyroom/recoveryKey`: the kind of sign-in and the installation
   (403), the role (403), the body (400), the password (400, 403), then under the lock no key (404), another `id` (409),
   the state (409). They do not depend on the `e2e-rooms` app, as creating and replacing do not: an administrator who
   switched the app off can still end the key.
4. **`id` in every body.** The caller ends the key they see. A page that is behind gets 409 and not the end of
   another key.
5. **`DELETE` deletes in the call** (decision of the owner of the plan, 2026-12-22). One method deletes the wraps and retires
   the key; the route and the background pass both call it. Under the lock of the key it checks `Id` and the state, stores
   `deletesOn` as now, deletes, moves the key to `FormerKeys` and empties `Id`; then the event and the announcement. The date
   is stored first so that a call that breaks off leaves a key nobody can enable and the pass finishes. The answer is 204.
6. **From `deletesOn` on nobody enables the key.** So a key whose deletion broke off never becomes active again.
7. **The pass.** Each period (default one minute, from the configuration, so that a stand need not wait 7 days: the delay
   of 7 days is configurable too) the service reads the setting of every portal and takes those that are `disabled`. For a
   portal with 24 hours or less left and no `DeletionNoticeOn` it queues the letter and then stores the time, both under the
   lock: a letter that cannot be queued is tried again by the next pass, and one whose time cannot be stored is queued again. For a portal whose
   date has come it calls the method of decision 5, with the system as the author of the event. An error of one portal, a record
   that cannot be read included, is logged and does not stop the others. On an installation that is not self-hosted the service does nothing, and a portal
   that is not active waits until it is. The two values are `files:recoveryKey:deletionPeriod` (5 seconds to 1 hour) and
   `files:recoveryKey:deletionDelay` (1 minute to 365 days); a new delay counts for keys disabled after it.
8. **One statement** (decision of the developer, 2026-12-22, on the measurement of task 4.1). `DeleteFileKeysAsync(Guid)`
   returns the number of deleted rows, and either every wrap is deleted or none. Measured on the test stand: 100 000 rows of
   one id, with an upload into a private room and the store of its file key running in a loop.

   | Way | Deletion, three runs | Longest upload during it |
   |---|---|---|
   | no deletion, 8 s | | 1214 ms (median 249 ms) |
   | one statement | 1223, 804, 467 ms | 1250, 851, 502 ms |
   | parts of 1 000 | 4229, 3968, 3004 ms | 461, 225, 132 ms |

   An upload may wait as long as the statement runs, and that time grows with the rows; more than 100 000 were not
   measured. Parts shorten the wait and make the call three to six times longer. The number in the event is that of the run
   that ended the key.
9. **An event outside a request.** The awaited send of the message service stored nothing without a request (confirmed in
   task 4.2 in `SendStoredAsync`). It takes an optional initiator now: the pass names `AutoCleanUp`, and callers that have a
   request are unchanged.
10. **Coverage.** The page and the three totals come from the database: one query for the totals, one for the page. The
    date of a stored file key is kept in the time of the portal and `VerifiedOn` in UTC: the bound is converted once,
    before the query, with the zone the portal has then. The stored date does not say in which zone it was written, so after
    a change of the zone, and in the hour a clock change repeats, the earlier wraps are shifted against the bound; no
    column may be added for it. `GetRecoveryKeyRoomsAsync` uses the same query for `uncheckedFiles`. MySQL keeps that date to the
    second, so a wrap stored in the second of the verification counts as unchecked.

    Measured in task 5.2 on 2026-12-22 on the test stand, 10 rooms of 10 000 files, nine of ten with a wrap, five calls
    each, never verified and then verified:

    | Route | Never verified | Verified |
    |---|---|---|
    | coverage summary | 4.6 s the first call, then 1.1 to 1.3 s | 0.9 to 1.2 s |
    | room list | 0.8 to 1.0 s | 0.5 to 0.7 s |
11. **The time of the words** is the word of the caller, stored for a reminder. No code decides anything by it.
12. **Attempts per caller.** The counter of the sign-in takes an optional argument that keys the count by the caller alone;
    only `DemandPasswordAsync` passes it. The event of a wrong password is best effort; blocked calls record nothing, so
    that the trail cannot be filled.
13. **A demoted administrator.** An event modelled on `UserDisabledIntegrationEvent` is published where every demotion passes,
    the removal of a user from the group of DocSpace admins or of the administrators of the documents, after the save and
    whether or not a socket message is asked for. Under the lock of the list the handler reads the roles from the store
    again and drops the user who has neither. The event is best effort: when it was not
    published, the next read of the list drops the user. A user promoted again before the
    handler ran stays in the list: they are a DocSpace admin.
14. **Archived rooms: each reader decides.**

    | Route or query | Archived room |
    |---|---|
    | rooms, files, wraps, keys of a user; recovery write | served |
    | wraps, header bytes, deletion of wraps of a room | served |
    | owner assignment | served (as before) |
    | addition of a member | 403 (as before) |
    | `setEncryptionInfo`, `PUT files/access`, `DELETE files/{fileId}/access/own` | 403 (as before) |
    | coverage summary, room list | counted (as before) |

15. **The recovery write checks the room again.**

    | Step | Failure | What is left |
    |---|---|---|
    | checks of the room and the items | refusal | nothing written |
    | file keys written | 500 in the item | the other items |
    | room read again, reading right of the user | user left: keys of this call deleted, 403 in the items | nothing |
    | deletion of those keys | logged, files stay in the event | keys of a file the user cannot reach |
    | event | logged | the keys |

    The room is read as a new object: the check of rights keeps the shares it read on the object it was given.
16. **An acting owner can be replaced** (decision of the owner of the plan, 2026-12-22). The former owner becomes a room manager,
    which `ChangeOwnerAsync` does already for an active account, and gets a letter; no password is asked. Naming the present owner is a
    repeated call: 200, nothing recorded.
17. **Letters.** All follow the letter of stage 3b about an added member: queued after the record of the audit trail, in a
    `try` of their own, a room named by its link.

    | Letter | To | When |
    |---|---|---|
    | key created or replaced, list changed, wraps deleted | portal owner | somebody else did it |
    | key disabled | portal owner and recovery administrators, not the caller | at once |
    | a day left | portal owner | the first pass with 24 hours or less left |
    | new room owner | former owner, when active and not the caller | at once |
    | the portal has a recovery key, not due yet | new portal owner, when still the owner | at the change of the owner |

    The last one is sent by the Files worker on an event of `ASC.Web.Api` (task 6.5 confirms there is no existing one).
    Enabling a key sends no letter: the settings show it.
18. **One lock for a batch, if it pays** (task 7.3). `PUT files/access` takes the lock of the key once per file. The pass of the
    client over a room is timed on the stand; only if one lock per call makes it at least a quarter faster is it built. The
    replacement asks the database whether a wrap exists instead of counting every room; that is done in any case.

    Timed in task 7.3 on 2026-12-22 on the test stand, over one room of 1 000 files in pages of 100: the list of files
    without a wrap, the own keys, the write. Five rounds, ms:

    | Round | List | Own keys | Write | Of the write, lock and read of the key | Share of the pass |
    |---|---|---|---|---|---|
    | 1 | 257 | 395 | 10 202 | 6 509 | 59% |
    | 2 | 168 | 181 | 6 925 | 4 485 | 61% |
    | 3 | 155 | 191 | 7 883 | 5 401 | 65% |
    | 4 | 88 | 101 | 2 473 | 1 604 | 60% |
    | 5 | 49 | 59 | 1 304 | 799 | 56% |

    The share is over a quarter in every round, so one lock per call is built (`RecoveryKeyWraps`): taken with the first wrap
    of the call and held to its last item, at most 200. Only the calls to the server are timed; the work of the browser is
    not. A change of the key waits for the call that holds the lock.
19. **`viewUrl` in the batch read of own keys** is what lets the client compare a key somebody else issued with the file
    before it wraps that key for the organization. It is made as in `getFileInfo`, without a request per file.

New audit actions, next to 5185: `RecoveryKeyRoomWrapsRead` 5186, `RecoveryKeyPasswordRefused` 5187, `RecoveryKeyDisabled` 5188,
`RecoveryKeyEnabled` 5189, `RecoveryKeyDeleted` 5190, `RecoveryKeyWordsChecked` 5191.
Each is added in one commit to: the enum, the set stored in the call, the actions mapper, the texts and their designer
file, the snapshot of the persisted enums, `RecoveryAuditOrderTests` and `RecoveryKeyAuditTests`.

## Shapes for the client (group 2)

- Settings: `recoveryKey { id, publicKey, state, isRecoveryAdmin?, disabledBy?, disabledOn?, deletesOn?, wordsCheckedOn? }`.
- `PUT recoveryKey/disable`, `PUT recoveryKey/enable`: body `{ id, passwordHash }`, answer the key as in the settings.
  `DELETE recoveryKey`: the same body, answer 204. `PUT recoveryKey/words-checked`: body `{ id }`, answer `{ id, wordsCheckedOn }`.
- `uncheckedFiles` in the summary, in its rooms and in the rooms of the list; `archived` in the rooms of a user;
  `viewUrl` in an item of `POST files/access/own`.

## Risks / Trade-offs

- [A listed administrator disables the key while the owner is away] → no wrap is deleted for 7 days, two letters go to the
  owner, only the owner decides either way.
- [A user who never opened returned files loses the way to them on a device that never confirmed the key, once the key is
  deleted] → their own entry replaces the issued one at the first opening; the client says it before the key is disabled.
- [The pass reads the setting of every portal each period] → one query over one setting id; an installation of this kind
  has few portals.
- [A backup taken while the key was disabled is restored after `deletesOn`] → the restored key is due, and the first pass
  ends it. A backup holds no wraps, so none is lost by that.
- [`FormerKeys` grows] → one entry per replacement or deletion, each behind a password.
- [The letters are only as good as the mail of the portal] → the state is in the settings answer and in the audit trail.

## Tests failing on the base

Taken by task 1.1 on 2026-12-22 on the merged base `093fbb49b5`, in four runs of `ASC.Files.Tests` (`_08_Privacy` split
into the external links, the recovery key and the rest, and `_07_Settings`): 1616 tests, 26 failed.

| Run | Tests | Failed |
|---|---|---|
| `_08_Privacy.RecoveryKey` | 390 | 0 |
| `_08_Privacy.ExternalLinks` | 171 | 1 |
| `_08_Privacy`, the rest | 615 | 21 |
| `_07_Settings` | 440 | 4 |

Two of them are the machine of the run: the listener of the webhooks could not open its address. The names and the first
message of each are kept with the developer, outside the repository. Task 8.1 compares by name: a failure that is not in
that list belongs to this change until shown otherwise.

## Migration Plan

Nothing stored is rewritten. The released client reads a disabled key as no key. Rolling the server back while a key is
disabled makes an older server of this branch read an unknown state; such a server was never released.

## Open Questions

None is left. Task 1.2 settled three with the client team on 2026-12-22, in the journal of the contract page, each as
this design assumed:

1. A key whose date has come and whose wraps are not deleted yet stays `disabled` with `deletesOn` in the past; there is no
   third state. The client tells it apart by the time.
2. `DELETE files/{fileId}/access/own` keeps answering 403 in an archived room, and the client offers no request there.
3. The names `words-checked`, `wordsCheckedOn` and `uncheckedFiles` stay. After the archive the developer
   renamed the route to `recoveryKey/phraseConfirmed`, the field to `phraseConfirmedOn` and the event to
   `RecoveryKeyPhraseConfirmed`; the texts of this change keep the first names, the spec of private-rooms has the new ones.

## Closing runs

### Wide runs (task 8.1)

On 2026-12-22 at `b7228531ca`, on portals the tests create without a key unless a test makes one. The four parts of
`ASC.Files.Tests` are those of "Tests failing on the base", compared by name.

| Run | Tests | Failed | Against the base |
|---|---|---|---|
| `_08_Privacy.RecoveryKey` | 440 | 0 | none on the base either |
| `_08_Privacy.ExternalLinks` | 171 | 1 | the same one |
| `_08_Privacy`, the rest | 615 | 21 | the same 21 |
| `_07_Settings` | 440 | 4 | the same four |
| `ASC.Web.Api.Billing.Tests`, whole | 587 | 7 | the same seven, from a run of their five classes at `093fbb49b5` |
| `ASC.Core.Common.Tests`, whole | 3605 | 1 | not run on the base |

The failure of the last row is `IntrospectionEndpointResolutionTests::RelativeEndpoint_IsResolvedAgainstTheAuthority`; no
commit of the stage touches that test or the method it calls. `ASC.Web.slnx` builds.

### Tests proven red (task 8.2)

`prove-red.sh` on 2026-12-22 at `7f58c1270f`, in two batches: red without the code named here, 16 of 16, each at the
assertion about that code, and green with it, 16 of 16. The last row ran alone, as without the date the pass ends every
disabled key.

| Test | What was taken away |
|---|---|
| `RecoveryRoomWrapsTests::AnEventThatCannotBeSaved_Is500_AndHandsNoWrapOut` | the wait for the stored event |
| `RecoveryWriteTests::AFileWithoutAWrap_Is404_AndTheEventNamesTheOtherFileAlone` | the condition on the wrap |
| `RecoveryKeyPasswordTests::WrongPasswordsFromSeveralAddresses_BlockTheCaller_AndNobodyElse` | the count by the caller alone |
| `RecoveryKeyFormerIdsTests::ALinkUnderAFormerId_IsRefused_AlsoAfterAnotherReplacementAndAVerification` | the former ids |
| `RecoveryKeyDisableTests::SomebodyElse_IsRefusedBeforeTheBody_AndTheKeyStaysActive` | the role check before the body |
| `RecoveryKeyDisableTests::ABatchWhileTheKeyIsDisabled_StoresTheOtherKeysAlone` | the lock shared with the batch |
| `RecoveryKeyEnableTests::TheAdministratorWhoDisabledTheKey_AndAUser_Are403` | the owner's check of enabling |
| `RecoveryKeyEnableTests::FromTheDateOfTheDeletionOn_Is409` | the check of the date |
| `RecoveryKeySettingsTests::ADisabledKey_IsDescribedToRecoveryAdministratorsAlone` | the short form of the key |
| `RecoveryKeyDeleteTests::AnActiveKey_AnotherId_NoId_AndAWrongPassword_AreRefused_AndNothingIsDeleted` | the check of the state |
| `RecoveryKeyDeleteTests::AListedAdministrator_IsRefused_AndSoIsAnonymous` | the owner's check of the deletion |
| `RecoveryKeyDeletionPassTests::OnItsDate_EveryWrapIsDeleted_AlsoInTheTrashAndTheArchive_WithTheAppOff` | the portal in the deletion |
| `RecoveryKeyCoverageTests::AdminOutsideTheRoom_Gets403_AndNoRoomIsNamed` | the role check of the summary |
| `RecoveryRoomRoutesAccessTests::TheMemberRoute_RefusesAnUnknown_AnOrdinary_AndAnArchivedRoom` | the refusal of an archived room |
| `RecoveryWriteTests::AUserRemovedDuringTheCall_KeepsNoKey_AndNothingIsRecorded` | the check after the write |
| `RecoveryKeyDeletionPassTests::ADayBefore_TheNoticeIsStored_AndTheKeyKeepsItsWraps_AndCanBeEnabled` | the date in the deletion |

### OpenAPI (task 8.3)

`files_2.0.json` was emitted from the code at `7f58c1270f` and compared with the committed one: no schema, property,
parameter or response code is removed. Two operations are gone from it, `files/@private` and `files/settings/external/private`;
they were renamed before the stage and are the same at `093fbb49b5`. The document is not committed.

### Joint runs (tasks 8.4 and 8.5)

On 2026-12-22 on one self-hosted stand on the developer's machine: the server of this branch at `4eef30462e`, Document
Server 10.0.5.65 (a test build with the encryption library), Mailpit, `files:recoveryKey:deletionDelay` 10 minutes and
`files:recoveryKey:deletionPeriod` 30 seconds. Run by the server session in the browser, without the client team, by users
made for the run: the portal owner, A and B (DocSpace admins), R and S (room admins), M and N (users). Letters were read in
Mailpit, socket events in the pages of the users, the stored entries in the database. Requests and screenshots of every step
are kept outside the repository and were given to the client team.

#### The released client (8.4): passed

The client of `release/v4.1.0` at `58803e89d22`. No request of either run names the recovery key.

1. A portal without a key: the owner created a room, uploaded two files, invited M and R and created a link with a
   password. M downloaded a file with the uploaded text. The owner then made R the owner of the room and left it.
2. The same portal while its key was disabled: R created a room, uploaded two files, invited N and S and created a link
   with a password. N downloaded a file with the uploaded text. R made S the owner and left; N opened the second file.
   No file got a wrap for the recovery key.

The results are those of the actions of the task: upload, invitation, link and owner change. What the new owner can open after
the former one left the room is not a part of them; it was put to the developer.

#### The acceptance (8.5): passed

The client of the paired branch at `1a420baf174`. The numbers are those of "Приёмка этапа" of the contract page; the order
of the run was 1–4, 8, 9, 7, 6, 11, 10, 5.

1. A disabled the key with A's password. The owner and B got the letter with the date, the owner alone the one that the
   deletion is near, as less than a day was left. `s:change-recovery-key` with `disabled` reached all five users whose pages
   were open. A file R uploaded afterwards got no wrap.
2. With the key disabled M, to whom A had handed the files before, A and R downloaded them with the uploaded text.
3. The owner enabled the key. The file of step 1 was counted as not prepared, 3 of 6; after "Prepare all files" and a visit
   of R it had a wrap, 4 of 6. The other two are files of run 1 of 8.4 and stayed so.
4. A disabled the key again and the owner deleted it. No wrap was left when the answer (204) had come, the audit event
   counts the 4 deleted ones, and M and R opened their files. A created a new key; R, M and S were shown both fingerprints,
   and after they trusted the new one their files got wraps for it.
5. On the portal restored in step 10 A disabled the key a third time at 13:53:29 (UTC), with the wrap of one file in it. The
   letter that the deletion is near went to the owner. At 14:03:49, 20 seconds after the date, the pass deleted the key and the
   wrap, with the system as the author of the event; the open tabs of A and of the owner changed to "no key" by themselves,
   and S opened the file. A then created a new key and checked its 24 words.
6. S archived a room. The tab marks it and offers no addition of a member. M started over with a new key pair, A handed M
   the 3 files, and M opened one. One wrap was spoiled in the database: the check named 1 file and its author, A deleted
   the wrap with A's password, and the owner got the letter. Back from the archive, the file got a wrap at the next visit of S.
7. A made S the owner of a room of R. S was no member, which the server refused with 400; the client led A through adding S and
   handing over 3 files, and back to the assignment. R stayed as a room manager and got both letters, the room called
   "Encrypted room". After the second room of R went to B the same way, the owner disabled R.
8. The owner made B a room admin and a DocSpace admin again. B was not on the list, and the coverage and the rooms
   answered B with 403.
9. A started over with a new key pair, could not open the files, handed the 3 files to themself and opened one.
10. A backup was made and restored on the pages of the settings. The key kept its id; the coverage was 0 of 8, and a file
    uploaded afterwards was prepared. The restore gives the users new ids, so the list of recovery administrators named nobody
    but the owner, who added A again. Key pairs are not in a backup: no member can prepare a file from before it again.
    The text of the tab, that access can be returned for the files members prepare again, holds for new files alone.
11. S opened a document in the editor, changed it and saved. The wrap made before the change (13:37:42) opens the version
    saved at 13:48:54: the check found all 6 wraps good. The entries of the file were not written again.

Besides the steps, the portal was given to B while the key was disabled: B got the letter to a new owner, with the date of the
deletion.

For the client team: the dialog of disabling shows a date 7 days ahead whatever `deletionDelay` is, while the tab shows the
date of the server afterwards; the text of the tab named in step 10; and why the client of S prepared the two files of run 2
of 8.4 at 13:47:26, at a visit of another room, and not at the visits before.

### Checks of the change (task 8.6)

On 2026-12-22, over the commit that writes this section: `openspec validate --all --strict` of version 2.3.0 passes, 38 of 38.
`api_test_coverage.py --spec private-rooms`: 66 operations, two not called, `getPrivateRoomsFolder` and `privateRoomLinks`, which are
not operations of this change. `scan.py --worktree` has one gate line: `release/v4.1.0` changed rules and review tooling after the
branch left it, so the base is brought in before the hand-over check.

### Final suites, after the hand-over check

On 2026-12-22 at `2644a433ff`, which holds the fixes of the hand-over check and the current `release/v4.1.0`. "Known defects" are
tests the repository marks `[Trait("Category", "Bug")]`; no test of the recovery key failed.

| Run | Tests | Failed | Known defects | The rest |
|---|---|---|---|---|
| `ASC.Core.Common.Tests`, whole | 3631 | 1 | 0 | the one of task 8.1 |
| `ASC.Notify.Tests`, whole | 5143 | 11 | 6 | 5 expect English text and got the language of the machine |
| `ASC.Files.Tests`, whole | 7367 | 80 | 63 | 9 of "Tests failing on the base", 4 the language, 2 the address, 2 named below |
| `ASC.People.Tests`: `_02_UserType`, `_03_UserStatus`, `_13_Groups` | 276 | 3 | 1 | 2 the language |
| `ASC.Web.Api.Tests`: `_02_Settings`, `_03_Authentication`, `_05_Security` | 1537 | 223 | 16 | 204 the address, 3 named below |
| `ASC.Web.Api.Billing.Tests`: `RecoveryKey` | 14 | 0 | 0 | none |

- The language: the 11 tests pass with `LANG=en_US.UTF-8`.
- The address: the webhook receiver of the tests cannot listen on its address on this machine, so these tests did not run their
  assertions.
- `FolderHistoryReportTerminateTests::Terminate_RightAfterStart_EndsCanceledWithoutResultOrCompletedWithResult`, the two failed
  tests of `StorageUpdateTests` and the one of `AccessToDevToolsAffectsApiKeyUpdateTests` pass when run again apart from the rest.
- `SocketFolderEventsTests::DeleteRecent_WithAFolderId_DoesNotTakeTheFolderOffItsParentList` fails again; its comment says it is
  red until a decision is made. The branch changes neither the test nor the two methods it reaches.

`prove-red.sh --patch` on the same commit: `RecoveryAdminsEventTests::ADemotedAdministrator_LeavesTheList_AndTheOthersGetTheEvent_WithoutARead`
is red without the event of a demotion and green with it.

## Hand-over

Written by task 8.3 from the code at `b7228531ca`. It gives what differs from "Hand-over" of the archived change
`2026-12-22-private-rooms-recovery-key-succession`; whatever is not named here is as described there, "key checks",
"room checks" and "password" included.

### Limits

| Limit | Value |
|---|---|
| Life of a disabled key | `files:recoveryKey:deletionDelay`, 7 days by default, 1 minute to 365 days |
| Period of the background pass | `files:recoveryKey:deletionPeriod`, 1 minute by default, 5 seconds to 1 hour |
| Letter about the near deletion | `RecoveryKeySettings.DeletionNotice` = 24 hours |
| Rooms per page of `getRecoveryKeyCoverage` | `GetRecoveryKeyCoverageRequestDto.MaxCount` = 100 |

### Refusals, in their order

- `disableRecoveryKey`: not self-hosted 403, not owner nor recovery administrator 403, no `id` 400, password, then under
  the lock the role again 403, no key 404, another `id` 409, a key already disabled 409.
- `enableRecoveryKey`: the same order for the portal owner alone; an active key 409, a key whose `deletesOn` has come 409.
- `deleteRecoveryKey`: the same order for the portal owner alone; an active key 409.
- `setRecoveryKeyWordsChecked`: not self-hosted 403, not owner nor recovery administrator 403, no active key 404, no `id`
  400, then under the lock the role again 403, another `id` or a key disabled in the meantime 409. No password.
- `replaceRecoveryKey`: under the lock a disabled key 409, also for the public key it has.
- `getRecoveryKeyCoverage`: paging 400, key checks; a recovery administrator reads it as the owner does.
- `setRecoveryRoomOwner`: key checks, room checks with an archived room taken, then under the lock of the room: the present
  owner, active, answers 200 and changes nothing; no role or no active account 400, a guest or a user 403, no personal key
  403, a file with a wrap whose key the user holds for no current pair 409. The 422 for an active owner is gone.
- An archived room is taken by every room route of the recovery key but `addRecoveryRoomMember`, which answers 403.
- `setRecoveryAccess`: an item whose file has no wrap for the key gets `error` 404; every stored item gets `error` 403 when
  the user no longer reads the room after the write.
- `getRecoveryKeyRoomWraps`: 500 when the audit event cannot be stored; no page is handed out.

### What a mock has to mirror

- The state is read from `recoveryKey` of the settings: `state`, and for recovery administrators alone `disabledBy`,
  `disabledOn`, `deletesOn`, `wordsCheckedOn`. After a deletion there is no `recoveryKey`.
- A disabled key takes no wrap and gives none: the routes with key checks answer 404. It can be disabled, enabled and
  deleted while the private rooms app is off.
- `DELETE privacyroom/recoveryKey` answers 204 without a body when no wrap is left. After a 500 the key stays `disabled` with
  `deletesOn` in the past: enabling answers 409, a repeated deletion finishes it, and so does the pass.
- Disabling, enabling, deleting and the word check send `s:change-recovery-key` with the `id`; there is no new event. A
  deletion sends it with the state `disabled`, so the settings have to be read again.
- Wrong passwords are counted per caller, whatever address they come from; the types of the two refusals are unchanged.
- `uncheckedFiles` is always present, in the summary, its rooms and the list. Before the first verification it equals the
  number of files with a wrap.
- An item of `POST files/access/own` has `viewUrl` when it has `fileKeys`.
