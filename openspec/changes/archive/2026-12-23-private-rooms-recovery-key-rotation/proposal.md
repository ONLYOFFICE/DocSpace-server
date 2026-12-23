# Proposal

## Why

Stage 4a gave a recovery key an end (`private-rooms-recovery-key-lifecycle`), but a key that files have wraps for still
cannot be changed: `PUT privacyroom/recoveryKey` answers 409. An organization that changes the people who know the 24
words, or fears that somebody else knows them, can only delete the key with everything prepared for it. This stage, 4b,
changes such a key and keeps every prepared file recoverable on the way: the new key works at once, the wraps of the
former one stay, recovery administrators carry them over, and the portal owner ends the change.

The client half of the change has the same name in `../client` and is pushed (`8249a3d44c4`).

## What Changes

- **BREAKING** (a route of this branch only) `PUT privacyroom/recoveryKey` replaces a key that has wraps and deletes none of
  them. It takes `phraseMayBeKnown`. It answers 409 while wraps of a former key are stored.
- **BREAKING** (a route of this branch only) `PUT privacyroom/recoveryKey/disable` answers 409 while wraps of a former key
  are stored.
- Three routes: `PUT privacyroom/recoveryKey/rooms/{roomId}/wraps`, `DELETE privacyroom/recoveryKey/former` and
  `GET privacyroom/recoveryKey/former/users`.
- The two reads of a room, its wraps and its headers, take the id of the former key.
- `recoveryKey` of the file settings gains `createdOn` and `formerKeys`, and for recovery administrators `formerKey` and
  `deletionDelay`.
- The coverage summary, its rooms and the room list gain `formerKeyFiles`.
- A file whose only key of the user was issued with a former recovery key needs recovery, and the recovery write replaces
  that key in one step.
- The recovery write refuses a key issued with a former recovery key, and a room gets no new owner who holds no key of a file
  that rests on the former key alone.
- Two audit events, for the wraps a recovery administrator stores and for the deletion of the former ones.

Out of this stage: recovery with the former key itself, a change that runs without a person, a list of the files or the
people who have not trusted the new key, legal texts and the outside review (stage 5).

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`: found by the routes under `privacyroom/recoveryKey` and by `getFilesSettings`. Modified and removed: the
  requirements named below. Added: the fields of the settings, the mark of a known phrase, the deletion of the former
  wraps, the reads by the id of the former key, the write of wraps by a recovery administrator, the count, the users who
  hold issued keys, the audit events.

Read and left as they are:

- `private-rooms`: "The recovery key is a recipient of file keys", "A wrap for the recovery key has a fixed format": the
  member's writes do not change. "Files of a room without a wrap for the recovery key": a file with a wrap for the former
  key alone is listed, so members prepare it again. "A recovery administrator deletes wraps of the recovery key": the current key
  only. "The wraps of a disabled key are deleted on its date": a key with a change open cannot be disabled, so the pass
  never meets two keys with wraps.
- `history-and-audit`: "What the audit trail records": the new actions are audit events by its rule.

## Breaks current behaviour

No route named here is in a released version, except `getFilesSettings`.

- "A recovery key that has no wraps is replaced" (renamed "The recovery key is replaced"): 200 where it answered 409 for a
  file with a wrap; 409 while wraps of a former key are stored.
- "No wrap stays under the id of a replaced key" (renamed "No wrap is stored under the id of a replaced key"): wraps stored
  before the replacement stay under the former `id`.
- "A replacement deletes the wraps left under the former key" (removed).
- "Replacing the recovery key is announced and recorded": the event also holds the mark.
- "Files that need recovery for a user": a file whose key was issued with a former recovery key counts too.
- "A recovery administrator writes file keys for the user": 409 in the item for a key issued with a former recovery key.
- "A recovery administrator assigns an owner to a private room": during a change a file with a wrap for the former key alone
  counts too, so its missing key is 409.
- "A recovery administrator disables the recovery key": one more 409.
- "The id of a former recovery key is not reused": the file settings and the answers that describe the key return the former
  ids.
- "The wraps of a room are read in pages", "Header bytes of files that have a wrap": as before without `keyId`; with that
  of the former key they serve its files.
- "Changed file keys of a private room are announced": the write of wraps by a recovery administrator announces them too.
- "Changing the recovery key or the list needs the caller's password", "Stored and deleted wraps are announced", "A stored
  change of the recovery key is recorded whatever follows": they name the new routes.
- The web client: a released version calls none of these routes and does not read the new fields. The client of this
  branch refuses to replace a key with wraps before it asks the server; the paired change removes that.
- The OpenAPI document and the SDKs: three operations, one field in three requests, new fields in three answers. No
  operation loses a field.
- Webhooks: none. Socket events: no new one; `s:change-recovery-key`, `s:change-recovery-key-coverage` and
  `s:change-room-file-keys` are sent in more cases.
- Backup and restore, portal migration, stored data: the mark and the time of creation are fields of the stored settings
  of the key. A record without them is read as a key without a date, and a former key without the mark. No table changes.
- A portal without a recovery key: every answer as before, and no new query.
- `openspec/deviations.md`: no row is touched.

## Impact

- Code: the settings record of the key, the recovery key manager, the privacy room controller (three routes), the settings
  answer, the file key queries of recovery and coverage, the audit actions with their texts and mappers.
- API: three new operations and the fields above.
- Tests: `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey`, unit tests in `common/Tests/ASC.Core.Common.Tests`, the
  SaaS suite in `web/ASC.Web.Api.Billing.Tests/Tests/RecoveryKey`.
- Paired: `../client` (same change name). `../buildtools` is not touched.
