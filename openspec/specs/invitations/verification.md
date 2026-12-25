# invitations — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

> Revision 2026-11-14 (09d4de0768..6fb6dfb17a): operationIds named in two requirements; no invitation behaviour changed in the range.


> Revision 2026-11-09 (bb406b409b..6fb013e745): the repeat check of letters (no letter for a repeat within the period, same answer); the rate limit of the resend and instruction endpoints is gone.

One row per requirement scenario of `spec.md`. Status: TEST-CONFIRMED — an integration test asserts it;
CODE-ONLY — read from the server code and/or the OpenAPI document, no test covers it; NOTES-ONLY — only
the release notes say it (none of the scenarios is in this state; everything that stayed notes-only was
left out, see the last section). Paths are relative to the repo root; `yaml` means
`sdk/docspace-api-spec/docspace-backend.yaml`.

Abbreviations: PT = `products/ASC.People/Tests/Tests`, FT = `products/ASC.Files/Tests/Tests`,
WT = `web/ASC.Web.Api.Tests/Tests`, UC = `products/ASC.People/Server/Api/UserController.cs`,
FS = `products/ASC.Files/Core/Utils/FileSharing.cs`, IS = `products/ASC.Files/Core/Core/VirtualRooms/InvitationService.cs`,
IV = `common/ASC.Api.Core/Security/InvitationValidator.cs`, PC = `web/ASC.Web.Api/Api/PortalController.cs`,
VRC = `products/ASC.Files/Server/Api/VirtualRoomsController.cs`.

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

Revision 2026-11-04 (release/v4.1.0, `d58816bece..3533ad8a89`): the AI projects of the new AI rooms section
refuse Guests on every invitation path and lower their link's Room manager access to Read for a User
(scenarios "Guest invited to an AI project", "Joining an AI project through its link", the AI-project bullet
of "Room types"); `GET`/`PUT settings/invitationsettings` got a test suite (`InvitationSettingsTests`), which
also pinned that an omitted switch is stored as off (scenario "Omitted switch is stored as off"). The line
numbers of UC moved with the `[RaisesWebhook]` declarations of the range and of FS by +8 after line 272; IS
moved with the AI-project checks. Behaviour of the existing scenarios is unchanged.

Revision 2026-11-20 (`ecb2d0849a`): an AI project's member role is Content creator instead of Read; its link's
Room manager access is lowered to Content creator for a User, and Read is refused with 403
(`AiProjectRolesTests.cs::Share_UserAtARoleAProjectDoesNotOffer_Returns403AndUserIsNotAdded`). The AI-project guest check of FS is in `FS::SetAceObjectAsync`.

Revision 2026-11-25: an AI project has no invitation link (`FileSecurity.cs::AvailableRoomAccesses`, 403 asserted by
`AiProjectInvitationLinkTests.cs::SetRoomLink_Invitation_Returns403AndNoLinkIsCreated`) and offers Content creator only; the scenario "Joining an AI project
through its link" is removed.

## Inviting members to the portal by email

| Claim | Source | Status |
|---|---|---|
| Allowed inviter creates a pending member (display name = email, id, no avatar, not anonymous) | PT/01_Profiles/InviteUsersTests.cs::InviteUsers_ByAllowedInviter_ShouldCreatePendingMember | TEST-CONFIRMED [run: PASS] |
| … with status Pending and activation Pending | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_ByAllowedInviter_ShouldResendToPendingMember; `web/ASC.Web.Core/Users/UserManagerWrapper.cs::AddInvitedUserAsync` | TEST-CONFIRMED [run: PASS] |
| Guest type refused for everyone (403 "Access denied") | PT/01_Profiles/InviteUsersTests.cs::InviteUsers_GuestType_ShouldThrowAccessDeniedForEveryone | TEST-CONFIRMED [run: PASS] |
| Equal or higher privilege refused (403), bug 79500 | PT/01_Profiles/InviteUsersTests.cs::InviteUsers_SameOrHigherPrivilegeType_ShouldThrowAccessDenied | TEST-CONFIRMED [run: PASS] |
| Overlong address 400 "maximum length of '255'", bug 79527 | PT/01_Profiles/InviteUsersTests.cs::InviteUsers_LongEmail_ShouldReturnValidationError | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | PT/01_Profiles/InviteUsersTests.cs::InviteUsers_Anonymous_ShouldThrowUnauthorized | TEST-CONFIRMED [run: PASS] |
| Existing address: related to inviter, type raised, not mailed | UC::InviteUsers; yaml `inviteUsers` description ; products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs::InviteUsers_AddressOfExistingUser_WithHigherType_RaisesTypeToRoomAdmin | TEST-CONFIRMED [run: PASS] (type raised) / CODE-ONLY (relation, not mailed) |
| Disabled account → 400 | UC::InviteUsers; yaml `inviteUsers` 400 ; products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs::InviteUsers_AddressOfDisabledAccount_ReturnsBadRequest | TEST-CONFIRMED [run: PASS] |
| Inviting an address again after its pending profile was deleted, within the repeat period: no second letter | PT/01_Profiles/ResendActivationTests.cs::InviteUsers_AgainAfterThePendingProfileWasDeleted_SendNoSecondLetter; yaml `inviteUsers` description | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Not enough paid seats → 402 before anything is sent | UC::InviteUsers; yaml `inviteUsers` 402 | CODE-ONLY |
| Answer lists every pending profile the caller may see | UC::InviteUsers; yaml description ; products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs::InviteUsers_Answer_ListsEarlierPendingProfilesToo (owner sees earlier pending profiles) | TEST-CONFIRMED [run: PASS] |

## Adding a member directly

| Claim | Source | Status |
|---|---|---|
| Member created with the flags of the requested type | PT/01_Profiles/AddMemberTests.cs::AddMember_ByAllowedActor_ShouldCreateMemberWithExpectedFlags | TEST-CONFIRMED [run: PASS] |
| Created-by is the caller, bug 80020 | PT/01_Profiles/AddMemberTests.cs::AddMember_OwnerCreatesUser_ShouldStampCreatedByWithOwner | TEST-CONFIRMED [run: PASS] |
| Directly added member is Active | PT/03_UserStatus/UserStatusGetTests.cs::Owner_FilterActive_ReturnsAllUserTypes; `UserManagerWrapper.cs::AddUserAsync` (activation Pending, status default Active) | TEST-CONFIRMED [run: PASS] |
| Guest type refused (403) | PT/01_Profiles/AddMemberTests.cs::AddMember_GuestType_ShouldThrowAccessDenied | TEST-CONFIRMED [run: PASS] |
| Equal or higher type refused (403) | `PT/01_Profiles/AddMemberTests.cs::AddMember_ByDocSpaceAdminCreatingDocSpaceAdmin_ShouldThrowAccessDenied, AddMember_ByRoomAdminCreatingRoomAdmin_ShouldThrowAccessDenied, AddMember_ByUserCreatingUser_ShouldThrowAccessDenied` | TEST-CONFIRMED [run: PASS] |
| Field length validation 400 | `PT/01_Profiles/AddMemberTests.cs::AddMember_LongFirstAndLastName_ShouldReturnValidationError, AddMember_LongEmail_ShouldReturnValidationError` | TEST-CONFIRMED [run: PASS] |
| Link-local avatar URL refused (403), bug 81491 | PT/01_Profiles/AddMemberTests.cs::AddMember_LinkLocalAvatarUrl_ShouldBeRejectedForSsrfProtection | TEST-CONFIRMED [run: PASS] |
| No free paid seat → created as User | UC::AddMember; yaml `addMember` description | CODE-ONLY |
| Scenario "Invitation mailed after a direct add": the returned and the stored profile are Active with activation Pending | PT/01_Profiles/AddMemberTests.cs::AddMember_WithAPassword_IsActiveWithItsEmailActivationPending | TEST-CONFIRMED |
| … the invitation with an activation link goes out also when a password is given | UC::AddMember (calls `UserManagerWrapper.AddUserAsync` with `afterInvite` = `fromInviteLink`, `notify` = true); `web/ASC.Web.Core/Users/UserManagerWrapper.cs::AddUserAsync` (no link: activation Pending, then `StudioNotifyService.UserInfoActivationAsync`, letter `user_activation_v1`); `common/Tests/ASC.Notify.Tests/Onboarding/SaasUserActivationLetterTests.cs` renders that letter but no test reads the mailbox after `addMember` | CODE-ONLY |

## Adding an account without a letter

| Claim | Source | Status |
|---|---|---|
| Hidden `POST /people/active` creates an account of the requested type, a guest included | UC::AddMemberAsActivated (`IgnoreApi`); `common/Tests/ASC.Tests.Common/Data/Invitations.cs::InviteGuestAsync`; PT/00_Regressions/GuestTest.cs::CreateGuest_ShouldCreateGuestSuccessfully (asserts `isVisitor`, not the activation status) | TEST-CONFIRMED |
| No letter is sent | UC::AddMemberAsActivated (calls `AddUserAsync` with `notify` = false) | CODE-ONLY |
| Status Active, activation Pending (not Activated) | PT/01_Profiles/AddMemberTests.cs::AddMemberAsActivated_Guest_IsActiveWithItsEmailActivationPending; UC::AddMemberAsActivated (calls `AddUserAsync` with `afterInvite` = false) | TEST-CONFIRMED |

## Account statuses Pending invite, Active and Disabled

| Claim | Source | Status |
|---|---|---|
| Statuses Active / Terminated / Pending, activation separate | `common/ASC.Core.Common/Core/EmployeeStatus.cs`, `EmployeeActivationStatus.cs`; release notes v2.6 (Accounts filter) | CODE-ONLY |
| Invited by email is Pending / Pending | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_ByAllowedInviter_ShouldResendToPendingMember | TEST-CONFIRMED [run: PASS] |
| Disabling all types, Terminated filter lists them | PT/03_UserStatus/UserStatusUpdateTests.cs::OwnerDeactivatesAllUserTypes_UpdatesStatusAndRoles; UserStatusGetTests.cs::Owner_FilterTerminated_ReturnsAllUserTypes | TEST-CONFIRMED [run: PASS] |
| Re-enabling restores Active and flags | PT/03_UserStatus/UserStatusUpdateTests.cs::OwnerActivatesAllUserTypes_RestoresStatusAndRoles | TEST-CONFIRMED [run: PASS] |
| Disabled account in a room invitation is skipped silently (empty members), bug 79020 | `FT/03_Rooms/Permissions/RoomSharePermissionsTests.cs::SetRoomSecurity_User_Forbidden, SetRoomSecurity_Guest_Forbidden`; FS::SetAceObjectAsync | TEST-CONFIRMED [run: PASS] |

## Resending the portal invitation or activation email

| Claim | Source | Status |
|---|---|---|
| Allowed inviter resends; member returned Pending / Pending | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_ByAllowedInviter_ShouldResendToPendingMember | TEST-CONFIRMED [run: PASS] |
| Guest resends for another account → 403 | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_ByGuest_ShouldThrowAccessDenied | TEST-CONFIRMED [run: PASS] |
| User resends for another account → 403, bug 79545 | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_ByUser_ShouldThrowAccessDenied | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_Anonymous_ShouldThrowUnauthorized | TEST-CONFIRMED [run: PASS] |
| Skipped accounts and resendAll: active / disabled skipped; activation instructions for non-confirmed; new link unless the letter is a repeat; resendAll admin-only; own id only for User/Guest | UC::ResendUserInvites (the `IsActive || Terminated` skip at `UC::ResendUserInvites`); yaml `resendUserInvites` ; `products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs::ResendUserInvites_ResendAll_ByUser_ReturnsForbidden, ResendUserInvites_ResendAll_ByGuest_ReturnsForbidden, ResendUserInvites_ResendAll_ByRoomAdmin_IsAllowed, ResendUserInvites_OwnIdByActiveUser_LeavesAccountActive, ResendUserInvites_DisabledAccount_LeavesItTerminated` | TEST-CONFIRMED [run: PASS] (resendAll refused for User and Guest, allowed for Room admin; own id accepted for User; active and disabled accounts keep their status) / CODE-ONLY (letters, new link) |
| Repeated resend: six calls in a row each answer 200 with the account (no 429 - the endpoint's own rate limit was removed in `eeaf3b6988`), one invitation letter | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_SixTimesInARow_SendNoSecondLetter; yaml `resendUserInvites` description | TEST-CONFIRMED [run: PASS] |
| Resend leaves the account unwritten (modification date unchanged), `55ba296b05` | PT/01_Profiles/ResendActivationTests.cs::ResendUserInvites_ToPendingMember_LeavesTheAccountUnwritten | TEST-CONFIRMED [run: PASS-ON-RERUN] |

## Portal invitation links per user type

| Claim | Source | Status |
|---|---|---|
| Create for a type the caller may invite (id, type, URL) | WT/04_Portal/Users/InvitationLinkCreateTests.cs::CreateInvitationLink_ByRole_CreatesLinkForTarget | TEST-CONFIRMED [run: PASS] |
| One link per type → 400 | PC::CreateInvitationLink (`ArgumentException`); yaml `createInvitationLink` 400 ; web/ASC.Web.Api.Tests/Tests/04_Portal/Users/InvitationLinkRulesTests.cs::CreateInvitationLink_SecondOfSameType_ReturnsBadRequest | TEST-CONFIRMED [run: PASS] |
| Link shared between admins (read by DocSpace admin / Room admin, created by owner) | WT/04_Portal/Users/InvitationLinkGetTests.cs::GetInvitationLinkByEmployeeType_ByRole_ReturnsLink | TEST-CONFIRMED [run: PASS] |
| Any allowed role deletes the owner's User link | WT/04_Portal/Users/InvitationLinkDeleteTests.cs::DeleteInvitationLink_ByRole_DeletesLinkForUser | TEST-CONFIRMED [run: PASS] |
| Type above the caller's reach → 403 (create) | WT/04_Portal/Users/InvitationLinkCreateTests.cs::CreateInvitationLink_ByRole_ReturnsAccessDenied | TEST-CONFIRMED [run: PASS] |
| … (read) | WT/04_Portal/Users/InvitationLinkGetTests.cs::GetInvitationLinkByEmployeeType_ByRole_ReturnsAccessDenied | TEST-CONFIRMED [run: PASS] |
| … (delete) | `WT/04_Portal/Users/InvitationLinkDeleteTests.cs::DeleteInvitationLink_ByRole_ReturnsAccessDeniedForHigherTarget, DeleteInvitationLink_ByRole_ReturnsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| … (update, User / Guest) | WT/04_Portal/Users/InvitationLinkUpdateTests.cs::UpdateInvitationLink_ByRole_ReturnsAccessDenied | TEST-CONFIRMED [run: PASS] |
| Guest type → 400 naming `EmployeeType` (create, read) | InvitationLinkCreateTests.cs::CreateInvitationLink_ForGuestType_ReturnsBadRequest; InvitationLinkGetTests.cs::GetInvitationLinkByEmployeeType_ForGuestType_ReturnsBadRequest | TEST-CONFIRMED [run: PASS] |
| `maxUseCount` 1001 → 400 (create, update); past expiration → 400 (create) | `InvitationLinkCreateTests.cs::CreateInvitationLink_Owner_MaxUseCountAbove1000_ReturnsBadRequest, CreateInvitationLink_Owner_PastExpiration_ReturnsBadRequest`; InvitationLinkUpdateTests.cs::UpdateInvitationLink_Owner_MaxUseCountAbove1000_ReturnsBadRequest; past expiration on update: web/ASC.Web.Api.Tests/Tests/04_Portal/Users/InvitationLinkRulesTests.cs::UpdateInvitationLink_PastExpiration_ReturnsBadRequest | TEST-CONFIRMED [run: PASS] |
| Limits stored (maxUseCount 1000 / currentUseCount 0; future expiration not expired) | `InvitationLinkCreateTests.cs::CreateInvitationLink_Owner_WithFutureExpiration_IsNotExpired, CreateInvitationLink_Owner_WithMaxUseCount1000_IsAccepted` | TEST-CONFIRMED [run: PASS] |
| Updating maxUseCount / expiration, own link by DocSpace admin / Room admin | `InvitationLinkUpdateTests.cs::UpdateInvitationLink_Owner_UpdatesMaxUseCount, UpdateInvitationLink_Owner_UpdatesExpiration, UpdateInvitationLink_ByRole_UpdatesOwnLink` | TEST-CONFIRMED [run: PASS] |
| Unknown link → 404 (update, delete) | InvitationLinkUpdateTests.cs::UpdateInvitationLink_Owner_NonExistentLink_ReturnsNotFound; InvitationLinkDeleteTests.cs::DeleteInvitationLink_Owner_NonExistentLink_ReturnsNotFound | TEST-CONFIRMED [run: PASS] |
| Deleted link is gone (second delete 404) | InvitationLinkDeleteTests.cs::DeleteInvitationLink_Owner_DeletesAndLinkIsGone | TEST-CONFIRMED [run: PASS] |
| Paid role with exhausted quota → 402, bug 81564 | `InvitationLinkGetTests.cs::GetInvitationLinkByEmployeeType_DocSpaceAdmin_QuotaReached_ReturnsPaymentRequired, GetInvitationLinkByEmployeeType_RoomAdmin_QuotaReached_ReturnsPaymentRequired` (skipped when the quota is unlimited, which is what the integration AppHost registers); `PC::CreateInvitationLink, GetInvitationLinkByEmployeeType` (`countPaidUserChecker.CheckAppend`) | CODE-ONLY (test exists but self-skips on the test portal) |
| Anonymous 401 (create, read, update, delete) | InvitationLinkCreateTests.cs::CreateInvitationLink_Anonymous_ReturnsUnauthorized; `InvitationLinkGetTests.cs::GetInvitationLinkByEmployeeType_Anonymous_ReturnsUnauthorized`; `InvitationLinkUpdateTests.cs::UpdateInvitationLink_Anonymous_ReturnsUnauthorized`; `InvitationLinkDeleteTests.cs::DeleteInvitationLink_Anonymous_ReturnsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Link URL carries `emplType`; use counted on registration; use limit → QuotaFailed; expired → Expired | `web/ASC.Web.Api/ApiModels/ResponseDto/InvitationLinkDto.cs::GetAsync`; UC::AddMember; `IV::ValidateCommonWithRoomLink, ValidateCommonLinkAsync` | CODE-ONLY |

## Legacy invitation link endpoint

| Claim | Source | Status |
|---|---|---|
| Allowed caller gets a URL | WT/04_Portal/Users/InvitationLinkGetDeprecatedTests.cs::GetInvitationLink_ByRole_ReturnsUrl | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | InvitationLinkGetDeprecatedTests.cs::GetInvitationLink_Anonymous_ReturnsUnauthorized | TEST-CONFIRMED [run: PASS] |

## Room invitation by account or group id

| Claim | Source | Status |
|---|---|---|
| Room owner adds a member; DocSpace admin in own room | FT/03_Rooms/Permissions/RoomSharePermissionsTests.cs::SetRoomSecurity_OwnerOwnRoom_MembersAdded | TEST-CONFIRMED [run: PASS] |
| Invited Room manager adds a member | `RoomSharePermissionsTests.cs::SetRoomSecurity_DisabledUserWithNotify_SilentlySkipped, SetRoomSecurity_RoomAdminInvitesForeignGuest_SilentlySkipped` | TEST-CONFIRMED [run: PASS] |
| Revoked manager → 403 | `RoomSharePermissionsTests.cs::SetRoomSecurity_RoomAdminInvitesForeignGuest_SilentlySkipped, SetRoomSecurity_InvitedRoomManager_MembersAdded` | TEST-CONFIRMED [run: PASS] |
| DocSpace admin outside the room → 403 | `RoomSharePermissionsTests.cs::SetRoomSecurity_OwnerOwnRoom_MembersAdded, SetRoomSecurity_DocSpaceAdminOwnRoom_MembersAdded` | TEST-CONFIRMED [run: PASS] |
| User / Guest cannot invite (403) — referenced from `user-type-permissions` | `RoomSharePermissionsTests.cs::SetRoomSecurity_DocSpaceAdminOwnRoom_MembersAdded, SetRoomSecurity_DocSpaceAdminForeignRoom_Forbidden, SetRoomSecurity_User_Forbidden` | TEST-CONFIRMED [run: PASS] |
| Room manager role for User / Guest → 403, not added | RoomSharePermissionsTests.cs::SetRoomSecurity_RoomManagerWithRevokedAccess_Forbidden | TEST-CONFIRMED [run: PASS] |
| Room admin inviting a foreign guest → empty result — referenced from `room-role-permissions` | `RoomSharePermissionsTests.cs::SetRoomSecurity_Guest_Forbidden, SetRoomSecurity_DisabledUserWithNotify_SilentlySkipped` | TEST-CONFIRMED [run: PASS] |
| Guest to an AI agent as Room manager / Content creator → 403 | FS::SetAceObjectAsync; release notes v3.6 | CODE-ONLY |
| Guest to an AI project by id (any access) or by the email of a Guest → 403 "The role is not available for this user type", not added; the project accepts Content creator only | `FT/03_Rooms/AiHub/AiProjectGuestInviteTests.cs::DirectInvite_Guest_Returns403AndGuestIsNotAdded, EmailInvite_Returns403` (message asserted); FS::SetAceObjectAsync; `products/ASC.Files/Core/Core/Security/FileSecurity.cs::AvailableRoomAccesses` (`AvailableRoomAccesses`, AI project); Viewer refused (403, not added): FT/03_Rooms/AiHub/AiProjectRolesTests.cs::Share_UserAtARoleAProjectDoesNotOffer_Returns403AndUserIsNotAdded | TEST-CONFIRMED [run: PASS] |
| Invisible subjects and notification: subject the caller cannot see is dropped | VRC `SetRoomSecurity` wrappers filter (`CanUserViewAnotherUserAsync`); yaml `setRoomSecurity` | CODE-ONLY |
| Group as subject | `FS::SetAceObjectAsync` (subject type resolved to Group, group members); `products/ASC.People/Tests/Tests/BaseTest.cs::InviteToRoom` helper "user or a group"; release notes v2.5; an AI project refuses a group with any access (403): `FT/03_Rooms/AiHub/AiProjectRolesTests.cs::Share_Group_Returns403AndGroupIsNotAdded` | CODE-ONLY (the AI project refusal: TEST-CONFIRMED, not run yet) |
| `notify` emails existing accounts that gained access, with `message` | FS::SetAceObjectAsync (`SendEmailRoomInviteExistingUserAsync`); yaml `RoomInvitationRequest.notify/message` | CODE-ONLY |

## Everyone system group as a share subject

| Claim | Source | Status |
|---|---|---|
| Everyone group accepted as share subject (file, read-write); link viewer still read-only, bug 78985 | FT/04_Security/FileShareTests.cs::EveryoneShare_FileWithLink_AnonymousAccess_FileUsesParentPermissions; `common/ASC.Core.Common/Users/Constants.cs::GroupEveryone`; `common/ASC.Common/Security/Authorizing/AuthConstants.cs::Everyone` | TEST-CONFIRMED [run: PASS] (file) — rooms: release notes v3.5 only, no test |

## Room invitation by email

| Claim | Source | Status |
|---|---|---|
| Unknown address → pending Guest profile created by caller, share recorded, room invitation email with `roomId` | FS::SetAceObjectAsync; IS::GetInvitationLink; `UserManagerWrapper.cs::AddInvitedUserAsync` ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs::SetRoomSecurity_UnknownAddress_CreatesPendingGuestWithAccess | TEST-CONFIRMED [run: PASS] (pending Guest profile, share recorded) / CODE-ONLY (letter, created by caller) |
| Access of an email-invited address switched back and forth (same account type): one letter, bug 79410 | `products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationResendTests.cs::InviteByEmail_AccessSwitchedBackAndForth_SendOneLetter` | TEST-CONFIRMED [run: PASS] |
| Existing pending account → related, access set, invitation resent | FS::SetAceObjectAsync ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs::SetRoomSecurity_AddressOfPendingAccount_GrantsAccessToThatAccount | TEST-CONFIRMED [run: PASS] (access set) / CODE-ONLY (relation, resend) |
| Address of an existing active account → related, access set, no invitation email, existing-user notice when `notify` | FS::SetAceObjectAsync ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs::SetRoomSecurity_AddressOfActiveAccount_GrantsAccessAndKeepsItActive | TEST-CONFIRMED [run: PASS] (access set, account stays Active) / CODE-ONLY (relation, letters) |
| Guest invitations disabled → 403 for the whole request | VRC `SetRoomSecurity` (`newGuestsInvited` / `AllowInvitingGuests`); yaml `setRoomSecurity` 403 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs::SetRoomSecurity_GuestInvitationsDisabled_RefusesWholeRequestWith403 | TEST-CONFIRMED [run: PASS] |
| Malformed or overlong address → 400 | `common/ASC.Api.Core/Model/EmailInvitationDto.cs::Email`; yaml `setRoomSecurity` 400 ; `products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs::SetRoomSecurity_MalformedAddress_ReturnsBadRequest, SetRoomSecurity_AddressOver255Characters_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Address rejected during profile creation → `warning`, other entries applied | FS::SetAceObjectAsync | CODE-ONLY |
| An email entry into an AI project → 403 "The role is not available for this user type" (the address resolves to no account; the project refuses the guest it would create) | FT/03_Rooms/AiHub/AiProjectGuestInviteTests.cs::EmailInvite_Returns403; FS::SetAceObjectAsync | TEST-CONFIRMED [run: PASS] |

The AI-project test above is the only integration test that sends an `email` entry to
`PUT /files/rooms/{id}/share`, and it asserts the refusal; the harness creates every member through
`POST /people` or `POST /people/active`, so the creation path of an email entry is still code-only.

## Resending room invitations

| Claim | Source | Status |
|---|---|---|
| Owner resends (one, several, all) | `FT/03_Rooms/Invitations/RoomInvitationResendTests.cs::ResendInvitations_ToInvitedUser_Succeeds, ResendInvitations_BatchWithMemberAndNonMember_Succeeds, ResendInvitations_Repeated_BothCallsSucceed` | TEST-CONFIRMED [run: PASS] |
| Invited Room manager resends | FT/03_Rooms/Permissions/RoomResendPermissionsTests.cs::ResendInvitations_Owner_Resent | TEST-CONFIRMED [run: PASS] |
| Across room types (Public, Form filling, Collaboration, VDR) | `RoomInvitationResendTests.cs::ResendInvitations_DoesNotChangeRoomMembership, ResendInvitations_ResendAll_DoesNotAffectAlreadyAcceptedMember` | TEST-CONFIRMED [run: PASS] |
| Membership untouched; active member keeps access, appears once | `RoomInvitationResendTests.cs::ResendInvitations_ToAlreadyActiveMember_IsNoOp, ResendInvitations_ToSeveralPendingUsers_Succeeds, ResendInvitations_DoesNotChangeRoomMembership` | TEST-CONFIRMED [run: PASS] |
| No-op bodies (no ids, empty array) | FT/03_Rooms/Invitations/RoomInvitationTests.cs::ResendInvitations_NoOpBody_LeavesInvitesUntouched | TEST-CONFIRMED [run: PASS] |
| Active member no-op; outsider skipped; member + outsider batch; repeated calls; `resendAll` ignores `usersIds` | `RoomInvitationResendTests.cs::ResendInvitations_ToInvitedUser_Succeeds, ResendInvitations_ToUserNotInRoom_SilentlySkippedAndSucceeds, ResendInvitations_ResendAll_Succeeds, ResendInvitations_ResendAllWithUsersIds_UsersIdsIgnored, ResendInvitations_BatchWithMemberAndNonMember_Succeeds` | TEST-CONFIRMED [run: PASS] |
| Non-member DocSpace admin / Room admin → 403 | `RoomResendPermissionsTests.cs::ResendInvitations_Owner_Resent, ResendInvitations_InvitedRoomManager_Resent` | TEST-CONFIRMED [run: PASS] |
| Member below Room manager → 403 | `RoomResendPermissionsTests.cs::ResendInvitations_Anonymous_Unauthorized, ResendInvitations_TerminatedRoomManager_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401; disabled manager 401 | `RoomResendPermissionsTests.cs::ResendInvitations_InvitedRoomManager_Resent, ResendInvitations_NotInvitedAdmin_Forbidden, ResendInvitations_Anonymous_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| Malformed account id → 400 | RoomInvitationTests.cs::ResendInvitations_MalformedUserId_ReturnsBadRequest | TEST-CONFIRMED [run: PASS] |
| Room id 0 / -1 / unknown / deleted → 404, bugs 81879, 81880 | `RoomInvitationTests.cs::ResendInvitations_IncorrectRoomId_ReturnsNotFound, ResendInvitations_NonExistentRoomId_ReturnsNotFound, ResendInvitations_DeletedRoom_ReturnsNotFound` | TEST-CONFIRMED [run: PASS] |
| Archived room → 403 | RoomInvitationTests.cs::ResendInvitations_ArchivedRoom_ReturnsForbidden | TEST-CONFIRMED [run: PASS] |
| Repeated resend (one member, or `resendAll`) six times: 200 each, one letter in all; the endpoint's own rate limit is gone (`eeaf3b6988`) | `products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationResendTests.cs::ResendInvitations_SixTimesInARow_SendOneLetter, ResendAll_SixTimesInARow_SendNoSecondLetter`; yaml `resendEmailInvitations` 200 text | TEST-CONFIRMED [run: PASS] |

## Invitation link of a room

| Claim | Source | Status |
|---|---|---|
| Second invitation link → 403, first remains | FT/03_Rooms/Links/RoomLinkCreateTests.cs::SetRoomLink_SecondInvitationLinkWithoutLinkId_IsRejectedAsSingleton; FS::MaxInvitationLinks (`MaxInvitationLinks = 1`) | TEST-CONFIRMED [run: PASS] |
| Recreated after deletion, exactly one | RoomLinkCreateTests.cs::SetRoomLink_InvitationLinkCanBeRecreatedAfterDeletion | TEST-CONFIRMED [run: PASS] |
| Accepted accesses Read / Review / Comment / Editing | RoomLinkCreateTests.cs::SetRoomLink_InvitationLinkAcceptsAccess | TEST-CONFIRMED [run: PASS] |
| Missing `linkType` → invitation link | RoomLinkCreateTests.cs::SetRoomLink_MissingLinkType_DefaultsToAnInvitationLink | TEST-CONFIRMED [run: PASS] |
| Missing access → no link | RoomLinkCreateTests.cs::SetRoomLink_MissingAccess_CreatesNoLink | TEST-CONFIRMED [run: PASS] |
| Custom / Public / Collaboration / VDR lifecycle | RoomLinkCreateTests.cs::SetRoomLink_SupportsInvitationCreateUpdateDelete | TEST-CONFIRMED [run: PASS] |
| AI project: no invitation link, creating one with Room manager or Content creator → 403, no link created | FT/03_Rooms/AiHub/AiProjectInvitationLinkTests.cs::SetRoomLink_Invitation_Returns403AndNoLinkIsCreated; `FileSecurity.cs::AvailableRoomAccesses` (no `InvitationLink` entry for the AI project); FS::SetAceObjectAsync | TEST-CONFIRMED [run: PASS] |
| Form filling room: invitation link with FillForms / ContentCreator created (200), second one 403 "exceed 1", Read 403 "role not available" | live run 2026-10-04 (scratchpad live-roles/report.md, scenario 13); the test RoomLinkCreateTests.cs::SetRoomLink_FillingFormsRoom_RejectsInvitationLinkCreation sends access Read only, so its 403 is the role check, not a ban on invitation links | TEST-CONFIRMED [run: PASS] (Read half) / LIVE-RUN (FillForms half) |
| Not the primary link | FT/03_Rooms/Links/RoomLinkPrimaryTests.cs::GetPrimaryLink_ReturnsTheExternalPrimaryLink_NotAnInvitationLink | TEST-CONFIRMED [run: PASS] |

## Following an invitation link

| Claim | Source | Status |
|---|---|---|
| Existing account not in room → added during the check, `UserExisted`, room data | IS::ConfirmAsync (`ResolveAccessAsync` → `ProcessShare`), 210-216; release notes v2.6; custom room: products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs::CheckConfirm_ExistingAccountNotInRoom_AnswersUserExistedAndAddsIt | TEST-CONFIRMED [run: PASS] (`UserExisted`, added with the link's access) / CODE-ONLY (room data in the answer) |
| Existing member → `UserExisted`, no new share | IS::ConfirmAsync ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs::CheckConfirm_ExistingMember_AnswersUserExistedAndKeepsItsAccess | TEST-CONFIRMED [run: PASS] |
| Unknown person → `Ok`, email, room data; registration creates, counts use, joins room | IS::ConfirmAsync; UC::AddMember; `IS::AddUserToRoomByInviteAsync, GetRoomDataAsync` | CODE-ONLY |
| Check not Ok → `POST /people` 403 | UC::AddMember; yaml `addMember` 403 | CODE-ONLY |
| Previously removed member → `UserExcluded` | IS::ConfirmAsync ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs::CheckConfirm_PreviouslyRemovedMember_AnswersUserExcluded | TEST-CONFIRMED [run: PASS] |
| Use limit reached → `QuotaFailed` | `IS::GetLinkDataAsync, ProcessShare` | CODE-ONLY |
| Expired / Invalid (expiration, foreign key, creator disabled or removed) | IS::GetLinkDataAsync; `IV::ValidateAsync, ValidateCommonWithRoomLink, ValidateCommonLinkAsync` ; unusable key: products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs::CheckConfirm_ForeignKey_AnswersInvalid | TEST-CONFIRMED [run: PASS] (unusable key → `Invalid`) / CODE-ONLY (expiration, creator disabled or removed) |
| Paid role for User / Guest lowered to highest free role, `QuotaFailed` when none | IS::ConfirmAsync (`ProcessForAgent`, `TrySetHighFreeRole`), 336-349, 424-431 | CODE-ONLY |
| Guest into an AI agent with a creator role → Viewer | IS::ProcessForAgent | CODE-ONLY |
| Guest into an AI project through its link → `QuotaFailed`, not added | FT/03_Rooms/AiHub/AiProjectGuestInviteTests.cs:81-103; `IS::ConfirmAsync, ProcessForAgent` (`ProcessForAgent` returns false for a Guest and an AI project) | TEST-CONFIRMED [run: PASS] |
| Individual link: password set → `UserExisted`; disabled or gone → `Invalid` | `IV::ValidateAsync, ValidateIndividualLinkAsync` | CODE-ONLY |
| Individual link visited too long ago → `Expired` | IV::ValidateIndividualLinkAsync | CODE-ONLY |
| Key from the confirmation cookie | `web/ASC.Web.Api/Api/AuthenticationController.cs::CheckConfirm` | CODE-ONLY |
| IP restriction → 403 | IS::ConfirmAsync; yaml `checkConfirm` 403 | CODE-ONLY |

The yaml describes `checkConfirm` as "read-only: it neither accepts the invitation nor signs anyone in".
For a signed-in account that follows a room invitation link this is not what the server does: the check
itself writes the share (IS::ConfirmAsync, `ProcessShare`) and the audit event. The spec follows the server.

## Invitation settings

| Claim | Source | Status |
|---|---|---|
| Defaults both on | WT/02_Settings/Common/InvitationSettingsTests.cs::GetInvitationSettings_Owner_BothFlagsEnabledByDefault; `common/ASC.Core.Common/Tenants/TenantUserInvitationSettings.cs::GetDefault` | TEST-CONFIRMED [run: PASS] |
| Anonymous read (200), 304 on `If-Modified-Since` | InvitationSettingsTests.cs::GetInvitationSettings_Anonymous_ReturnsSettings (anonymous 200); `SettingsController.cs::GetTenantUserInvitationSettings`; yaml | TEST-CONFIRMED [run: PASS] (anonymous read) / CODE-ONLY (304) |
| Update needs the portal-settings right: Owner and DocSpace admin 200 and the read reflects the values, User 403, anonymous 401 | InvitationSettingsTests.cs::UpdateInvitationSettings_OwnerDisablesBoth_ReadBackConfirms, UpdateInvitationSettings_DocSpaceAdmin_Succeeds, UpdateInvitationSettings_User_ThrowsForbidden, UpdateInvitationSettings_Anonymous_ThrowsUnauthorized; `SettingsController.cs::UpdateInvitationSettings` | TEST-CONFIRMED [run: PASS] |
| Omitted switch is stored as off (a body with `allowInvitingGuests` only resets `allowInvitingMembers` to false) | InvitationSettingsTests.cs::UpdateInvitationSettings_FieldOmitted_ResetsItToFalse (raw body); `SettingsController.cs::UpdateInvitationSettings` (a new settings object from the two booleans, no merge) | TEST-CONFIRMED [run: PASS] |
| Members off blocks invite by email, direct add, invitation links (CRUD), legacy link | `UC::InviteUsers, AddMember`; `PC::GetInvitationLink, CreateInvitationLink, GetInvitationLinkByEmployeeType, UpdateInvitationLink, DeleteInvitationLink` ; links create, update, delete: `web/ASC.Web.Api.Tests/Tests/04_Portal/Users/InvitationLinkRulesTests.cs::CreateInvitationLink_MembersInvitationsDisabled_ReturnsForbidden, UpdateInvitationLink_MembersInvitationsDisabled_ReturnsForbidden, DeleteInvitationLink_MembersInvitationsDisabled_ReturnsForbidden`; invite by email: products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs::InviteUsers_MembersInvitationsDisabled_OwnerGetsForbidden | TEST-CONFIRMED [run: PASS] (invite by email; link create, update, delete) / CODE-ONLY (direct add, legacy link) |
| Guests off blocks email entries in a room invitation and guest creation | VRC `SetRoomSecurity`; `UC::AddMemberAsActivated, AddMember` ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs::SetRoomSecurity_GuestInvitationsDisabled_RefusesWholeRequestWith403 | TEST-CONFIRMED [run: PASS] (email entries in a room invitation) / CODE-ONLY (guest creation) |
| Stored link cannot be accepted while its type is blocked | UC::AddMember (settings checked after the link resolved the type) | CODE-ONLY |

`InvitationSettingsTests` toggles the switches but no test exercises an invitation while a switch is off; the
effect rows above stay code-only.

## Invitation quota

| Claim | Source | Status |
|---|---|---|
| Sending reduces `invitationLimit` by one | PT/00_Regressions/InvitationLimitTest.cs::InviteUsers_ShouldChangeInvitationLimit; `web/ASC.Web.Core/Notify/StudioNotifyService.cs::SendEmailRoomInviteAsync` (`ReduceLimit`) | TEST-CONFIRMED [run: PASS] (returns early when the limit is unlimited, which is the default) |
| Quota exceeded → 400 "Invitation limit is exceeded" | InvitationLimitTest.cs::InviteUsers_ShouldChangeInvitationLimit; `common/ASC.Api.Core/Model/EmailInvitationDto.cs::IsValid` | TEST-CONFIRMED [run: PASS] (same caveat) |
| Following the link gives one back, capped at the limit | UC::AddMember; `web/ASC.Web.Core/Users/UserInvitationLimitHelper.cs::IncreaseLimit` | CODE-ONLY |
| Config keys `web:invitation-limit` (unlimited by default) and `web:invitation-limit-duration` (24 hours), exposed in settings | `web/ASC.Web.Core/SetupInfo.cs::SetupInfo`; InvitationLimitTest.cs::InviteUsers_ShouldChangeInvitationLimit; release notes, technical changes v2.6 | CODE-ONLY |

## Daily email invitation rate limit

| Claim | Source | Status |
|---|---|---|
| Per-portal fixed one-day window (`core:hosting:rateLimiterOptions:maxEmailInvitationsPerDay`), each address one permit, no address not counted, 429 | `common/ASC.Api.Core/Core/BaseStartup.cs::ConfigureServices`; `RateLimiterPolicy.cs::EmailInvitationApi`; UC `[EnableRateLimiting(EmailInvitationApi)]` on `POST invite`; VRC on `PUT {id}/share`; release notes, technical changes v2.6 | CODE-ONLY |

## Paid-user limit when inviting

| Claim | Source | Status |
|---|---|---|
| Room manager for User / Guest → 403, not added | RoomSharePermissionsTests.cs::SetRoomSecurity_RoomManagerWithRevokedAccess_Forbidden; FS::SetAceObjectAsync (`AvailableUserAccesses`) | TEST-CONFIRMED [run: PASS] |
| Paid type beyond the quota → 402 (email invite; link create / read) | UC::InviteUsers; `PC::CreateInvitationLink, GetInvitationLinkByEmployeeType`; `InvitationLinkGetTests.cs::GetInvitationLinkByEmployeeType_DocSpaceAdmin_QuotaReached_ReturnsPaymentRequired, GetInvitationLinkByEmployeeType_RoomAdmin_QuotaReached_ReturnsPaymentRequired` (self-skips) | CODE-ONLY |
| Direct creation with no free seat → User | UC::AddMember | CODE-ONLY |

Release notes v2.0 describe a warning and a downgrade to Editor when a User is invited to a room with a
paid role; the server today refuses the request (403, role not available) and only the link-follow path
downgrades (IS::ConfirmAsync). The spec
follows the server.

## Sharing a guest with another manager

| Claim | Source | Status |
|---|---|---|
| Owner / DocSpace admin / own Room admin get a `/s/` link | `WT/04_Portal/Guests/GuestSharingLinkTests.cs::GetGuestSharingLink_Owner_ForOwnGuest_ReturnsLink, GetGuestSharingLink_Owner_ForGuestCreatedByDocSpaceAdmin_ReturnsLink, GetGuestSharingLink_DocSpaceAdmin_ForGuestCreatedByOwner_ReturnsLink, GetGuestSharingLink_DocSpaceAdmin_ForOwnGuest_ReturnsLink, GetGuestSharingLink_RoomAdmin_ForOwnGuest_ReturnsLink` | TEST-CONFIRMED [run: PASS] |
| Room admin or User for the owner's guest → 403 | WT/04_Portal/Guests/GuestSharingLinkPermissionsTests.cs::GetGuestSharingLink_NonOwnerNonAdmin_ForGuestCreatedByOwner_ReturnsForbidden | TEST-CONFIRMED [run: PASS] |
| Target not a guest → 400; unknown → 404 | UC::GetGuestSharingLink | CODE-ONLY |
| Approve: relation created, profile returned, idempotent; User / Guest → 403 | UC::ApproveGuestShareLink; yaml `approveGuestShareLink` | CODE-ONLY (needs a browser-set confirm cookie, see PT/11_Guests/GuestsApiTests.cs::GuestsApiTests) |

## Guest relations decide whose guest it is

| Claim | Source | Status |
|---|---|---|
| Room admin removes own guests; they leave its room | `PT/11_Guests/GuestsApiTests.cs::DeleteGuests_RoomAdminRemovesGuests_ExcludedFromRoom, DeleteGuests_RoomAdminRemovesSingleGuest_Succeeds` | TEST-CONFIRMED [run: PASS] |
| Owner, DocSpace admin, User, guest, non-inviting Room admin → 403 (bug 80628) | `PT/11_Guests/GuestsPermissionsTests.cs::DeleteGuests_Owner_Forbidden, DeleteGuests_DocSpaceAdmin_Forbidden, DeleteGuests_RoomAdmin_DeactivatedGuestFromAnotherUsersList_Forbidden, DeleteGuests_RoomAdmin_GuestFromAnotherUsersList_Forbidden, DeleteGuests_User_Forbidden, DeleteGuests_Guest_Forbidden` | TEST-CONFIRMED [run: PASS] |
| Invited by email then made a Guest: only the inviter may remove it | PT/11_Guests/GuestsPermissionsTests.cs::DeleteGuests_MemberInvitedByEmailThenMadeGuest_OnlyTheInviterOwnsIt | TEST-CONFIRMED [run: PASS] |

## Encrypted email in confirmation links

| Claim | Source | Status |
|---|---|---|
| Links carry `encemail`, not `email` | `web/ASC.Web.Core/Utility/CommonLinkUtility.cs::GetToken`; release notes v3.5 | CODE-ONLY |
| `encemail` accepted and decrypted on check and consume | `web/ASC.Web.Api/Api/AuthenticationController.cs::CheckConfirm`; `common/ASC.Api.Core/Security/EmailValidationKeyModelHelper.cs::GetModel, ValidateAsync, DecryptEmail`; UC::ApproveGuestShareLink | CODE-ONLY |

## Left out of the spec, and why

- Release notes v2.6, "Pending invite / Active / Disabled" filter in Accounts, and v3.0 hourglass icon for
  unconfirmed users in the invite panel — the UI filter and icon; the server side (status values, status
  filter) is in the statuses requirement.
- Release notes v3.5, "Everyone group in the invite panel" — the panel is UI; the server accepts the group
  as a share subject (tested for a file), no room test exists, so only the general requirement is kept.
- Release notes v3.7, "Invite via link restrictions" and the Contacts panel without a type combobox — the
  settings (use limit, expiration) are in the portal invitation links requirement; the panel is UI.
- Release notes v3.2, hiding the "invite" options in the Contacts context menu — UI; the server refusal
  (403) is in the invitation settings requirement.
- Release notes v2.6, "redirect into the room" after following a link — the redirect is the client's; the
  server side (share written, room id and title returned) is in the following requirement.
- Release notes v2.6.1 and v2.0, toasts and warnings on the paid-user limit — UI; the server answers
  (402, 403, downgrade on link) are in the paid-user requirement. The v2.0 downgrade-to-Editor on a room
  invitation no longer exists on the server (see above).
- Release notes v3.1, "GuestInviteForm" confirm page — the page is the client's; the two endpoints behind
  it are specified.
- Release notes v3.0, the renamed types and roles, "guests only through rooms", "Room admin invites only
  User and Guest" — already in `user-type-permissions` and `room-role-permissions`.
- `POST /api/2.0/settings/sendjoininvite` (join request from the login page, trusted domains) — not an
  invitation by a portal member; outside the capability.
- The AI-agent specific rules (v3.6) are kept only where they touch invitations (guest role in an agent), and
  the AI rooms section of 4.1.0 likewise (Guests refused in an AI project, its link's Room manager access
  lowered to Content creator for a User); what a project links and how its members read those rooms is in
  `room-role-permissions`, the room type itself in `room-types`.

## Suspected defects

None of the D-numbers of `openspec/deviations.md` names this spec; R3 (400 vs 403 for the Guest type) is kept under
`user-type-permissions` and is still open as of 2026-11-04 (`PortalController.cs` is outside the 4.1.0
range). No new defect: the invitation tests of the range (`InvitationSettingsTests`, the AI-project suites)
are green by their remarks and carry no bug trait.

## Revision 2026-11-14 (09d4de0768..6fb6dfb17a)

| Claim | Source | Status |
|---|---|---|
| Portal invitation links per user type: `createInvitationLink`, `getInvitationLinkByEmployeeType`, `updateInvitationLink`, `deleteInvitationLink` are the four routes the requirement described | `web/ASC.Web.Api.Tests/Tests/04_Portal/Users/InvitationLink{Create,Get,Update,Delete,Rules}Tests.cs` | naming only, rows above unchanged |
| Invitation settings: `getTenantUserInvitationSettings`, `updateInvitationSettings` | `web/ASC.Web.Api.Tests/Tests/02_Settings/Common/InvitationSettingsTests.cs` | naming only, rows above unchanged |
| `signupThirdPartyAccount` 403 now also names an invitation link with no uses left; documented 500 removed (`9c6fcec6c5`) | `products/ASC.People/Server/Api/ThirdpartyController.cs` | READ |
