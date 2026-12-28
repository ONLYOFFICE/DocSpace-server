# Design

## Context

Read in the code on 2026-12-28 at `6c2e29e4c3`:

- `RecoveryKeyManager.ReplaceAsync` checks the caller, `publicKey` and the password, then works under the lock of the key on
  the record read again: no key 404, a disabled key 409, the current `publicKey` 200, an unfinished change 409, then the save.
- `DisableAsync`, `EnableAsync`, `DeleteAsync`, `SetVerifiedAsync`, `SetRoomWrapsAsync`, `DeleteRoomWrapsAsync` and
  `DeleteFormerWrapsAsync` already take the `id` of the key and answer 409 for another one.
- `AnnounceAsync` sends the `id` and the serialized `RecoveryKeyState` of a record. `RecordDeletedAsync` calls it with the
  record read before the deletion, whose state is `disabled`. Both ways of a deletion, the call of the owner and the
  background pass, end there. The hub passes `id` and `state` on as they come.

## Goals / Non-Goals

Goals: a replacement changes the key its caller saw and no other; a client tells a deletion from a disabling by the event.

Non-goals: a new status or an `error.type` for the refusal; a new state of the API; any change of `POST
privacyroom/recoveryKey`, which already answers 409 when a key exists.

## Decisions

1. **`id` is required**, a nullable GUID like in the other changes of the key: missing, null or zeros 400. Rejected: an
   optional `id`, which leaves a call without it as it was. The rule costs nothing while the route is unreleased.
2. **The place of the 400**: after the check of the caller, together with that of `publicKey` and before the password, so a
   malformed call is not counted as a wrong attempt ("Changing the recovery key or the list needs the caller's password").
3. **The comparison is under the lock**, on the record read again there, after 404 for no key, 409 for a disabled key and
   200 for the current `publicKey`, and before the check of an unfinished change. The `publicKey` comes first so that a
   repeated call gets the key it made, although its `id` is now a former one ("The recovery key is replaced", "The same
   public key").
4. **409 without a type**, with the message the neighbours have. Whatever the reason of a 409 on this route, the client
   reads the settings again and shows the key as it is.
5. **`deleted` is a value of the event only.** `RecoveryKeyState` gets no member: it is published as the state of a key in the
   settings, and a deleted key is not in them. `AnnounceAsync` takes the `id` and the text of the state; the callers with
   a record pass its state, `RecordDeletedAsync` passes `deleted`.

Existing data: nothing stored changes, so the modified requirements hold for a key created before the change.

## Risks / Trade-offs

- [The client of the branch sends no `id` until its half lands] → its replacement answers 400 in between; the present server
  does not read the field, so the client can send it first. Both halves land before the merge.
- [A page that did not hold the deleted key learns nothing from its settings] → `deleted` tells it that a missing key is the
  final state.

## Joint run

On 2026-12-28 the client team ran the server at `de158de803` with the client at `769ceef3a56` on a new portal; the server
logged no error about the key. The whole table is in the client's change `private-rooms-recovery-key-release`, `design.md`
(client commit `3c5e7cd948c`). For this change:

- `PUT privacyroom/recoveryKey` without `id` and with zeros answered 400, with the `id` of a former key 409, and with that
  `id` and the current public key 200 with the current key.
- A replacement whose answer was lost was sent again with the same `id`: 200 with the same new key, one former key added,
  one event.
- After a deletion by the owner and after one on the date all seven open pages got the `id` of the key with `state`
  `deleted`.
