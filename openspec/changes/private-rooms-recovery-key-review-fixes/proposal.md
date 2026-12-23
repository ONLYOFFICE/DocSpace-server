# Proposal

## Why

The review of both branches before the merge asked for two rules the routes of the recovery key do not have yet: a user's
own file key stays while nobody else could issue it again, and a deletion of wraps names the key it is meant for. Both
routes are still unreleased, so the rules cost no released client anything.

## What Changes

- **BREAKING** (a route of this branch only) `DELETE files/{fileId}/access/own` answers 409 and deletes nothing when the
  caller holds a key of the file and nobody else could issue one.
- **BREAKING** (a route of this branch only) `DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` takes `id`, the current
  recovery key: 400 without it, 409 for the `id` of another key.
- The requirement "The events of the recovery key are saved before the answer" stays as it is. The code follows it to the
  letter, "with the audit trail off" being the only case that stores nothing, and the reads of one user's wraps and of
  header bytes get tests of the whole route, as the read of a room's wraps has.

Out of this change: the other remarks of the review, which wait until after the merge.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`: found by the routes `DELETE files/{fileId}/access/own` and
  `DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps`. Modified: the requirements named below. Added: "A file key nobody
  could issue again stays".

Read and left as they are:

- `private-rooms`: "The events of the recovery key are saved before the answer", see above. "A file key made for a former
  key pair is missing": the new refusal reads the key pairs of a user as this report does, except a key set that cannot be
  read, which does not count here. "A recovery administrator stores wraps for the current key" and "The wraps of a former key
  stay until the portal owner deletes them": they take `id` already, and the deletion now answers for it as they do.

## Breaks current behaviour

Neither route is in a released version.

- "A user removes their own file key": one more answer, 409, where the call answered 204 and deleted the key.
- "A recovery administrator deletes wraps of the recovery key": `id` is required, so a call without it answers 400 where it
  answered 200; 409 for another key. The scenario "Deletion and replacement at once" says what each call answers.
- "Deleting wraps needs the caller's password": the scenario "Order of refusals" names the place of the two new refusals.
- The web client: a released version calls neither route. The client of this branch calls both and has to send `id` and to
  explain the 409 of the own key; its team learns the shapes from the journal of the contract page.
- The OpenAPI document and the SDKs: one new field in one request, 409 for two operations. The published ones do not hold
  these operations yet.
- Webhooks, socket events, backup and restore, the portal migration, stored data: no change. A refused call sends and
  records nothing.
- `openspec/deviations.md`: no row is touched.

## Impact

`FileStorageService`, `RecoveryKeyManager`, `FileDao` with one new query, `FilesController`, `PrivacyRoomController`, one
request DTO, `MessageService`. No change of the database schema. The portal without a recovery key: only the refusal of
`DELETE files/{fileId}/access/own` applies there, by the keys of the other members.
