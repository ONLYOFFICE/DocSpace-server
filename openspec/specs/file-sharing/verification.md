# file-sharing — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

> Revision 2026-11-14 (09d4de0768..6fb6dfb17a): new requirements for the members of a group on an access list and for the access list of a room; `getGroupsMembersWithFileSecurity` is no longer left out.


Every requirement and scenario of `spec.md`, with where it was verified. Paths are relative to the repo
root (`server/`); test paths omit the `products/ASC.Files/Tests/Tests/` prefix. `yaml` is
`sdk/docspace-api-spec/docspace-backend.yaml`. Status: **TEST-CONFIRMED** (an integration test asserts it),
**CODE-ONLY** (read from the product code or the OpenAPI document, no test), **NOTES-ONLY** (only the
release notes say it — nothing of that kind was written into the spec; such items are listed at the end as
left out). Line references were refreshed after the merge of release/v4.1.0 (`3533ad8a89`; previous state
`d58816bece`); the "Revision after v4.1.0" section at the end says what that merge changed here.

## Requirement rows

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

| Claim | Source | Status |
|---|---|---|
| **Sharing a file or folder from My documents with accounts and groups** | | |
| Accepted levels for a user/group share on an entry in My documents: ReadWrite, Editing, Review, Comment, Read, Restrict (and FillForms on a PDF form); None withdraws; room roles, Varies, and FillForms on a non-PDF file refused with 403 | `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:46-127` (users on a docx, groups, refused levels on file and folder, FillForms on a PDF); `FileSecurity.cs::_availableRoomFileAccesses`, `FileSharing.cs` (`ErrorMessage_RoleNotAvailable` → 403) | TEST-CONFIRMED [run: PASS] |
| File shared with two accounts at Read / Editing — listed, each reads with its own access | `04_Security/FileShareTests.cs:516-583` | TEST-CONFIRMED [run: PASS] |
| Folder shared with a group at Editing — group record, members read folder and files with Editing | `04_Security/FolderShareTests.cs:446-579` | TEST-CONFIRMED [run: PASS] |
| File shared with a group at Comment — members get comment, not edit | `04_Security/FileShareTests.cs:586-653` | TEST-CONFIRMED [run: PASS] |
| Access None withdraws: record disappears, former member gets 403 | `04_Security/Sharing/FileSecurityInfoReadTests.cs:195-205`, `FolderShareTests.cs:665-727`, `FileSecurityInfoPermissionsTests.cs:222-234` | TEST-CONFIRMED [run: PASS] |
| Empty share list / empty access string → 200, empty list | `04_Security/Sharing/SetSecurityInfoTests.cs:48-69`; yaml `setFileSecurityInfo`, `setSecurityInfo` descriptions | TEST-CONFIRMED [run: PASS] |
| Sharing message too long → 400 | `04_Security/Sharing/SetSecurityInfoTests.cs:127-143` (bug 79156 trait); yaml `setFileSecurityInfo` | TEST-CONFIRMED [run: PASS] |
| **Who may share and with whom** | | |
| Account with a Read share cannot re-share → 403 | `04_Security/Sharing/SetSecurityInfoTests.cs:73-87, 147-156` | TEST-CONFIRMED [run: PASS] |
| Guest cannot re-share → 403, own share kept, nothing added | `04_Security/Sharing/SetSecurityInfoTests.cs:97-123, 165-186` (bug 83263); `products/ASC.Files/Core/Utils/FileSharing.cs::CanSetAccessAsync` (`CanSetAccessAsync` returns false for a guest) | TEST-CONFIRMED [run: PASS] |
| Guest of another member silently dropped (Room admin, User) | `04_Security/FileShareTests.cs::FileShare_GuestWhoDoesNotBelongToMe_ReturnEmpty, FileShare_UserSharesFileFromMy_WithGuestNotBelongingToUser_ReturnEmpty`; `SetSecurityInfoTests.cs:190-206`; yaml `setFileSecurityInfo` | TEST-CONFIRMED [run: PASS] |
| Own guest / DocSpace admin / Room admin / User accepted as recipients of a User's or Room admin's file | `04_Security/FileShareTests.cs::FileShare_GuestWhoDoesNotBelongToMe_ReturnEmpty, FileShare_UserSharesFileFromMy_WithNonGuestTypes_Success` | TEST-CONFIRMED [run: PASS] |
| **Sharing state of an entry** | | |
| `sharedForUser` / `shared` / `sharedExternal` for user share, public link, internal link | `04_Security/FileShareTests.cs::SharedProperties_FileWithPublicExternalLink_ReturnsSharedTrue, SharedProperties_FileSharedWithUser_ReturnsSharedForUserTrue, SharedProperties_FileWithInternalExternalLink_ReturnsSharedExternalFalse`; `FolderShareTests.cs:799-864` | TEST-CONFIRMED [run: PASS] |
| The three flags of each room on a page of the rooms list (a member, a group, an external link, an internal link, no share; seen by the owner and by a member) | `03_Rooms/Listing/RoomsFolderPageShareFlagsTests.cs::GetRoomsFolder_EachPageOfOne_CarriesTheShareFlagsOfItsOwnRoom, GetRoomsFolder_APage_CarriesTheShareFlagsAListingSortedByTagsGives, GetRoomsFolder_APageSeenByAMember_CarriesTheShareFlagsOfTheRoom` | TEST-CONFIRMED |
| `parentShared` on a file inside a folder with a link | `04_Security/FolderShareTests.cs:79-113` | TEST-CONFIRMED [run: PASS] |
| **Reading the sharing rights of an entry** | | |
| Owner record: isOwner true, canEditAccess false, canRevoke false, subject type User; single record when unshared | `04_Security/Sharing/FileSecurityInfoReadTests.cs:60-107`; `GetSecurityInfoTests.cs:130-137, 252-261` | TEST-CONFIRMED [run: PASS] |
| Shared user record: isOwner false, canRevoke false (canEditAccess true in the batch answer) | `FileSecurityInfoReadTests.cs:129-140, 214-225`; `GetSecurityInfoTests.cs:236-248, 375-387` | TEST-CONFIRMED [run: PASS] |
| 401 anonymous, 403 without access, 404 missing / id 0 / negative / permanently deleted | `FileSecurityInfoPermissionsTests.cs:49-57, 161-170`; `FileSecurityInfoLifecycleTests.cs:85-108, 126-135`; `GetSecurityInfoPermissionsTests.cs:47-55, 131-140` | TEST-CONFIRMED [run: PASS] |
| Shared account reads rights (single and batch) | `FileSecurityInfoPermissionsTests.cs:147-158`; `GetSecurityInfoPermissionsTests.cs:110-122` | TEST-CONFIRMED [run: PASS] |
| Guest shared directly: single-file GET 403, batch POST 200 | `FileSecurityInfoPermissionsTests.cs:188-205`; `GetSecurityInfoPermissionsTests.cs:144-157` | TEST-CONFIRMED [run: PASS] |
| Guest on `getFolderSecurityInfo` → 403 with or without access | `04_Security/Sharing/GetFolderSecurityInfoPermissionsTests.cs:47-84` (bug 79219) | TEST-CONFIRMED [run: PASS] |
| File moved to trash: record gone, shared account 403 | `FileSecurityInfoLifecycleTests.cs:112-151` | TEST-CONFIRMED [run: PASS] |
| Batch skips unknown ids, empty request → empty list, unreadable entry → 403 for User and Guest | `GetSecurityInfoTests.cs:351-357, 391-407`; `GetSecurityInfoPermissionsTests.cs:125-173` (bug 82675); yaml `getSecurityInfo` | TEST-CONFIRMED [run: PASS] |
| **Access priority when several rights apply** | | |
| Order user → group (incl. admin group, Everyone) → current link → remembered links; closer level first | `FileSecurity.cs::GetUserOrderedSubjectsAsync` (`SubjectOrderType`), `FileSecurity.cs::GetCurrentShareAsync` (subject order, then `Level`; since v4.1.0 the virtual AI-project record of an AI-hub room sorts after every stored record, which touches no entry outside the AI rooms) | CODE-ONLY |
| Personal Editing beats a Read link | `04_Security/FileShareTests.cs:656-697` | TEST-CONFIRMED [run: PASS] |
| Group Comment applies; personal Read then beats group Comment and an Editing link | `04_Security/FileShareTests.cs:700-786` | TEST-CONFIRMED [run: PASS] |
| Anonymous visitor gets the link's rights | `04_Security/FileShareTests.cs:773-786`; `ShareInheritanceTests.cs:193-218` | TEST-CONFIRMED [run: PASS] |
| Everyone share does not reach an anonymous visitor (Read link → Read) | `04_Security/FileShareTests.cs::EveryoneShare_FileWithLink_AnonymousAccess_FileUsesParentPermissions` (bug 78985); `FileSecurity.cs::GetUserOrderedSubjectsAsync` (Everyone added only for a real account) | TEST-CONFIRMED [run: PASS] |
| Share on the file beats the share on its folder | `04_Security/FileShareTests.cs::FolderWithShare_FileWithShare_UsesOwnPermissions` (bug 78782) | TEST-CONFIRMED [run: PASS] |
| Sub-folder share beats parent share, for the folder and for files inside; rights read by the account show ReadWrite | `FileShareTests.cs::FolderWithShare_SubFolderWithShare_FileUsesParentPermissions` (bug 78968); `FolderShareTests.cs:764-796`; `ShareInheritanceTests.cs:885-909` (bug 78848) | TEST-CONFIRMED [run: PASS] |
| Folder share beats a link on a file / folder inside | `FileShareTests.cs::FolderWithShare_FileWithLink_UsesOwnPermissions` (bug 78426), `FileShareTests.cs::FolderWithShare_FolderWithLink_UsesOwnPermissions` (bug 78852) | TEST-CONFIRMED [run: PASS] |
| Share given on a file created inside a shared folder is recorded at the file level | `FileShareTests.cs::SetFileSecurityInfo_InSharedFolder_OverridesParentFolderPermissions` (bug 78660) | TEST-CONFIRMED [run: PASS] |
| In rooms a personal right beats link rights | `04_Security/RoomShareTests.cs:1147-1178` (Viewer of a custom room opening an Editing file link keeps Read); `FileSecurity.cs::GetUserOrderedSubjectsAsync` | TEST-CONFIRMED [run: PASS] |
| **The last opened link is remembered** | | |
| Opening via link + recent records a `RecentByLink` tag; earlier link tags for the entry are removed (only the last link counts) | `products/ASC.Files/Core/Utils/EntryManager.cs::MarkAsRecent`, `products/ASC.Files/Core/Utils/FileMarker.cs::MarkAsRecentByLink`; `FileSecurity.cs::GetUserOrderedSubjectsAsync` (remembered links join the subject list) | CODE-ONLY |
| Three links in turn → access by id equals the last link | `04_Security/FileShareTests.cs::SharedFolder_MultipleExternalLinks_ChecksAccessViaLastLink` | TEST-CONFIRMED [run: PASS] |
| Unused link deleted → file stays in Shared with me | `04_Security/FileShareTests.cs::FileAccessViaLink_DeletingUnusedLink_FileRemainsInSharedWithMe` (bug 77819) | TEST-CONFIRMED [run: PASS] |
| **The Shared with me section** | | |
| Shared file / folder listed with its access | `FileShareTests.cs::GetFileSecurityInfo_SharedFile_ReturnsSecurityInformation, SharedFolder_ExternalLinkRead_ChecksReadAccessInSharedFolder`; `FolderShareTests.cs:428-442` | TEST-CONFIRMED [run: PASS] |
| Folder reached through a link appears after `getExternalShareData` | `04_Security/FolderShareTests.cs:729-762` (bug 77613) | TEST-CONFIRMED [run: PASS] |
| `sharedBy` and `ownedBy` on entries read through a share; `sharedBy` filter on the listing | `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:128-154` (two sharers, `sharedBy`/`ownedBy` on each entry, `sharedBy` filter); yaml `getFolderByFolderId` `sharedBy` | TEST-CONFIRMED [run: PASS] |
| Sub-folder of another member's My documents → 403 | `02_Folders/Read/FolderReadTests.cs:44-55` (bug 78077) | TEST-CONFIRMED [run: PASS] |
| New-item count 1 then 2 after sharing files; folders too | `FileShareTests.cs::SharedFolder_NewItemsCount_IncreasesAfterSharingFiles`; `FolderShareTests.cs:582-662` | TEST-CONFIRMED [run: PASS] |
| PDF / PDF form filter in Shared with me | `01_Files/Forms/SharedWithMePdfFilterTests.cs:47-100` | TEST-CONFIRMED [run: PASS] |
| File whose parent the caller cannot open reports Shared with me as its folder | `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:156-172` (file in an unshared sub-folder: `folderId` = Shared with me, the folder itself refused) | TEST-CONFIRMED [run: PASS] |
| **Removing a share / Remove from list** | | |
| Owner revokes shares on file, folder, several, mixed; former user 403 | `04_Security/Sharing/RemoveSecurityInfoTests.cs:53-201` (bug 83259) | TEST-CONFIRMED [run: PASS] |
| DocSpace admin on owner's file, Room admin on file in own room → 200 true | `RemoveSecurityInfoPermissionsTests.cs:60-106` | TEST-CONFIRMED [run: PASS] |
| Recipient (Guest/User/Room admin, Read) removes file or folder from own Shared with me → 200 | `RemoveSecurityInfoPermissionsTests.cs:134-180` (bug 83262) | TEST-CONFIRMED [run: PASS] |
| Unrelated account → 403, entry stays shared; 401 anonymous | `RemoveSecurityInfoPermissionsTests.cs:47-57, 114-132, 182-245` | TEST-CONFIRMED [run: PASS] |
| Unknown ids / unshared entry / empty body → 200 true | `RemoveSecurityInfoTests.cs:151-158, 205-225` | TEST-CONFIRMED [run: PASS] |
| Recipient's call clears the recipient's favorites, recent and new marks; owner record and links untouched; the owner's own call on an entry of their own My documents revokes the shares but keeps the owner's marks | `04_Security/Sharing/RemoveSecurityInfoTests.cs:228-271` (recipient), `273-303` (owner); `FileSharing.cs` `RemoveAceAsync` (early return under the caller's My documents) | TEST-CONFIRMED [run: PASS] |
| Folder reached by link removed, then reopened → back in the list | `04_Security/FolderShareTests.cs:729-762` | TEST-CONFIRMED [run: PASS] |
| **Guests cannot re-share** | | |
| `CanSetAccessAsync` false for every guest regardless of access | `04_Security/Sharing/SetSecurityInfoTests.cs:209-233` (guest holding ReadWrite or Editing re-shares → 403, nothing added); `FileSharing.cs::CanSetAccessAsync` | TEST-CONFIRMED [run: PASS] |
| Guest sees only the owner in `getSharedUsers` | `04_Security/Sharing/SharedUsersTests.cs:155-172` (bug 81109) | TEST-CONFIRMED [run: PASS] |
| Member list: no caller, no accounts without access; 403 / 401 / 404 | `SharedUsersTests.cs:47-145, 176-238, 286-291` (bug 83105) | TEST-CONFIRMED [run: PASS] |
| **Sharing a PDF form from My documents** | | |
| Link rights on a form in My documents: Editing, FillForms, Comment, Read, None | `04_Security/ShareInheritanceTests.cs:829-842` | TEST-CONFIRMED [run: PASS] |
| Link rights on a form in a Form filling room: FillForms, None | `04_Security/ShareInheritanceTests.cs:812-826` | TEST-CONFIRMED [run: PASS] |
| User/group share on a form in My documents accepts FillForms | `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:100-111`; FillForms on a docx refused: `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:81-97`; `FileSecurity.cs::GetAccesses` | TEST-CONFIRMED [run: PASS] |
| Default primary link on a file in My documents: Read, no expiration, no password, download allowed, not internal | `04_Security/FileShareTests.cs:73-92`; `FolderShareTests.cs:79-104` | TEST-CONFIRMED [run: PASS] |
| **The Recent section** | | |
| Files only, newest first, personal | `01_Files/Recent/RecentTests.cs:228-255` (two marks 1.5 s apart listed newest first, no folders, the share recipient's Recent empty) | TEST-CONFIRMED [run: PASS] |
| My documents, sub-folder and room files recorded; folder-type filters (My documents, rooms, one type, several) | `01_Files/Recent/RecentTests.cs:43-217` | TEST-CONFIRMED [run: PASS] |
| Room file added by owner / manager / editor / commenter / guest; origin folder and room reported | `01_Files/Recent/RecentRoomFileAccessTests.cs:49-171`; `AddFileToRecentTests.cs:90-134` | TEST-CONFIRMED [run: PASS] |
| Another member's private file → 403; anonymous → 401; missing → 404; idempotent | `01_Files/Recent/RecentPermissionsTests.cs:81-111`; `AddFileToRecentTests.cs:60-72, 138-149` | TEST-CONFIRMED [run: PASS] |
| Delete from Recent: single, several, not-in-recent; 401 anonymous; no access check, no body | `01_Files/Recent/DeleteRecentTests.cs:43-90`; `DeleteRecentPermissionsTests.cs:46-93`; yaml `deleteRecent` | TEST-CONFIRMED [run: PASS] |
| Recorded when opened through the file handler | `products/ASC.Files/Core/HttpHandlers/FileHandler.ashx.cs::TryMarkAsRecent` (`TryMarkAsRecent`) → `EntryManager.MarkAsRecent` | CODE-ONLY |
| At most 1000 recent marks per account | `products/ASC.Files/Core/Core/Dao/TeamlabDao/TagDao.cs::MaxRecentTagsCount, SaveTagsAsync` (`MaxRecentTagsCount`) | CODE-ONLY |
| **The Favorites section** | | |
| Read access suffices (User, Guest on a room file); 401 anonymous | `06_Operations/Favorites/AddFavoritesPermissionsTests.cs:47-120`; `DeleteFavoritesPermissionsTests.cs:46-115` | TEST-CONFIRMED [run: PASS] |
| Add/remove answer true, idempotent, unknown ids ignored, empty body ok | `AddFavoritesTests.cs:46-218`; `DeleteFavoritesTests.cs:46-210` | TEST-CONFIRMED [run: PASS] |
| A file the caller cannot read and an unknown id in one batch are skipped, add and remove answer true, only the readable file is listed | `06_Operations/Favorites/FavoritesPersonalTests.cs:97-124` (v4.1.0) | TEST-CONFIRMED [run: PASS] |
| Per account; lost room access drops entry and total; trash hides; archived room stays | `02_Folders/Favorites/FavoritesAccessTests.cs:60-192`; `FavoritesListingTests.cs:134-147`; `AddFavoritesTests.cs:222-234, 273-286` | TEST-CONFIRMED [run: PASS] |
| Two members mark one room file; removing one mark (twice) leaves the other's; the file stays in its folder with its content | `FavoritesPersonalTests.cs:55-95` (v4.1.0) | TEST-CONFIRMED [run: PASS] |
| Mark survives the Trash: hidden while trashed, listed again after a move back to My documents, content unchanged | `FavoritesPersonalTests.cs:126-158` (v4.1.0) | TEST-CONFIRMED [run: PASS] |
| isFavorite true, origin room title | `FavoritesListingTests.cs:72-99, 150-164` (the origin title is read from the typed `FileDto` since v4.1.0: listing entries arrive as their concrete type, picked by `entryKind`) | TEST-CONFIRMED [run: PASS] |
| Item-kind filter, folder-type filter, paging, sort, search, count 0 → 400 | `FavoritesFilterTypeTests.cs:47-150`; `06_Operations/Favorites/FavoritesTests.cs:49-341`; `FavoritesQueryTests.cs:48-163` | TEST-CONFIRMED [run: PASS] |
| Toggle true then false | `06_Operations/Favorites/ToggleFileFavoriteTests.cs:46-69` | TEST-CONFIRMED [run: PASS] |
| Removing the mark leaves the source listed | `DeleteFavoritesTests.cs:144-157` | TEST-CONFIRMED [run: PASS] |
| **Default access rights** | | |
| Replace, single, empty resets to default, duplicates ok, no body 400, invalid value 400 | `07_Settings/SharingDefaults/DefaultAccessRightsTests.cs:84-160` (invalid value: bug 82641 trait; the refusal is the request model's own validation, `products/ASC.Files/Server/ApiModels/RequestDto/DefaultAccessRightsrequestDto.cs:51-59`; the test's "currently accepts" comment is stale) | TEST-CONFIRMED [run: PASS] |
| Reflected in files settings, per account, every role, 401 anonymous / terminated | `DefaultAccessRightsTests.cs:162-243` (through the generated client since v4.1.0; only the body-less request stays raw) | TEST-CONFIRMED [run: PASS] |
| **Portal-wide external sharing switches** | | |
| Owner and DocSpace admin may change; Room admin / User / Guest 403; 401 anonymous / terminated | `07_Settings/SharingDefaults/ExternalShareTests.cs:120-177`; `ExternalShareSocialMediaTests.cs:126-186`; `ExternalSharingSettingsTests.cs:97-112` | TEST-CONFIRMED [run: PASS] |
| Turning external sharing off also turns social media off; social media ANDed with external share | `ExternalShareTests.cs:90-100`; `ExternalShareSocialMediaTests.cs:111-122`; `ExternalSharingSettingsTests.cs:116-130` | TEST-CONFIRMED [run: PASS] |
| Settings persisted and read back (defaultShareLinkInternal, applyToDocuments/Rooms, blockExistingLinks) | `ExternalSharingSettingsTests.cs:59-93` | TEST-CONFIRMED [run: PASS] |
| Restriction for documents → file link internal; rooms only → public; block existing links → ExternalAccessDenied for anonymous, Ok for signed-in | `04_Security/ExternalShareAccessTests.cs:60-211` | TEST-CONFIRMED [run: PASS] |

### Scenarios added in the 2026-10-24 clean-up, and the code names moved out of the spec text

| Scenario (requirement) | Source | Status |
|---|---|---|
| Accepted access levels (Sharing a file or folder from My documents) | `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:46-127` | TEST-CONFIRMED [run: PASS] |
| Caller without access or missing entry (Reading the sharing rights) | `FileSecurityInfoPermissionsTests.cs:49-57, 161-170`; `FileSecurityInfoLifecycleTests.cs:85-108, 126-135`; `GetSecurityInfoPermissionsTests.cs:47-55, 131-140` | TEST-CONFIRMED [run: PASS] |
| Batch with unknown identifiers (Reading the sharing rights) | `GetSecurityInfoTests.cs:351-357, 391-407`; yaml `getSecurityInfo` | TEST-CONFIRMED [run: PASS] |
| Group shares and rooms follow the same order (Access priority) | `FileSecurity.cs::GetUserOrderedSubjectsAsync` (Everyone and the admin group added for a real account); release notes v3.6 | CODE-ONLY |
| Shared by and owned by (The Shared with me section) | `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:128-154` | TEST-CONFIRMED [run: PASS] |
| Parent the caller cannot open (The Shared with me section) | `04_Security/Sharing/MyDocumentsAccessLevelsTests.cs:156-172` | TEST-CONFIRMED [run: PASS] |
| Nothing to remove (Removing a share) | `RemoveSecurityInfoTests.cs:151-158, 205-225` | TEST-CONFIRMED [run: PASS] |
| History bounded (The Recent section) | `products/ASC.Files/Core/Core/Dao/TeamlabDao/TagDao.cs::MaxRecentTagsCount, SaveTagsAsync` (`MaxRecentTagsCount` = 1000) | CODE-ONLY |
| Listing filters (The Favorites section) | `FavoritesFilterTypeTests.cs:47-150`; `06_Operations/Favorites/FavoritesTests.cs:49-341`; `FavoritesQueryTests.cs:48-163` | TEST-CONFIRMED [run: PASS] |
| Names moved out of the spec text: the "product code" of the Purpose is `FileSecurity`, `FileSharing`, `EntryManager`, `FileMarker` and `TagDao`; "the file handler" is `FileHandler.ashx.cs::TryMarkAsRecent` (`TryMarkAsRecent`) | files cited in the rows above | CODE-ONLY |

### Scenarios added in the v4.1.0 revision

| Scenario (requirement) | Source | Status |
|---|---|---|
| Unreadable entry in a batch (The Favorites section) | `06_Operations/Favorites/FavoritesPersonalTests.cs:97-124` | TEST-CONFIRMED [run: PASS] |
| Mark survives the Trash (The Favorites section) | `FavoritesPersonalTests.cs:126-158` | TEST-CONFIRMED [run: PASS] |
| Favorites are per account — the AND on removing one member's mark; Removing a mark leaves the source untouched — the AND on the content | `FavoritesPersonalTests.cs:55-95` | TEST-CONFIRMED [run: PASS] |
| Marks of the caller (Removing a share), added 2026-11-11 | `04_Security/Sharing/RemoveSecurityInfoTests.cs:228-303` | TEST-CONFIRMED [run: PASS] |

Counts: 91 rows — TEST-CONFIRMED 84, CODE-ONLY 7 (2026-11-11: 11 rows closed by tests; left CODE-ONLY: the full
priority order incl. the admin group and Everyone (2 rows), the `RecentByLink` tag bookkeeping, recording on open
through the file handler, the 1000-mark cap (2 rows) and the code-names row), NOTES-ONLY 0.
Spec: 14 requirements, 72 scenarios.

## Where the server differs from the release notes (spec follows the server)

| Release note | Server |
|---|---|
| v3.5: "Recent shows the last 100 files" | `TagDao.MaxRecentTagsCount` is 1000: the 1000 newest recent / recent-by-link marks per account are kept, older ones are deleted on each save. The OpenAPI document names no limit. |
| v3.1 item 13: a link on a PDF form in Documents "is initially created for editing" | A primary link requested without parameters on a file in My documents is a Read link (`FileShareTests.cs:73-92`); Editing is offered but has to be asked for. |
| v3.6: the Shared by filter "is not available to USER and GUEST, who have no access to contacts" | No server-side refusal exists: the `sharedBy` parameter of `getFolderByFolderId` is accepted for every caller (yaml l. 15545-15553; `FileSecurity.GetSharesForMeAsync`). The restriction is a client-side rule, so it is not in the spec. |
| v3.6: "Author, Shared by, Access level" in the Details tab | The server supplies `createdBy`, `sharedBy`, `ownedBy` and `access` on the entry (yaml `FileDto`); the tab itself is client behaviour and is not specified. |
| OpenAPI `removeSecurityInfo` description: "a directly invited member … is refused" | The tests for bug 83262 (`RemoveSecurityInfoPermissionsTests.cs:136-180`) assert and pass that a member the entry was shared with directly removes it from their own list with 200; the spec follows the tests, the document text is stale. |

## Left out of the spec, and why

- **30-day handling of shared documents when a member is demoted to Guest** (v3.1 Contacts): no
  integration test covers it (`products/ASC.People/Tests/Tests/10_UserData` covers reassign/remove of a
  deactivated member's data, not demotion), and the OpenAPI document describes `POST /api/2.0/people/type`
  as handing rooms and shared files to the chosen admin in the same job, with no 30-day delay or read-only
  period mentioned. Nothing verifiable to write; left out rather than copied from the notes.
- **Recent marks a file "opened for viewing, editing, form submit"** (v3.5): the server records a file in
  `EntryManager.MarkAsRecent` whenever it is opened through the file handler or added explicitly; the exact
  editor events are client-side. The spec says "opened" and names the handler.
- **Limited context menu in Recent; "Move to" / "Copy" in Recent and Favorites menus** (v3.5, v4.0): client
  menus, not server behaviour.
- **Location tooltip in Recent** (v3.5): client behaviour.
- **Link settings, link counts, password pages, folder links for anonymous visitors** (v3.5): specified in
  `shared-links`; this spec only uses links where they interact with user and group shares.
- **Delete-confirmation and tar.gz settings** (`07_Settings/SharingDefaults/ChangeDeleteConfirmTests.cs`,
  `DownloadTarGzTests.cs`) and the **default template** (`DefaultTemplateTests.cs`): they sit in the
  SharingDefaults test folder but are not sharing behaviour.
- **Editor mention notifications** (`04_Security/Sharing/SendEditorNotify*Tests.cs`): editor feature, not
  sharing; several of its cases are open bugs (83430).
- **`changeFileOwner`** (`GroupAndOwnerSharingTests.cs`): covered only by a bug-trait test (66897) whose current state is
  unknown; not asserted here. (`getGroupsMembersWithFileSecurity` is specified since revision 2026-11-14.)
- **Link-resolution flags `isAuthenticated` / `isRoomMember`** (`ShareResolveLink*Tests.cs`): belong to links.
- **Deviations D11, D12** in `openspec/deviations.md` concern links and are not restated.
- **The `entryKind` discriminator** every listing entry carries since v4.1.0 (`7d641bf729`) and the
  `hasMetadataFields` flag (`857b062058`): shape of the listing, specified in `file-operations` and `metadata`;
  here they only changed how the favorites and Shared with me tests read an entry's id.
- **The AI rooms** (`AiHub` root, `InstructionsRoom`, `KnowledgeRoom`, `AiProjectRoom`): the v4.1.0 changes to
  `FileSecurity`, `SecurityDao`, `FileSharing` and `InvitationService` add their role tables, the virtual
  `AiProject` share record a project member reads linked rooms through, and the refusal of guests in a project.
  None of it touches a share from My documents; `ai-agents` and `room-types` own it.

## Revision after v4.1.0 (`d58816bece..3533ad8a89`)

The merge changed no sharing rule this spec states. The test delta of the sharing area is: one new class
(`06_Operations/Favorites/FavoritesPersonalTests.cs`, `c957208af5`), three scenarios and two AND-clauses of
"The Favorites section" written from it; the sharing-defaults, favorites-listing, recent and
remove-security tests moved from raw HTTP to the generated client (`632c2fc262`, `04d7b2fb32`) without a
change of assertion; two new bug tests on primary links (84872 on `createFilePrimaryExternalLink` after a
revoke, 84873 on a custom room's primary link revoked the way the client does it) belong to `shared-links`.
Product-side, `changeDefaultAccessRights` and the external-sharing switches are untouched; the only
sharing-code change outside the AI rooms is the `RaisesWebhook` declarations on `changeFileOwner`.

## Revision 2026-11-06 (`1f1b052f7d..0ebdbb7c84`)

| Claim | Source | Status |
|---|---|---|
| `removeSecurityInfo`: an administrator outside a private room gets 403; ordinary rooms unchanged; the rest of that case in `private-rooms` | `20262fdcb5`; `private-rooms`, "An administrator outside cannot empty a private room" and "Clearing access on a private room" | CROSS-REFERENCE |
| `removeSecurityInfo` text corrected: a directly invited member is not refused, the call takes them out of their own list | `20262fdcb5`, endpoint description only. Matches "Recipient removes the entry from their own list", no spec change | READ |
| Recent with `searchArea=PrivateRooms` answers 400 | `private-rooms`, "Recent has no private rooms area" | CROSS-REFERENCE, not repeated here |

## Suspected defects

Re-check of the items `openspec/deviations.md` assigns to this area, and what the new tests add.

| # | Where | Verdict / what the server does | Evidence |
|---|---|---|---|
| R7 | `getFilePrimaryExternalLink` (shared-links, cross-referenced here under "Sharing a PDF form from My documents") | NOT REPRODUCED in run 365d87fe60 — the test asserting 403 for a User without access to a file in the owner's My documents passes; its summary recording 200 with an empty list is stale; no fixing commit identified. | `01_Files/Links/FileLinkPrimaryTests.cs:189-210` (bug 81572) |
| D11, D12 | links on folders and entries in My documents / rooms | STILL OPEN — unchanged by the range: no commit touched the link limits or the folder-link expiration in a Form filling room, and no test on them was added or changed. | `deviations.md` rows; `git log d58816bece..3533ad8a89` on `FileSharing.cs` (AI-room guest refusal only) |
| FS1 | `addFavorites` / `deleteFavoritesFromBody` | Not a defect, recorded so nobody files it as one: a file the caller cannot read is skipped silently with `true`, the same answer as for a readable one; a client cannot tell from the answer which marks were set. The spec states the skip. | `FavoritesPersonalTests.cs:97-124`; yaml `addFavorites` (l. 23410) |
| FS2 | `changeDefaultAccessRights` | Not a defect: bug 82641 is fixed by the request model's own validation (an out-of-range number → 400); the test asserts 400 and is green, only its inline comment still says "currently accepts". Would close nothing in `deviations.md` (the bug was never listed there). | `DefaultAccessRightsTests.cs:150-160`; `DefaultAccessRightsrequestDto.cs:51-59` — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| FS3 | `getSharedUsers` after a link expires | A user admitted by the link stays listed although they lost the file (bug 85375); a revoked link drops them | `products/ASC.Files/Tests/Tests/04_Security/Sharing/SharedUsersViaLinkTests.cs::GetSharedUsers_UserAdmittedByALink_IsDroppedWhenTheLinkExpires` (red), `GetSharedUsers_UserAdmittedByALink_IsDroppedWhenTheLinkIsRevoked` (green), run 2026-11-28 |

No new file-sharing defect came out of the range: the only new bug-trait tests of the area (84872, 84873) are
link bugs and are to be added to the `shared-links` rows of `deviations.md`, not here.

## Revision 2026-11-14 (09d4de0768..6fb6dfb17a)

| Claim | Source | Status |
|---|---|---|
| **Members of a group on an entry's access list**: a reader with read access gets no members, total 0, file and folder; the owner gets them | `04_Security/Sharing/AccessListMembersTests.cs:56-73,82-98` (`bf49b2b96a`) | TEST-CONFIRMED [run: PASS] |
| A group without a record on the file: empty, total 0 (it used to count any portal group) | `04_Security/Sharing/AccessListMembersTests.cs:109-125` | TEST-CONFIRMED [run: PASS] |
| `filterValue` in upper case: list and count agree | `04_Security/Sharing/GroupAndOwnerSharingTests.cs:96-115` (`2410f9d7fb`; on MySQL proves nothing red, the comparison ignores case anyway) | TEST-CONFIRMED [run: PASS] |
| Rule: list shown only when `CanSeeSharesAsync` (room → any reader, otherwise manager) | `products/ASC.Files/Core/Utils/FileSharing.cs::GetSharedInfoShortFileAsync, GetPureShareSubjectsAsync` | CODE-ONLY for the room-reader column |
| **Reading the access list of a room**: order, `filterType` default, links only with the right to see them, 403/404/400 | `products/ASC.Files/Server/Api/VirtualRoomsController.cs::GetRoomSecurityInfo`; yaml `getRoomSecurityInfo` | CODE-ONLY (many room tests call it as a helper, none asserts the order or the refusals here) |
| A User member reads the room access list without other members' contact details | `04_Security/Sharing/AccessListMembersTests.cs:165-184` | TEST-CONFIRMED [run: PASS] |
| Documented 500 "An id is a number that is not a 32-bit integer" removed from `getSecurityInfo`, `setSecurityInfo`, `removeSecurityInfo`, `changeFileOwner` | `0ff3031b59` | READ; no requirement cited it |
