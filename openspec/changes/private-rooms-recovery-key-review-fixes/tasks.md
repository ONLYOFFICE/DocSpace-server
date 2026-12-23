# Tasks

Branch `feature/private-rooms-organization-key`. No artifact, comment, commit message or test name describes a weakness of
code: they state the target behaviour only.

- `IT <Class>` is `dotnet test --project products/ASC.Files/Tests/ASC.Files.Tests.csproj -- --filter-class "*<Class>"`;
- `UT <Class>` is the same for `common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj`;
- `VALIDATE` is `npx -y @fission-ai/openspec@2.3.0 validate private-rooms-recovery-key-review-fixes --strict`.

Each run goes through the lock the server and the client sessions share. The tests of groups 2 to 4 are written first and
seen red once, in one run per test project, before the code.

## 1. The contract

- [ ] 1.1 The entry in the journal of the contract page: both 409, the field `id`, the correction of the entry about an empty
  item of a batch. Verify: the entry is on the page; `VALIDATE`

## 2. The own file key

- [ ] 2.1 New `OwnFileKeyStaysTests`: a scenario of "A file key nobody could issue again stays" each. The cases of
  `OwnFileKeyDeleteTests` that answer 204 keep another holder with a key for a current pair. Verify: red before 2.2
- [ ] 2.2 The check of decisions 1 to 7 in `DeleteOwnFileKeyAsync`, the precompiled query and its method of `IFileDao` in all
  implementations. Verify: `IT OwnFileKeyStaysTests`, `IT OwnFileKeyDeleteTests`

## 3. The deletion of wraps names its key

- [ ] 3.1 `DeleteRoomWraps` of `RecoveryKeyTestBase` sends `id`; new cases in `RecoveryWrapsDeleteTests` (the former key, no `id`,
  zeros) and `RecoveryWrapsDeletePasswordTests` (the order of refusals); the race of `RecoveryKeyReplaceRaceTests` asserts the
  answers of its scenario. Verify: red before 3.2
- [ ] 3.2 `id` in `DeleteRecoveryKeyWrapsRequest` and `DeleteRoomWrapsAsync` (decision 8). Verify: `IT RecoveryWrapsDeleteTests`,
  `IT RecoveryWrapsDeletePasswordTests`, `IT RecoveryKeyReplaceRaceTests`, and the other classes that call the helper:
  `RecoveryFileKeysEventTests`, `RecoveryPasswordRefusalTypesTests`, `RecoveryArchivedRoomTests`, `RecoveryVerificationAuditTests`

## 4. The events

- [ ] 4.1 Unit tests of the answers of `SendStoredAsync` in `RecoveryAuditOrderTests` (decision 9); a test of the whole route for
  the wraps of a user and for header bytes: the event cannot be saved, 500, nothing in the answer. Verify: `UT` red before 4.2
- [ ] 4.2 `SendStoredAsync` by decision 9. Verify: `UT RecoveryAuditOrderTests`, `IT RecoveryWrapsTests`, `IT RecoveryHeadersTests`

## 5. Closing

- [ ] 5.1 The texts of both operations and of the field by `.claude/rules/openapi-endpoint-docs.md` and `openapi-dto-docs.md`,
  409 in `[SwaggerResponse]`; the rows of `verification.md` of the added and modified requirements, by test name. Verify:
  `python3 .claude/skills/review-branch/scan.py --worktree --gate`
- [ ] 5.2 Once: `prove-red.sh --each --mutate`, a mutation per decision: the pair of the other holder, the link, the state of the
  key, the former key, the lock, the `id`, the answer of `SendStoredAsync`; then the `08_Private` folder, compared with the failures
  known on the base. Verify: the totals below in "Closing runs" of design.md
- [ ] 5.3 `openspec validate --all --strict` of version 2.3.0, `openspec validate --specs --no-interactive`,
  `api_test_coverage.py --spec private-rooms`. The operations of the change and their tests: `deleteOwnEncryptionInfo`,
  `OwnFileKeyStaysTests`; `deleteRecoveryKeyWraps`, `RecoveryWrapsDeleteTests`. Verify: no error
- [ ] 5.4 Tell the client team the commit; the client sends `id` and explains the 409. Verify: the entry on the stage page

## Workflow follow-up

- One joint run with the client half: the deletion of broken wraps after a verification, and the refusal of the own key.
- Archive the change once the client half has landed.
