# Tasks

Branch `feature/private-rooms-organization-key`. No artifact, comment, commit message or test name describes a weakness of
code: they state the target behaviour only.

- `IT <Class>` is `dotnet test --project products/ASC.Files/Tests/ASC.Files.Tests.csproj -- --filter-class "*<Class>"`;
- `UT <Class>` is the same for `common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj`;
- `NT <Class>` is the same for `common/Tests/ASC.Notify.Tests/ASC.Notify.Tests.csproj`;
- `VALIDATE` is `npx -y @fission-ai/openspec@2.3.0 validate private-rooms-recovery-key-closing-fixes --strict`.

Each run goes through the lock the server and the client sessions share. The shapes of 1.2 come first. Then the tests of
groups 2 to 6 are written and seen red once, in one run per test project, before the code of these groups.

## 1. The shapes

- [x] 1.1 The answer to the client's proposal in the journal of the stage page. Verify: the entry is on the page; `VALIDATE`
- [x] 1.2 `readOn` in `RecoveryKeyRoomsDto` and `startedOn` in `SetRecoveryKeyVerifiedRequestDto`, with their texts. Verify: the
  build of `ASC.Files` without a new warning

## 2. The verification

- [x] 2.1 `RecoveryVerifiedTests` and `RecoveryUncheckedFilesTests`: the scenarios of "The time of a finished verification is
  stored and reported" and of "The room list of the recovery key names the time it was read"; the helper of
  `RecoveryKeyTestBase` sends `startedOn`. Verify: red before 2.2
- [x] 2.2 Decisions 1 to 4. Verify: `IT RecoveryVerifiedTests`, `IT RecoveryUncheckedFilesTests`, and the other classes that
  call the helper

## 3. The own file key

- [x] 3.1 The case of the former key in `OwnFileKeyStaysTests`: 409, then 204 once the file has a wrap for the current key.
  Verify: red before 3.2
- [x] 3.2 Decision 5. Verify: `IT OwnFileKeyStaysTests`

## 4. The attempts

- [x] 4.1 A unit test of the limits: each of the three values below, at and above the default; the two scenarios of the
  sign-in settings in `RecoveryKeyPasswordTests`. Verify: red before 4.2
- [x] 4.2 Decision 6. Verify: `UT` of the new class, `IT RecoveryKeyPasswordTests`, `UT BruteForceCounterKeysTests`

## 5. The ids of former keys

- [x] 5.1 `RecoveryKeyFormerIdsTests`: the scenario "File key under a former id" for `setEncryptionInfo` and for the batch, for
  each way a member opens a file, and the same for a disabled key. Verify: the run says which cases are red before 5.2
- [x] 5.2 Decision 7. Verify: `IT RecoveryKeyFormerIdsTests`, `IT FileKeysRecipientReadsTests`, `IT FileKeysBatchWriteTests`

## 6. The letters

- [x] 6.1 `RecoveryKeyLettersTests`: the scenarios of "The listed recovery administrators get letters about the key and the
  list"; `RecoveryKeyLetterTextsTests`: the letter about a replaced key names the portal owner. Verify: red before 6.2
- [x] 6.2 Decisions 8 and 9, the changed sentence in the 29 translations. Verify: `NT RecoveryKeyLettersTests`,
  `NT RecoveryKeyLetterTextsTests`

## 7. Closing

- [x] 7.1 The texts of the touched operations by `.claude/rules/openapi-endpoint-docs.md` and `openapi-dto-docs.md`; the rows of
  `verification.md` of the added and modified requirements, by test name. Verify:
  `python3 .claude/skills/review-branch/scan.py --worktree --gate`
- [x] 7.2 Once: a mutation per decision (the later time, a time to come, the active key, each of the three limits by one step,
  the reserved ids, each recipient of the letters); then the `08_Private` folder, compared with the failures known on the base.
  Verify: the totals in "Closing runs" of design.md
- [x] 7.3 `openspec validate --all --strict` of version 2.3.0, `openspec validate --specs --no-interactive`,
  `api_test_coverage.py --spec private-rooms`. The change adds no operation. Verify: no error
- [ ] 7.4 Tell the client team the commit. Verify: the entry on the stage page

## Workflow follow-up

- One joint run with the client half: a verification with a wrap stored meanwhile, and the block after wrong passwords.
- Archive the change once the client half has landed.
