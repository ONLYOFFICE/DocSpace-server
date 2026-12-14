# Proposal

## Why

Stage 1 made the recovery key of a self-hosted portal a recipient of file keys, and stage 2 covered the files with
wraps for it (`openspec/changes/archive/2026-12-12-private-rooms-recovery-key-recipient`,
`openspec/changes/archive/2026-12-14-private-rooms-recovery-key-coverage`). A wrap is of use only when somebody may
open it for a user. This stage is restore, part 3a of the plan: the portal owner names the recovery administrators,
and a recovery administrator gives a user who holds a new personal key the file keys of their rooms again. The stage
also completes rules of stages 1 and 2 that their review named. The web client builds on these shapes in its change of
the same name (`../client/openspec/changes/private-rooms-recovery-key-restore`).

## What Changes

- The portal owner keeps the list of recovery administrators: `GET` and `PUT privacyroom/recoveryKey/admins`. Only an
  active DocSpace admin can be listed; the portal owner is always one and is not stored. A listed user who is demoted,
  disabled or deleted stops being a recovery administrator with the next call.
- A recovery administrator, who need not be a member of any room, works for one user through five routes under
  `privacyroom/recoveryKey/users/{userId}`: the private rooms of the user that have files to recover (`rooms`), the
  files of one room (`rooms/{roomId}/files`), the wraps of the recovery key of those files (`rooms/{roomId}/wraps`),
  the public keys of the user (`keys`), and the write of the new file keys (`rooms/{roomId}/access`). Each route makes
  its own checks; the access rules of rooms and files get no exception.
- A file needs recovery for a user when the user holds no file key made for a key pair of their current set.
- Handing wraps out and writing file keys for a user are recorded in the audit trail, one event per call, and in no
  history of a file or a room.
- **BREAKING** for the routes of stages 1 and 2: `POST` and `PUT privacyroom/recoveryKey` take the owner's
  `passwordHash` next to `publicKey` and check it as the sign-in does, behind the same guard against repeated
  attempts. A wrong password answers 403, an owner whose account has no password 422, and nothing changes.
- `recoveryKey` of `getFilesSettings` carries `isRecoveryAdmin` for a caller who is a recovery administrator, so a
  client learns it without a call of its own.
- **BREAKING** on every portal, SaaS included: `setEncryptionInfo` and `PUT files/access` replace the stored file key
  of another recipient only for the owner or a manager of the room, or when the stored key was made for a key pair the
  recipient no longer holds. Any other such entry is not stored and its recipient is named in the new list
  `refusedUserIds` of the answer; the other entries of the call are stored. A recipient's first key is written as
  before by whoever may add content.
- `setEncryptionInfo` takes at most 500 entries in `keys`, and a `privateKeyEnc` of at most 4096 characters; the same
  size applies to an item of `PUT files/access`. A recipient named twice in one write answers 400.
- The rules of stages 1 and 2 are completed:
  - a stored creation, replacement or wrap is recorded and announced also when the lock of the key cannot be released
    afterwards;
  - the pin record of a deleted user is deleted on a self-hosted installation only;
  - the replacement of the key answers 409 only for a wrap of a file the coverage summary counts, and deletes the
    wraps of other files with the former key;
  - the coverage summary answers 404 while the `e2e-rooms` app is off.
- All new routes exist on a self-hosted installation only. On SaaS each answers 403.
- No table, column or index is added: the list is a settings record of the portal, and the new reports read the
  existing stores of rooms, files, file keys and personal keys.

Out of this stage (part 3b and later): reading the header of a file for recovery, deleting the wraps of the recovery
key, naming a successor, rooms without an owner, the verification of wraps, disabling the key, a screen of the
coverage summary.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`:
  - modifies "Issuing file keys" (`setEncryptionInfo`): an entry that would replace a stored key the caller may not
    replace is not stored and is answered in `refusedUserIds`;
  - modifies "An item of the batch write holds at most 500 keys" (`PUT files/access`, `setEncryptionInfo`): the single
    call has the same limit and answers 400;
  - modifies "The portal owner replaces a recovery key that has no wraps" (`PUT privacyroom/recoveryKey`): 409 for a
    wrap of a file the coverage summary counts;
  - modifies "Coverage of the portal by the recovery key" (`GET privacyroom/recoveryKey/coverage`): 404 while the
    `e2e-rooms` app is off;
  - modifies "The pin record is deleted with its user": on a self-hosted installation only;
  - modifies "The portal owner creates the recovery key" (`POST privacyroom/recoveryKey`): the request carries
    `passwordHash` too;
  - modifies "The recovery key is reported with the file settings" (`getFilesSettings`): `isRecoveryAdmin`;
  - modifies "Membership decides who sees a private room" (`GET privacyroom/recoveryKey/users/{userId}/rooms`): a
    recovery administrator reads the `roomId` and `title` of the private rooms of a user that have files to recover;
  - adds the requirements of the replacement rule and the limits of the file key writes, of the list of recovery
    administrators (`GET` and `PUT privacyroom/recoveryKey/admins`), of the five recovery routes, of their audit
    events, and the completed rules above.

Read and left as they are:

- `private-rooms`: "File keys of several files are written in one call" and "A batch item that fails outside its
  checks carries error 500": an item is still handled as `setEncryptionInfo` handles its file, so the new rules reach
  the batch through it. "The batch write is limited to 200 files", "A caller reads their own file keys of several
  files", "The batch read is limited to 200 files".
- `private-rooms`: "The recovery key is a recipient of file keys", "A wrap for the recovery key has a fixed format",
  "An entry for the recovery key names the key in publicKeyId", "The wrap for the recovery key does not follow its
  writer": the wrap for the key stays written once, whoever sends it.
- `private-rooms`: "No wrap stays under the id of a replaced key", "Replacing the recovery key is announced and
  recorded", "The recovery key leaves a record in the audit trail", "Creating the recovery key is announced", "The
  public key of the recovery key has a fixed size", "The public key of the recovery key gives a usable exchange": the
  new requirements add rules next to them and none of their sentences stops being true; a call of their scenarios
  carries the owner's `passwordHash`.
- `private-rooms`: "Missing file keys of a room", "Who may ask for missing file keys", "Access keys of a room",
  "Reading file keys and public keys of a file", "The new owner must hold the file keys", "Leaving a private room
  revokes file keys", "Disabling a user deletes their file keys", "Deleting a user deletes their file keys".
- `private-rooms`: "Titles in the audit trail", "Private entries answer as missing while the app is off", "The routes
  of the recovery key answer 403 where it does not exist".
- `history-and-audit`: "What the audit trail records" is not changed: the three new actions are audit events by its
  rule.

## Breaks current behaviour

- "Issuing file keys", on every portal including SaaS, released clients included. `setEncryptionInfo` and an item of
  `PUT files/access` no longer replace every stored key they name. The stored key of another recipient is replaced
  when the caller is the owner or a manager of the room (may change the room's access), or when the stored key names
  a key pair that is not in the recipient's current set. Otherwise the entry is not stored, the stored key stays, and
  the answer names the recipient in `refusedUserIds`; the call still answers 200. A caller's own key and a
  recipient's first key are written as before. The flows of the released web client keep working (design.md, "Flows
  that write a key for somebody else"): upload, invitation, the retry of a pending access, link creation and owner
  change write first keys or run for a manager; the re-wrap for a member with a new key pair replaces a key of a
  former pair. A released client ignores the unknown list, and the recipient it names keeps a key that opens the file.
- `setEncryptionInfo`: more than 500 entries in `keys`, a `privateKeyEnc` of more than 4096 characters, or a
  recipient named twice answers 400 and stores nothing, on every portal. The web client sends one entry per recipient
  and wraps of a few hundred characters; the limit of the size is agreed with the client team before code (task 1.2).
  In `PUT files/access` the item carries `error` 400.
- "An item of the batch write holds at most 500 keys": only its last sentence changes, with the line above.
- "The portal owner replaces a recovery key that has no wraps": a wrap of a file that no private room holds any more
  does not answer 409; such wraps are deleted when the key is replaced. A caller that got 409 before may now get 200.
- "Coverage of the portal by the recovery key": while the `e2e-rooms` app is off the portal owner gets 404 where the
  summary answered 200. No screen reads the summary yet.
- "The pin record is deleted with its user": on SaaS the deletion of a user reads and writes no pin record. Nothing a
  caller sees changes: no pin record is stored there.
- "Membership decides who sees a private room": a recovery administrator reads, through
  `GET privacyroom/recoveryKey/users/{userId}/rooms` only, the `roomId` and `title` of private rooms they are not a
  member of, when the named user is a member and has files to recover there. Nobody else is affected: the room
  listings, the room, its files and its keys answer as before, and the audit trail keeps hiding the titles.
- "The portal owner creates the recovery key" and the replacement: the request of `POST` and of
  `PUT privacyroom/recoveryKey` gains `passwordHash`, and a call without it answers 400. The routes are on this
  branch only and in no released version; their caller is the web client of this branch. The client of stage 2 sends
  `publicKey` alone, so its creation and replacement calls are refused with 400 until it sends the field; no screen
  of that client calls them. The replacement's answer for the current `publicKey` needs the password too.
- "The recovery key is reported with the file settings": `recoveryKey` gains the optional `isRecoveryAdmin`. A client
  that does not know it ignores it; nothing else of the answer changes.
- The web client: a released version calls none of the new routes. On a portal without a recovery key the client of
  this stage sends none of the new requests.
- The OpenAPI document and the published SDKs get seven operations, `refusedUserIds` in two answers, `passwordHash`
  in two requests and `isRecoveryAdmin` in the settings with the next regeneration. No existing operation loses a
  field; `POST` and `PUT privacyroom/recoveryKey` gain the status 422.
- Webhooks: not affected.
- Socket events: `s:change-recovery-key-admins` is new, sent to the connections of the portal owner and of each user
  the list gained or lost. The existing events keep their payloads.
- Backup and restore: the list is a settings record and is part of a backup like every setting; file keys are not.
  Deviation PR4 stays as it is: the change neither fixes it nor makes it worse.
- The portal migration and stored data: nothing stored changes its form. Stored file keys are not rewritten; the
  replacement rule reads `publicKeyId` of a stored key as it was sent.
- A portal without a recovery key: every existing route answers as before, except the rule and the limits of the file
  key writes above.
- Deviation PR11 (the two writes of a member's removal) is read and not touched. No other row of
  `openspec/deviations.md` is touched.

## Impact

- Code: the privacy room controller (seven routes), the recovery key manager (the list, the order of record and lock,
  the replacement), the file key write of the files service and both controllers of it, the data access of files (the
  query of files to recover, the rows of named recipients, an insert that keeps a stored row), the deletion of a
  user's personal data, the socket notifier and the socket service (one event), the audit texts and mappers.
- API: seven new operations; `refusedUserIds` in the answers of `setEncryptionInfo` and `PUT files/access`. The
  OpenAPI documents and the SDKs are regenerated with the next regular regeneration.
- Tests: `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey`, unit tests in `common/Tests/ASC.Core.Common.Tests`,
  and the suite on the SaaS stack (`web/ASC.Web.Api.Billing.Tests/Tests/RecoveryKey`).
- Paired: `../client` (same change name). `../buildtools` is not touched: every new route starts with
  `api/2.0/privacyroom/`, which the proxy already sends to the files service.
