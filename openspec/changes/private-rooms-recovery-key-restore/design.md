# Design

## Context

See proposal.md for the motivation. This is part 3a of the recovery key plan, "restore". Stages 1 and 2 are archived
as `openspec/changes/archive/2026-12-12-private-rooms-recovery-key-recipient` and
`openspec/changes/archive/2026-12-14-private-rooms-recovery-key-coverage`; their decisions stand unless a decision
below names the one it replaces. Both teams work from a contract draft of stage 3a. It is a proposal: where the code
called for another shape, the decision below says so, and "Differences from the contract draft" lists them. Once a
shape is in this branch, the code is the contract.

Found with CodeGraph (index synced 2026-12-14, before the merge of task 1.1). Checked again on 2026-12-15 (task 1.1):
the branch holds `release/v4.1.0` up to `ffdeed320f` (merge `f34f968a85`), and that merge changed none of the files of
the symbols below (it changed billing, payments and DNS settings only), so every statement holds as written:

- `FileDao.SetFileKey` deletes the rows of the named recipients of a file and inserts the sent ones in one
  transaction. Its one caller is `FileStorageService.SetEncryptionInfoAsync`; the callers of that are the two
  controller actions `FilesController.SetEncryptionInfoAsync` and `FilesControllerCommon.SetEncryptionInfoBatch`. No
  other code of the server writes a file key row, besides `FileDao.AddFileKeyIfAbsentAsync` for the recovery key.
- `FileStorageService.SetEncryptionInfoAsync` admits a caller who reads the file and for whom
  `FileSecurity.CanCreateAsync` holds on the room, takes the entry of the recovery key out, and accepts each other
  entry whose recipient reads the file (`FileSecurity.CanReadAsync(file, userId)`) or is a link that covers it
  (`GetCoveringLinksAsync`). It records `MessageAction.FileKeysSet` through `FilesMessageService.SendAsync`, which
  is what puts the write into the history of the file.
- `AccessRequestDto.Keys` has no limit of its length and `AccessRequestKeyDto.PrivateKeyEnc` none of its size.
  `FilesControllerCommon.BatchItemKeysLimit` (500) limits an item of the batch only. `PublicKeyId` of a row
  (`DbFileKeys.PublicKeyId`, a GUID) is stored as sent.
- `FileSharing.CanSetAccessAsync` is the right to change the access of a room: it refuses a guest and otherwise
  follows `FileSecurity.CanEditAccessAsync`. `EncryptionKeyPairDtoHelper.DemandRoomAccessManagerAsync` demands it
  for `getRoomMissingFileKeys`.
- The key set of any user is read with `EncryptionLoginProvider.GetKeysAsync(userId)`;
  `EncryptionKeyPairDtoHelper.ParseKeyIds` gives its ids, the all-zero id for a pair stored in the old format.
  `ReplaceKeyPairAsync` overwrites a pair under its id; `CreateKeyPairAsync` adds a pair under a new id.
- `FileDao.GetFilesWithoutKeyOfAsync` (`FilesWithoutKeyOfAsync`) pages the encrypted current files of a room by file
  id through the folder tree and the key of the file keys table. `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync`
  has four callers (`GetLinkFilesWithoutKeyAsync`, `GetMissingFileKeysAsync`, `ChangeOwnerAsync`,
  `DemandPrivateRoomsCanPassToAsync`) and loads the files of the room.
- `FolderDao.GetPrivateRoomIdsWithMemberAsync` lists the private rooms a user is a member of;
  `PrivateRoomAccountHelper.GetOwnedPrivateRoomIdsAsync` those the user owns.
- `RecoveryKeyManager.CreateAsync`, `ReplaceAsync` and `StoreWrapIfCurrentAsync` release the lock
  `{tenant}_recovery_key` in a `finally`; `CreateAsync` and `ReplaceAsync` send the audit record and the event after
  it, and the controllers call `RecordWrapsStored` after the write returned. `ReplaceAsync` answers 409 when
  `FileDao.AnyFileKeyOfUserAsync` finds any row under the id of the key.
- `RecoveryKeyManager.GetCoverageAsync` demands the owner and the key and reads `PrivateRoomsCoverageAsync`, which
  counts the files inside private rooms of Rooms and of the archive. It does not ask `PrivateRoomsGate`.
- `PrivateRoomsGate.IsEnabledAsync` is the switch of the `e2e-rooms` app; `FoldersController.GetPrivateRoomsFolder`
  answers 404 while it is off.
- `FileStorageService.DeletePersonalDataAsync` deletes the file keys of a user and calls
  `RecoveryKeyManager.DeletePinAsync`, on every installation.
- `RecoveryKeySettings.ReadStoredAsync` reads the portal's record past the cache through
  `SettingsManager.LoadForUsersAsync` with the empty user id.
- `FileSecurity.IsDocSpaceAdministratorAsync(userId)` is true for a member of the admin group and for a product
  administrator of Files. The portal owner is `Tenant.OwnerId` (`RecoveryKeyManager.DemandOwner`).
- `QuotaSocketManager.ChangeRecoveryKeyPinAsync` sends an event to the connections of one user.
- Password: the sign-in checks a password hash with `UserManager.GetUsersByPasswordHashAsync` behind
  `BruteForceLoginManager.AttemptAsync` (`AuthenticationController.GetUserAsync`); the other caller of the hash check
  is `SecurityContext.DemandNewPasswordHashAsync`, which refuses a reused password. Actions of the owner such as the
  change of the portal owner are confirmed by a link sent by e-mail (`ConfirmType`, `ConfirmAuthHandler`). No route
  asks a signed-in caller for the password again, and no session records when the password was last confirmed.

Found in `../client` with CodeGraph, for the flows of decision 3: `setFileEncryptionKeys` is called by
`writeOwnEntry`, `writeRecoveryKeyEntry` and `fanOutToRoom` (upload), `wrapFilesForMembers`,
`backfillEncryptedFilesForRoomMembers` and `wrapFilesForLink`; `setFileEncryptionKeysBatch` by `coverBatch`. The
editor package calls neither.

Existing behaviour the design relies on, capability `private-rooms`:

- "Issuing file keys": the caller's checks, `skippedUserIds`, the record in the history of the file. The replacement
  rule adds a decision per entry after them.
- "Leaving a private room revokes file keys", "Disabling a user deletes their file keys": a member who comes back has
  no stored key, so the keys written for them are first keys.
- "Creating an encryption key", "Rotating an encryption key", "Deleting an encryption key": a user who starts over
  holds a pair under a new id; the stored file keys still name the former id.
- "Links of an item of a private room belong to those who manage the room's links": the wrap of a link is written by
  a caller who manages the room.
- "The recovery key is a recipient of file keys", "A wrap for the recovery key has a fixed format": a wrap is a row
  under the id of the key; the recovery routes read these rows.
- "Coverage of the portal by the recovery key": the route that goes to the data access itself and checks its caller
  itself; the recovery routes follow it.
- "Private entries answer as missing while the app is off", "The section's own endpoint": the answer of a private
  room while the app is off is 404.
- "Titles in the audit trail": the new events name a room by its id.
- "The recovery key exists only on a self-hosted installation": every new route repeats its check.

Capability `history-and-audit`: "What the audit trail records" covers the new actions.

## Goals / Non-Goals

**Goals:**

- A portal that never creates a recovery key answers every existing route as before, except the replacement rule and
  the limits of the file key writes.
- No schema change: no table, column or index.
- A recovery administrator needs no membership: each recovery route checks its own caller, and `FileSecurity` gets no
  new case.
- A recovery can stop anywhere and go on: what is left is read from the server.
- Every released flow that writes a key for another recipient keeps working under the replacement rule.

**Non-Goals:**

- Part 3b: reading a file's header for recovery, deleting wraps of the key, a successor, rooms without an owner, the
  verification of wraps.
- Checking the format of a member's `privateKeyEnc`: released clients write formats of their own.
- A second key that signs what the organization issues: the recovery key is the sender of the keys it writes.
- Changing `getRoomMissingFileKeys` or `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync`.
- A report of the files whose key of the caller was issued by the organization. The client rewrites such a key when
  the user opens the file; rewriting the others belongs to the stage that replaces a key that has wraps (stage 4).
- A recovery key on SaaS.

## Decisions

### Follow-ups of stages 1 and 2

1. **A stored change is recorded, whatever the lock does afterwards.** In the creation, the replacement and the write
   of a wrap, a failure to release the lock after the change was saved is logged and not thrown: the call answers as
   stored, records its audit event and sends its socket event. A failure before the save keeps its answer. The order
   save, record, announce, release goes into one helper that takes the steps as delegates, so a unit test can make
   the release fail. Task 1.3 first confirms through CodeGraph that a lock that was not released ends by itself
   (`IDistributedLockProvider`); if it does not, the release failure is thrown after the record instead.
   Confirmed on 2026-12-15 (task 1.3): `RedisFairLockHandle.DisposeAsync` stops the timer that extends the lock
   before it runs the release script, so a lock whose release fails keeps its key in Redis no longer than the
   lock's expiry (`core:lock:expiry`, 30 seconds by default in `RedisLockOptionsBuilder`); the in-memory provider releases with
   `SemaphoreSlim.Release`. The helper is `RecoveryKeyChangeOrder.RunAsync`; a failed release is logged as
   `WarningRecoveryKeyLockReleaseFailed`, after a failed change too, where the change's own exception is thrown.
2. **The pin record goes with its user on a self-hosted installation only.** `DeletePersonalDataAsync` calls
   `DeletePinAsync` only there; elsewhere no pin record exists and none is read or written.
3. **A recipient is named once.** `SetEncryptionInfoAsync` refuses with 400 a request whose `keys` name one `userId`
   twice, before anything is stored; the recovery key's id is no exception.
4. **The replacement looks at the files the summary counts.** `ReplaceAsync` answers 409 when an encrypted current
   file inside a private room of Rooms or of the archive holds a row under the current id, the set
   `PrivateRoomsCoverageAsync` counts. When none does, it deletes every row left under the current id under the lock
   (`FileDao.DeleteFileKeysAsync(Guid)`) and saves the new key, so "No wrap stays under the id of a replaced key"
   holds for every file. Found on 2026-12-15 (task 1.6): a file deleted from a private room skips the Trash
   (`FileDao.UseTrashForRemove` is false for an encrypted file under the Rooms root), and `FileDao.DeleteFilesAsync`
   deletes its file keys with it, so it leaves no wrap. A subfolder of a private room deleted without `immediately`
   leaves the room with its files, which the summary then no longer counts, and their wraps stay: the case
   `RecoveryKeyReplaceTests.cs::AWrapOfAFileOutsideTheRooms_DoesNotStopTheReplacement_AndIsDeleted` sets up. The deletion and the save are
   not one transaction: when the save fails, the call answers 500, the former key stays and nothing is recorded, while the
   rows already deleted stay deleted. They are the rows a successful replacement deletes too, and the next call
   replaces the key (`RecoveryKeyReplaceTests.cs::AFailedSave_KeepsTheFormerKey_RecordsNothing_AndTheNextCallReplaces`). The check
   reuses `GetPrivateRoomsCoverageAsync`, so `AnyFileKeyOfUserAsync` lost its last caller and was deleted. Alternative: the summary names such files; refused, a file outside a room has no room to be listed under.
5. **The summary follows the app.** `GetCoverageAsync` answers 404 while `PrivateRoomsGate.IsEnabledAsync` is false,
   after the owner check and before the key is read, as `getPrivateRoomsFolder` answers.
6. **The missing tests of stages 1 and 2** (task 1.8) are added to their existing classes and change no requirement.

### The replacement rule of file keys

7. **The rule is one pure function.** `FileKeyReplaceRule.MayReplace(callerId, recipientId, storedPublicKeyId,
   recipientKeyIds, callerManagesRoom)` is true when the recipient is the caller, when the caller manages the room, or
   when `storedPublicKeyId` is not among `recipientKeyIds`. It has no I/O and a unit test.
   - *The caller manages the room* is `FileSharing.CanSetAccessAsync(room)`: the right `getRoomMissingFileKeys`
     demands, which the owner and the managers of the room hold and a guest never does. For a file without a room it
     is false.
   - *The current set of the recipient* is `ParseKeyIds(EncryptionLoginProvider.GetKeysAsync(recipientId))`. For a
     link it is the id of the link itself, which the client sends as `publicKeyId`.
   - Ids are GUIDs, so their comparison knows no letter case.
8. **The write decides per entry, and a kept row is kept by the store.** After its existing checks,
   `SetEncryptionInfoAsync` reads the stored rows of the named recipients of the file in one query. An entry with no
   stored row is a first key: it is inserted with an insert that keeps a row that appeared meanwhile (the way
   `AddFileKeyIfAbsentAsync` writes the wrap of the recovery key, for many rows in one statement), unless the rule
   would let the caller replace it anyway. An entry with a stored row is replaced through `SetFileKey` when the rule
   allows it. Every other entry is not stored and its recipient goes to `refusedUserIds`; an insert that found a row
   goes there too. The manager check and the key sets are read only when a stored row of another recipient is found.
9. **A refusal of an entry is a list in the answer, not a status.** `FileKeysWrittenDto` and the batch item get
   `refusedUserIds`. The single route has no error per entry, and a 403 for the call would drop the caller's own key
   and the legitimate entries sent with it. Alternatives: `skippedUserIds`, refused: it means that the recipient
   cannot read the file, and a released client then shows the member as waiting for access.
   `alreadyWrittenUserIds`, refused: it is the list of the recovery key, and it would hide a refusal.
   `FileKeysSet` names the recipients that were stored, as before.
10. **Limits of the write.** `privateKeyEnc` of an entry for a user or a link holds at most 4096 characters on both
    routes. `setEncryptionInfo` has no limit of entries: a released client writes every recipient of a room in one
    call, and a limit would refuse its writes in a room of more recipients on every portal (dropped by the developer on
    2026-12-16, after the client team found it). An item of the batch keeps its 500 entries. More answers 400 for the call, `error` 400 for an item. Agreed
    with the client team on 2026-12-15 (task 1.2): a released client writes every wrap at 102 bytes, 136 characters
    of base64, so 4096 holds more than four times the longest value. Nothing else of a member's value is checked.
    The rule of decision 7 and these limits apply on every installation, SaaS included; the developer decided so on
    2026-12-16, and a later change refines them for SaaS.

#### Flows that write a key for somebody else

Every flow re-sends the caller's own keys of the file with the new ones (`getEncryptionInfo` returns the caller's own
keys only), which the rule always allows.

| Flow (client symbol) | What it writes for others | Under the rule |
| --- | --- | --- |
| Upload (`uploadEncryptedFile`, `fanOutToRoom`) | keys of every member and covering link, for a file created by the upload | first keys: inserted |
| Invitation (`rewrapForInvitedMembers`, `wrapFilesForMembers`) | keys of the invited members | first keys; the inviter manages the room |
| Retry of a pending access (`retryPendingAccess`) | keys a member still lacks | first keys; the caller manages the room |
| Member backfill (`maybeBackfillEncryptedRoomImpl`, `backfillEncryptedFilesForRoomMembers`) | with the report of missing keys: the keys the report names; without it: a key for every member | first keys are inserted; a stored key is replaced for a manager and kept, named in `refusedUserIds`, for anybody else |
| Re-wrap for a member with a new key pair | a key that replaces one made for the former pair | allowed for any caller who may add content: the stored `publicKeyId` is not in the current set |
| Link creation (`createPrivateItemLink`, `wrapFilesForLink`) | the wrap of the new link | first key; the caller manages the room's links |
| Owner change (`prepareNewOwner`, `rewrapMissingFilesForMember`) | the keys the new owner lacks | first keys; the caller manages the room |
| Coverage (`coverBatch`, `writeRecoveryKeyEntry`) | the wrap of the recovery key | written once, as before; not under this rule |
| Recovery (decision 17) | the user's keys, by a recovery administrator | its own route and checks; not under this rule |

Two cases end differently than before and are accepted: a caller who is not a manager and sends a key for a member
whose stored key names a pair of the current set gets the member in `refusedUserIds`; and a pair replaced in place
under its id (`ReplaceKeyPairAsync`) reads as current, so its owner, the room's owner or a manager re-wraps for it.
The web client replaces a pair in place in its passphrase flows (`updateEncryptionKeys`) and starts over with a pair
under a new id.

### The list of recovery administrators

11. **The list is a settings record of the portal.** One record with the ids, read past the cache as
    `RecoveryKeySettings.ReadStoredAsync` reads the key, saved under the lock of the key. The portal owner is not
    stored. `PUT privacyroom/recoveryKey/admins` takes the whole list, 0 to 100 ids, and stores each id once; the
    owner's own id is left out. An id that is no active DocSpace admin (`FileSecurity.IsDocSpaceAdministratorAsync`,
    status active) refuses the call with 400. Both routes answer 404 without a key in `state` `active`: the list
    belongs to a key. They do not depend on the `e2e-rooms` app, as the creation of the key does not.
12. **Being a recovery administrator is decided at every call.** The caller is the portal owner, or is in the stored
    list and is an active DocSpace admin now. The stored list drops an id that fails this when the list is next read
    or saved by a route, and at once where the files product already learns of the change: the deletion of the
    account (`DeletePersonalDataAsync`) and its disabling (`PrivateRoomAccountHelper`, where the file keys of a
    disabled user are revoked). Removal is final: a user promoted again later is added again by the owner (decided by
    the plan owner on 2026-12-14). `getFilesSettings` reads the list too (decision 22), so the read that removes an
    id is frequent. The paths, found through CodeGraph (task 4.3):
    - disabling: every way saves the account through `UserManager.UpdateUserInfoAsync`, which publishes
      `UserDisabledIntegrationEvent`; the Files worker and the People actions (`UpdateUserStatus`, `UpdateMember`,
      `DeleteProfile`) call `PrivateRoomAccountHelper.RevokeFileKeysOfDisabledAsync`, which drops the id
      (`RecoveryKeyManager.DropAdminAsync`). The same call drops a user made a guest (`LeavePrivateRoomsAsync`);
    - deletion: `FileStorageService.DeletePersonalDataAsync` drops the id; an account is disabled before it is
      deleted, so it is usually gone by then;
    - demotion, which the files product does not see: `UserManagerWrapper.UpdateUserTypeAsync` and
      `UpdateUserTypeProgressItem` (a type change), `WebItemSecurity.SetProductAdministrator` (the administrator of
      the files product), and the LDAP synchronization (`LdapOperationJob.TakeUsersRightsAsync`,
      `LdapUserImporter.TrySyncUserGroupMembership`). The id is dropped at the next read or save of the list. Until
      then it holds no right, since every call checks the role; a promotion before that read keeps the id listed.
13. **The list is announced and recorded.** A change records `RecoveryKeyAdminsChanged` with the caller, the ids of
    the new list and the removed ids, and sends `s:change-recovery-key-admins` without a payload to the connections
    of the portal owner and of each user of the former or the new list, who all may read it (`QuotaSocketManager`, as
    the pin event), awaited, its failure logged. A `PUT` that changes nothing records and sends nothing. The same
    event, without a record, follows when a disabled account is taken off the list and when a read takes off ids
    that are no recovery administrators now; that read logs a failure of the save and still answers.

### Password confirmation

14. **The owner's password hash travels with the request** (decided by the plan owner on 2026-12-14; the server had
    no confirmation of a signed-in caller's password to reuse). `POST` and `PUT privacyroom/recoveryKey` take
    `passwordHash` next to `publicKey`, in the form the sign-in takes it. It is checked with
    `UserManager.GetUsersByPasswordHashAsync(tenant, ownerId, passwordHash)`, whose login may be the id of the
    account (`EFUserService.GetUserByPasswordHashAsync`), and its outcome goes through
    `BruteForceLoginManager.AttemptAsync` under the owner's id as the login, so the attempts are counted and blocked
    with the limits of the sign-in, on a count of their own: the owner's id and the caller's address, not the email
    the sign-in counts under. Order of refusals: 401 not signed in; 403 not self-hosted or not the portal owner; 400
    `publicKey` of another shape or exchange, or `passwordHash` missing or empty; 403 too many attempts, then 403 a wrong password; then the answers the routes had: 409 for a second
    key; 404, 200 for the current `publicKey` and 409 for the replacement. The password is checked before the store
    is read, so the answer for the current `publicKey` needs it too.
    - `AttemptAsync` throws `AuthenticationException` for no user, which the API answers as 401
      (`ResponseWrapper`); the routes turn it into a 403 of their own, since the caller is signed in and stays so.
      `BruteForceCredentialException` keeps its 403.
    - Confirmed in task 3.1 (2026-12-16): every account holds a password in its security record. One created
      through a directory gets a generated one (`LdapUserManager.TryAddLDAPUser`, `LdapUtils.GeneratePassword`),
      one created through a single sign-on as well (`SsoHandlerService.AddUserAsync`,
      `UserManagerWrapper.GeneratePassword`). So no read tells an owner without a password apart, and the 422 of the
      first draft is dropped (decided by the developer on 2026-12-16). Such an owner gets 403 for a wrong password
      until they set a password of the portal (`PUT people/{userId}/password`, which refuses no such account).
    - `AttemptAsync` without a captcha answer counts the attempt and refuses with `BruteForceCredentialException`
      once the attempts of `LoginSettings` are spent; an accepted attempt is taken off the count
      (`BruteForceLoginManager.AttemptAsync`, `CheckRecaptchaAsync`).

### The recovery routes

15. **The checks of every recovery route, in this order.** A query value out of range 400; not self-hosted 403; the
    caller is no recovery administrator 403; the `e2e-rooms` app off 404; no key in `state` `active` 404; `userId`
    names no active account 404. With a room: no such room 404; not a private room 400; archived 403; the user does
    not read it (`FileSecurity.CanReadAsync(room, userId)`) 403. The routes live in the recovery key manager, go to
    the data access as the coverage summary does, and call no `FileSecurity` check for the caller.
16. **A file to recover is a query.** An encrypted current file of the room, at any depth, for which the
    user holds no row whose `PublicKeyId` is in the user's current set; the set is read once per call and passed as
    a parameter. The list of a room adds "and a row under the current id of the recovery key", pages after a file id
    and reads one row more than `count`, as `FilesWithoutKeyOfAsync` does. A stored row of a member whose
    `PublicKeyId` was never the id of a pair counts as not current: its file is issued again.
17. **Wraps and the write go room by room.** `POST .../rooms/{roomId}/wraps` and `PUT .../rooms/{roomId}/access`
    carry the room in the address. The room and the user's right in it are checked once per call, each file by one
    query for "an encrypted current file of this room", and the audit event names one room. This replaces the
    contract's routes without a room. A wrap is handed out only for a file the user still needs recovered, and the
    write stores a key only for such a file (409 for the item otherwise), so a repeated call does no harm.
18. **The write of recovery.** An item is `{ fileId, publicKeyId, privateKeyEnc }`; `publicKeyId` must be in the
    user's current set and `privateKeyEnc` within the size of decision 10. The row of the user is written with
    `SetFileKey`. The answer has one item per file in the order sent, with `error` as the batch write gives it:
    400, 404, 409, and 500 for a failure of the store. The replacement rule is not asked: the route has its own
    caller.
19. **Audit only.** `RecoveryKeyWrapsIssued` and `RecoveryKeyAccessRestored`, one per call that handed out or stored
    something, through `MessageService` with the caller, the user, the room id, the number of files and their ids;
    the target is the user. Neither goes through `FilesMessageService`, so no history of a file or a room gets an
    entry, and `FileKeysSet` is not recorded.
20. **Self-hosted only, checked in each new route.** The seven routes answer 403 when the installation is not
    self-hosted.
21. **Proposed operationIds**: `getRecoveryKeyAdmins`, `setRecoveryKeyAdmins`, `getRecoveryRooms`,
    `getRecoveryFiles`, `getRecoveryWraps`, `getRecoveryUserKeys`, `setRecoveryAccess`. Fixed when the shapes land
    (group 2).
22. **`isRecoveryAdmin` in the settings answer.** `RecoveryKeyDto`, the `recoveryKey` object of `getFilesSettings`,
    gets the optional boolean `isRecoveryAdmin`: true for the portal owner and for a listed active DocSpace admin,
    absent for anybody else. `FilesSettingsDtoConverter.Get` builds the answer for each request in a scoped service
    that already reads the caller (`AuthContext`) and the key; the answer itself is not cached, so a field per
    caller is safe. The list is read as the key is read there, from the cached record, and has the window of
    "Another instance learns of a new recovery key within its cache time"; the routes decide from the store. The
    answers of `POST` and `PUT privacyroom/recoveryKey` are the same object and carry `true`.

How the modified requirements stay consistent for existing data:

- "Issuing file keys": no stored row is rewritten. A row written by a released client keeps the `publicKeyId` it was
  sent with; the rule reads it as it is.
- "The portal owner replaces a recovery key that has no wraps": wraps of files outside the private rooms are deleted
  only by a replacement that answers 200.
- "Coverage of the portal by the recovery key", "The pin record is deleted with its user": no stored row changes its
  form; a pin record on SaaS does not exist.
- "Membership decides who sees a private room": no listing changes; the titles are those the rooms already have.
- "The portal owner creates the recovery key": a key created before this change stays as it is; the password is asked
  of new calls only.
- "The recovery key is reported with the file settings": the three fields of stage 1 are reported as before.

## Differences from the contract draft

- Replacement rule of file keys: the refusal of an entry is the list `refusedUserIds` with 200, not a 403
  (decision 9), and a first key is written with an insert that keeps a row stored meanwhile (decision 8).
- Replacement of the recovery key: the first of the two variants, plus the deletion of the wraps left under the
  former id (decision 4).
- Recovery routes 3 and 5 name the room in the address, and wraps are handed out only for files that still need
  recovery (decision 17). The write answers 409 for a file that needs none.
- The list routes answer 404 without a key (decision 11).
- Password: no existing mechanism fitted; the plan owner chose the hash in the request (decision 14).
- `isRecoveryAdmin` in the settings answer (decision 22), asked for by the client team.

## Risks / Trade-offs

- [The replacement rule changes a released route on SaaS] → every flow of the released client is listed above with
  its outcome; the closing group runs the client of `release/v4.1.0` against the branch (task 6.4).
- [The write reads the stored rows of the named recipients on every call] → one query by the key of the file keys
  table; the manager check and the key sets are read only when another recipient's row exists, which an upload never
  meets. The key sets of all such recipients of a file are read in one query.
- [A stored key is replaced by a delete and an insert, not on the condition that the row read before is still
  there] → a key written for a current pair in the moment between the read and the write of another caller can be
  replaced; the member's client issues it again. Kept so by the developer on 2026-12-17, for the member write and the
  recovery write alike.
- [A replacement of the recovery key deletes the wraps of files the coverage does not count, a file of a private
  room in the trash included] → such a file restored from the trash has no wrap until a member issues its keys again.
  Kept so by the developer on 2026-12-17.
- [First keys of a caller who is not a manager are written by an insert of their own] → one statement for the call;
  measured with the upload of task 1.10.

  Measured on 2026-12-15 with `FileKeysReplaceRuleTests.cs::AnUploadForTenMembers_StoresEveryFirstKey` (the room's
  owner writes the keys of ten members and their own), through the general query log of the test database, one run;
  the measurement code was not committed. The write added one SELECT of the stored rows of the named recipients. The
  ten first keys were written by one INSERT, and the test reads all ten back. The owner's own key went through the
  existing replacement: a transaction with one DELETE and one INSERT. No key set and no manager check were read,
  since no other recipient's row was stored. The reads of the recipients' accounts and rights before the write are
  as before and were not counted.
- [`publicKeyId` of rows written by old clients may be any value] → such a row reads as not current: any caller who
  may add content replaces it, and recovery issues the file again.
- [A recovery administrator learns titles of rooms they are not a member of] → decided by the plan owner; only for
  rooms of the named user that have files to recover.
- [A recovery fills the audit trail] → one event per call of at most 200 files.
- [The list of rooms counts files per room on each call] → recovery administrators only, one user at a time; paged in
  memory as the coverage summary is.
- [The lock release failure cannot be made on the integration stack] → the unit test of decision 1.
- [The Document Server writes file keys through its own library, which this change cannot read] → the joint editor
  check of the closing group (task 6.5) saves a file as a member who is not a manager.

## Tests failing on the base

Task 1.1, run on 2026-12-15 at 3a4b4c748d (the merged base f34f968a85 with the proposal only, no code of this stage),
`dotnet test products/ASC.Files/Tests/ASC.Files.Tests.csproj -- --filter-namespace "*_08_Privacy*" --filter-namespace
"*_07_Settings*"` in one run: 1 339 tests, 1 292 passed, 47 failed. Among the messages: a connection to
`host.docker.internal` timed out, the webhook probe got no answer, a background operation ran past the deadline of
its test; no failure was looked into further. A task of this stage compares its failures with this list
and does not rerun these to confirm them; the closing runs of group 6 compare against it too.

- `_07_Settings.Quota.QuotaEnforcementTests`: `MoveFile_IntoAnotherAccountsFullMyDocuments_IsRefusedAndLeavesItsQuota`, `MoveFile_IntoRoomWithoutRoomForIt_IsRefusedWithoutOverrun`, `UpdateRoomsQuota_AbovePortalQuota_Returns400`
- `_07_Settings.Quota.RoomQuotaChangeTests`: `UpdateRoomsQuota_ArchivedRoom_ReturnsForbidden`
- `_07_Settings.Quota.RoomQuotaResetTests`: `ResetRoomQuota_ArchivedRoom_ReturnsForbidden`
- `_08_Privacy.ExternalLinks.PrivateLinkCleanupTests`: `DeleteFile_DeletesTheKeyMaterialOfItsLinks`, `DeleteFolder_DeletesTheKeyMaterialOfItsLinksAndOfItsFilesLinks`, `DeleteRoom_DeletesTheKeyMaterialOfItsLinks`
- `_08_Privacy.ExternalLinks.PrivateLinkCountTests`: `InAnArchivedRoom_AFileKeepsReportingItsLinks`
- `_08_Privacy.ExternalLinks.PrivateLinkEventTests`: `ADocSpaceAdminOutsideTheRoom_GetsNoWebhookAboutTheFileOrItsLink`
- `_08_Privacy.ExternalLinks.PrivateLinkGateTests`: `AnArchivedRoom_ShutsItsLinks_AndTheRestoreOpensThem`
- `_08_Privacy.PrivateRoomBulkDownloadTests`: `AFolder_ComesBackAsAnArchiveOfItsFilesOnly`, `AMembersArchiveOfTheRoom_HoldsTheSameFiles`, `ASingleFile_ComesBackAsItself`, `AWholeRoom_ComesBackWithItsFolderStructure`, `SeveralFiles_ComeBackInOneArchiveWithTheirBytes`
- `_08_Privacy.PrivateRoomCopyMoveTests`: `MovingAFileIntoAFolderOfTheSamePrivateRoom_Succeeds_AndKeepsItsFileKey`
- `_08_Privacy.PrivateRoomCreateTests`: `CreateRoom_PrivateUnsupportedType_RaisesNoRoomCreatedWebhook`
- `_08_Privacy.PrivateRoomDisableTests`: `TheAnnouncement_DeletesTheFileKeysOfATerminatedOrRemovedAccount_AndNotOfOneActiveAgain`
- `_08_Privacy.PrivateRoomDownloadTests`: `APermanentlyDeletedFile_IsNoLongerServed`
- `_08_Privacy.PrivateRoomFileKeysMembershipTests`: `FileOfAnArchivedPrivateRoom_CanBeReadButNoKeyCanBeIssued`
- `_08_Privacy.PrivateRoomFileKeysTests`: `Missing_ArchivedRoom_IsRefused`
- `_08_Privacy.PrivateRoomForbiddenOperationsTests`: `ABatchThatIncludesAPrivateFile_IsRefusedAsAWhole_AndCopiesOrMovesNoPrivateFile`
- `_08_Privacy.PrivateRoomGuestDemotionTests`: `OwnerOfAnArchivedPrivateRoom_IsRefusedBeforeAnythingChanges`
- `_08_Privacy.PrivateRoomInviteTests`: `InvitingTheOwnersOwnId_DoesNotListTheOwnerTwice`
- `_08_Privacy.PrivateRoomLeaveAndClearTests`: `AnArchivedRoom_TakesNoMembershipChange_AndLeavingItIsANoOp`, `AnArchivedRoom_TakesNoMembershipChange_AndLeavingItIsANoOp`
- `_08_Privacy.PrivateRoomMemberChangesTests`: `TheSameInvitationRemovalLeaveAndRoleChange_SentTwiceAtOnce_LeaveOneConsistentState`
- `_08_Privacy.PrivateRoomPresignedAddressTests`: `AfterTheFileIsDeleted_AnOldAddressServesNoBytes`, `AfterTheMemberIsRemoved_NoNewAddressIsIssued_AndTheOldOneNeverOpensForTheirOwnCredentials`, `AfterTheRoomIsDeleted_AnOldAddressServesNoBytes`, `BothPresignedMethods_ServeAMemberTheFile_TheSecondAddsADocumentServiceToken`
- `_08_Privacy.PrivateRoomSectionTests`: `AdminOutsideTheRoom_DoesNotSeeActiveOrArchivedPrivateRoomInAnyArea`, `AdminOutsideTheRoom_DoesNotSeeActiveOrArchivedPrivateRoomInAnyArea`, `ArchivedPrivateRoom_LeavesTheSectionForTheArchive`
- `_08_Privacy.PrivateRoomSettingsTests`: `CreateFromTemplate_Private_IsRefusedBeforeAnythingStarts`, `CreateFromTemplate_Private_IsRefusedBeforeAnythingStarts`
- `_08_Privacy.PrivateRoomUploadSessionTests`: `ARoomArchivedDuringAnUpload_RefusesNewSessions_TheOpenOneIsRecorded`, `ASessionOfADeletedFolderOrADeletedRoom_IsGoneAndStoresNothing`
- `_08_Privacy.PrivateRoomUploadValidationTests`: `UploadIntoAFolderDeletedFromTheRoom_IsAnsweredAsNotFound`, `UploadIntoAnArchivedPrivateRoom_IsRefused`
- `_08_Privacy.RecoveryKey.FileKeysBatchWriteTests`: `AFileOfAnArchivedRoom_IsRefused_AndNothingIsStoredForIt`
- `_08_Privacy.RecoveryKey.RecoveryKeyCoverageTests`: `AnArchivedRoom_IsMarked_AndStaysInTheTotals`
- `_08_Privacy.RecoveryKey.RecoveryKeyMissingFilesAccessTests`: `TheOwnerOnAnArchivedRoom_Gets403`
- `_08_Privacy.RecoveryKey.RecoveryKeyRecipientTests`: `AFileOfAnArchivedRoom_Is403_AndStoresNothing`
- `_08_Privacy.RoomAccessKeysTests`: `GetUserKeysForRoom_DeletedPrivateRoom_ReturnsNotFound`
- `_08_Privacy.RoomCandidateKeysTests`: `ArchivedRoom_IsRefused`

## Closing runs

Task 6.1, run on 2026-12-16 at 5d162e5152, on portals that never create a recovery key unless the test does:

- `dotnet test products/ASC.Files/Tests/ASC.Files.Tests.csproj -- --filter-namespace "*_08_Privacy*"
  --filter-namespace "*_07_Settings*"`: 1 450 tests, 1 434 passed, 16 failed. Fifteen failures are on the list above.
  The other one, `_07_Settings.Storage.ThirdPartyAccessPermissionsTests.ChangeAccessToThirdparty_DeletedDocSpaceAdmin_Unauthorized`,
  failed again alone: deleting the user gets 502 "The OAuth service failed", because the stand refused the connection
  to the identity registration service (port 9090). The branch changes neither the AppHost nor People since
  3a4b4c748d; the failure was not looked into further.
- `dotnet test web/ASC.Web.Api.Billing.Tests/ASC.Web.Api.Billing.Tests.csproj -- --filter-class "*RecoveryKeySaasTests"`:
  10 of 10 passed.
- No existing test outside `08_Private/RecoveryKey` changed an assertion. Outside that folder the branch adds tests
  to `PrivateLinkFileKeysTests.cs` and extends shared helpers: `PrivacyRoomTestBase` sends the owner's password with
  a body that names none and reads `refusedUserIds`; `BaseTest` and `PortalClients` of both suites gain helpers and
  clients.

Task 6.2, on 2026-12-16: `files_2.0.json` emitted by `dotnet build products/ASC.Files/Server/ASC.Files.csproj
-p:GenerateApiDocs=true` at 3a4b4c748d and at 2d061647b9, compared by operation id and schema name. The documents are
not committed.

- Operations added: `getRecoveryKeyAdmins`, `setRecoveryKeyAdmins`, `getRecoveryRooms`, `getRecoveryFiles`,
  `getRecoveryWraps`, `getRecoveryUserKeys`, `setRecoveryAccess`. None removed.
- Operations changed, in their description and response texts only, with no new status code: `createRecoveryKey`,
  `replaceRecoveryKey`, `getRecoveryKeyCoverage`, `setEncryptionInfo`, `setEncryptionInfoBatch`.
- Schemas added: the request and answer schemas of the seven operations (`RecoveryKeyAdminsDto`,
  `SetRecoveryKeyAdminsRequestDto`, `RecoveryRoomsDto`, `RecoveryRoomDto`, `RecoveryFilesDto`, `GetRecoveryWrapsRequest`,
  `RecoveryWrapDto`, `RecoveryUserKeyDto`, `SetRecoveryAccessItemRequest`, `RecoveryAccessWrittenDto` and their wrappers).
  None removed.
- Properties added: `refusedUserIds` in `FileKeysWrittenDto` and `FileKeysBatchWrittenDto`, `passwordHash` in
  `CreateRecoveryKeyRequestDto` and `ReplaceRecoveryKeyRequestDto`, `isRecoveryAdmin` in `RecoveryKeyDto`; members
  `RecoveryKeyAdminsChanged` (5178), `RecoveryKeyWrapsIssued` (5179) and `RecoveryKeyAccessRestored` (5180) in
  `MessageAction`. No property removed.

Task 6.5, first half, on 2026-12-17: the server at 644128ad00, the client of the feature branch at 4f70ba01002 (not
`release/v4.1.0`), DocSpace 3.1.0, Document Server 10.0.5.14, on a portal with an active recovery key. A room owned
by a room administrator, with two users invited as Editor; each of the three has a key pair, and
`privacyroom/{roomId}/access` lists all three. One Editor opened the encrypted file the owner had created, typed a
line and saved it: the Document Server sent its `savefile` and the track callback with status 2; no file key write
was sent, as the file key does not change on a save. The other Editor, after the session had closed, and the owner,
then the first Editor, each opened the file again and saw the line. `files.log` holds no error of the Files code for
that time.

Task 6.5, second half, on 2026-12-17: the same stand recreated from scratch, the same versions, the client of the
feature branch at 8dd66605c49, on a portal without a recovery key (`recoveryKey` absent from `files/settings` before
and after the run). The same setup: a room administrator's encrypted room, two users invited as Editor, a key pair
each. One Editor opened the file the owner of the room had created, typed a line and saved it: the track callbacks
came with status 6 and 2. The other Editor, the owner of the room and the first Editor each opened the file again
and saw the line. `files.log` holds no entry at the error level from the Files code for that time; one `GET
files/file/{fileId}/openedit` answered 403 before most of the openings, and each of those openings went on and showed
the file.

Task 6.4, on 2026-12-17, on the same stand and portal without a recovery key: server 314a974a4d, the client of
`release/v4.1.0` at 9a8c2d9d4fc. A room administrator uploaded a file into the encrypted room of 6.5 and invited a
new user with a key pair as Editor, who opened the files of the room. A member reset their key and created a new
pair; at the next upload the client asked to trust the new key, and the new file holds a wrap for the new pair. The
files uploaded before keep the wrap for the old pair: `privacyroom/{roomId}/access/missing` counts any wrap of the
member, this branch does not change that query, and so the client re-wraps nothing for them. The administrator
created a link with a password; afterwards `access/missing` reported nothing for the link. Then a new room
administrator with a key pair was invited as Room manager and made the owner of the room, and opened a file of the
room in the editor. Every request of the client to `api/2.0` answered 200, the one `openedit` 403 per opening
described above aside; none of them went to a route this change adds.

## Migration Plan

Nothing stored changes and nothing is migrated. The stage ends with the archive of this change; the branch is merged
into `release/v4.1.0` once, after the last stage of the plan. Rollback reverts the code; the list record stays in the
settings store unread.

## Hand-over

Written by task 6.3 at e196c0b11d. The routes, field names and refusal texts are read from the code of that commit;
this section names where they are decided.

Commits of the stage, in their order after 3a4b4c748d, merges left out: `bc77e10062`, `ef6a2a504f`, `a9f96e3db2`,
`6ad664a197`, `ba89a01ca0`, `6874dfdb7f`, `1ac148115b`, `41237d482d`, `94dd12bff4`, `e4981df9ca`, `10b4fbad2e`,
`28cb03a001`, `f236aae45a`, `4c4aff677c`, `9d0f00b346`, `bba0618c8a`, `fe3e60fe5d`, `069c29735e`, `3c1a24a979`,
`3e18e9b739`, `942309e0e2`, `c5dab23409`, `7977c80764`, `9b9177d862`, `81c4e22428`, `2117c805ce`, `b68c4fda6b`,
`90c9163a0a`, `ae9cd6ceab`, `ff460a46cc`, `5d162e5152`, `2d061647b9`, `e196c0b11d`.

Limits, as constants of the code:

- the list of recovery administrators: 100 ids as sent (`RecoveryAdmins.Limit`);
- a page of `GET .../users/{userId}/rooms`: 1 to 100 rooms (`GetRecoveryRoomsRequestDto.MaxCount`), 100 when left out;
- a page of `GET .../rooms/{roomId}/files`: 1 to 1000 file ids (`GetRecoveryFilesRequestDto.MaxCount`), 1000 when left
  out;
- `POST .../wraps`: 200 different file ids (`RecoveryKeyManager.MaxWraps`), an id named twice counting once;
- `PUT .../access`: 200 items (`RecoveryWriteRule.MaxItems`), each file named once;
- `privateKeyEnc` of every file key write, the recovery write included: 1 to 4096 characters
  (`FileStorageService.MaxFileKeyLength`);
- `PUT files/access`: 200 files (`FilesControllerCommon.BatchLimit`), 500 entries of `keys` per item
  (`FilesControllerCommon.BatchItemKeysLimit`); the single `setEncryptionInfo` has no limit of entries.

Refusals in their order:

- the five routes under `privacyroom/recoveryKey/users/{userId}` (`RecoveryKeyManager.DemandRecoveryAsync`): 403 on an
  installation that is not self-hosted; 403 for a caller who is neither the portal owner nor a listed active DocSpace
  admin; 404 while the end-to-end encrypted rooms app is off; 404 without an active recovery key; 404 when `userId` is
  not an active user. The routes with a room go on: 404 when the room is not found or is no room, 400 when it is not
  private, 403 when it is archived or the user cannot read it;
- `POST .../wraps` then (`GetRecoveryWrapsAsync`): 400 without `fileIds`, 400 for more than 200 different ids; an empty
  list answers `[]`;
- `PUT .../access` then (`SetRecoveryAccessAsync`): 400 for the list as a whole (missing, over 200 items, an empty item,
  a file named twice); an empty list answers `[]`. Each item then, in the order sent: `error` 404 when the file is no
  encrypted file of the room, 409 when it needs no recovery, 400 for a `publicKeyId` the user does not hold now, 400
  for a key outside 1 to 4096 characters, 500 when the store fails for that file alone;
- `GET privacyroom/recoveryKey/admins` (`GetAdminsAsync`): 403 off a self-hosted installation, 403 for a caller who is
  neither the owner nor a current recovery administrator, 404 without a recovery key;
- `PUT privacyroom/recoveryKey/admins` (`SetAdminsAsync`): 403 for anyone but the owner or off a self-hosted
  installation, 400 without `userIds` or with more than 100, 404 without a recovery key, 400 when an id is no active
  DocSpace admin.

A request the model binding cannot read, or a `count`, `startIndex` or `afterFileId` out of its range, is 400; its place
in the order above is not pinned by a test.

What a mock has to mirror besides the order:

- `rooms` lists only rooms with files to recover that the user reads and that are not archived, ascending by room id;
  `files` lists file ids ascending after `afterFileId`, with `hasMore`;
- `wraps` answers only the files of the room that need recovery and hold a wrap, ascending by file id, and skips the
  other ids without an error;
- `keys` answers the user's current key pairs with their public halves only, `[]` for a user without one;
- `access` answers one item per file in the order sent; a repeated write of the same file is 409 and stores nothing;
- the audit trail gets one record per call that served a wrap or stored a key, with the user, the room and the file
  ids; a refused call, an empty list and a write that stores nothing record nothing; no file history entry;
- `PUT admins` sends `s:change-recovery-key-admins` without data to the owner and to each user of the former or the
  new list; the same list sent again records and sends nothing; an admin taken off the list because the account was
  disabled, or by a read after a demotion, sends the same event to the owner and the former list.

## Open Questions

Proposed answers of the server team, agreed with the client team in the journal of the contract page on 2026-12-15
(task 1.2): no objection to the names of 1, the limit of 4 holds (a released client writes `privateKeyEnc` of 136
characters, decision 10), and 7 is accepted, the client learns of restored access when it opens the file. The shapes
are the code of bc77e10062.

1. Names: the routes and operationIds of decision 21; fields `userIds` and `ownerId` (list), `rooms`, `roomId`,
   `title`, `filesToRecover`, `recoverableFiles`, `fileIds`, `hasMore`, `privateKeyEnc`, `publicKeyId`,
   `refusedUserIds`, `passwordHash`, `isRecoveryAdmin`; audit actions `RecoveryKeyAdminsChanged`, `RecoveryKeyWrapsIssued`,
   `RecoveryKeyAccessRestored`; socket event `s:change-recovery-key-admins`.
2. Password confirmation: `passwordHash` in the request (decision 14). Decided by the plan owner on 2026-12-14.
3. The replacement of the key and files outside the rooms: the first variant with the deletion of decision 4.
4. The file key writes: 4096 characters, no limit of entries on the single call (decision 10); a manager is whoever may change the room's
   access (decision 7).
5. The pin record format: the client team's.
6. Handing wraps out: one call per room, up to 200 files (decision 17).
7. No socket event tells the user that their keys were written: the client learns it on its next read of the file's
   keys. Agreed with the client team on 2026-12-15.
8. A recovery administrator who stops being a DocSpace admin loses the routes at once and leaves the stored list no
   later than its next read or save; a later promotion does not bring them back (decision 12). Decided by the plan
   owner on 2026-12-14.
