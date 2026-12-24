# Proposal

## Why

The last review of both branches before the merge asked the server to make five rules of the recovery key exact: what a
recorded verification stands for, which wrap keeps a file recoverable, how many wrong passwords the actions with the key
take, which ids a write of file keys stores nothing under, and who hears about a change of the key. The routes are not in a
released version yet, so the rules cost no released client anything.

## What Changes

- `GET privacyroom/recoveryKey/rooms` holds a new field, `readOn`, the server's time before the page was read.
- **BREAKING** (a route of this branch only) `PUT privacyroom/recoveryKey/verified` takes `startedOn`, the `readOn` the
  verification began with, and stores it as `verifiedOn`: 400 without it or for a time to come. An earlier time than the
  stored one changes nothing.
- **BREAKING** (a route of this branch only) `DELETE files/{fileId}/access/own` answers 409 when a wrap for a former
  recovery key is all that is left besides the caller's key.
- The password of the actions with the key takes at most 5 wrong attempts within 60 seconds and blocks for at least 60
  seconds, whatever the settings of the sign-in; stricter settings apply as they are.
- A write of file keys returns the `id` of a deleted recovery key in `skippedUserIds`, as it does for a replaced and for a
  disabled one.
- The letters about a created or replaced key and about a changed list go to the listed recovery administrators too, as the
  letter about a disabled key does.

Out of this change, by the decision of the plan's owner: the deletion of a disabled key on its date stays as it is.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`: found by the routes `GET privacyroom/recoveryKey/rooms`, `PUT privacyroom/recoveryKey/verified`,
  `DELETE files/{fileId}/access/own`, `POST` and `PUT privacyroom/recoveryKey`, `PUT privacyroom/recoveryKey/admins` and by
  the operationId `setEncryptionInfo`. Modified: the five requirements named below. Added: "The room list of the recovery
  key names the time it was read" and "The listed recovery administrators get letters about the key and the list".

Read and left as they are:

- "Files not checked since the last verification are counted": it counts from `verifiedOn`, whose meaning moves to the begin
  of the verification; the rule and its scenarios hold.
- "No wrap is stored under the id of a replaced key" and "A disabled key takes and gives nothing": they name
  `skippedUserIds` for these ids already.
- "Deleting wraps needs the caller's password" and "A refused password has refusals of its own": the check, its place and
  its types stay; the attempts are those of the modified requirement.
- "Letters about the end of a recovery key": the model of the new letters.
- `access-settings`: the routes of the sign-in settings and the sign-in itself do not change.

## Breaks current behaviour

None of the routes with the recovery key is in a released version.

- "The time of a finished verification is stored and reported": `startedOn` is required, so a call without it answers 400
  where it answered 200, and `verifiedOn` is the time sent instead of the time of the call.
- "A file key nobody could issue again stays": 409 where a wrap for the former key alone gave 204. The user calls it again
  once the file has a wrap for the current key.
- "Changing the recovery key or the list needs the caller's password": a portal whose sign-in tolerates more than 5
  attempts, or a shorter period or block than 60 seconds, blocks earlier or longer on these routes. With the default
  settings nothing changes.
- "The id of a former recovery key is not reused": it names the write of file keys now.
- "The portal owner gets letters about the recovery key": the owner's letters stay; a call of the owner now queues letters
  for others.
- The web client: a released version calls none of the changed routes of the key and reads no new field. The client of this
  branch sends `startedOn`; its team proposed the shape and handles the 409 of the own key already.
- The OpenAPI document and the SDKs: one new field in one answer and one in one request. The published ones do not hold these
  operations yet.
- Webhooks, socket events, backup and restore, the portal migration: no change. Stored data: a `verifiedOn` stored before the
  change stays valid as a time and is replaced by the next verification.
- `openspec/deviations.md`: no row is touched.

## Impact

`RecoveryKeyManager`, `FileStorageService`, `BruteForceLoginManager`, `NotifyClient`, `PrivacyRoomController`, one request and
one response DTO, the text of one letter in 30 languages. No change of the database schema. A portal without a recovery key
sees no difference, except that the list of recovery administrators, which it may have, sends its letters to the listed too.
