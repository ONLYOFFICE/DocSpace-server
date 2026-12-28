# Tasks

Branch `feature/private-rooms-organization-key`. Every text, test name and commit message states the target behaviour only.

- `IT <Class>` is `dotnet test --project products/ASC.Files/Tests/ASC.Files.Tests.csproj -- --filter-class "*<Class>"`;
- `VALIDATE` is `npx -y @fission-ai/openspec@2.3.0 validate private-rooms-recovery-key-replaced-id --strict`.

Each run goes through the lock the server and the client sessions share. The tests of groups 2 and 3 are written first and
seen red once, in one run, before the code.

## 1. The contract

- [x] 1.1 The entry in the journal of the contract page: `id` of the replacement with its refusals, `state` `deleted` of the
  event. Verify: the entry is on the page; `VALIDATE`

## 2. The replacement names its key

- [x] 2.1 `PrivacyRoomTestBase.cs::ReplaceRecoveryKey` adds the stored `id` to a body that names none, as it adds the password, so
  the present tests keep their meaning. New cases in `RecoveryKeyReplaceTests`: no `id` and zeros 400 with no wrong attempt
  counted, the `id` of a former key and an unknown one 409 with nothing stored, sent or recorded, a repeated call with the
  former `id` 200; in `RecoveryKeyReplaceRaceTests`: two replacements of one key at once, 200 and 409. Verify: red before 2.2
- [x] 2.2 `Id` in `ReplaceRecoveryKeyRequestDto`, decisions 1 to 4 in `ReplaceAsync`, the call in
  `RecoveryKeyLettersTests` of `ASC.Notify.Tests`. Verify: `IT RecoveryKeyReplaceTests`, `IT RecoveryKeyReplaceRaceTests`; both
  test projects build

## 3. The event of a deletion

- [x] 3.1 `RecoveryKeyDeleteTests.cs::TheOwner_DeletesADisabledKeyAtOnce_AndCreatesAnother` and
  `RecoveryKeyDeletionPassTests.cs::OnItsDate_EveryWrapIsDeleted_AlsoInTheTrashAndTheArchive_WithTheAppOff` expect one event with
  `state` `deleted` and the `id` of the key. Verify: red before 3.2
- [x] 3.2 Decision 5 in `AnnounceAsync` and `RecordDeletedAsync`; the comment of `ChangeRecoveryKeyAsync`. Verify:
  `IT RecoveryKeyDeleteTests`, `IT RecoveryKeyDeletionPassTests`

## 4. Closing

- [x] 4.1 The remarks, the response texts and the field by `.claude/rules/openapi-endpoint-docs.md` and `openapi-dto-docs.md`; the
  document of the Files API with this change only; the rows of `verification.md` of the added and modified requirements, by
  test name. Verify: `python3 .claude/skills/review-branch/scan.py --worktree --gate --base HEAD`
- [x] 4.2 Once: a mutation per decision (the check for a missing `id`, the comparison, its place after the `publicKey`, the state of
  the event); then every class of the `RecoveryKey` folder on the final code. Verify: the totals in the commit message
- [x] 4.3 `openspec validate --all --strict` of version 2.3.0, `openspec validate --specs --no-interactive`,
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec private-rooms`. The operations and
  their tests: `replaceRecoveryKey`, `RecoveryKeyReplaceTests`; `deleteRecoveryKey`, `RecoveryKeyDeleteTests`. Verify: no error
- [x] 4.4 Tell the client team the commit. Verify: the entry on the stage page

## Workflow follow-up

- One joint run with the client half: a replacement after another administrator's, and a deletion seen by an open page.
- Archive the change once the client half has landed.
