# Tasks

Branch `feature/private-rooms-organization-key`, paired with the branch of the same name in `../client`. Group 1 lands first:
the client team waits for the shapes. Groups 3, 4 and 5 need group 2. A shape that must differ from the contract page is
written into its journal first, then changed in code. No artifact, comment, commit message or test name describes a
weakness of code: they state the target behaviour only.

How this stage checks its work:

- **"Verify" names the narrowest command that can fail for the task**, through the `test-runner` agent:
  - `IT <Class>` is `dotnet test --project products/ASC.Files/Tests/ASC.Files.Tests.csproj -- --filter-class "*<Class>"`;
  - `UT <Class>` is the same for `common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj`;
  - `SAAS <Class>` is the same for `web/ASC.Web.Api.Billing.Tests/ASC.Web.Api.Billing.Tests.csproj`;
  - `VALIDATE` is `npx -y @fission-ai/openspec@2.3.0 validate private-rooms-recovery-key-rotation --strict`, the only check of a
    task that changes documents alone.
- Each run goes through the lock the server and the client sessions share. Wide runs and the red proof appear once, in
  group 6.
- The tick goes into the commit of the code. The client team gets one log entry per group: what landed and the commit.

New classes go to `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey/` and call new routes over raw HTTP until the SDK
is regenerated. A method of `IFileDao` gets all its implementations; a query is `[PreCompileQuery]` with the tenant.

## 1. The contract and the shapes

- [x] 1.1 Answer the four open questions in the journal of the contract page; measure the search for issued keys on 100 000
  rows first (decision 11). Verify: `VALIDATE`
- [x] 1.2 The three routes with their DTOs, `[SwaggerResponse]` for every code and descriptions; each answers 501 after the
  checks of the sign-in, the installation and the role. The new fields of requests and answers of "Shapes for the client",
  left out of an answer until their group fills them. SaaS: 403. Verify: the build; `IT RecoverySessionOnlyTests`,
  `SAAS RecoveryKeySaasTests` with the new routes. Then the log entry with the commit

## 2. The change opens and ends

- [x] 2.1 `ReplaceAsync` by decisions 1 to 4: no wrap deleted, 409 while a change is open, the mark, `createdOn`. Verify:
  `IT RecoveryKeyReplaceTests`, `IT RecoveryKeyReplaceRaceTests`, `IT RecoveryKeyFormerIdsTests` with a stored record of the
  form before the change, `IT RecoveryKeyAuditTests`
- [x] 2.2 The settings: `createdOn`, `formerKeys`, `formerKey`, `deletionDelay`, each for its readers. Verify:
  `IT RecoveryKeySettingsTests`
- [x] 2.3 `disable` answers 409 while a change is open. Verify: `IT RecoveryKeyDisableTests`
- [x] 2.4 `DELETE privacyroom/recoveryKey/former` with event 5193 and the announcement (decisions 9 and 10). Verify: new
  `RecoveryFormerWrapsDeleteTests`, `IT RecoveryKeyPasswordTests`, `IT RecoveryKeySocketTests`

## 3. Carrying files over

- [x] 3.1 `keyId` in the wraps and the headers of a room (decision 7), with the former id in the events. Verify: new
  `RecoveryFormerWrapsReadTests`, `IT RecoveryRoomWrapsTests`, `IT RecoveryHeadersTests`
- [x] 3.2 `PUT privacyroom/recoveryKey/rooms/{roomId}/wraps` with event 5192 and the announcement of the coverage (decisions 8
  and 9). Verify: new `RecoveryWrapsStoreTests` and `RecoveryWrapsStoreLimitsTests`, a member's write at the same moment
  among them
- [x] 3.3 `formerKeyFiles` in the summary, its rooms and the room list. Measure the summary on 100 000 files as decision 10 of
  the previous change did, times into design.md. Verify: `IT RecoveryKeyCoverageTests`, `IT RecoveryRoomsListTests`

## 4. Issued keys

- [x] 4.1 The condition of decision 13 in the five queries and in the write. Verify: new `RecoveryIssuedKeysTests`,
  `IT RecoveryFilesTests`, `IT RecoveryWriteTests`, `IT RecoveryWrapsTests`; `UT` of the text of an id against a key made
  with it
- [x] 4.2 `GET privacyroom/recoveryKey/former/users` (decision 12). Verify: new `RecoveryFormerUsersTests`
- [x] 4.3 Tell the client team that the logic is complete, with the commit

## 5. Texts

- [x] 5.1 The descriptions of the changed operations by `.claude/rules/openapi-endpoint-docs.md`: the replacement, `disable`,
  both reads, the recovery routes, the settings. Verify: `scan.py --worktree --gate`
- [x] 5.2 The rows of `verification.md` for every requirement the change adds or modifies, each citing its test by name.
  Verify: `scan.py --worktree --gate`

## 6. Closing

- [x] 6.1 Once: the recovery key folder and `prove-red.sh` over the new tests, with a mutation per decision: the role of the
  deletion, the open change in the replacement and in `disable`, the format of a stored wrap, the sender in the condition,
  the pages. Verify: the list with its result in "Closing runs"
- [x] 6.2 Once: each suite whose product code the change touched, compared with "Tests failing on the base", and a portal that
  never creates a key. Verify: totals and date in "Closing runs"
- [x] 6.3 The difference of the OpenAPI documents: nothing removed. The new operations and the tests that call them:
  `setRecoveryKeyRoomWraps`, `deleteFormerRecoveryKeyWraps`, `getFormerRecoveryKeyUsers`. Verify: the list in
  "Closing runs"
- [ ] 6.4 With the client team: the released client on a portal without a key and on one with an open change; the acceptance by
  the steps of the contract page. Verify: the result of each step in "Closing runs". It waits for groups 5 to 7 of the client
- [ ] 6.5 `openspec validate --all --strict` of version 2.3.0, `openspec validate --specs --no-interactive`,
  `api_test_coverage.py --spec private-rooms` and `scan.py --worktree --gate`. Every task above is ticked or moved below with
  its reason

## Workflow follow-up

- Regenerate the API specification and the SDKs with the next regular run; move the tests from raw HTTP to the SDK.
- Archive together with the client change of the same name.
- Stage 5: the legal texts, the administrator guide, the outside review, the merge into `release/v4.1.0`.
