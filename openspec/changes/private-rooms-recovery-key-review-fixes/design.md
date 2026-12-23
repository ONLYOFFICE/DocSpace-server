# Design

## Context

Read in the code on 2026-12-23 at `4de99bbe6c`:

- `FileStorageService.DeleteOwnFileKeyAsync` checks the file, the read right, the room and the archive, then deletes the
  caller's row with `DeleteFileKeysAsync` and announces the room. It takes no lock.
- A file key is a row (portal, file, recipient) with `PublicKeyId`, the key pair it was made for. The recipient is a user, a
  link or a recovery key. Rows of a user go when the user leaves the room, is disabled or is deleted, so the row of another
  user is the row of a member.
- `RecoveryKeyManager.RunLockedAsync` runs a change under the lock of the key: creation, replacement, disabling, deletion of
  the key, of the former wraps and of a room's wraps, and every stored wrap.
- `SetRoomWrapsAsync` and `DeleteFormerWrapsAsync` take `id`, check it for null and zeros before the password and compare it
  under the lock. `DeleteRoomWrapsAsync` reads the current key under the lock and has no `id`.
- `MessageService.SendStoredAsync` is new in this branch. Only events of the recovery key go through it.

## Goals / Non-Goals

Goals: a call of a user never ends the last way back to a file by itself; a deletion of wraps touches the key the
administrator checked and no other. No change of the database schema.

Non-goals: a check that a stored key really opens the file, which the server cannot make; a guard in the other ways a key
goes (leaving a room, disabling an account, deleting a key pair), which have rules of their own.

## Decisions

1. **What counts as a way back**: a row of another user made for a key pair that user holds now, or a wrap for a key that
   recovery works with. The rule of the pair is that of "A file key made for a former key pair is missing". A set that
   cannot be read does not count here, though it does in that report: a refusal costs a repeated call, a deletion costs the
   file. Rejected: any row of another user, which also counts the rows nobody can open any more.
2. **A link does not count.** Its wrap is opened with the secret of the link, and nobody issues keys to members from it.
3. **The recovery keys that count**: the current one in `state` `active`, and the former one while its wraps are stored,
   since its files can still be carried over. A disabled key serves no wrap and is deleted on its date; when the owner
   enables it, the user repeats the call.
4. **409, without a type.** It is the only 409 of the route, so the status is enough for the client.
5. **No key of the caller, no refusal**: 204 as before, so a repeated call stays safe. The check comes last, after the archive.
6. **Under the lock of the key.** The check and the deletion run in `RunLockedAsync`, so two holders cannot both pass, and the
   wraps, the state and the id of the key do not change in between. One lock of the portal is enough: the call is a rare,
   manual step. Rejected: a lock per file, which would not cover the deletion of wraps. A key pair deleted by its owner at the
   same moment is not covered; the file is then in the state of any file whose holders deleted their pairs.
7. **One query** returns the other rows of the file, the recipient and `PublicKeyId`, without the caller's; links and pairs
   are told apart in the code by the key sets of the recipients. A file has as many rows as the room has members and links.
8. **`id` of the deletion of wraps** has the name, the checks and the order it has in the two neighbours: missing or zeros 400
   with the checks of the list, before the password; another key 409 under the lock, after the password and after 404 for no
   active key. The `id` of the former key is another key too: its wraps go with `DELETE privacyroom/recoveryKey/former`. An empty
   list is answered before the lock, as now, whatever the `id`.
9. **`SendStoredAsync` returns 0 only with the audit trail off**; in every other case it returns the id of the stored event
   or null. The callers do not change: null is 500 for a read and a line in the log for a change.

## Risks / Trade-offs

- [The refusal keeps a key the user cannot open] → it does no harm: such a key can be replaced, and the call works as soon as
  the file has a wrap or another holder.
- [The call waits for a batch that stores wraps, since both take the lock of the key] → 503 after the wait of the lock, as the
  other calls under it; nothing is deleted.
- [The client of the branch sends no `id` until its half lands] → its deletion of broken wraps answers 400 in between; the
  commits of both halves are named to each other, and no stand run of the verification falls in between.
