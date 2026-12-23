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
   file. Rejected: any row of another user, which also counts the rows nobody can open any more. The role of the other user is
   not asked: one who may only read cannot issue the key at once, but opens it, and issues it when a room manager raises the
   role, so the file is not lost.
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
7. **One query** returns the rows of the file, the recipient and `PublicKeyId`, the caller's own included, which tells
   whether there is anything to delete; links and pairs are told apart in the code by the key sets of the recipients, read in
   one more query when no wrap decides. A file has as many rows as the room has members and links.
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

## Closing runs

On 2026-12-23, on `e52e7390c5` with this change. "Base" is the list of "Tests failing on the base" of the archived change
`2026-12-23-private-rooms-recovery-key-rotation`, compared by name.

| Run | Tests | Failed | Against the base |
|---|---|---|---|
| the 12 classes of tasks 2 to 4 without the product change | 79 | 12 | the new behaviour |
| the same with it | 79 | 0 | none |
| `RecoveryAuditOrderTests` without the product change, and with it | 9 | 2, then 0 | the new behaviour, none |
| `_08_Privacy`, whole | 1363 | 23 | the same, none new |
| `ASC.Core.Common.Tests`, whole | 3752 | 2 | the same one, and one named below |

The one is `OFormRequestManagerTests::Get_FileHostKeepsFailing_LeavesTheCircuitOfTheListHostClosed`, which passed two runs of
its class afterwards; the change does not touch what it tests.

Each decision taken away, with the test that failed. The mutations ran in three groups, those of a group guarded by
different tests:

| What was taken away | Test |
|---|---|
| the pair the other holder has now | `OwnFileKeyStaysTests::AnotherHolderWithANewKeyPair_Is409_UntilAKeyForThatPairIsStored` |
| a link does not count | `OwnFileKeyStaysTests::ALinkAlone_Is409_AndTheKeyStays` |
| a set that cannot be read does not count | `OwnFileKeyStaysTests::AnotherHolderWhoseKeySetCannotBeRead_Is409_AndTheKeyStays` |
| the state of the key | `OwnFileKeyStaysTests::AWrapForADisabledKey_Is409_AndTheKeyStays` |
| the former key | `OwnFileKeyStaysTests::AWrapForTheFormerKey_Is204_AndAFileWithoutAWrap409` |
| no key of the caller, no refusal | `OwnFileKeyStaysTests::WithoutAKeyOfTheCaller_NothingIsRefused` |
| the lock | `OwnFileKeyStaysTests::TwoHoldersAtOnce_OneIs204_TheOther409_AndOneKeyStays` |
| the comparison of `id` | `RecoveryWrapsDeleteTests::TheIdOfTheFormerKey_Is409_AndEveryWrapStays`, `RecoveryWrapsDeletePasswordTests::TheIdOfAFormerKey_IsRefusedAfterThePassword`, `RecoveryKeyReplaceRaceTests::ADeletionWhileTheKeyIsReplaced_WaitsForIt_AndIs409_AndTheFormerWrapStays` |
| the refusal of a missing `id` | `RecoveryWrapsDeleteTests::NoId_OrOneOfZeros_Is400_AndTheWrapStays`, `RecoveryWrapsDeletePasswordTests::TheCallerAndTheList_AreCheckedBeforeThePassword_AndARefusedListIsNoWrongAttempt` |
| the answer of `SendStoredAsync` | `RecoveryAuditOrderTests::AnEventThatCannotBeMade_IsNotStored` |

### The joint run with the client

On 2026-12-23, this server at `190c03090d` with the client of `release/v4.1.0` at `a58a675957a` and then with the client of the
branch at `53d7f1ada94`. The steps are in design.md of the client's change `private-rooms-recovery-key-release`, "The released
client against this server".

| What | Result |
|---|---|
| the released client on a portal without a recovery key and with an active one | as before; it sends no request of the key |
| a verification with one damaged wrap, then the deletion of the damaged ones | the request names the current key, that wrap alone is deleted |
| the same request without `id`, with another `id`, with another `id` and no files | 400, 409, 200 with an empty list |
| the removal of the own key when only a link holds a wrap besides | 409, the key stays |
| the same with the keys of the others back | 204 |
