# Design

## Context

See proposal.md for the motivation. This is stage 2 of the recovery key plan, "coverage". Stage 1 is archived as
`openspec/changes/archive/2026-12-12-private-rooms-recovery-key-recipient`; its decisions stand unless a decision below
names the one it replaces. Both teams work from a contract draft of stage 2. Once a shape is in this branch, the code
is the contract, and the draft only keeps the log of changes.

Found with CodeGraph (index synced 2026-12-12; checked again against the code after the merge of `release/v4.1.0` on 2026-12-13):

- `RecoveryKeyManager.GetAsync` returns no key when the installation is not self-hosted, and otherwise loads the
  settings record through `SettingsManager.LoadAsync`, which answers from a cache. `RecoveryKeyManager.CreateAsync`
  checks the owner and the size of the public key (`IsCanonicalBase64Of`), stores the key in `StoreAsync` under the lock
  `{tenant}_recovery_key` after `SettingsManager.ClearCacheAsync`, records `MessageAction.RecoveryKeyCreated` and calls
  `QuotaSocketManager.ChangeRecoveryKeyAsync(id, state)`. `IssueIdAsync` refuses an id that a user, a group, a share
  subject, a link key or a file key row holds (`FileDao.AnyFileKeyOfUserAsync`).
- `SettingsManager.LoadForUsersAsync` reads rows of the settings table for a list of user ids without the cache
  (`WebStudioSettingsOfUsersAsync`); the record of the portal is the row of the empty user id.
  `SettingsManager.SaveForCurrentUserAsync` and `LoadForCurrentUserAsync` keep a record per user. A save returns false
  when the store refuses it, and a record equal to its default is stored as no row.
- `FileStorageService.SetEncryptionInfoAsync` reads the key with `RecoveryKeyManager.GetAsync`, takes the entry for it
  out, checks it with `RecoveryKeyManager.IsWrapOf` (length, version byte, maker's id) and inserts it with
  `FileDao.AddFileKeyIfAbsentAsync`. `PublicKeyId` of the entry is stored as sent. The other entries are written by
  `FileDao.SetFileKey`.
- `FilesControllerCommon.SetEncryptionInfoBatch` checks the shape of the call (`BatchLimit`, 200), then calls
  `SetEncryptionInfoAsync` per item and turns an exception into the item's `error` when `ApiRefusal.Of` maps it. Any
  other exception leaves the loop. `ApiRefusal.Of` decides by the type of the exception. One
  `RecoveryKeyManager.RecordWrapsStored(keyId, files)` is recorded for the call; its description is the id of the key
  and the number of files, its target the id of the key (`MessageTarget.Create`).
- `AccessRequestDto.Keys` and `SetEncryptionInfoBatchItemRequest.Keys` have no limit of their length.
- `FileSharingAceHelper.IsRecoveryKeyAsync` reads the key with `RecoveryKeyManager.GetAsync`; its callers are
  `ValidatePrivateLinksAsync` and `SetPrivateLinkAsync`.
- `ShareLinkKeyDao.DeleteAsync` deletes the key of a link, the wraps of its secret and, with
  `DeleteAllFileKeysOfUserAsync`, every file key row under the link id. Its callers are
  `FileSharingAceHelper.RevokePrivateLinkAsync` and `PutBackLinkKeyAsync`. The other caller of
  `DeleteAllFileKeysOfUserAsync` is `FileDao.DeleteFileKeysAsync(Guid)`, which
  `FileStorageService.DeletePersonalDataAsync` calls for a deleted user. `RecoveryKeyManager` takes `ShareLinkKeyDao`
  in its constructor.
- `EncryptionKeyPairDtoHelper.GetMissingFileKeysAsync` demands the right to change the room's access
  (`DemandRoomAccessManagerAsync`) and builds its answer from members and links.
  `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync` loads every file of the room with its subfolders and filters in
  memory; it has no paging.
- The file keys table (`DbFileKeys`) has the key portal, file, recipient and an index on portal and recipient. A file
  row carries `Encrypted` and `CurrentVersion` (`DbFile`), the private flag of a room is in `DbRoomSettings.Private`,
  and the folders of a room are found through the folder tree.
- The personal key pairs are not settings: `EncryptionKeyPairDtoHelper.GetKeyPairAsync` reads them through the login
  provider. `DbUserService.RemoveUserAsync` deletes no settings row of the user.
- `PrivacyRoomControllerCommon` has no anonymous route: a caller who is not signed in gets 401 before a route runs.
- The repository references no library that computes an X25519 exchange.
- The tests of `08_Private/RecoveryKey` read the audit rows from the database (`AspireHostFixture.OpenDatabaseAsync`),
  so a test can also prepare a stored row.

Existing behaviour the design relies on, capability `private-rooms`:

- "The portal owner creates the recovery key": the replacement follows its rights, its lock and its way of issuing an
  `id`.
- "The recovery key is a recipient of file keys" and "A wrap for the recovery key has a fixed format": a wrap is a file
  key row under the key's `id`, stored once per file. Both reports count these rows.
- "Issuing file keys": a caller who may not add content gets 403, also for a file of an archived private room. The
  report of a room admits the same callers.
- "Missing file keys of a room" and "Who may ask for missing file keys": left as they are; the new report is a route of
  its own because its callers and its paging differ.
- "A link of a private item takes an id of its own" and "Revoking a link deletes its key material": the wraps of a link
  and the wraps of the recovery key share one store.
- "Deleting a user deletes their file keys": the pin record is deleted at the same place.
- "Keys and file keys are not backed up": the wraps follow this rule; the pin record is a setting and is backed up.
- "Private entries answer as missing while the app is off": the caller's own key operations stay open there, and the
  pin record is the caller's own.
- "The recovery key exists only on a self-hosted installation": every new route repeats its check.

Capability `history-and-audit`: "What the audit trail records" covers the new action `RecoveryKeyReplaced`.

## Goals / Non-Goals

**Goals:**

- A portal that never creates a recovery key answers every existing route as before.
- No schema change: no table, column or index.
- A covering pass can be driven by the server's state alone: the report tells what is left, in an order that survives
  the files it covers.
- The limits of the pass are numbers taken from a measurement, not guesses.

**Non-Goals:**

- Recovery administrators, disabling the key, replacing a key that has wraps, handing wraps out, verifying wraps.
- A screen for the coverage summary.
- Asking the portal owner for the password again when the key is created or replaced: it comes with the settings page
  (stage 4, decided by the plan owner on 2026-12-12).
- A change of the portal owner: the product only reminds of the words of the key, with the settings page (stage 4,
  decided by the plan owner on 2026-12-12).
- Changing `getRoomMissingFileKeys` or the check of a new room owner: group 7 measures them, their code stays.
- Reading or checking the pin value: its content belongs to the client's change.
- A recovery key on SaaS.

## Decisions

1. **Decisions about the key read the record from the store.** `RecoveryKeyManager` gets a read past the cache, built
   on the direct read `SettingsManager.LoadForUsersAsync` already has. The file key write, the link id check
   (`IsRecoveryKeyAsync`), the replacement, the guard of decision 5 and both reports use it. `getFilesSettings` keeps the
   cached read: it is asked on every page load and decides nothing. The batch write reads the record once per call and
   hands it to each item. This replaces the window stage 1 named for `setEncryptionInfo`; the window of the settings
   answer stays. On SaaS no record is read, as before.
2. **Replacement is the creation with a precondition.** `PUT privacyroom/recoveryKey` runs under the lock of the
   creation. It reads the record from the store, answers 404 without a key, 200 with the current record and no
   other effect for a public key equal to the current one (a caller whose first answer was lost repeats the call and
   must be able to tell it from a refusal), 409 when `AnyFileKeyOfUserAsync` finds a row under the current `id`, then
   saves a record with a new random `id` (`Guid.NewGuid`; the server issues it, so the lookups of `IssueIdAsync` for
   an id already held were dropped on 2026-12-14) and `state` `active`. Alternative: keeping the `id` and changing the public key; refused, a wrap
   stored a moment earlier would then sit under the id of a key that cannot open it.
3. **A wrap for the key and the replacement take the same lock.** The file key write stores a wrap for the key under
   the lock of the replacement, after it read the record from the store under that lock: when the `id` is no longer
   the current one, it stores no wrap and returns the id in `skippedUserIds`. The replacement holds the lock while it
   looks for wraps and saves the new record. So a wrap stored first makes the replacement answer 409, and a replacement
   that comes first leaves no wrap under the former `id`; nothing is removed afterwards. A lock that cannot be taken
   answers 503 for the single call, as everywhere in the API, and `error` 500 for an item of a batch. Decided at the hand-over check on 2026-12-14, in place of a removal after
   the save whose own failure left the row. Alternative kept from the first draft: the removal; refused for that
   failure. Cost: one lock per file that gets a wrap for the key, held for one read and one insert.
4. **The former id is not kept.** Nothing is stored under it once the replacement answered, so a later link may take
   it. The list of former ids arrives with the stage that replaces a key that has wraps (stage 1, open question 5).
5. **Deleting by a link id spares the recovery key.** `ShareLinkKeyDao.DeleteAsync` is the one place that deletes
   file key rows by a link id; it reads the recovery key record from the store through the settings manager (the
   manager cannot be injected there, it takes the DAO itself) and deletes no file key row when the id is the current
   key's.
6. **The public key is checked without a private half.** The exchange gives the all-zero value for every private key
   exactly when the public key encodes a point of small order, and those encodings are a short fixed set. Decided in
   task 1.5 (2026-12-13): the server carries the set, no library. `RecoveryKeyManager` reads the key as X25519 does
   (little-endian, the top bit cleared, reduced modulo p) and refuses the u-coordinates 0, 1, p - 1 and the two points
   of order 8; the repository references no X25519 library, and one would be added for this check alone. The tests send each encoding of the set (p and p + 1, two with the top bit set among them) and
   the public key of RFC 7748 §6.1.
   It runs in the creation and in the replacement, after the size check.
7. **`publicKeyId` of a recovery entry is the key's `id`.** Checked with the format, before anything is stored, with
   the same refusal: 400 for the request, `error` 400 for the item of a batch. This replaces the answer to open
   question 9 of stage 1.
8. **One batch item holds at most 500 entries in `keys`.** The single-file route has no limit, so the contract's
   fallback value applies. It was kept after the load measurement (task 7.4, 2026-12-14). The limit is the item's
   refusal, not the call's: `error` 400, nothing stored for that file. The single-file route keeps its shape.
9. **A failure of an item is not a refusal.** An item's `error` 403 comes from the checks of the single write alone.
   The write marks a failure of its data access, a read or a write, with an exception type of its own
   (`FileKeysStoreException.RunAsync`), so that `ApiRefusal.Of`, which decides by type, never maps it. A lock that was
   not acquired keeps its own type (decision 3). The batch loop catches it into `error` with `statusCode` 500 and a fixed message
   without detail, logs the cause and goes on with the next item. The single-file route answers 500 for it.
10. **The files of `RecoveryKeyWrapsStored` go to the description.** The description becomes the id of the key, the
    number of files and the ids of the files; the target stays the id of the key, and the text of the report stays.
    The batch limit bounds the list to 200 ids. Alternative: the file ids as the target; refused, the target of stage 1
    is the key and readers filter by it.
11. **The report of a room is a query, read after a file id.** `GET privacyroom/{roomId}/recoveryKey/missing` answers
    the ids of the encrypted files of the room, at any depth, that have a row for the caller and none for the current
    key, greater than `afterFileId`, in ascending order, `count` at most. It reads one row more than `count` to set
    `hasMore`. The query goes from the folder tree to the files and looks both rows up by the key of the file keys
    table, so it needs no new index. A file the caller holds no key for is left out: the caller could not wrap it, and
    a pass would be handed it again on every run. Offset paging is refused: covered files leave the result, and a pass
    would skip as many as it covered.
12. **The report admits who may write the wrap.** Its checks are those of the file key write, on the room: the room
    exists (404), the caller reads it (403), it is a private room (400), the caller may add content (403). An archived
    room therefore answers 403, as `setEncryptionInfo` and `getRoomMissingFileKeys` do. Without a key in `state`
    `active` the answer is 200 with an empty list: there is nothing to cover.
13. **The coverage summary is the owner's and carries the titles.** `GET privacyroom/recoveryKey/coverage` counts the
    encrypted files of private rooms and those without a row under the current key, over the whole portal, and lists
    the rooms that have such files in ascending order of `roomId`, `count` rooms from `startIndex`. A room carries
    `roomId`, `title`, `totalFiles`, `uncoveredFiles`, `archived`, `ownerId` and `ownerRemoved` (the account of
    `ownerId` no longer exists). The title lets the owner tell the people of a room which room is meant (decided by the
    plan owner on 2026-12-12). It is the one place where the portal owner reads the title of a private room they are
    not a member of: "Membership decides who sees a private room" gets this exception, limited to this route and to
    the portal owner, and nothing else opens. The room listing (`FileSecurity.GetVirtualRoomsAsync`), the room and its
    files, its keys and the report of decision 12 answer the owner outside the room as before; "Titles in the audit
    trail", "Titles in letters" and "Titles in webhooks" speak of other outputs and stay true. The title is read by the
    summary's own query, not through the room listing. Without a key the answer is 404: there is no key to state
    coverage for. Offset paging is kept here: the summary is read, not worked off.
14. **The pin is a settings record of the user.** One record with one field, the value as sent. The server checks
    that it is canonical base64 of 1 to 1024 bytes and nothing else. `PUT` saves it for the caller and answers the
    value; a save the store refuses answers 500. `GET` reads the caller's record from the store, not from the cache,
    so a value saved through one instance is read through another at once. The routes take no user id: a caller reaches
    their own record only. They do not depend on the `e2e-rooms` app or on a created key, as the caller's own key
    operations do not. After a save, every connection of the caller gets `s:change-recovery-key-pin` in the private
    room of the user, without the value, as `s:change-deep-link-handling-mode` does; its failure is logged and not
    returned. Decided at the hand-over check on 2026-12-14 (`socket-events.md`: the record is readable through the API).
15. **The pin goes with its user.** `FileStorageService.DeletePersonalDataAsync` saves the default record for the
    deleted user, which the settings store keeps as no row. It is the place that deletes the user's file keys. A save
    the store refuses fails the deletion, as a failed deletion of the file keys does.
16. **Self-hosted only, checked in each new route.** The five routes answer 403 when the installation is not
    self-hosted, before anything is read.
17. **Proposed operationIds**: `replaceRecoveryKey`, `getRoomRecoveryKeyMissingFiles`, `getRecoveryKeyCoverage`,
    `getRecoveryKeyPin`, `setRecoveryKeyPin`. They are fixed when the shapes land (group 2) and recorded on the
    coordination page.

How the modified requirements stay consistent for existing data:

- "Another instance learns of a new recovery key within its cache time": no stored row changes. A portal with a key
  created in stage 1 is read from the same record.
- "The recovery key leaves a record in the audit trail": events recorded before this change keep their two values;
  a reader of the description takes the file ids as an optional third value.
- "Membership decides who sees a private room": no stored data changes and no listing changes. The titles are those
  the rooms already have; the summary reads them for the portal owner alone.
- `publicKeyId` (decision 7): a wrap stored in stage 1 is not read again by the server and is not rewritten; the rule
  applies to new writes.

## Risks / Trade-offs

- [The file key write reads a settings row from the store on every call of a self-hosted portal] → one read by the
  key of the settings table; the batch write reads it once per call. Measured in group 7.
- [Every covering write of a portal takes the lock of the key for each file that gets a wrap for it] → the lock is
  held for one read of the record and one insert; a write waits only while another write or a replacement holds it.
- [The report is one query per page over the files of a room] → measured in group 7 on rooms of 1 000, 20 000 and
  100 000 files; `count` stays 1000 at most (task 7.4).
- [The portal owner learns the titles of private rooms they are not a member of] → decided by the plan owner; the
  summary names only rooms that have uncovered files, to the portal owner only, and a DocSpace admin gets 403.
- [The coverage summary counts over the whole portal on every call] → owner only, no screen calls it in this stage;
  measured in group 7 and kept as it is (task 7.4).
- [The editor works with encrypted files through its own library, which this stage does not change] → the stage is
  accepted only after the joint check of the editor on a portal with a key and on one without (task 8.7).
- [A covering pass floods the audit trail] → one event per call, as in stage 1; its description is bounded by the
  batch limit.
- [A failure of the store cannot be made to happen on the integration stack at will] → task 1.7 names the way the
  test reaches it, or marks the row CODE-ONLY.
- [The SaaS stack has no private room] → the test of the stored record (task 1.9) prepares the settings row in the
  database and checks the routes and the settings answer; the file key write on SaaS stays unverified by a test.
- [A client of stage 1 does not know the new routes] → it calls none of them, and no existing answer changes shape.
- [The pin record is in a backup, the wraps are not] → after a restore the client reads its pin and finds every file
  reported as not covered; it covers them again.

## Migration Plan

Nothing stored changes and nothing is migrated. The stage ends with the archive of this change; the branch is merged
into `release/v4.1.0` once, after the last stage of the plan. The stage adds nothing a portal has to migrate to:
without a created key no new request is sent by the client, and the new routes answer their empty or refusing shapes. Rollback reverts the code; pin records
stay in the settings store unread.

## Open Questions

Answers of the server team, agreed with the client team on the contract page on 2026-12-13 (task 1.2); the plan owner
decided 1, 5 and 7.

1. Titles of rooms in the coverage summary: each room of the summary carries its `title` (decision 13). Decided by
   the plan owner on 2026-12-12.
2. Names: `recoveryKey/missing`, `recoveryKey/coverage`, `recoveryKey/pin`, `RecoveryKeyReplaced`, `fileIds`, `hasMore`,
   `uncoveredFiles` as drafted. Agreed on 2026-12-13.
3. The report of a room on a portal without a key: 200 with an empty list (decision 12). The coverage summary answers
   404 there (decision 13). Agreed on 2026-12-13.
4. The limit of `keys` in a batch item: 500, kept after the measurement (decision 8). The file ids of
   `RecoveryKeyWrapsStored`: the third value of the description (decision 10). Agreed on 2026-12-13.
5. Asking the owner for the password again on creation and replacement: not in this stage; with the settings page
   in stage 4. Decided by the plan owner on 2026-12-12.
6. The pin record while the `e2e-rooms` app is off: the routes stay open, the record is the caller's own (decision 14).
   Agreed on 2026-12-13.
7. A change of the portal owner does not hand the secret over: the product only shows a reminder about the words, in
   stage 4. Decided by the plan owner on 2026-12-12.
8. An archived room in the report of a room: 403, not an empty list (decision 12). The client skips archived rooms
   without a request. Agreed on 2026-12-13.
9. A caller who is not signed in on the pin routes: 401, as on every route of `privacyroom`. A guest is signed in and
   is served. Agreed on 2026-12-13.
