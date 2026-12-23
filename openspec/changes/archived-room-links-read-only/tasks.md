# Tasks

## 1. Server

- [x] 1.0 Re-read on this branch the Archive branch of `FileSecurity` (the actions it allows) and how a link of a private item is gated: the Archive branch allows Read, Delete, ReadHistory, Copy, Move, Download, ReadLinks and IndexExport (Delete and Move only of the room itself); a link of a private item is closed while its room is archived by `ExternalShare.IsPrivateLinkAllowedIn`
- [x] 1.1 In `products/ASC.Files/Core/Helpers/ExternalLinkHelper.cs::ValidateAsync`, answer Invalid for an entry in Trash only; a link of an archived private room is already Invalid from the gate of private links. Reporting Read for a role above Viewer was tried and dropped: it changed no test (design.md)
- [x] 1.2 In `products/ASC.Files/Core/Core/Security/ExternalShare.cs::ValidateRecordAsync`, the same: Trash invalid, an archived room served. A check of its own for an archived private room was tried and dropped: switched off, the private link tests stayed green (design.md)
- [x] 1.3 Rewrite the sentence of the `getExternalShareData` remarks (`products/ASC.Files/Server/Api/SecurityController.cs`, `share/{key}`) that says a link to an archived entry is invalid; keep `.claude/rules/openapi-endpoint-docs.md`
- [x] 1.4 Check in `../client` how the link page treats `status` Ok for a room in the Archive, and write the finding into the proposal's "Breaks current behaviour": read in the code (`PublicRoomStore.setRoomData`, `fetchPublicRoom`), not tried in a browser
- [x] 1.5 In `ExternalLinkHelper.ValidateAsync`, skip the mark of a signed-in caller (recent by link and the socket event) and the socket event of the password step for an entry whose root is the Archive
- [x] 1.6 In `EntryManager.MarkAsRecent` (add to Recent, download through a link), skip the mark by the link for a file whose root is the Archive, and the Recent entry too when the caller can read the file only through the link
- [x] 1.7 In `ExternalShare.IsGlobalRestrictionApplies`, apply the external-sharing setting of the Rooms section to entries whose root is the Archive
- [x] 1.8 In `ExternalShare.GetLinkDataAsync`, give a folder link of an archived room its address

## 2. Tests

- [x] 2.1 Integration tests for each scenario of "Links of an archived room": `03_Rooms/Links/ArchivedRoomLinkTests.cs::PrimaryLinkOfAnArchivedPublicRoom_ListsAndOpensItsContent`, `EditorLinkOfAnArchivedCustomRoom_OpensReadOnly_AndTheRestoreGivesItsRoleBack`, `FileLinkInAnArchivedRoom_OpensTheFile`, `FileLinkOfAFileInTrash_IsInvalid`. A write through an anonymous link is not tested: creating a file anonymously on a link token answers 401 whether or not the room is archived, so the read-only side is pinned by the editor's `mode`
- [x] 2.4 Integration test of the scenario "Signed-in member who is not in the room": `ArchivedRoomLinkTests.cs::PrimaryLinkOfAnArchivedPublicRoom_ForASignedInNonMember_DoesNotPutTheRoomIntoTheirLists`. `ArchivedRoomLinkTests.cs::FileLinkInAnArchivedRoom_AddedToRecentByASignedInNonMember_DoesNotJoinTheirSharedList` for 1.6. CODE-ONLY: roles other than Editor (Reviewer, Commenter, Form filler, Content creator), read-only by the Archive branch of `FileSecurity`; the expired and password statuses of an archived room's link, from the same checks as for an active room; the socket event of the password step
- [x] 2.5 `04_Security/ExternalShareAccessTests.cs::AccessExistingLinksOfArchivedRoom_WhenBlockEnabled_AsAnonymous_AreDenied, AccessExistingLinksOfArchivedRoom_WhenBlockEnabled_AsSignedInNonMember_ReturnsOk, AccessExistingLinkOfArchivedRoom_WhenRestrictionDoesNotReachIt_AsAnonymous_ReturnsOk` for 1.7; `ArchivedRoomLinkTests.cs::FileLinkInAnArchivedRoom_AddedToRecentByASignedInNonMember_DoesNotJoinTheirRecent, FileLinkInAnArchivedRoom_AddedToRecentByACallerWithTheirOwnAccess_JoinsTheirRecent` for the Recent part of 1.6; `ArchivedRoomLinkTests.cs::FolderLinkInAnArchivedRoom_KeepsItsAddress_AndListsTheFolder` for 1.8. Red before the fixes 2026-12-23; red again with 1.7, 1.8 and the Recent part of 1.6 taken away by mutation, green with them (29 of 29)
- [x] 2.2 Check that the tests of the rules this change keeps still pass: `08_Private/ExternalLinks/PrivateLinkGateTests.cs::AnArchivedRoom_ShutsItsLinks_AndTheRestoreOpensThem`, `03_Rooms/Links/RoomLinkValidationTests.cs::SetRoomLink_ArchivedRoom_Returns403`, `03_Rooms/Links/RoomLinkPrimaryTests.cs::GetPrimaryLink_ArchivedPublicRoom_StillReturnsPrimaryLink`, `02_Folders/Links/FolderLinkCreateTests.cs::CreatePrimaryLink_ArchivedRoom_Returns403` (2026-12-21: these classes with the private link, share, archive and unarchive classes, 130 total, 129 green; `RoomLinkPrimaryTests.cs::RevokePrimaryLink_CustomRoomTheWayTheUiDoes_LinkCanBeReadAgain` red, and red also without 1.1/1.2)
- [x] 2.3 Prove 2.1 red without 1.1/1.2 and green with them: 2026-12-21, without them 3 of 4 red (`status` Invalid instead of Ok), the Trash test green as it should be; with them 4 of 4 green

## 3. Checks

- [ ] 3.1 `openspec validate --specs --no-interactive` and `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec shared-links`; the change adds no operationId, so no new operation needs a test. Done: `openspec validate --specs` 30 passed, the change valid with `--strict`. Open: `api_test_coverage.py` needs the `sdk/docspace-api-spec` submodule, which this worktree has not initialised
- [x] 3.2 Build `ASC.Web.slnx` with no new warnings (0 warnings, 0 errors; `ASC.Files.Core` and `ASC.Files` rebuilt with `--no-incremental`)

## Workflow follow-up

- Add the `verification.md` rows of "Links of an archived room" (`shared-links`), the archived scenarios of `room-types` and of `file-sharing` when the change is archived, with the tests of 2.1, 2.4 and 2.5
- Re-emit the OpenAPI documents and regenerate the SDKs (`generate-sdk`) for the changed remarks
- Archive the change after the merge
