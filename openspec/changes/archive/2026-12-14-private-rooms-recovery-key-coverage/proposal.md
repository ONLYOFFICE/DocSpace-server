# Proposal

## Why

Stage 1 gave a self-hosted portal a recovery key that a file key can be wrapped for
(`openspec/changes/archive/2026-12-12-private-rooms-recovery-key-recipient`). A key helps only for the files that hold
a wrap for it. This stage is coverage: a client learns which files of a room still lack the wrap and writes it, the
portal owner sees how much of the portal is covered, a user confirms the key once and not on every device, and the
owner can replace a key nobody has used yet. The web client builds on these shapes in its change of the same name
(`../client/openspec/changes/private-rooms-recovery-key-coverage`).

## What Changes

- The portal owner replaces the recovery key while no file holds a wrap for it: `PUT api/2.0/privacyroom/recoveryKey`
  takes a new public half and answers 200 with a new `id`. With a wrap stored the call answers 409. A wrap for the key
  is stored under the same lock, so none is stored under the former `id`.
- A member who may add content reads the files of a private room that have no wrap for the recovery key and that the
  member holds a key for: `GET api/2.0/privacyroom/{roomId}/recoveryKey/missing`, in pages that continue after the
  last file id received.
- The portal owner reads the coverage of the portal: `GET api/2.0/privacyroom/recoveryKey/coverage` answers the number
  of encrypted files of private rooms, the number without a wrap, and the rooms that have such files, each with its
  title.
- A signed-in user keeps one opaque pin record of their own: `GET` and `PUT api/2.0/privacyroom/recoveryKey/pin`. The
  server stores the value as sent and checks only its size and form. The user's connections learn of a new record
  from `s:change-recovery-key-pin`.
- The rules of stage 1 are completed:
  - the file key write and the link id check read the recovery key from the store, so every instance applies a new
    key at once;
  - deleting the key material of a link keeps the wraps of the recovery key;
  - a public key whose X25519 exchange gives the all-zero value is refused;
  - an entry for the recovery key names the key in `publicKeyId`;
  - one item of `PUT files/access` holds at most 500 entries in `keys`;
  - an item of `PUT files/access` that fails outside its checks carries `error` 500 and does not fail the call;
  - the audit event `RecoveryKeyWrapsStored` names the files.
- The limits of the batch routes and of the new report are measured under load, and the measured values are then
  written into the requirements.
- All of this exists on a self-hosted installation only. On SaaS every new route answers 403.
- No table, column or index is added: the pin is a settings record of the user, and both reports read the existing
  stores of files, rooms and file keys.

Out of this stage: the list of recovery administrators, disabling the key and deleting its wraps, replacing a key that
has wraps, the routes that hand wraps out for recovery, the verification of wraps, and a screen for the coverage
summary.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`:
  - modifies "Another instance learns of a new recovery key within its cache time" (`getFilesSettings`,
    `setEncryptionInfo`, `setExternalLink`): only the settings answer may lag;
  - modifies "The recovery key leaves a record in the audit trail" (`setEncryptionInfo`, `PUT files/access`):
    `RecoveryKeyWrapsStored` names the files;
  - modifies "Membership decides who sees a private room" (`GET privacyroom/recoveryKey/coverage`): the coverage
    summary names to the portal owner, with their titles, the private rooms that have files without a wrap;
  - adds the requirements of the replacement (`PUT privacyroom/recoveryKey`), of the report
    (`GET privacyroom/{roomId}/recoveryKey/missing`), of the coverage summary
    (`GET privacyroom/recoveryKey/coverage`), of the pin record (`GET` and `PUT privacyroom/recoveryKey/pin`), and
    the completed rules of `POST privacyroom/recoveryKey`, `setEncryptionInfo` and `PUT files/access`;
  - modifies "File keys of several files are written in one call": an item holds at most 500 keys and carries
    `error` 500 when the store fails, which the single call does not;
  - modifies "Revoking a link deletes its key material": a wrap stored under the `id` of the recovery key stays.

Read and left as they are:

- `private-rooms`: "The portal owner creates the recovery key", "The public key of the recovery key has a fixed size",
  "The recovery key is reported with the file settings", "Creating the recovery key is announced", "The recovery key
  exists only on a self-hosted installation", "The recovery key is a recipient of file keys", "A wrap for the recovery
  key has a fixed format", "The batch write is limited to 200 files", "A caller reads their own file keys of several files", "The batch read is limited to 200 files": the new
  requirements add rules next to them and none of their sentences stops being true.
- `private-rooms`: "Missing file keys of a room" and "Who may ask for missing file keys" (`getRoomMissingFileKeys`):
  the report of members and links keeps its route, its shape and its callers.
- `private-rooms`: "A link of a private item takes an id of its own", "Deleting an item deletes the key material of
  its links", "Deleting a user deletes their file keys", "Keys and file keys are not backed up".
- `history-and-audit`: "What the audit trail records" is not changed: `RecoveryKeyReplaced` is an audit event by its
  rule.

## Breaks current behaviour

The routes and fields of stage 1 are on this branch only and in no released version, so the callers below are the web
client of this branch and the tests.

- "Another instance learns of a new recovery key within its cache time": `setEncryptionInfo` accepts a wrap for a new
  key, and a new link is refused the key's `id`, on every instance at once. Only `getFilesSettings` may still answer
  from a cached record. No caller loses anything: an id that was skipped before is now stored.
- "The recovery key leaves a record in the audit trail": the description of `RecoveryKeyWrapsStored` gets one more
  value, the ids of the files. The action, its target and its first two values stay. The audit trail report shows the
  text of stage 1; a reader of the raw description sees the added value.
- "Membership decides who sees a private room": the portal owner reads, in the coverage summary only, the `roomId`
  and the `title` of private rooms they are not a member of, when those rooms have files without a wrap for the
  recovery key. On a portal without a recovery key the summary answers 404 and names nothing. Nobody else is
  affected: a DocSpace admin gets 403, the room listings, the room itself, its files and its keys answer the owner as
  before, and the audit trail, letters and webhooks keep hiding the titles.
- `POST privacyroom/recoveryKey` refuses with 400 a public key whose exchange gives the all-zero value. A key pair made
  by a client never has such a public half.
- `setEncryptionInfo` and `PUT files/access` refuse with 400 an entry for the recovery key whose `publicKeyId` is not
  the key's `id`. The web client sends the key's `id` there, and the client of stage 1 writes no wrap for the key.
- `setEncryptionInfo`: a failure of the store while the keys are checked or stored answers 500, on a portal without a
  recovery key too; some such failures answered 403. A lock of the key that cannot be taken answers 503, as every lock
  of the API does.
- `PUT files/access`: an item with more than 500 entries in `keys` carries `error` 400. An item that fails outside
  its checks carries `error` 500 and the other items are answered, where the whole call answered 500. The web client
  reads `error.statusCode` per item; its change of the same name repeats an item with 500 later.
- The web client: no released version calls a route of this stage. On a portal without a recovery key the client of
  this stage sends none of the new requests.
- The OpenAPI document and the published SDKs get five operations with the next regeneration. No existing operation
  changes its shape.
- Webhooks: not affected.
- Socket events: `s:change-recovery-key` is also sent after a replacement, with the new `id`. Its payload is the one of
  stage 1. `s:change-recovery-key-pin` is new: the user's own connections get it after the user stores a pin record.
- Backup and restore: the pin record is a settings record and is part of a backup like every setting; file keys are
  not. A restored portal reports every file of a private room as not covered. This keeps deviation PR4 as it is: the
  change neither fixes it nor makes it worse.
- The portal migration and stored data: nothing stored changes its form.
- A portal without a recovery key: every existing route answers as before while the store answers; a failure of the
  store in `setEncryptionInfo` answers 500 (above). The file key write reads one settings record from the store where
  it read the cached one.
- No other row of `openspec/deviations.md` is touched.

## Impact

- Code: the privacy room controller (five routes), the recovery key manager (replacement, the read from the store,
  the check of the public key), the file key write of the files service and the batch write of the files controller,
  the link id check and the deletion of the key material of a link, the data access of files (two report queries),
  the deletion of a user's personal data (the pin record), the audit texts.
- API: five new operations. The OpenAPI documents and the SDKs are regenerated with the next regular regeneration.
- Tests: `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey`, and the suite on the SaaS stack
  (`web/ASC.Web.Api.Billing.Tests/Tests/RecoveryKey`).
- Paired: `../client` (same change name). `../buildtools` is not touched: every new route starts with
  `api/2.0/privacyroom/`, which the proxy already sends to the files service.
