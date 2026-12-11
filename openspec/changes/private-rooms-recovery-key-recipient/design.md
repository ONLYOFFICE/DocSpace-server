# Design

## Context

See proposal.md for the motivation. This is stage 1 of the recovery key plan; the web client's change of the same name
builds on the shapes below, and both teams agreed on a contract draft before the first code. Once a shape is in this
branch, the code is the contract, and the draft only keeps the log of changes.

Found with CodeGraph (index synced 2026-12-11):

- `FileStorageService.SetEncryptionInfoAsync` loads the file, checks that the caller reads it, that its room is private
  and that the caller may create in the room, then decides each entry: a recipient who reads the file is accepted, then a
  working link that covers it (`GetCoveringLinksAsync`), everybody else goes to the skipped list. Accepted entries go to
  `FileDao.SetFileKey` in one call, and one `MessageAction.FileKeysSet` names all of them.
- `FileDao.SetFileKey` writes the rows of the named recipients in one transaction. The key of the file keys table is the
  portal, the file and the recipient, so a file holds at most one row per recipient. The third-party file DAOs store
  nothing and read nothing.
- `FilesController.SetEncryptionInfoAsync` answers `FileKeysWrittenDto`, which has `SkippedUserIds` only.
  `GetEncryptionInfoAsync` checks read access and returns the caller's rows (`FileDao.GetFileKeys` by caller id) as
  `FileKeysDto`.
- `SettingsController.GetFilesSettings` is `[AllowAnonymous]`: it serves a signed-in caller and a caller who holds the key
  of an external link, and answers 401 to anybody else. `FilesSettingsDto` already carries `PrivateRoomLinks`.
- `ChangePrivateRoomLinksSettingsAsync` of the files settings helper is the model of a portal setting with an event: it saves a copy
  of the settings record, then calls `QuotaSocketManager.ChangePrivateRoomLinksSettingsAsync`, which posts
  `change-private-room-links-settings` to the room `{tenant}-quota`; a socket failure is logged and does not fail the call.
- `DbSettingsManager` saves a settings record whole and reads it through a cache. `WebStudioModuleSpecifics` backs up every
  row of the settings table.
- `FileSharingAceHelper.ValidatePrivateLinksAsync` refuses a new link whose id is a user, a group, a share subject or a
  stored link key, and `SetPrivateLinkAsync` repeats the stored-key check under the lock of the link id.
- `EncryptionKeyPairDtoHelper.GetMissingFileKeysAsync` reports members, the room creator and working links, and leaves out
  a listed id that is not a user of the portal.
- `PrivacyRoomControllerCommon` (`privacyroom`) holds the personal key routes; they answer 409 through
  `CustomHttpException`.
- Responses are written with null values left out (`ConfigureJsonOptions`), so an unset `recoveryKey` or `error` is absent
  from the JSON, and an empty list is written as `[]`.
- The integration stack of `ASC.Files.Tests` is self-hosted (`AspireHostFixture.Standalone` is true). The only SaaS stack
  is the one of `web/ASC.Web.Api.Billing.Tests`.

Existing behaviour the design relies on, capability `private-rooms`:

- "Issuing file keys" and "Reading file keys and public keys of a file": the batch routes run the same checks per file.
- "Access keys of a room", "Missing file keys of a room", "Who receives the keys of a file": these lists are built from
  members and links, so the recovery key never enters them and they need no change.
- "A link of a private item takes an id of its own" and "Revoking a link deletes its key material": a link's wraps are
  rows under the link's id, the same store the recovery key uses, so the two kinds of id must never meet.
- "Keys and file keys are not backed up": the wraps of the recovery key are file keys and follow this rule.
- "Private entries answer as missing while the app is off": the caller's own key operations stay open there.
- "The portal switches external links of private rooms": the model for a setting in `getFilesSettings` with an event.

Capability `history-and-audit`: the scenario "File key events of a private room" stays as it is for users and links.

## Goals / Non-Goals

**Goals:**

- A portal that never creates a recovery key answers every existing route as before, with one added empty list in the
  answer of `setEncryptionInfo`.
- No schema change: no table, column or index.
- Names without the word "organization" (`recoveryKey`, `privacyroom/recoveryKey`): a SaaS scheme shares this core.
- The rights of the existing write are not widened: a Read member still cannot write a wrap.

**Non-Goals:**

- The list of recovery administrators, disabling the key, the deletion of its wraps, replacing the key, coverage reports,
  routes that hand out wraps of the recovery key, the audit actions of those stages.
- Checking the wrap beyond its length, its version byte and its maker's id. The format belongs to the client's
  specification.
- A recovery key on SaaS.

## Decisions

1. **The recovery key is one settings record of the portal.** It holds `id`, `publicKey` and `state`. It is a record of
   its own, not a field of the files settings record, because later stages let other people change other parts, and a
   settings record is saved whole. Alternative: a new table; refused, the plan forbids a schema change.
2. **The server issues the `id`.** A new random id, checked before the save: no user, no group, no share subject and no
   stored link key holds it, and the file keys store has no row under it. The creation runs under a distributed lock of
   the portal (the pattern of `SetPrivateLinkAsync`), so that two concurrent calls give one key and one 409: the settings
   store has no conditional save.
3. **Stage 1 writes one state, `active`.** The field `state` is in the shape from the start, so the stages that add
   `disabling` do not change the shape. A portal without a key has no record and no field.
4. **`recoveryKey` goes to signed-in callers only.** `getFilesSettings` also serves the visitor of a link, who is not
   signed in; the field is left out for that caller. A guest is signed in and gets it.
5. **The event carries `id` and `state`, not `publicKey`.** `.claude/rules/socket-events.md` limits a payload to ids,
   because joining a socket room is not access-checked; the client re-reads `getFilesSettings`. The event goes through
   `QuotaSocketManager` to the room `{tenant}-quota`, next to the private room links event, with its Node route and hub
   function in the same commit. It is sent after the save, awaited, and its failure is logged, not returned.
6. **The recovery recipient is decided before the read check.** An entry whose `userId` equals the id of the active key
   is taken out of the list first; it never reaches the per-recipient read check or the link lookup. On SaaS and without
   a key there is no such id, so the existing code path decides every entry as today.
7. **The recovery wrap is inserted on its own and only when absent.** The rows of users and links keep their write. The
   recovery row is a separate insert that treats the duplicate-key answer of the store as "already written"; this also
   settles two concurrent writers without a lock. Its outcome does not roll back the rows of the other recipients.
8. **Format check before any write.** A recovery entry that is not canonical base64 of 102 bytes with the version byte 3
   and the caller's id as the maker's id refuses the request with 400 before anything is stored, for the other
   recipients too. In a batch this refuses the file's item, not the call. The maker's id is bytes 38 to 53 (counted from
   0) in the byte order of the UUID's text form, as the client's change lays version 3 out (its decision 2). Checking it
   lets `RecoveryKeyWrapsStored` name the member whose id the wrap carries; the server still cannot open the wrap, so
   this proves nothing about its content (decided by the developer on 2026-12-11, open question 11).
9. **No `FileKeysSet` for the recovery wrap.** The recovery id is left out of the recipients of the event, and a request
   that stores nothing else sends no event. A covering pass over a portal would otherwise write one history entry per
   file. The recovery key has two audit actions of its own in this stage (decided by the owner on 2026-12-11):
   `RecoveryKeyCreated`, recorded when the key is created, and `RecoveryKeyWrapsStored`, recorded once per request that
   stored at least one wrap for the key, with the id of the key and the number of files; the batch write records one
   event for the whole call. Neither is a tracked action of the file history. A key that can open every covered file
   must not come into being, or be given wraps, without a record of who did it.
10. **The link id check also names the recovery key.** `ValidatePrivateLinksAsync` and the check under the lock in
    `SetPrivateLinkAsync` refuse the id of the recovery key. Stage 1 has one key per portal and never retires it, so
    there are no former ids to check yet.
11. **Batch routes run the checks of the single calls.** The limit and the shape checks (200 items, numeric ids, no
    repeated file in a write) are decided before the first file is touched. The read is one pass: the files, the read
    check and the caller's rows are loaded once for the whole list. The write is a loop over the single-file write,
    each item's refusal caught into `error` with the status and the message the single call answers
    (`ApiRefusal`); decided by the developer on 2026-12-11 for stage 1, until the load measurement of the plan. Numeric
    ids only: the third-party stores hold no keys.
12. **Self-hosted only, checked in each new route.** The three new routes answer 403 when the installation is not
    self-hosted, and the settings field and the recovery branch of the write are not reached there.
13. **Proposed operationIds**: `createRecoveryKey`, `setEncryptionInfoBatch`, `getOwnEncryptionInfoBatch`. They are fixed
    when the shapes land (tasks group 1) and recorded on the coordination page.

How the modified requirements stay consistent for existing data:

- "Issuing file keys": stored rows are not touched. The new list is empty unless the request names the recovery key.
- "A link of a private item takes an id of its own": the check runs for new links only. The id of the recovery key is
  issued after checking that no link, share subject or file key row holds it, so no existing link is refused or changed.

## Risks / Trade-offs

- [The settings record is read through a cache, so an instance may not see a new key at once] → checked in task 2.1:
  another instance answers from the settings record it has cached, so it may miss a new key until it reloads that
  record. Named in the requirement "Another instance learns of a new recovery key within its cache time". The creation
  itself reads the record past the cache under its lock; `RecoveryKeyCreateTests` runs two creations at once.
- [`SetEncryptionInfoAsync` loads the file once per recipient for the read check; 200 files with several recipients each
  is many loads] → the limit of 200 is provisional until the load measurement of the plan; the batch read loads its
  files and rows once, the batch write still loads per item (decision 11).
- [A wrap for the recovery key is written once per file] → the key of a file does not change when a new version of the
  file is saved (the client's change `private-rooms-editor-contract`, "no new key wraps"), so the first wrap stays the
  right one.
- [A covering pass floods the audit trail] → one `RecoveryKeyWrapsStored` event per request, not per file, and none in
  the file history (decision 9); a request that stored nothing for the key records none.
- [A backup holds the recovery key record and not its wraps] → the restored portal reports the key, and clients write
  wraps for it again as files are covered. Deviation PR4 stays as it is.
- [The SaaS refusals cannot be reached from `ASC.Files.Tests`] → the suite for them runs on the SaaS stack
  (tasks 2.6, 3.5, 4.5).
- [`PUT files/access` and `POST files/access/own` share their first segments with routes that take a file id] → literal
  segments win over a parameter; task 1.2 checks it on the running stack.
- [A client of the previous version does not know the recovery key] → it writes no wrap for it and reads none; the lists
  it reads do not change. The client team checks this against the branch after the write lands.

## Migration Plan

Nothing stored changes and nothing is migrated. The stage can merge on its own: without a created key the only visible
difference is the empty `alreadyWrittenUserIds`. Rollback reverts the code; a created key record and its wraps stay in
the stores unread, and the wraps can be deleted by the key's id.

## Open Questions

Settled on 2026-12-11 for stage 1. The client's change of the same name lists the same questions without another
proposal; each answer is recorded in the log of the contract page. "Default" marks the draft's answer kept unchanged.

1. Names: `recoveryKey`, `alreadyWrittenUserIds`, `s:change-recovery-key` as drafted. The route is
   `POST privacyroom/recoveryKey`, not `recovery-key`: route segments of this repository are camelCase (decided by
   the developer on 2026-12-11, recorded on the contract page before the shapes landed).
2. A wrap of another version for the recovery key: 400 for the request, and in a batch `error` 400 for the file's item.
   Default, 2026-12-11.
3. The date of the planned deletion: `state` only in stage 1; the date field arrives with the stage that adds
   disabling. Default, 2026-12-11.
4. The batch limit and the error of an item: 200 files until the load measurement; `error` with `statusCode` and
   `message`; an empty list answers 200 with an empty list; a file named twice is refused in a write and counts once in a
   read. Default, 2026-12-11.
5. The ids of former keys for the link id check: not needed in stage 1; a settings record of its own in the stage that
   replaces keys. Default, 2026-12-11.
6. The audit trail: both events are recorded in this stage (decision 9, decided by the owner on 2026-12-11). The action
   names are `RecoveryKeyCreated` and `RecoveryKeyWrapsStored`. Default, 2026-12-11.
7. Creating the key does not depend on the `e2e-rooms` app, as the caller's own key operations do not. Default,
   2026-12-11.
8. The batch routes do not need a created key; on a self-hosted portal without one they work for users and links.
   Default, 2026-12-11.
9. A recovery entry whose `publicKeyId` is not the key's `id`: not checked; the client sends the key's `id` there.
   Default, 2026-12-11.
10. The payload of `s:change-recovery-key`: `id` and `state` (decision 5). Recorded on the contract page on 2026-12-11.
11. A recovery entry whose maker's id is not the caller's id: refused with 400 (decision 8). Decided by the developer on
    2026-12-11, asked by the internal review of the key scheme.
12. A public key equal to a former recovery key of the portal: belongs to the stage that replaces keys; stage 1 has one
    key per portal and never retires it.
13. A control wrap kept with the key record: none in stage 1 (decided on 2026-12-11); it returns with the stage that
    verifies wraps.
