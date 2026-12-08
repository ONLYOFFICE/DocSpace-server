# people-and-groups — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

> Revision 2026-11-14 (09d4de0768..6fb6dfb17a): the share search (people, accounts and group lists) now follows the visibility rule of bug 79163; profiles of other accounts reach a User or a Guest without contact details; account and group socket events carry the id alone; `deleteProfile` specified.


> Revision 2026-11-09 (bb406b409b..6fb013e745): the repeat check of letters (no letter for a repeat within the period, same answer); the rate limit of the resend and instruction endpoints is gone.

> Revision 2026-11-11: the CODE-ONLY rows were covered by new integration tests where the `integration-test` stand reaches them, each class run alone (`dotnet test --filter-class`), all PASS. Rows still marked CODE-ONLY say why they are unreachable; partly covered rows name the part that stays CODE-ONLY.

Paths are relative to the repo root. `yaml` is `sdk/docspace-api-spec/docspace-backend.yaml` (working tree of the
submodule, HEAD `baf28cf`, 2026-11-06). Tests are under `products/ASC.People/Tests/Tests/`, by folder: `P/`
`01_Profiles`, `T/` `02_UserType`, `S/` `03_UserStatus`, `E/` `04_Email`, `F/` `06_Photos`, `Q/` `08_Search`, `H/`
`09_Theme`, `D/` `10_UserData`, `U/` `11_Guests`, `X/` `12_ThirdPartyAccounts`, `G/` `13_Groups`, `R/`
`14_GroupSearch`, `M/` `15_PeopleGroups`. Code: `User` `products/ASC.People/Server/Api/UserController.cs`, `Photo`
`.../PhotoController.cs`, `Third` `.../ThirdpartyController.cs`, `Reassign` `.../ReassignController.cs`, `Remove`
`.../RemoveUserDataController.cs`, `Groups` `.../GroupsController.cs`, `Accounts` `.../AccountsController.cs`,
`Queue` `common/ASC.Data.Reassigns/QueueWorker.cs`, `Portal` `web/ASC.Web.Api/Api/PortalController.cs`.

Status: **TEST-CONFIRMED** means the assertion at that line was read. **TEST-CONFIRMED (by name)** means the row
cites the generated test index only (method name, SDK call, asserted status) and the assertion body was not read.
**CODE-ONLY** means no test; read from the code or the yaml. No test was run for this document.
Line numbers of the code come from the tree as of 2026-11-06.

## Requirement rows

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

| Claim | Source | Status |
|---|---|---|
| **Reading another profile by ID** | | |
| Owner, DocSpace admin, Room admin read a Room admin; `id`, `email` returned | `P/GetProfileByUserIdTests.cs:41-52` | TEST-CONFIRMED [run: PASS] |
| User 403 "Access denied" on the Owner | `P/GetProfileByUserIdTests.cs:58` | TEST-CONFIRMED [run: PASS] |
| Guest 403; removed profile 404; anonymous 401 | `P/GetProfileByUserIdTests.cs:71,84,98` | TEST-CONFIRMED [run: PASS] (by name) |
| **Reading a profile by email** | | |
| Own address, every type: the caller's own profile (`id`, names and `email` match `getSelfProfile`) | `P/GetProfileByEmailTests.cs::GetProfileByEmail_LookingUpOwnEmail_ShouldReturnOwnProfile` | TEST-CONFIRMED [run: PASS] |
| Owner→admin, admin→Room admin, Room admin→User succeed | `P/GetProfileByEmailTests.cs:78` | TEST-CONFIRMED [run: PASS] |
| User/Guest on another 403; unknown 404; anonymous 401 | `P/GetProfileByEmailTests.cs:116,130,102,91` | TEST-CONFIRMED [run: PASS] (by name) |
| `encemail` decrypted; no address 400 | `P/ProfileLookupRulesTests.cs:44`; `UserController.cs::GetProfileByEmail` | TEST-CONFIRMED [run: PASS] for the 400; `encemail` decryption stays CODE-ONLY (needs an address encrypted with the instance key) |
| **Own profile and profile list** | | |
| Self profile; Guest has no personal folder | `P/GetSelfProfileTests.cs:45,62,87` | TEST-CONFIRMED [run: PASS] (by name) |
| List with flags for Owner/admin; User, Guest 403; anonymous 401 | `P/GetAllProfilesTests.cs:46,78,91,104` | TEST-CONFIRMED [run: PASS] (by name) |
| **Checking whether an email is taken** | | |
| Roles LinkInvite, GuestShareLink, Authenticated; `exists`, `status`; blank → 400 | `P/ProfileLookupRulesTests.cs:53,65,74,83,98` | TEST-CONFIRMED [run: PASS] for Authenticated, LinkInvite (invitation link query in the `confirm` header), `exists`/`status`, blank 400, anonymous without a key 401; the GuestShareLink role stays CODE-ONLY |
| `exists` with `Pending` and `Terminated` holders; a malformed or missing address 400 | `P/ProfileLookupRulesTests.cs::CheckUserExistsByEmail_InvitedAddressNotYetAccepted_ReportsPending`, `CheckUserExistsByEmail_DeactivatedProfile_StillHoldsAddressAndReportsTerminated`, `CheckUserExistsByEmail_MalformedOrMissingAddress_ReturnsBadRequest` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| **Token diagnostics** | | |
| `name`, `claims` as `type:value` | `P/ProfileLookupRulesTests.cs:129` | TEST-CONFIRMED [run: PASS] |
| **Editing a profile** | | |
| Own names persist; `displayName` built from them (letters only, see PG-1) | `P/UpdateMemberTests.cs:49-70` | TEST-CONFIRMED [run: PASS] |
| `12345` → 400 "Incorrect firstname or lastname" | `P/UpdateMemberTests.cs:126` | TEST-CONFIRMED [run: PASS] |
| Overlong names 400 (User, Guest); unknown 404; anonymous 401 | `P/UpdateMemberTests.cs:139,156,187,173` | TEST-CONFIRMED [run: PASS] (by name) |
| **Nobody else edits the Owner** | | |
| 403 for the listed actors, bug 79724 | `P/UpdateMemberTests.cs:105-120`; `00_Regressions/UserTest.cs:67` | TEST-CONFIRMED [run: PASS] |
| **Interface language of a profile** | | |
| Own `es` persists | `P/UpdateMemberCultureTests.cs:50-62` | TEST-CONFIRMED [run: PASS] |
| Owner, admin, Room admin, User, Guest on others 403, bug 65478 | `P/UpdateMemberCultureTests.cs:66-85,105-127` | TEST-CONFIRMED [run: PASS] |
| Overlong 400 (bug 79918); unknown 404; anonymous 401 | `P/UpdateMemberCultureTests.cs:180,165,151` | TEST-CONFIRMED [run: PASS] (by name) |
| **Deleting one disabled profile** | | |
| Disabled target deleted, Guest included (bug 80753) | `P/DeleteMemberTests.cs:54-76` | TEST-CONFIRMED [run: PASS] |
| Not disabled 403 (bug 79560); unknown 404 | `P/DeleteMemberTests.cs:82,96,126` | TEST-CONFIRMED [run: PASS] (by name) |
| **Deleting several disabled profiles** | | |
| Both returned with status and flags | `P/RemoveUsersTests.cs:47-62` | TEST-CONFIRMED [run: PASS] |
| Wrong field name 400, bug 80048 (body text "Value cannot be null. (Parameter 'inDto?.UserIds')") | `P/RemoveUsersTests.cs:181-198` | TEST-CONFIRMED [run: PASS] |
| Not disabled 403 (79560, 79876); non-admin 403; anonymous 401 | `P/RemoveUsersTests.cs:71,87,105,165` | TEST-CONFIRMED [run: PASS] (by name) |
| **Deleted profile leaves the contact list** | | |
| Plain and after reassignment, bug 83188 | `P/DeletedUserVisibilityTests.cs:46,61` | TEST-CONFIRMED [run: PASS] (by name) |
| **Disabling and re-enabling accounts** | | |
| Four types, status and flag each | `S/UserStatusUpdateTests.cs:43-65` | TEST-CONFIRMED [run: PASS] |
| Re-activation; denied pairs in `user-type-permissions` | `S/UserStatusUpdateTests.cs:76`; `S/UserStatusUpdatePermissionsTests.cs:98-129` | TEST-CONFIRMED [run: PASS] (by name) |
| **Listing accounts by status** | | |
| Owner, admin, Room admin lists; Room admin Terminated empty 200; User, Guest 403 | `S/UserStatusGetTests.cs:43,106,174,199`; `S/UserStatusGetPermissionsTests.cs:44,62,86` | TEST-CONFIRMED [run: PASS] (by name) |
| **Activation status through a confirmation link** | | |
| Roles Activation, EmailActivation; list must be the caller alone, else 400; welcome letter once | `UserController.cs::UpdateUserActivationStatus` | CODE-ONLY (unreachable: the confirmation key arrives only in a letter) |
| **Who may start an email change** | | |
| Allowed pairs | `E/EmailChangeInstructionsTests.cs:43-55,124-134` | TEST-CONFIRMED [run: PASS] |
| DocSpace admin on a Guest: 200 (the web client offers "Change email" too) | live check 2026-11-14 on the `test` stand; `products/ASC.People/Server/Api/UserController.cs::SendEmailChangeInstructions` (only an admin target needs the Owner) | LIVE-CONFIRMED |
| Denied pairs 403 "Access denied" | `E/EmailChangeInstructionsPermissionsTests.cs:42-73` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | `E/EmailChangeInstructionsPermissionsTests.cs:134` | TEST-CONFIRMED [run: PASS] (by name) |
| **Immediate change versus instructions** | | |
| Owner on self: 200, sign-in with the new address | `E/EmailChangeInstructionsTests.cs:94-120` | TEST-CONFIRMED [run: PASS] |
| Non-admin only gets a letter; admin path writes the address | `E/EmailChangeInstructionsRulesTests.cs:44,59` | TEST-CONFIRMED [run: PASS] (stored address unchanged for a non-admin on self; written and `NotActivated` for the Owner on a User; the letter itself not read) |
| Address switched back and forth by an admin six times: two letters, one per address | `E/EmailChangeInstructionsTests.cs:65-86` | TEST-CONFIRMED [run: PASS] |
| **Validation of an email change** | | |
| Malformed 400 naming the Email field; unknown 404 message | `E/EmailChangeInstructionsPermissionsTests.cs:86-115` | TEST-CONFIRMED [run: PASS] |
| Longer than 255 → 400 | `E/EmailChangeInstructionsPermissionsTests.cs:117` | TEST-CONFIRMED [run: PASS] (by name) |
| Disabled/pending 404, taken address 400, same address 400 | `E/EmailChangeInstructionsRulesTests.cs:75,90,106,124` | TEST-CONFIRMED [run: PASS]; the account's own address is caught by the "taken" lookup before the "same address" check, so that check is unreachable but the answer is the same 400 |
| **Applying an email change from a link** | | |
| Role EmailChange; 403 cases; lower-cased; Activated; empty 400 | `UserController.cs::ChangeUserEmail` | CODE-ONLY (unreachable: the EmailChange key arrives only in a letter) |
| **Reading a user photo** | | |
| Own; Owner/admin on anyone; Room admin except Guest | `F/PhotoGetTests.cs:49-85` | TEST-CONFIRMED [run: PASS] |
| Room admin→Guest 403; User/Guest→others 403 | `F/PhotoGetPermissionsTests.cs:48-100` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401; unknown 404 | `F/PhotoEdgeCaseTests.cs:48,63` | TEST-CONFIRMED [run: PASS] (by name) |
| **Uploading a photo** | | |
| Own upload `success` true (bug 80569) | `F/PhotoUploadTests.cs:49-70` | TEST-CONFIRMED [run: PASS] |
| `autosave` versus temporary file | `F/PhotoCropAndUrlTests.cs:48,62` | TEST-CONFIRMED [run: PASS] |
| **A refused upload answers 200** | | |
| Other account: `success` false, "Security error." | `F/PhotoUploadPermissionsTests.cs:50-58` | TEST-CONFIRMED [run: PASS] |
| 20 MB → message about 5 MB; SVG → `success` false; no part 400 | `F/PhotoEdgeCaseTests.cs:108-165` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | `F/PhotoEdgeCaseTests.cs:126` | TEST-CONFIRMED [run: PASS] |
| **Setting a photo from a URL** | | |
| Own only, empty 400, same URL skips download | `F/PhotoCropAndUrlTests.cs:108,123,142` | TEST-CONFIRMED [run: PASS] (the download of a foreign URL is not exercised: no reachable image host) |
| **Cropping a photo** | | |
| Own only; `tmpFile` flow; zero size = whole image | `F/PhotoCropAndUrlTests.cs:76,92` | TEST-CONFIRMED [run: PASS] (that the crop covers the whole image is read from the code; the test sees the avatar change) |
| **Deleting a photo** | | |
| Own, every type; others 403 | `F/PhotoDeleteTests.cs:48-58`; `F/PhotoDeletePermissionsTests.cs:48-60` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401; unknown 404 | `F/PhotoEdgeCaseTests.cs:78,93` | TEST-CONFIRMED [run: PASS] (by name) |
| **People search reads the stored names** | | |
| Plain query over stored columns, decoded name needed; never index lag | `Q/SearchRulesTests.cs:49` (found with no poll right after the invitation); `common/ASC.Core.Common/Users/UserQueryHelper.cs:53` | TEST-CONFIRMED [run: PASS]; the HTML-encoded `displayName` part stays per test comment (PG-1) |
| **Filtered people lists** | | |
| Every type found for Owner | `Q/FilterSearchTests.cs:43-52` | TEST-CONFIRMED [run: PASS] |
| Room admin does not see Owner's guest | `Q/FilterSearchPermissionsTests.cs:44-60` | TEST-CONFIRMED [run: PASS] |
| admin, Room admin finds; User/Guest 403; anonymous 401, both operations | `Q/FilterSearchTests.cs:59,75,105,122`; `Q/FilterSearchPermissionsTests.cs:64,77,90,100,118,131,144` | TEST-CONFIRMED [run: PASS] (by name) |
| **Type flags in search results** | | |
| Owner flags, bug 80587 | `Q/FilterSearchTests.cs:140-150` | TEST-CONFIRMED [run: PASS] |
| **Administrator-only searches** | | |
| Owner finds each role | `Q/GlobalSearchTests.cs:50-60` | TEST-CONFIRMED [run: PASS] |
| admin finds; Room admin, User, Guest 403 on all three; anonymous 401 | `Q/GlobalSearchTests.cs:66,82,98`; `Q/GlobalSearchPermissionsTests.cs:48-213` | TEST-CONFIRMED [run: PASS] (by name) |
| **Searching by status** | | |
| Active then Terminated | `Q/GlobalSearchTests.cs:114-122` | TEST-CONFIRMED [run: PASS] |
| **People an entry can be shared with** | | |
| Invited User finds a fellow member | `Q/SharedSearchTests.cs:168-185,446-460` | TEST-CONFIRMED [run: PASS] |
| User NOT invited 403 (the tests say "RoomMember" but never invite him) | `Q/SharedSearchPermissionsTests.cs:116-126,312-322` | TEST-CONFIRMED [run: PASS] |
| Invited Guest 403, bug 79218 | `Q/SharedSearchPermissionsTests.cs:343-360` | TEST-CONFIRMED [run: PASS] |
| Rule: can read and not a guest; unknown 404 | `Q/SearchRulesTests.cs:60,73` | TEST-CONFIRMED [run: PASS] |
| Folder variants; Owner, admin, Room admin finds; anonymous 401 | `Q/SharedSearchTests.cs:111-148,250-307,389-426`; `Q/SharedSearchPermissionsTests.cs:132,148,214-246,328,368` | TEST-CONFIRMED [run: PASS] (by name) |
| **Accounts and groups an entry can be shared with** | | |
| Room manager finds; invited User with editing 403; outside admin 403 | `Q/SharedSearchTests.cs:89-104`; `Q/SharedSearchPermissionsTests.cs:47-82` | TEST-CONFIRMED [run: PASS] |
| Rule: can edit access | `Q/SearchRulesTests.cs:73` (Editing member reads people, refused accounts) | TEST-CONFIRMED [run: PASS] |
| Folder and room variants; Guest 403; anonymous 401 | `Q/SharedSearchTests.cs:190-228,329-367`; `Q/SharedSearchPermissionsTests.cs:83,101,163-199,261-297` | TEST-CONFIRMED [run: PASS] (by name) |
| **Accounts search needs a text** | | |
| Empty text → count and total 0 | `Q/SearchRulesTests.cs:91` | TEST-CONFIRMED [run: PASS] |
| **Theme of an account** | | |
| Default System; cycles through three themes, every type | `H/ThemeTests.cs:43-85,88-95` | TEST-CONFIRMED [run: PASS] |
| Stored per caller | `H/ThemePerAccountTests.cs:43,61` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | `H/ThemePermissionsTests.cs:42,53` | TEST-CONFIRMED [run: PASS] (by name) |
| **Plugin theme of an account** | | |
| Stored, returned by `getPortalTheme` and `getSelfProfile`; a plugin the portal does not have is accepted | `H/PluginThemeTests.cs::ChangePortalTheme_WithPluginTheme_StoresItForThemeAndSelf` | TEST-CONFIRMED |
| Cleared by a missing, empty or blank `pluginTheme`, 255 spaces included | `H/PluginThemeTests.cs::ChangePortalTheme_WithoutPluginTheme_ClearsTheStoredOne` | TEST-CONFIRMED |
| 255 characters with no colon stored as given; 256 letters or 256 spaces 400, its message naming the field | `H/PluginThemeTests.cs::ChangePortalTheme_PluginTheme255Characters_IsStored, ChangePortalTheme_PluginThemeOver255Characters_Returns400` | TEST-CONFIRMED |
| `pluginTheme` of a profile filled by `getSelfProfile` only | `UserController.cs::GetSelfProfile`; `common/ASC.Api.Core/Model/EmployeeFullDto.cs::PluginTheme` | CODE-ONLY |
| **Whether a reassignment is necessary** | | |
| Owner, admin true; non-admin 403. The tests send no `userId`, so they prove only "true when rooms exist", not "this user's rooms" | `D/NecessaryReassignTests.cs:43-78` | TEST-CONFIRMED [run: PASS] |
| Peer admin 403; Guest conversion counts shared entries | `D/UserDataRulesTests.cs:45,58,74` | TEST-CONFIRMED [run: PASS] |
| **Starting a data reassignment** | | |
| Owner starts; active source 400; non-admin 403 | `D/ReassignStartTests.cs:43-55,77-108` | TEST-CONFIRMED [run: PASS] |
| admin starts; anonymous 401 | `D/ReassignStartTests.cs:59,180` | TEST-CONFIRMED [run: PASS] (by name) |
| Recipient rule, Owner and self as source | `D/UserDataRulesTests.cs:108` (to User, Guest, disabled Room admin; from Owner, self) | TEST-CONFIRMED [run: PASS] |
| **Watching a data reassignment** | | |
| Completed, `error` empty; peer admin 403 (bug 78957) | `D/ReassignProgressTests.cs:43-58,105-125` | TEST-CONFIRMED [run: PASS] |
| admin; non-admin 403; anonymous 401 | `D/ReassignProgressTests.cs:62,83,98` | TEST-CONFIRMED [run: PASS] (by name) |
| **Cancelling a data reassignment** | | |
| Canceled, `isCompleted` true | `D/ReassignTerminateTests.cs:43-60` | TEST-CONFIRMED [run: PASS] |
| admin; non-admin 403; peer admin 403 (bug 79320); anonymous 401 | `D/ReassignTerminateTests.cs:64,87,110,131` | TEST-CONFIRMED [run: PASS] (by name) |
| People administrator's job: a DocSpace admin gets 403 "Access denied" on reading or cancelling the reassignment of a disabled People administrator | `D/ReassignProgressTests.cs::GetReassignProgress_AsDocSpaceAdminForPeopleAdministrator_ThrowsAccessDenied`; `D/ReassignTerminateTests.cs::TerminateReassign_AsDocSpaceAdminForPeopleAdministrator_ThrowsAccessDenied`; still 403 after a job with `deleteProfile` deleted the profile, for a People administrator and a DocSpace admin: `D/ReassignProgressTests.cs::GetReassignProgress_AsDocSpaceAdminAfterTheOwnersJobDeletedAnAdministrator_ThrowsAccessDenied`; `UserJobAccess.cs::DemandOwnerForAdministratorAsync` | TEST-CONFIRMED; cancelling after the deletion CODE-ONLY (the same check) |
| **Starting a data removal** | | |
| Room passes to the Owner, bug 80714 | `D/RemoveStartTests.cs:44-74` | TEST-CONFIRMED [run: PASS] |
| Owner, admin start; non-admin 403; anonymous 401 | `D/RemoveStartTests.cs:77,92,109,125` | TEST-CONFIRMED [run: PASS] (by name) |
| 400 cases | `D/UserDataRulesTests.cs:146` (unknown, Owner, self, active) | TEST-CONFIRMED [run: PASS] |
| **Watching and cancelling a data removal** | | |
| Progress `error` empty; terminate succeeds (Owner) | `D/RemoveProgressTests.cs:43-52`; `D/RemoveTerminateTests.cs:44-52` | TEST-CONFIRMED [run: PASS] |
| admin; non-admin 403; anonymous 401 | `D/RemoveProgressTests.cs:57,73,109`; `D/RemoveTerminateTests.cs:56,70,110` | TEST-CONFIRMED [run: PASS] (by name) |
| Peer administrator's removal: a DocSpace admin gets 403 "Access denied" on the job of a disabled DocSpace admin | `D/RemoveProgressTests.cs` `GetRemoveProgress_AsDocSpaceAdminForAnotherDocSpaceAdminsRemoval_ThrowsAccessDenied`; `D/RemoveTerminateTests.cs` `TerminateRemove_AsDocSpaceAdminForAnotherDocSpaceAdminsRemoval_ThrowsAccessDenied` | TEST-CONFIRMED |
| People administrator's removal: a DocSpace admin gets 403 "Access denied" on starting, reading or cancelling the removal of a disabled People administrator; the Owner starts it | `D/RemoveStartTests.cs::StartRemove_AsDocSpaceAdminForPeopleAdministrator_ThrowsAccessDenied, StartRemove_AsOwnerForPeopleAdministrator_StartsRunning`; `D/RemoveProgressTests.cs::GetRemoveProgress_AsDocSpaceAdminForPeopleAdministrator_ThrowsAccessDenied`; `D/RemoveTerminateTests.cs::TerminateRemove_AsDocSpaceAdminForPeopleAdministrator_ThrowsAccessDenied`; still 403 after the job deleted the profile, for a People administrator and a DocSpace admin: `D/RemoveProgressTests.cs::GetRemoveProgress_AsDocSpaceAdminAfterTheOwnersJobDeletedAnAdministrator_ThrowsAccessDenied`; a People administrator starts the removal of a User and gets 403 for a room admin: `D/RemoveStartTests.cs::StartRemove_AsPeopleAdministratorForUser_StartsRunning, StartRemove_AsPeopleAdministratorForRoomAdmin_ThrowsAccessDenied`; a DocSpace admin gets 403 for another DocSpace admin: `D/RemoveStartTests.cs::StartRemove_AsDocSpaceAdminForAnotherDocSpaceAdmin_ThrowsAccessDenied`; `UserJobAccess.cs::DemandOwnerForAdministratorAsync` | TEST-CONFIRMED; cancelling after the deletion CODE-ONLY (the same check) |
| **Asking to delete one's own profile** | | |
| Member gets own email in the answer; Owner 403 | `D/SendInstructionsToDeleteTests.cs:52-61, 87-97` | TEST-CONFIRMED [run: PASS] |
| LDAP 403 | `Remove:102-105` | CODE-ONLY (unreachable: no LDAP on the stand) |
| Six calls in a row: each answer holds the email, one letter; no 429 (rate limit removed, `eeaf3b6988`) | `D/SendInstructionsToDeleteTests.cs:63-84` | TEST-CONFIRMED [run: PASS] |
| **Deleting a guest's personal folder** | | |
| All five types 403 (a fresh Guest has no folder) | `D/DeletePersonalFolderTests.cs:43-62`; `Remove:219-224`; `Queue:147-154` | TEST-CONFIRMED [run: PASS] |
| A Guest with a folder gets the job | `D/UserDataRulesTests.cs:182` (a User with a personal file converted to Guest) | TEST-CONFIRMED [run: PASS-ON-RERUN] (the move of shared entries to the folder's modifier is not asserted) |
| **Watching the personal folder deletion** | | |
| Caller only, empty body when nothing queued | `D/UserDataRulesTests.cs:167,182` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| **Watching a type conversion** | | |
| 100, `isCompleted`, `error` empty | `T/UserTypeChangeTests.cs:153-162` | TEST-CONFIRMED [run: PASS] |
| Room admin, User, Guest 403 | `T/UserTypeProgressAndTerminatePermissionsTests.cs:44,63,82` | TEST-CONFIRMED [run: PASS] (by name) |
| Peer administrator's conversion: a DocSpace admin gets 403 "Access denied" on reading or cancelling the conversion of another DocSpace admin, until the job has made that account a User | `T/UserTypeProgressAndTerminatePermissionsTests.cs::GetUserTypeUpdateProgress_DocSpaceAdminForAnotherDocSpaceAdmin_ThrowsAccessDenied, TerminateUserTypeUpdate_DocSpaceAdminForAnotherDocSpaceAdmin_ThrowsAccessDenied, GetUserTypeUpdateProgress_DocSpaceAdminAfterTheOwnersJobDemotedAnotherAdmin_ReadsTheJob, TerminateUserTypeUpdate_DocSpaceAdminAfterTheOwnersJobDemotedAnotherAdmin_IsAllowed`; `UserJobAccess.cs::DemandOwnerForDocSpaceAdminAsync` | TEST-CONFIRMED |
| **Cancelling a type conversion** | | |
| Admin cancels the Owner's conversion of a Room admin; Canceled; target unchanged | `T/UserTypeChangeTests.cs::TerminateUserTypeUpdate_DocSpaceAdminTerminatesUpdateOfRoomAdminStartedByOwner_LeavesTargetUnchanged` | TEST-CONFIRMED |
| Room admin, User, Guest 403 | `T/UserTypeProgressAndTerminatePermissionsTests.cs:101-212` | TEST-CONFIRMED [run: PASS] (by name) |
| **Listing third-party providers** | | |
| No linked entry, each names a provider, env empty list | `X/ThirdPartyAuthProvidersTests.cs:48-75` | TEST-CONFIRMED [run: PASS] |
| Anonymous allowed, login URL | `X/ThirdPartyAccountLinkTests.cs:45` | TEST-CONFIRMED [run: PASS] for anonymous 200; the login URL stays CODE-ONLY (the stand configures no provider, the list is empty) |
| **Linking a third-party account** | | |
| 400, 403, cancellation (live OAuth not tested) | `Third:157-185`, yaml `linkThirdPartyAccount` | CODE-ONLY (unreachable: needs a serialized profile from a completed provider authorization, encrypted with the instance key; 403 needs a SaaS tariff without OAuth) |
| **Unlinking a third-party account** | | |
| Link removed, 200 | `X/ThirdPartyAccountLinkTests.cs:58` | TEST-CONFIRMED [run: PASS] for 200 on a provider that is not linked; removing a real link stays CODE-ONLY (no link can be made here) |
| **Joining through a third-party account** | | |
| Anonymous, invitation check, cancellation empty body | `Third:212-307`, yaml `signupThirdPartyAccount` | CODE-ONLY (unreachable: needs a provider-issued serialized profile) |
| **Who may manage groups** | | |
| User manager forbidden: `removeMembersFrom`, `setMembersTo` | `G/GroupPermissionRemoveMembersTests.cs:227-235`; `G/GroupPermissionSetMembersTests.cs:165` | TEST-CONFIRMED [run: PASS] |
| DocSpace admin allowed, non-admin 403, anonymous 401, each operation | `G/GroupPermission*Tests.cs` (`_DocSpaceAdmin_`, `_NonAdminRoles_Forbidden`, `_Anonymous_Unauthorized`); `G/GroupPermissionDeleteGroupTests.cs:72,86` | TEST-CONFIRMED [run: PASS] (by name) |
| **Who may read groups** | | |
| `getGroup`: admins and Room admin yes, User and Guest 403 | `G/GroupPermissionGetGroupTests.cs:83-110` | TEST-CONFIRMED [run: PASS] |
| `getGroupByUserId` own 403; `getGroups` matrix | `G/GroupPermissionGetByUserIdTests.cs:77,90,102,116,128,142`; `G/GroupPermissionGetGroupsListTests.cs:46,61,77` | TEST-CONFIRMED [run: PASS] (by name) |
| **Creating a group** | | |
| Missing, empty names and manager; unknown manager, member; dedupe; manager-only count 1 | `G/GroupPermissionCreateTests.cs:52-115,190-197`; `G/GroupCreateTests.cs:98-106` | TEST-CONFIRMED [run: PASS] |
| Overlong (255 chars) 400 | `G/GroupPermissionCreateTests.cs:146-155` | TEST-CONFIRMED [run: PASS] |
| Wrong types, blank name, special and unicode names | `G/GroupPermissionCreateTests.cs:119,128,137,159,170,180` | TEST-CONFIRMED [run: PASS] (by name) |
| **Reading a group** | | |
| Malformed 404 | `G/GroupPermissionGetGroupTests.cs:55-59` | TEST-CONFIRMED [run: PASS] |
| `includeMembers` default and false; unknown 404 | `G/GroupReadTests.cs:50,65,81`; `G/GroupPermissionGetGroupTests.cs:46` | TEST-CONFIRMED [run: PASS] (by name) |
| **Groups of a user** | | |
| Malformed 404; unknown empty | `G/GroupPermissionGetByUserIdTests.cs:46-61` | TEST-CONFIRMED [run: PASS] |
| Lists and follows changes | `G/GroupReadTests.cs:110-191` | TEST-CONFIRMED [run: PASS] (by name) |
| **Listing and filtering groups** | | |
| Filters, paging, sort, bad parameters | `G/GroupsQueryTests.cs:54-217`; `G/GroupPermissionGetGroupsListTests.cs:94-119` | TEST-CONFIRMED [run: PASS] (by name) |
| **Updating a group** | | |
| Remove beats add; empty body unchanged | `G/GroupPermissionUpdateGroupTests.cs:104-118`; `G/GroupUpdateTests.cs:147-158` | TEST-CONFIRMED [run: PASS] |
| Each field; all at once; unknown 404 | `G/GroupUpdateTests.cs:42-117`; `G/GroupPermissionUpdateGroupTests.cs:46` | TEST-CONFIRMED [run: PASS] (by name) |
| **Update ignores unknown users** | | |
| Unknown manager, unknown added, non-member removed | `G/GroupPermissionUpdateGroupTests.cs:58-102` | TEST-CONFIRMED [run: PASS] |
| **Deleting a group** | | |
| Second delete 404 | `G/GroupPermissionDeleteGroupTests.cs:55-62` | TEST-CONFIRMED [run: PASS] |
| Gone from get and list; unknown 404 | `G/GroupDeleteTests.cs:49,57,69`; `G/GroupPermissionDeleteGroupTests.cs:46` | TEST-CONFIRMED [run: PASS] (by name) |
| **Moving members between groups** | | |
| One member; same group (bug 81710); target manager kept | `G/GroupMembersMoveTests.cs:49-60`; `G/GroupPermissionMoveMembersTests.cs:54-72,116-130`; `Groups:376-380` | TEST-CONFIRMED [run: PASS] |
| Many, overlap, empty source, counts (81497), idempotent, 404s | `G/GroupMembersMoveTests.cs:65-192`; `G/GroupPermissionMoveMembersTests.cs:74,88,102` | TEST-CONFIRMED [run: PASS] (by name) |
| **Replacing the members of a group** | | |
| Manager left out; manager kept once | `G/GroupMembersReplaceTests.cs:169-198` | TEST-CONFIRMED [run: PASS] |
| Unknown ID 400; malformed 400; disabled only 400 (bug 79368) | `G/GroupPermissionSetMembersTests.cs:70-90`; `M/GroupMembersTests.cs:44-66` | TEST-CONFIRMED [run: PASS] |
| Empty and null lists 400; unknown group 404 | `G/GroupPermissionSetMembersTests.cs:47,93,105,118,130` | TEST-CONFIRMED [run: PASS] (by name) |
| Valid + unknown mix keeps the valid ones (any-valid check) | `G/GroupMembersReplaceTests.cs:235` | TEST-CONFIRMED [run: PASS] |
| **Adding members to a group** | | |
| All clauses, null list bug 81484 | `G/GroupMembersAddTests.cs:49-153`; `G/GroupPermissionAddMembersTests.cs:46,57,70,84` | TEST-CONFIRMED [run: PASS] (by name) |
| **Removing members from a group** | | |
| null `members` unchanged (bug 81509); mixed malformed: status below 500, unchanged | `G/GroupPermissionRemoveMembersTests.cs:141-150,190-207` | TEST-CONFIRMED [run: PASS] |
| Rest | `G/GroupMembersRemoveTests.cs:53-219`; `G/GroupPermissionRemoveMembersTests.cs:46,67,98,114,175` | TEST-CONFIRMED [run: PASS] (by name) |
| **Setting the group manager** | | |
| New manager added, members stay; unknown user 404; empty `userId` 400 | `G/GroupManagerTests.cs:92-108`; `G/GroupPermissionSetManagerTests.cs:57-77` | TEST-CONFIRMED [run: PASS] |
| Rest | `G/GroupManagerTests.cs:49-156`; `G/GroupPermissionSetManagerTests.cs:46,80,91` | TEST-CONFIRMED [run: PASS] (by name) |
| **Groups an entry is shared with** | | |
| With and without access | `R/GroupFileSharedTests.cs:107-118` | TEST-CONFIRMED [run: PASS] |
| Rest, all three operations | `R/GroupFileSharedTests.cs:48-227`; `R/GroupFolderSharedTests.cs:47-327`; `R/GroupRoomSharedTests.cs:49-135`; `R/GroupRoomSharedValidationTests.cs:81-120` | TEST-CONFIRMED [run: PASS] (by name) |
| **Everyone in the group lists** | | |
| System and shared; fresh portal count 1; through parent | `R/GroupEveryoneSharedTests.cs:49-70,146-152` | TEST-CONFIRMED [run: PASS] |
| Name search, exclude, paging, folder | `R/GroupEveryoneSharedTests.cs:73-128,156-180` | TEST-CONFIRMED [run: PASS] (by name) |
| **Filtering the group lists** | | |
| All clauses | `R/GroupFileSharedTests.cs:159`; `R/GroupFolderSharedTests.cs:146-219`; `R/GroupRoomSharedTests.cs:162-272` | TEST-CONFIRMED [run: PASS] (by name) |
| **Who may read the group lists** | | |
| Room admin owner of a room: group shared; admin on Owner's 403; invited Read 403; rule can edit access | `R/GroupSearchPermissionsTests.cs:43,279-292,326`; `Groups:782-785` | TEST-CONFIRMED [run: PASS] (re-cited 2026-11-14: the User file owner of the old scenario now gets only Everyone, see the revision section) |
| Others | `R/GroupSearchPermissionsTests.cs:130,146,162,174-249,294,310,344` | TEST-CONFIRMED [run: PASS] (by name) |
| **Unknown entries in the group lists** | | |
| Non-numeric, empty, negative | `R/GroupFileSharedTests.cs:185-197`; `R/GroupRoomSharedValidationTests.cs:55-78` | TEST-CONFIRMED [run: PASS] |
| Others, deleted folder | `R/GroupFileSharedTests.cs:174`; `R/GroupFolderSharedTests.cs:235-261`; `R/GroupRoomSharedValidationTests.cs:46` | TEST-CONFIRMED [run: PASS] (by name) |
| **Guests of a Room admin's list** | | |
| All clauses, bug 80628 | `U/GuestsApiTests.cs:46,72`; `U/GuestsPermissionsTests.cs:44-156` | TEST-CONFIRMED [run: PASS] (by name) |
| **Marking the gift message as read** | | |
| Per-account flag; error only logged | `web/ASC.Web.Api.Tests/Tests/04_Portal/Users/GiftMessageMarkTests.cs:52,61` | TEST-CONFIRMED [run: PASS] for 200 for every role (repeated) and anonymous 401; the stored flag stays CODE-ONLY (no operation reads it) |
| **Letters after portal registration** | | |
| One-hour key; letters; not idempotent; also switches on the configured second factor for the portal | `web/ASC.Web.Api/Api/PortalController.cs::SendCongratulations`, yaml `sendCongratulations` | CODE-ONLY (unreachable: the key arrives only through the registration letter flow) |
| Scenario "Account other than the owner": 403 before the key is checked, nothing sent, the second factor untouched | `web/ASC.Web.Api/Api/PortalController.cs::SendCongratulations` (the owner check is its first statement) | CODE-ONLY (a key that is valid for another account arrives only by letter, and with an invalid key the call answers 403 without the owner check too, so a test cannot fail) |

## Differences between the yaml and the server

| Operation | yaml | Server |
|---|---|---|
| `getGroupsWithFilesShared`, `...Folders...`, `...Rooms...` | 400 "A parameter has the wrong type" | a non-numeric ID answers 404 (`R/GroupFileSharedTests.cs:185`, `R/GroupRoomSharedValidationTests.cs:65`) |
| `getGroupByUserId` | no 404 of its own | a malformed ID answers 404 from the route constraint (`G/GroupPermissionGetByUserIdTests.cs:46`) |
| `uploadMemberPhoto` | 200 carries a refusal in the body; no 403 or 404 listed | same, consistent, but the sibling photo operations answer 403 and 404 for the same conditions; an unknown ID ends up in the catch-all and is a 200 too (`Photo:373-393`) |

## Left out

| What | Reason |
|---|---|
| None of the operations of the owned tags | All 59 listed in `coverage-absent.txt` are in a requirement |
| `addMember`, `inviteUsers`, `resendUserInvites` (`P/AddMemberTests`, `P/InviteUsersTests`, `P/ResendActivationTests`) | `invitations` |
| `updateUserType`, `startUserTypeUpdate` (`T/UserTypeChangeTests`, `T/UserTypeUpdatePermissionsTests`) | `user-type-permissions` |
| People / Password, sign-in, two-factor, recovery | A separate capability, by instruction |
| The audit records and webhooks of these operations | `history-and-audit`, `webhooks-and-api-keys` |
| `RemoveMembersFrom_MissingMembersRequest_RejectedBySdk`, `SetGroupManager_NullRequestBody_RejectedBySdk` | The 400 is raised by the generated client, no request reaches the server |

## Suspected defects

| # | Where | What the server does | Evidence | Evidence kind |
|---|---|---|---|---|
| PG-1 | `displayName` of a profile | Comes back HTML-encoded (`O&#39;Hara`) while `firstName`, `lastName` and the stored columns are not, so feeding it back to a search finds nothing | `common/ASC.Core.Common/Users/DisplayUserSettings.cs:63,102` (encodes by default), `common/ASC.Api.Core/Model/EmployeeDto.cs:173`; `P/UpdateMemberTests.cs` comment at the name generation; `Q/SearchTestBase.cs:42-46` decodes | per test comment |
| PG-2 | `updateGroup` | Takes any non-null `groupName`, so an empty or blank name would be stored, while `addGroup` refuses a blank name with 400. `SaveGroupInfoAsync` itself was not read | `Groups:185` versus `Groups:262` (`?? group.Name`); yaml lists only the length as a 400 | red by code reading |
| PG-3 | `linkThirdPartyAccount`, `signupThirdPartyAccount` | A `serializedProfile` that is not Base64 answers 500 instead of 400 (bugs 85084, 85085) | `products/ASC.People/Tests/Tests/12_ThirdPartyAccounts/ThirdPartyAccountLinkTests.cs::LinkThirdPartyAccount_SerializedProfileNotBase64_ReturnsBadRequest`, `SignupThirdPartyAccount_SerializedProfileNotBase64_ReturnsBadRequest` | red test, run 2026-11-28 |

## Revision 2026-11-14 (09d4de0768..6fb6dfb17a)

| Claim | Source | Status |
|---|---|---|
| **Whom the share search offers a User or a Guest**: co-member yes, stranger no, by name and email | `Q/ShareCandidates/ShareCandidateUsersTests.cs:46`; `Q/ShareCandidates/ShareCandidateCallersTests.cs:72`; `Q/ShareCandidates/ShareCandidateAccountsTests.cs:45,67,90` | TEST-CONFIRMED [run: PASS] (by name) |
| Owner of its room; members of a group in its room; in a room through a group; archived room | `Q/ShareCandidates/ShareCandidateUsersTests.cs:66,88,131,147` (`f706d19375`) | TEST-CONFIRMED [run: PASS] (by name) |
| Owner and DocSpace admin offered every member; Room admin every member with full profile | `Q/ShareCandidates/ShareCandidateCallersTests.cs:45,59`; `Q/ShareCandidates/ShareCandidateProfileTests.cs:103` | TEST-CONFIRMED [run: PASS] (by name) |
| Accounts with a granting record on the entry or its parent folder are known | `Q/ShareCandidates/ShareCandidateAccessListTests.cs:46,70`; members of a group the file is shared with are not: `:97` | TEST-CONFIRMED [run: PASS] (by name) |
| **What does not make an account known**: restricted from the room (self, own group), restricted member, restricted group, Restrict record on the room, group manager no member, template recipients; restricted in one room only still known | `Q/ShareCandidates/ShareCandidateUsersTests.cs:108,168,192,215,237,259,282,304`; `Q/ShareCandidates/ShareCandidateRoomUsersTests.cs:46` (`4cce45495e`, `1a215ae902`, `c48dbab686`, `328a620d4a`) | TEST-CONFIRMED [run: PASS] (by name) |
| **Access state in the share search**: a reader learns no other recipient and no `shared`, in My documents, a room and a public room; `includeShared` empty | `Q/ShareCandidates/ShareCandidateAccessListTests.cs:125,154,185,207`; `UserController.cs::GetUsers` (`CanSeeSharesAsync`: room → any reader, otherwise manager; an entry read without its parent room type counts as outside a public room, `products/ASC.Files/Core/Utils/FileSharing.cs::GetPureShareSubjectsAsync`) | TEST-CONFIRMED [run: PASS] (by name); `excludeShared` removing nobody and `shared` true for a denying record CODE-ONLY (`597660e87b`, `328a620d4a`) |
| **Guests and inviters**: guest met only in a room not offered, related guest offered; Room admin not related gets only the guest of the room with `area` All; `inviterId` of another ignored except for a DocSpace admin | `Q/ShareCandidates/ShareCandidateCallersTests.cs:92,116,153`; `Q/ShareCandidates/ShareCandidateFiltersTests.cs:79,100` (`575c1e1007`, `2410f9d7fb`) | TEST-CONFIRMED [run: PASS] (by name) |
| **Profiles in the share search**: short profile for a User, people, folder and accounts searches | `Q/ShareCandidates/ShareCandidateProfileTests.cs:46,66,82` (`85fdddac88`) | TEST-CONFIRMED [run: PASS] (by name) |
| **Groups offered to a User or a Guest**: only Everyone with total 1 although a group holds access, the group stays in `getFileSecurityInfo`; name search finds nothing (total 0); Room admin gets portal groups; folder variant | `R/GroupSearchPermissionsTests.cs:66-83,92-110,117-128,197`; `Q/ShareCandidates/ShareCandidateAccountsTests.cs:117`; `products/ASC.Files/Core/Utils/FileSharing.cs::GetKnownToSubjectsAsync` (`f2cfa73361`, `c48dbab686`) | TEST-CONFIRMED [run: PASS] |
| **Contact details of another account**: room access list and group members on an access list, User member gets no location, notes, contacts | `products/ASC.Files/Tests/Tests/04_Security/Sharing/AccessListMembersTests.cs:135-155,165-184` (`bf49b2b96a`); form roles and file or folder access lists by the same profile builder, `common/ASC.Api.Core/Model/EmployeeFullDto.cs` (`GetFullAsync`) | TEST-CONFIRMED [run: PASS] for the two cited lists; the others CODE-ONLY |
| **Closing one's own profile through the confirmation link** | `User:818-858`; yaml `deleteProfile` (401 replaces the unreachable 404, `893c80e16c`) | CODE-ONLY (unreachable: the `ProfileRemove` key arrives only by letter) |
| **Real-time account and group events**: add-user and update-user carry `id` alone; update-group the group id alone; change-my-type reaches that user | `products/ASC.Files/Tests/Tests/05_Features/Socket/SocketPortalEventsTests.cs:97-99,135,147` (`10b9a0ad34`, `d4251f038b`) | TEST-CONFIRMED [run: PASS]; add-guest, update-guest and add-group CODE-ONLY (`common/ASC.Api.Core/Socket/UserSocketManager.cs`) |
| Share search test classes moved from `16_ShareCandidates` to `08_Search/ShareCandidates` (`2cf612f989`) | git | READ |
| Documented 500 removed from `addMember`, `deleteMember`, `removeUsers`, `updateMember`, the people searches with `filterBy` group, `linkThirdPartyAccount`, `signupThirdPartyAccount` (which also names a link with no uses left for its 403); `updateUserActivationStatus` now documents 401 and 403. No requirement cited a 500; the activation requirement states only the 400 | `9c6fcec6c5`, `893c80e16c` | READ |
