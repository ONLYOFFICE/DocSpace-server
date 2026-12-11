# Proposal

## Why

On a self-hosted installation the portal owner wants a way to return access to the files of private rooms when a person
loses their key, or to hand the files of a person who left to a successor. The first stage gives the server a recovery
key that a file key can be wrapped for, next to members and links. It also gives clients batch routes, so that the
files a portal already has can be covered without one request per file. The web client builds on these shapes in its
change of the same name (`../client/openspec/changes/private-rooms-recovery-key-recipient`).

## What Changes

- The portal owner creates one recovery key for the portal: `POST api/2.0/privacyroom/recovery-key` takes the public
  half and answers 201 with an `id` the server issues. The private half and the secret it is derived from never reach
  the server.
- `getFilesSettings` reports the key as one optional field, `recoveryKey` (`id`, `publicKey`, `state`), to every
  signed-in caller. A portal without a key has no such field. Creating the key is announced over the socket.
- `setEncryptionInfo` accepts one more kind of recipient: an entry whose `userId` is the `id` of the recovery key. Such
  a wrap is stored once per file, has a fixed format (version 3, 102 bytes), and is not tied to the member who wrote
  it. The answer gets one more field, `alreadyWrittenUserIds`.
- Two batch routes: `PUT api/2.0/files/access` writes file keys for several files, `POST api/2.0/files/access/own`
  reads the caller's own file keys for several files. Each file passes the checks of the single-file call.
- A link of a private item cannot take the `id` of the recovery key as its `linkId`.
- All of this exists on a self-hosted installation only. On SaaS the three new routes answer 403 and `recoveryKey` is
  never reported.
- No table, column or index is added: the key is a settings record of the portal, and its wraps are rows of the
  existing file keys store under the key's `id`.

Out of this stage: the list of recovery administrators, disabling the key and deleting its wraps, replacing the key,
coverage reports, the routes that hand wraps out for recovery, and the audit actions of those later stages. The two
audit events of this stage, the creation of the key and the storing of wraps for it, are part of it (decided by the
owner on 2026-12-11).

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`:
  - modifies "Issuing file keys" (`setEncryptionInfo`, `PUT files/{fileId}/access`): the answer gets
    `alreadyWrittenUserIds`;
  - modifies "A link of a private item takes an id of its own" (`setExternalLink`, `linkId`): the recovery key's `id`
    is refused too;
  - adds the requirements of the recovery key (`POST privacyroom/recovery-key`, `recoveryKey` of `getFilesSettings`),
    of the recovery key as a recipient of `setEncryptionInfo`, and of the batch routes (`PUT files/access`,
    `POST files/access/own`).

Read and left as they are:

- `private-rooms`: "Access keys of a room" (`getUserKeysForRoom`), "Missing file keys of a room"
  (`getRoomMissingFileKeys`), "Reading file keys and public keys of a file" (`getEncryptionInfo`,
  `getEncryptionAccess`), "Keys and file keys are not backed up", "The portal switches external links of private
  rooms" (`getFilesSettings`).
- `files-settings`: "Encryption data of a file" (`getEncryptionInfo`). The batch read answers `fileKeys` in its shape.
- `history-and-audit`: the scenario "File key events of a private room" (`FileKeysSet`) stays true for users and links.
  That a wrap for the recovery key records no such event, and which events of their own the recovery key records, is
  stated in `private-rooms`. "What the audit trail records" is not changed: both new actions are audit events by its rule.

## Breaks current behaviour

- "Issuing file keys": the answer of `setEncryptionInfo` carries one more field, `alreadyWrittenUserIds`, an empty list
  on every portal without a recovery key. Statuses, `skippedUserIds`, what is stored and what is recorded stay as they
  are for users and links.
  - The web client reads `skippedUserIds` only and ignores an unknown field. Its change of the same name starts
    reading the new one and adds it to its mock of the route, whose contract test compares the whole answer.
  - The OpenAPI document and the published SDKs get the field with the next regeneration. A client generated earlier
    ignores it.
  - Webhooks, socket events, the portal migration and stored data are not affected.
- "A link of a private item takes an id of its own": a new link whose `linkId` is the `id` of the recovery key answers
  400. The `id` is issued by the server at random, so no existing link holds it, and a client that generates its own
  link ids does not meet it. Nobody is affected on a portal without a recovery key.
- `getFilesSettings` gets one optional field. It is absent until the portal owner creates a key, so the answer of a
  portal that never creates one is the same as before.
- New socket event `s:change-recovery-key`. Existing events are not changed.
- Backup and restore: the settings record of the recovery key is part of a backup like every portal setting, while file
  keys are not ("Keys and file keys are not backed up"). A restored portal reports the key and holds no wraps for it.
  This keeps deviation PR4 as it is: the change neither fixes it nor makes it worse.
- No other row of `openspec/deviations.md` is touched.

## Impact

- Code: the privacy room controller and its key helper (the new route and settings record), the file settings answer,
  the file key write of the files service and its data access, the files controller (two batch routes), the link id
  check of private links, the quota socket notifier and the socket service (`common/ASC.Socket.IO`).
- API: three new operations, one new response field, one new optional settings field. The OpenAPI documents and the
  SDKs are regenerated with the next regular regeneration.
- Tests: `products/ASC.Files/Tests/Tests/08_Private`, and a suite on the SaaS stack for the refusals there.
- Paired: `../client` (same change name). `../buildtools` is not touched: every new route starts with
  `api/2.0/files/` or `api/2.0/privacyroom/`, which the proxy already sends to the files service.
