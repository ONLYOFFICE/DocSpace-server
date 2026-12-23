# Tasks

## 1. Server

- [x] 1.1 In `UpdateMember` (`products/ASC.People/Server/Api/UserController.cs`), for another account whose activation status is Pending and that is neither LDAP nor SSO, validate `firstName`/`lastName` as on one's own account (400 before anything is stored) and apply them; leave every other field of another account ignored; a sent name equal to the stored one is no change and is not validated
- [x] 1.2 Rewrite the remarks of `updateMember`, its second `[RaisesWebhook]` condition (one attribute per condition: `disable` or `isUser`, and the names of another, pending account); keep `.claude/rules/openapi-endpoint-docs.md`. The 400 `[SwaggerResponse]` text is not changed ("The first and last name pair is not a valid user name", already covers it)

## 2. Tests

- [x] 2.1 Integration tests in `products/ASC.People/Tests/Tests/01_Profiles/` for each scenario of "Names of another account that is not activated yet": `UpdateMemberTests.cs::UpdateMember_PendingAccountByDocSpaceAdmin_AppliesNames`, `UpdateMember_PendingAccountWithIncorrectName_ShouldReturnValidationErrorAndKeepNames`, `UpdateMember_RegisteredAccountByDocSpaceAdmin_KeepsNames` (a User registered through the invitation link: a profile an admin adds through the API stays Pending), `UpdateMember_PendingAccountByRoomAdmin_ShouldThrowAccessDenied`, `UpdateMember_PendingAccountDisabledWithItsEmptyNames_IsNotRefused`
- [x] 2.2 Check that the tests cited by "Editing a profile" and "Nobody else edits the Owner" in `openspec/specs/people-and-groups/verification.md` still pass: `UpdateMemberTests.cs::UpdateMember_UpdatingOwnProfile_ShouldPersistNameChange`, `UpdateMemberTests.cs::UpdateMember_UpdatingOwner_ShouldThrowAccessDeniedForEveryoneElse`, `UpdateMemberTests.cs::UpdateMember_IncorrectName_ShouldReturnValidationError` (2026-12-21: `UpdateMemberTests` and `ResendActivationTests`, 29 of 29 green; the whole People suite 984, 5 red, of them 4 red also without 1.1 and 1 green on a re-run)
- [x] 2.3 Prove 2.1 red without 1.1 and green with it: 2026-12-21, without 1.1 `UpdateMemberTests` 20 total, 2 failed (`..._AppliesNames`, `..._ShouldReturnValidationErrorAndKeepNames`); with it 0 failed

- [x] 2.4 Mark CODE-ONLY what no test reaches: an account stays Pending until it confirms its email, also when it already signs in (`web/ASC.Web.Core/Users/UserManagerWrapper.cs::AddUserAsync` stores Pending, only a confirmed email key sets Activated); the LDAP and SSO exclusion (no LDAP or SSO on the stand) and the socket event of a name change of another account, all `UserController.cs::UpdateMember`
- [x] 2.5 The other effects of such a rename: `user.updated` in `web/ASC.Web.Api.Tests/Tests/02_Settings/Webhooks/WebhookUserPayloadTests.cs::UserUpdated_PendingAccountRenamedByTheOwner_IsPublished`, the audit record in `UpdateMemberTests.cs::UpdateMember_PendingAccountRenamed_RecordsAUserUpdatedEvent`; a call refused for another field keeps the names: `products/ASC.Files/Tests/Tests/08_Private/PrivateRoomGuestDemotionTests.cs::OwnerOfAPrivateRoomRenamedAndMadeGuestInOneCall_IsRefused_AndKeepsTheNames`; the caller's own names with a refused `files` address: `UpdateMemberTests.cs::UpdateMember_OwnNamesWithARefusedPhotoUrl_ShouldThrowAccessDeniedAndKeepNames`. CODE-ONLY: `disable` sent with a refused `isUser`, kept out of the cache by the same copy of the account (`UserController.cs::UpdateMember`)

## 3. Checks

- [ ] 3.1 `openspec validate --specs --no-interactive` and `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec people-and-groups`; the change adds no operationId, so no new operation needs a test. Done: `openspec validate --specs` 30 passed, the change valid with `--strict`. Open: `api_test_coverage.py` needs the `sdk/docspace-api-spec` submodule, which this worktree has not initialised
- [x] 3.2 Build `ASC.Web.slnx` with no new warnings (0 warnings, 0 errors; `ASC.People` rebuilt with `--no-incremental`)

## Workflow follow-up

- Add the `verification.md` rows of "Names of another account that is not activated yet" (`people-and-groups`) when the change is archived, with the tests of 2.1
- Regenerate the webhook contract `common/ASC.Webhooks.Core/Contract/docspace-webhooks.yaml` (`common/Tools/ASC.Webhooks.Contract`) after the documents are re-emitted: its text of `updateMember` still names the old condition
- Update the row of "Which actions emit which events, and to whom" in `openspec/specs/webhooks-and-api-keys/verification.md` (the `updateMember` condition) when the change is archived
- Re-emit the OpenAPI documents and regenerate the SDKs (`generate-sdk`) for the changed remarks
- Archive the change after the merge
