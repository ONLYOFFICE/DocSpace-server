# Tasks

Branch `feature/private-rooms-organization-key`, paired with the branch of the same name in `../client`. Group 2 (shapes
without logic) lands right after 1.1 and 1.2: the client team waits for it. Group 1 completes rules of stages 3a and 3b
and may follow group 2. Groups 3, 5, 6 and 7 need group 2 only; group 4 needs group 3. A shape that must differ from the
contract page is written into its journal first, then changed in code. No artifact, comment, commit message or test name
describes a weakness of code: they state the target behaviour only.

How this stage checks its work:

- **"Verify" names the narrowest command that can fail for the task**, through the `test-runner` agent:
  - `IT <Class>` is `dotnet test products/ASC.Files/Tests/ASC.Files.Tests.csproj --no-build -- --filter-class "*<Class>"`
    against the stand that is started once per session;
  - `UT <Class>` is `dotnet test common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj -- --filter-class "*<Class>"`;
  - `NT <Class>` is the same for `common/Tests/ASC.Notify.Tests/ASC.Notify.Tests.csproj`;
  - `SAAS <Class>` is `dotnet test web/ASC.Web.Api.Billing.Tests/ASC.Web.Api.Billing.Tests.csproj --no-build -- --filter-class "*<Class>"`;
  - `VALIDATE` is `OPENSPEC_TELEMETRY=0 npx -y @fission-ai/openspec@2.3.0 validate private-rooms-recovery-key-lifecycle --strict`,
    the only check of a task that changes documents alone.
- **Wide runs appear once**, in group 8. A test known to fail on the base is compared with "Tests failing on the base".
- **"Proven red"** (`prove-red.sh`) is run in one batch in task 8.2 over the tests the tasks mark so; a task does not run it.
- **"Confirm first"** starts with a check of the assumption in the code. If it does not hold, stop and ask the developer.
- **No task records progress alone.** The tick goes into the commit of the code. The client team gets one log entry per
  group, at most 600 characters: what landed and the commit.

New classes go to `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey/` and call new routes over raw HTTP until the SDK
is regenerated. A method of `IFileDao` gets all its implementations; a query is `[PreCompileQuery]` with the tenant.

## 1. First: the base and the rules of stages 3a and 3b

- [ ] 1.1 By the developer, before the first session: merge a fresh `release/v4.1.0` into the branch and archive
  `private-rooms-recovery-key-succession`. By the session: run `codegraph sync`, read the statements of "Context" of
  design.md again and correct them, write the tests of `08_Private` and `07_Settings` that fail on the base into "Tests failing on the
  base". Verify: `VALIDATE`, then `openspec validate --all --strict` of the same version; the build of `ASC.Files`
- [x] 1.2 Settle the three open questions of design.md with the client team in the journal of the contract page; write the
  answers into design.md and the delta. Verify: `VALIDATE`
- [x] 1.3 Record the read of the wraps of a room and hand the page out after its event (action 5186, every place design.md
  names). Correct the description of the route and add its 500. Verify: `IT RecoveryRoomWrapsTests`,
  `IT RecoveryVerificationAuditTests`, `UT RecoveryAuditOrderTests`. Red: the event that cannot be saved
- [x] 1.4 The recovery write takes a file with a wrap only: the query of the targets gets the id of the key, and
  `SetRecoveryAccessAsync` uses the key `DemandRecoveryAsync` returns. The refusal is 404, not 409: the client counts 409 as
  returned. Verify: `IT RecoveryWriteTests`. Red: the file without a wrap
- [x] 1.5 Count wrong passwords of the key routes per caller (decision 12) and record a wrong password (action 5187).
  `CreationRefused_RecordsNothing` and `ReplacementRefused_RecordsNothing` follow the new requirement. Verify:
  `IT RecoveryKeyPasswordTests`, `IT RecoveryWrapsDeletePasswordTests`, `IT RecoveryKeyAuditTests`. Red: attempts from two
  addresses

## 2. Shapes of the new routes, without logic

- [x] 2.1 The four routes with their DTOs, `[SwaggerResponse]` for every code and descriptions; each answers 501 after the
  checks of the sign-in, the installation and the role. The fields of "Shapes for the client", left out of an answer until
  their group fills them. Verify: the build; `IT RecoverySessionOnlyTests` with the new routes added
- [x] 2.2 SaaS: every new route answers 403. Verify: `SAAS RecoveryKeySaasTests`. Then tell the developer the branch is ready
  to push, and write the log entry with the commit

## 3. The state of the key

- [x] 3.1 The settings record of decision 1 with one method that makes a changed record; the reserved ids in the two checks of
  `FileSharing` and in `ShareLinkKeyDao.DeleteAsync`; `ReplaceAsync` adds the former key. Complete the table of readers of the
  state in design.md. Verify: `RecoveryKeyFormerIdsTests` (new), `IT RecoveryKeyWrapLifetimeTests`,
  `IT RecoveryKeyStoreReadTests` with a stored record of the former form. Red: a link under a former id
- [x] 3.2 `disable` with its event 5188, the announcement and the refusals in the order of decision 3. Verify: new
  `RecoveryKeyDisableTests`. Red: the role; the batch in progress
- [x] 3.3 A disabled key takes and gives nothing: the requirement of this name over every route. Verify: new
  `RecoveryKeyDisabledRoutesTests`, `IT RecoveryKeyReplaceRaceTests`
- [x] 3.4 `enable` with event 5189: the owner alone, 409 from `deletesOn` on. Verify: new `RecoveryKeyEnableTests`. Red: the listed
  administrator; the date reached
- [x] 3.5 The settings answer: `state`, the fields for recovery administrators alone. Verify: `IT RecoveryKeySettingsTests`. Red:
  a member reads `disabledBy`

## 4. The deletion

- [ ] 4.1 Confirm first, by measuring on the stand: deleting 100 000 file keys of one id in one statement, with uploads into
  a private room running. Write the times into design.md and choose by decision 8. The method returns the number of rows.
  Verify: the numbers in design.md; `IT RecoveryKeyReplaceTests`
- [ ] 4.2 Confirm first that the awaited send of the message service stores nothing outside a request; then give it an
  initiator (decision 9). Verify: `UT RecoveryAuditOrderTests` with the new case
- [ ] 4.3 `DELETE privacyroom/recoveryKey` with event 5190: the method of decision 5, the wraps deleted when the call answers. Verify: new `RecoveryKeyDeleteTests`. Red: the active key; the listed
  administrator
- [ ] 4.4 The background service of decision 7, which calls the method of 4.3, and its two configuration values. Verify: new
  `RecoveryKeyDeletionPassTests` with a short delay: every scenario of "The wraps of a disabled key are deleted on its date".
  Red: the date not reached; the wraps of another portal

## 5. Coverage and the words

- [ ] 5.1 The summary for recovery administrators, its totals and its page by the database. Verify: `IT RecoveryKeyCoverageTests`,
  `IT RecoveryKeyCoveragePagingTests`. Red: a DocSpace admin outside the list
- [ ] 5.2 `uncheckedFiles` in the summary and in the room list (decision 10). Verify: `IT RecoveryRoomsListTests`, new
  `RecoveryUncheckedFilesTests` with the portal 9 hours ahead of UTC. Measure both routes on 100 000 files, times into design.md
- [ ] 5.3 `words-checked` with event 5191. Verify: new `RecoveryWordsCheckedTests`
- [ ] 5.4 `viewUrl` in the batch read of own keys. Verify: `IT FileKeysBatchReadTests`; the number of queries for 200 files does not
  grow with their number

## 6. Letters and the list

- [ ] 6.1 A demoted administrator leaves the list (decision 13): the event, its handler, the subscription. Verify:
  `IT RecoveryAdminsStandingTests`, by the change of the type and by the removal of the product administrator
- [ ] 6.2 The letters to the portal owner about the key, the list and the wraps. Verify: new `RecoveryKeyLettersTests` in
  `NT`; the answer of the route when the queue refuses
- [ ] 6.3 The letter about a disabled key and the one a day before. Verify: `NT RecoveryKeyLettersTests`,
  `IT RecoveryKeyDeletionPassTests`
- [ ] 6.4 Tell the client team that groups 3 to 5 are complete, with the commit; from here its handlers mirror the logic
- [ ] 6.5 Confirm first that no event of a changed portal owner exists; then the letter to the new owner. Verify:
  `NT RecoveryKeyLettersTests`; the change of the owner on a portal without a key queues nothing

## 7. Rooms

- [ ] 7.1 Archived rooms by the table of decision 14, `archived` in the rooms of a user, descriptions of the routes. Verify:
  `IT RecoveryAccessTests`, `IT RecoveryRoomRoutesAccessTests`, `IT RecoveryVerifiedTests`; the tests that refused an archived
  room are split into an ordinary room, refused, and an archived one, served; an administrator recovers their own access. Red:
  the addition of a member to an archived room
- [ ] 7.2 The owner assignment for an acting owner, with the letter to the former one. Verify: `IT RecoveryOwnerAssignTests`,
  `NT RecoveryKeyLettersTests`
- [ ] 7.3 `ReplaceAsync` asks whether a wrap exists. Then time the pass of the client over one room of 1 000 files, and build the one
  lock per batch only by the rule of decision 18; the times go into design.md. Verify: `IT RecoveryKeyReplaceTests`,
  `IT RecoveryKeyReplaceRaceTests`, `IT FileKeysBatchWriteTests`
- [ ] 7.4 The second check of the recovery write by the table of decision 15. Verify: `IT RecoveryWriteTests`, `IT RecoveryAuditTests`.
  Red: the user removed during the call

## 8. Closing

- [ ] 8.1 Run once `08_Private` and `07_Settings` on a portal that never creates a key, and the SaaS suite; compare with the base.
  Verify: totals and date in "Closing runs"
- [ ] 8.2 Run `prove-red.sh` once over every test marked "Red". Verify: the list with its result in "Closing runs"
- [ ] 8.3 Re-emit the OpenAPI documents and check that nothing was removed; fill "Hand-over": limits, refusals in their order,
  what a mock mirrors. The documents are not committed. Verify: `VALIDATE`; one log entry that points to it
- [ ] 8.4 With the client team: the client of `release/v4.1.0` against the branch, on a portal without a key and on one with a
  disabled key: upload, invitation, link, owner change, and no request of the key. Verify: the result in "Closing runs"
- [ ] 8.5 The acceptance on the joint stand, by the steps of "Приёмка этапа" of the contract page: disable, enable, disable, delete,
  create a new key; an archived room; an acting owner replaced; a demoted administrator. One log entry at the start and one at
  the end; the steps and their results go to "Closing runs"
- [ ] 8.6 Run `python .claude/skills/review-branch/scan.py --worktree`, `openspec validate --all --strict` of version 2.3.0, and the
  coverage script of `openspec-maintain` for `private-rooms`. Every task above is ticked or moved below with its reason

## Workflow follow-up

- Regenerate the API specification and the SDKs with the next regular run; move the tests from raw HTTP to the SDK.
- Translations of the new letters and audit texts from the translators.
- Archive together with the client change of the same name. The branch is merged into `release/v4.1.0` once, after the last
  stage.
- Stage 4b, `private-rooms-recovery-key-rotation`, is proposed after 8.5.
