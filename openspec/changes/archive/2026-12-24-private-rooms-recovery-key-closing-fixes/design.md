# Design

## Context

Read in the code on 2026-12-24 at `1f37a0d9f6`:

- `RecoveryKeyManager.SetVerifiedAsync` stores the time of the call. `FileDao.UncheckedFrom` turns `VerifiedOn` into the
  portal's time, cut to the second, and the counts of unchecked files start there.
- `CanBeIssuedAgainAsync` takes a wrap for the active key or for the former one as a way back to the file.
- `BruteForceLoginManager.AttemptAsync` counts with `LoginSettings`: 5 attempts, 60 seconds, 60 seconds by default, each from 1
  to 9999. With `anyAddress`, which only the recovery key passes, the counter is one per login.
- `SetEncryptionInfoAsync` decides on the active key first, then stores for each recipient who reads the file or is a link
  that covers it. `RecoveryKeySettings.ReadReservedIdsAsync` returns the ids of the key and of every former one.
- `DisableAsync` queues its letter for the owner and then for each current recovery administrator, each on its own. The other
  letters about the key go to the owner alone.

## Goals / Non-Goals

Goals: `verifiedOn` never covers a wrap the verification did not see; the rules above hold for every caller. No change of the
database schema, no new route.

Non-goals: a check on the server that a verification really read every room, which stays the word of the administrator; the
deletion of a disabled key on its date.

## Decisions

1. **The time comes from the server and travels through the client.** `readOn` is taken before the rooms are read, the client
   keeps that of its first page, also over an interruption, and returns it as `startedOn`. Rejected: the clock of the browser;
   a start stored on the server, which needs one more route and a record per run.
2. **`startedOn` is required.** With an optional field a call without it would have to mean the time of the call.
3. **The later time wins**, compared under the lock of the key. The call with the earlier one answers 200 with the stored time
   and is recorded and announced as any other: a verification did finish.
4. **Order of refusals of `verified`**: the caller, the app and the key as now, then `id` and `startedOn` (400), then under the
   lock another key (409). A value that is no date reads as no time and answers 400 with the missing one.
5. **Only the active key is a way back** to a file. The former one serves the change of the key, and its words may be gone by
   then. `FormerIdOf` leaves the condition; the wraps of the former key are read by its id as before.
6. **The limits of the actions with the key** are the stricter of the settings and the defaults, value by value: the fewer
   attempts, the longer period, the longer block. The defaults come from `LoginSettings.GetDefault`, so they are written
   once. The decision is a function of the settings with a unit test, used where `anyAddress` is set. The sign-in keeps its
   own limits and counters.
7. **Reserved ids are left out of the recipients** before the read check, once per request: the ids are read with the plan of
   the write, for a batch too. The `id` of the active key goes the way it goes now. Every other recipient is accepted for
   what the recipient reads.
8. **One helper for the letters**: the loop of `DisableAsync` becomes a method that queues a letter for the owner and for each
   current recovery administrator, and creation, replacement and the change of the list call it. The list is read after the
   change, so who left it gets no letter: the settings the letter points to are closed to them. The deletion of a room's
   wraps keeps its one letter to the owner.
9. **One text changes**: the letter about a replaced key tells its reader to delete the recovery data of the former key,
   which only the portal owner can. It names the portal owner instead. The other two texts are true for every recovery
   administrator, the owner being one of them.

How the kept requirements stay true for stored data: a `verifiedOn` stored by the time of the call is a valid time, and the
next verification replaces it, since its `readOn` is later.

## Risks / Trade-offs

- [Two servers whose clocks differ: `startedOn` of the one is a time to come for the other] → 400 and nothing stored; the
  repeated call passes once the difference has gone by. A verification takes longer than clocks kept in step differ.
- [A wrap whose date was taken before `readOn` and which is committed after the verification read its room] → counted as
  checked; the window is one write of the store.
- [The client of the branch sends no `startedOn` until its half lands] → its verification ends without a time in between; the
  commits of both halves are named to each other.
- [A list with four administrators gets up to five letters per change] → the changes are rare, and each needs a password.

## Closing runs

On 2026-12-24, on `1f37a0d9f6` with this change. "Base" is the list of "Tests failing on the base" of the archived change
`2026-12-23-private-rooms-recovery-key-rotation`, compared by name.

| Run | Tests | Failed | Against the base |
|---|---|---|---|
| the tests of tasks 2 to 5 without the product change | 22 | 10 | the new behaviour |
| the 10 classes of tasks 2 to 5 with it | 76 | 0 | none |
| the limits and `BruteForceCounterKeysTests` without it, and with it | 15 | 3, then 0 | the new behaviour, none |
| `RecoveryKeyLettersTests`, `RecoveryKeyLetterTextsTests`, `RecoveryKeyReplacedLetterTests` in 30 languages without it, and with it | 78 | 4, then 0 | the new behaviour, none |
| `_08_Privacy`, whole | 1382 | 22 | the same, none new |

`RecoveryKeyPasswordTests::ASignInThatToleratesLess_TightensTheLimits` and the cases of a former id without a link of the room
passed without the change too: they pin what was so.

Each decision taken away, 15 mutations in 4 series, with the test that failed:

| What was taken away | Test |
|---|---|
| the later time wins | `RecoveryVerifiedTests::AVerificationThatBeganEarlier_ReportedLater_KeepsTheLaterTime` |
| the refusal of a time to come, and on its own that of a value that is no date | `RecoveryVerifiedTests::NoTime_NoDate_AndATimeToCome_Are400_AndTheStoredTimeStays` |
| only the active key is a way back | `OwnFileKeyStaysTests::AWrapForTheFormerKeyAlone_Is409_UntilAWrapForTheCurrentKeyIsStored` |
| the default limits | `RecoveryKeyPasswordTests::ASignInThatToleratesMore_DoesNotLoosenTheLimits` |
| the attempts one more and one fewer, the period and the block a second shorter and longer | `LoginSettingsNotWeakerThanDefaultTests` |
| the reserved ids for a link that covers the file | `RecoveryKeyFormerIdsTests::ALinkUnderAFormerId_GetsNoFileKey_AndItsRevocationLeavesTheStoredOnes` |
| the link of the request counts for the caller alone | `RecoveryKeyFormerIdsTests::AFileKeyUnderTheIdOfAKeyThatIsNotActive_IsSkipped_AndTheMembersIsStored` |
| the letter of the portal owner, and on its own its catch | `RecoveryKeyLettersTests::EachChangeOfAnAdministrator_TellsThePortalOwnerAndTheOtherListedAdministrators`, `ALetterAboutTheListThatCannotBeQueued_DoesNotStopTheOtherLetters_NorTheChange` |

Not shown by a test: that `readOn` is taken before the rooms are read and not after, and that the reserved ids are left out
before the read check, which only saves the reading.

The client team ran the client of `release/v4.1.0` and the client of the branch at `dc1eee0f397`, which sends `startedOn`,
against `3406977ff9` on 2026-12-24 and found no error of the server. The steps and the results are in `design.md` of the
client's change `private-rooms-recovery-key-release`, "The released client against this server". The pages of the SDK were not
part of the run.
