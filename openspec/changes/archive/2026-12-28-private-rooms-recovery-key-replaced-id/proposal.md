# Proposal

## Why

The review of the pull requests asked for two shapes at the seam of the server and the client: a replacement names the
recovery key it replaces, as every other change of the key does, and the event of a deleted key says that the key was
deleted. The route and the event are still unreleased, so both cost no released client anything.

## What Changes

- **BREAKING** (a route of this branch only) `PUT privacyroom/recoveryKey` takes `id`, the recovery key to replace: 400
  without it, 409 when another key is the current one. The current key's `publicKey` still answers 200 and changes nothing,
  whatever key `id` names, so a call whose answer was lost can be repeated.
- **BREAKING** (an event of this branch only) `s:change-recovery-key` of a deleted key carries `state` `deleted` where it
  carried `disabled`. The states of the API stay `active` and `disabled`.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`: found by the routes `PUT privacyroom/recoveryKey` (`replaceRecoveryKey`) and
  `DELETE privacyroom/recoveryKey` (`deleteRecoveryKey`) and by the event `s:change-recovery-key`. Added: "A replacement
  names the key it replaces". Modified: the requirements named below.

Read and left as they are: "Replacing the recovery key is announced and recorded" (a refusal with 409 already sends and
records nothing), "The mark of a known phrase is set by the replacement alone" (the mark goes to the key that is replaced,
which is now the one the caller named), "Creating the recovery key is announced".

## Breaks current behaviour

Neither the route nor the event is in a released version.

- "The recovery key is replaced": the call takes `id`. A call without it answers 400 where it answered 200; one with the
  `id` of another key answers 409.
- "Changing the recovery key or the list needs the caller's password": the scenarios "Right password" and "Order of
  refusals" name `id`; a missing one is refused before the password is checked.
- "A disabled key takes and gives nothing": the scenario "Another key" names `id`; the answer stays 409.
- "The portal owner deletes a disabled key at once" and "The wraps of a disabled key are deleted on its date": the event
  they send has `state` `deleted`.
- The web client: a released version neither calls the route nor listens to the event. The client of this branch does both;
  its team asked for these shapes, sends `id` and stops reading the settings again once the deleted key is gone from them.
- The OpenAPI document and the SDKs: one new field in one request. The published ones do not hold the operation yet.
- Socket events: the value above; the name, the room and the fields of the event stay.
- Webhooks, backup and restore, the portal migration, stored data: no change.
- `openspec/deviations.md`: no row is touched.

## Impact

`RecoveryKeyManager`, `PrivacyRoomController`, `ReplaceRecoveryKeyRequestDto`, the comment of `QuotaSocketManager`, the
document of the Files API. No change of the database schema. A portal that never creates the key sees no difference.
