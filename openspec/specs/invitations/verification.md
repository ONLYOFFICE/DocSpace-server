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
(`AiProjectRolesTests.cs:46-60`). The AI-project guest check of FS is now at `:285-291`.

Revision 2026-11-25: an AI project has no invitation link (`FileSecurity.cs::AvailableRoomAccesses`, 403 asserted by
`AiProjectInvitationLinkTests.cs:44-63`) and offers Content creator only; the scenario "Joining an AI project
through its link" is removed.

## Inviting members to the portal by email

| Claim | Source | Status |
|---|---|---|
| Allowed inviter creates a pending member (display name = email, id, no avatar, not anonymous) | PT/01_Profiles/InviteUsersTests.cs:56-72 | TEST-CONFIRMED [run: PASS] |
| … with status Pending and activation Pending | PT/01_Profiles/ResendActivationTests.cs:70-71; `web/ASC.Web.Core/Users/UserManagerWrapper.cs::AddInvitedUserAsync` | TEST-CONFIRMED [run: PASS] |
| Guest type refused for everyone (403 "Access denied") | PT/01_Profiles/InviteUsersTests.cs:81-98 | TEST-CONFIRMED [run: PASS] |
| Equal or higher privilege refused (403), bug 79500 | PT/01_Profiles/InviteUsersTests.cs:112-124 | TEST-CONFIRMED [run: PASS] |
| Overlong address 400 "maximum length of '255'", bug 79527 | PT/01_Profiles/InviteUsersTests.cs:129-138 | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | PT/01_Profiles/InviteUsersTests.cs:141-150 | TEST-CONFIRMED [run: PASS] |
| Existing address: related to inviter, type raised, not mailed | UC:512-532; yaml `inviteUsers` description ; products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs:59-69 | TEST-CONFIRMED [run: PASS] (type raised) / CODE-ONLY (relation, not mailed) |
| Disabled account → 400 | UC:514-517; yaml `inviteUsers` 400 ; products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs:46-57 | TEST-CONFIRMED [run: PASS] |
| Inviting an address again after its pending profile was deleted, within the repeat period: no second letter | PT/01_Profiles/ResendActivationTests.cs:161-181; yaml `inviteUsers` description | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Not enough paid seats → 402 before anything is sent | UC:487-498; yaml `inviteUsers` 402 | CODE-ONLY |
| Answer lists every pending profile the caller may see | UC:552-564; yaml description ; products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs:71-82 (owner sees earlier pending profiles) | TEST-CONFIRMED [run: PASS] |

## Adding a member directly

| Claim | Source | Status |
|---|---|---|
| Member created with the flags of the requested type | PT/01_Profiles/AddMemberTests.cs:55-85 | TEST-CONFIRMED [run: PASS] |
| Created-by is the caller, bug 80020 | PT/01_Profiles/AddMemberTests.cs:90-110 | TEST-CONFIRMED [run: PASS] |
| Directly added member is Active | PT/03_UserStatus/UserStatusGetTests.cs:43-69; `UserManagerWrapper.cs::AddUserAsync` (activation Pending, status default Active) | TEST-CONFIRMED [run: PASS] |
| Guest type refused (403) | PT/01_Profiles/AddMemberTests.cs:290-308 | TEST-CONFIRMED [run: PASS] |
| Equal or higher type refused (403) | PT/01_Profiles/AddMemberTests.cs:153-216 | TEST-CONFIRMED [run: PASS] |
| Field length validation 400 | PT/01_Profiles/AddMemberTests.cs:113-150 | TEST-CONFIRMED [run: PASS] |
| Link-local avatar URL refused (403), bug 81491 | PT/01_Profiles/AddMemberTests.cs:246-263 | TEST-CONFIRMED [run: PASS] |
| No free paid seat → created as User | UC:398-404; yaml `addMember` description | CODE-ONLY |
| Guests are created through hidden `POST /people/active`, activated | UC:136-226 (`IgnoreApi`); `common/Tests/ASC.Tests.Common/Data/Invitations.cs:90-128`; PT/00_Regressions/GuestTest.cs:39-53 | TEST-CONFIRMED [run: PASS] |

## Account statuses Pending invite, Active and Disabled

| Claim | Source | Status |
|---|---|---|
| Statuses Active / Terminated / Pending, activation separate | `common/ASC.Core.Common/Core/EmployeeStatus.cs`, `EmployeeActivationStatus.cs`; release notes v2.6 (Accounts filter) | CODE-ONLY |
| Invited by email is Pending / Pending | PT/01_Profiles/ResendActivationTests.cs:70-71 | TEST-CONFIRMED [run: PASS] |
| Disabling all types, Terminated filter lists them | PT/03_UserStatus/UserStatusUpdateTests.cs:43-73; UserStatusGetTests.cs:72-103 | TEST-CONFIRMED [run: PASS] |
| Re-enabling restores Active and flags | PT/03_UserStatus/UserStatusUpdateTests.cs:76-108 | TEST-CONFIRMED [run: PASS] |
| Disabled account in a room invitation is skipped silently (empty members), bug 79020 | FT/03_Rooms/Permissions/RoomSharePermissionsTests.cs:116-139; FS:140-144 | TEST-CONFIRMED [run: PASS] |

## Resending the portal invitation or activation email

| Claim | Source | Status |
|---|---|---|
| Allowed inviter resends; member returned Pending / Pending | PT/01_Profiles/ResendActivationTests.cs:52-72 | TEST-CONFIRMED [run: PASS] |
| Guest resends for another account → 403 | PT/01_Profiles/ResendActivationTests.cs:102-118 | TEST-CONFIRMED [run: PASS] |
| User resends for another account → 403, bug 79545 | PT/01_Profiles/ResendActivationTests.cs:123-139 | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | PT/01_Profiles/ResendActivationTests.cs:183-193 | TEST-CONFIRMED [run: PASS] |
| Skipped accounts and resendAll: active / disabled skipped; activation instructions for non-confirmed; new link unless the letter is a repeat; resendAll admin-only; own id only for User/Guest | UC:1596-1709 (the `IsActive || Terminated` skip at `:1701`); yaml `resendUserInvites` ; products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs:97-157 | TEST-CONFIRMED [run: PASS] (resendAll refused for User and Guest, allowed for Room admin; own id accepted for User; active and disabled accounts keep their status) / CODE-ONLY (letters, new link) |
| Repeated resend: six calls in a row each answer 200 with the account (no 429 - the endpoint's own rate limit was removed in `eeaf3b6988`), one invitation letter | PT/01_Profiles/ResendActivationTests.cs:75-99; yaml `resendUserInvites` description | TEST-CONFIRMED [run: PASS] |
| Resend leaves the account unwritten (modification date unchanged), `55ba296b05` | PT/01_Profiles/ResendActivationTests.cs:142-159 | TEST-CONFIRMED [run: PASS-ON-RERUN] |

## Portal invitation links per user type

| Claim | Source | Status |
|---|---|---|
| Create for a type the caller may invite (id, type, URL) | WT/04_Portal/Users/InvitationLinkCreateTests.cs:52-67 | TEST-CONFIRMED [run: PASS] |
| One link per type → 400 | PC:265-273 (`ArgumentException`); yaml `createInvitationLink` 400 ; web/ASC.Web.Api.Tests/Tests/04_Portal/Users/InvitationLinkRulesTests.cs:51-60 | TEST-CONFIRMED [run: PASS] |
| Link shared between admins (read by DocSpace admin / Room admin, created by owner) | WT/04_Portal/Users/InvitationLinkGetTests.cs:52-66 | TEST-CONFIRMED [run: PASS] |
| Any allowed role deletes the owner's User link | WT/04_Portal/Users/InvitationLinkDeleteTests.cs:72-85 | TEST-CONFIRMED [run: PASS] |
| Type above the caller's reach → 403 (create) | WT/04_Portal/Users/InvitationLinkCreateTests.cs:145-159 | TEST-CONFIRMED [run: PASS] |
| … (read) | WT/04_Portal/Users/InvitationLinkGetTests.cs:100-113 | TEST-CONFIRMED [run: PASS] |
| … (delete) | WT/04_Portal/Users/InvitationLinkDeleteTests.cs:120-155 | TEST-CONFIRMED [run: PASS] |
| … (update, User / Guest) | WT/04_Portal/Users/InvitationLinkUpdateTests.cs:149-164 | TEST-CONFIRMED [run: PASS] |
| Guest type → 400 naming `EmployeeType` (create, read) | InvitationLinkCreateTests.cs:121-135; InvitationLinkGetTests.cs:83-92 | TEST-CONFIRMED [run: PASS] |
| `maxUseCount` 1001 → 400 (create, update); past expiration → 400 (create) | InvitationLinkCreateTests.cs:162-190; InvitationLinkUpdateTests.cs:102-115; past expiration on update: web/ASC.Web.Api.Tests/Tests/04_Portal/Users/InvitationLinkRulesTests.cs:62-71 | TEST-CONFIRMED [run: PASS] |
| Limits stored (maxUseCount 1000 / currentUseCount 0; future expiration not expired) | InvitationLinkCreateTests.cs:70-98 | TEST-CONFIRMED [run: PASS] |
| Updating maxUseCount / expiration, own link by DocSpace admin / Room admin | InvitationLinkUpdateTests.cs:46-99 | TEST-CONFIRMED [run: PASS] |
| Unknown link → 404 (update, delete) | InvitationLinkUpdateTests.cs:118-128; InvitationLinkDeleteTests.cs:88-98 | TEST-CONFIRMED [run: PASS] |
| Deleted link is gone (second delete 404) | InvitationLinkDeleteTests.cs:48-67 | TEST-CONFIRMED [run: PASS] |
| Paid role with exhausted quota → 402, bug 81564 | InvitationLinkGetTests.cs:122-150 (skipped when the quota is unlimited, which is what the integration AppHost registers); PC:265, 327 (`countPaidUserChecker.CheckAppend`) | CODE-ONLY (test exists but self-skips on the test portal) |
| Anonymous 401 (create, read, update, delete) | InvitationLinkCreateTests.cs:101-114; GetTests.cs:69-80; UpdateTests.cs:131-144; DeleteTests.cs:101-114 | TEST-CONFIRMED [run: PASS] |
| Link URL carries `emplType`; use counted on registration; use limit → QuotaFailed; expired → Expired | `web/ASC.Web.Api/ApiModels/ResponseDto/InvitationLinkDto.cs:125`; UC:385-388; IV:191-218 | CODE-ONLY |

## Legacy invitation link endpoint

| Claim | Source | Status |
|---|---|---|
| Allowed caller gets a URL | WT/04_Portal/Users/InvitationLinkGetDeprecatedTests.cs:54-67 | TEST-CONFIRMED [run: PASS] |
| Anonymous 401 | InvitationLinkGetDeprecatedTests.cs:84-97 | TEST-CONFIRMED [run: PASS] |

## Room invitation by account or group id

| Claim | Source | Status |
|---|---|---|
| Room owner adds a member; DocSpace admin in own room | FT/03_Rooms/Permissions/RoomSharePermissionsTests.cs:11-47 | TEST-CONFIRMED [run: PASS] |
| Invited Room manager adds a member | RoomSharePermissionsTests.cs:164-184 | TEST-CONFIRMED [run: PASS] |
| Revoked manager → 403 | RoomSharePermissionsTests.cs:187-209 | TEST-CONFIRMED [run: PASS] |
| DocSpace admin outside the room → 403 | RoomSharePermissionsTests.cs:50-69 | TEST-CONFIRMED [run: PASS] |
| User / Guest cannot invite (403) — referenced from `user-type-permissions` | RoomSharePermissionsTests.cs:72-112 | TEST-CONFIRMED [run: PASS] |
| Room manager role for User / Guest → 403, not added | RoomSharePermissionsTests.cs:218-237 | TEST-CONFIRMED [run: PASS] |
| Room admin inviting a foreign guest → empty result — referenced from `room-role-permissions` | RoomSharePermissionsTests.cs:143-161 | TEST-CONFIRMED [run: PASS] |
| Guest to an AI agent as Room manager / Content creator → 403 | FS:278-283; release notes v3.6 | CODE-ONLY |
| Guest to an AI project by id (any access) or by the email of a Guest → 403 "The role is not available for this user type", not added; the project accepts Content creator only | FT/03_Rooms/AiHub/AiProjectGuestInviteTests.cs:45-78 (message asserted); FS:285-291; `products/ASC.Files/Core/Core/Security/FileSecurity.cs::AvailableRoomAccesses` (`AvailableRoomAccesses`, AI project); Viewer refused (403, not added): FT/03_Rooms/AiHub/AiProjectRolesTests.cs:46-60 | TEST-CONFIRMED [run: PASS] |
| Invisible subjects and notification: subject the caller cannot see is dropped | VRC `SetRoomSecurity` wrappers filter (`CanUserViewAnotherUserAsync`); yaml `setRoomSecurity` | CODE-ONLY |
| Group as subject | `FS::SetAceObjectAsync` (subject type resolved to Group, group members); `products/ASC.People/Tests/Tests/BaseTest.cs::InviteToRoom` helper "user or a group"; release notes v2.5; an AI project refuses a group with any access (403): `FT/03_Rooms/AiHub/AiProjectRolesTests.cs::Share_Group_Returns403AndGroupIsNotAdded` | CODE-ONLY (the AI project refusal: TEST-CONFIRMED, not run yet) |
| `notify` emails existing accounts that gained access, with `message` | FS:449-479 (`SendEmailRoomInviteExistingUserAsync`); yaml `RoomInvitationRequest.notify/message` | CODE-ONLY |

## Everyone system group as a share subject

| Claim | Source | Status |
|---|---|---|
| Everyone group accepted as share subject (file, read-write); link viewer still read-only, bug 78985 | FT/04_Security/FileShareTests.cs:1192-1223; `common/ASC.Core.Common/Users/Constants.cs:45-49`; `common/ASC.Common/Security/Authorizing/AuthConstants.cs:41` | TEST-CONFIRMED [run: PASS] (file) — rooms: release notes v3.5 only, no test |

## Room invitation by email

| Claim | Source | Status |
|---|---|---|
| Unknown address → pending Guest profile created by caller, share recorded, room invitation email with `roomId` | FS:301-328, 422-436; IS:61-66; `UserManagerWrapper.cs::AddInvitedUserAsync` ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs:52-66 | TEST-CONFIRMED [run: PASS] (pending Guest profile, share recorded) / CODE-ONLY (letter, created by caller) |
| Access of an email-invited address switched back and forth (same account type): one letter, bug 79410 | `products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationResendTests.cs:217-237` | TEST-CONFIRMED [run: PASS] |
| Existing pending account → related, access set, invitation resent | FS:303-321 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs:68-81 | TEST-CONFIRMED [run: PASS] (access set) / CODE-ONLY (relation, resend) |
| Address of an existing active account → related, access set, no invitation email, existing-user notice when `notify` | FS:315-321, 449-479 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs:83-97 | TEST-CONFIRMED [run: PASS] (access set, account stays Active) / CODE-ONLY (relation, letters) |
| Guest invitations disabled → 403 for the whole request | VRC `SetRoomSecurity` (`newGuestsInvited` / `AllowInvitingGuests`); yaml `setRoomSecurity` 403 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs:99-123 | TEST-CONFIRMED [run: PASS] |
| Malformed or overlong address → 400 | `common/ASC.Api.Core/Model/EmailInvitationDto.cs:59-61`; yaml `setRoomSecurity` 400 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs:125-146 | TEST-CONFIRMED [run: PASS] |
| Address rejected during profile creation → `warning`, other entries applied | FS:322-335 | CODE-ONLY |
| An email entry into an AI project → 403 "The role is not available for this user type" (the address resolves to no account; the project refuses the guest it would create) | FT/03_Rooms/AiHub/AiProjectGuestInviteTests.cs:61-79; FS:285-291 | TEST-CONFIRMED [run: PASS] |

The AI-project test above is the only integration test that sends an `email` entry to
`PUT /files/rooms/{id}/share`, and it asserts the refusal; the harness creates every member through
`POST /people` or `POST /people/active`, so the creation path of an email entry is still code-only.

## Resending room invitations

| Claim | Source | Status |
|---|---|---|
| Owner resends (one, several, all) | FT/03_Rooms/Invitations/RoomInvitationResendTests.cs:60-96, 152-161 | TEST-CONFIRMED [run: PASS] |
| Invited Room manager resends | FT/03_Rooms/Permissions/RoomResendPermissionsTests.cs:29-45 | TEST-CONFIRMED [run: PASS] |
| Across room types (Public, Form filling, Collaboration, VDR) | RoomInvitationResendTests.cs:293-312 | TEST-CONFIRMED [run: PASS] |
| Membership untouched; active member keeps access, appears once | RoomInvitationResendTests.cs:241-285 | TEST-CONFIRMED [run: PASS] |
| No-op bodies (no ids, empty array) | FT/03_Rooms/Invitations/RoomInvitationTests.cs:99-118 | TEST-CONFIRMED [run: PASS] |
| Active member no-op; outsider skipped; member + outsider batch; repeated calls; `resendAll` ignores `usersIds` | RoomInvitationResendTests.cs:74-84, 99-149 | TEST-CONFIRMED [run: PASS] |
| Non-member DocSpace admin / Room admin → 403 | RoomResendPermissionsTests.cs:50-69 | TEST-CONFIRMED [run: PASS] |
| Member below Room manager → 403 | RoomResendPermissionsTests.cs:119-152 | TEST-CONFIRMED [run: PASS] |
| Anonymous 401; disabled manager 401 | RoomResendPermissionsTests.cs:72-113 | TEST-CONFIRMED [run: PASS] |
| Malformed account id → 400 | RoomInvitationTests.cs:120-138 | TEST-CONFIRMED [run: PASS] |
| Room id 0 / -1 / unknown / deleted → 404, bugs 81879, 81880 | RoomInvitationTests.cs:150-204 | TEST-CONFIRMED [run: PASS] |
| Archived room → 403 | RoomInvitationTests.cs:206-223 | TEST-CONFIRMED [run: PASS] |
| Repeated resend (one member, or `resendAll`) six times: 200 each, one letter in all; the endpoint's own rate limit is gone (`eeaf3b6988`) | `products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationResendTests.cs:171-192, 195-214`; yaml `resendEmailInvitations` 200 text | TEST-CONFIRMED [run: PASS] |

## Invitation link of a room

| Claim | Source | Status |
|---|---|---|
| Second invitation link → 403, first remains | FT/03_Rooms/Links/RoomLinkCreateTests.cs:82-104; FS:63 (`MaxInvitationLinks = 1`) | TEST-CONFIRMED [run: PASS] |
| Recreated after deletion, exactly one | RoomLinkCreateTests.cs:107-133 | TEST-CONFIRMED [run: PASS] |
| Accepted accesses Read / Review / Comment / Editing | RoomLinkCreateTests.cs:136-156 | TEST-CONFIRMED [run: PASS] |
| Missing `linkType` → invitation link | RoomLinkCreateTests.cs:201-214 | TEST-CONFIRMED [run: PASS] |
| Missing access → no link | RoomLinkCreateTests.cs:218-231 | TEST-CONFIRMED [run: PASS] |
| Custom / Public / Collaboration / VDR lifecycle | RoomLinkCreateTests.cs:297-324 | TEST-CONFIRMED [run: PASS] |
| AI project: no invitation link, creating one with Room manager or Content creator → 403, no link created | FT/03_Rooms/AiHub/AiProjectInvitationLinkTests.cs:44-63; `FileSecurity.cs::AvailableRoomAccesses` (no `InvitationLink` entry for the AI project); FS:196-200 | TEST-CONFIRMED [run: PASS] |
| Form filling room: invitation link with FillForms / ContentCreator created (200), second one 403 "exceed 1", Read 403 "role not available" | live run 2026-10-04 (scratchpad live-roles/report.md, scenario 13); the test RoomLinkCreateTests.cs:387-404 sends access Read only, so its 403 is the role check, not a ban on invitation links | TEST-CONFIRMED [run: PASS] (Read half) / LIVE-RUN (FillForms half) |
| Not the primary link | FT/03_Rooms/Links/RoomLinkPrimaryTests.cs:118-134 | TEST-CONFIRMED [run: PASS] |

## Following an invitation link

| Claim | Source | Status |
|---|---|---|
| Existing account not in room → added during the check, `UserExisted`, room data | IS:96-207 (`ResolveAccessAsync` → `ProcessShare`), 210-216; release notes v2.6; custom room: products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs:66-76 | TEST-CONFIRMED [run: PASS] (`UserExisted`, added with the link's access) / CODE-ONLY (room data in the answer) |
| Existing member → `UserExisted`, no new share | IS:109-128, 210-216 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs:78-89 | TEST-CONFIRMED [run: PASS] |
| Unknown person → `Ok`, email, room data; registration creates, counts use, joins room | IS:220-224; UC:263-280, 385-388, 420-423; IS:330-360 | CODE-ONLY |
| Check not Ok → `POST /people` 403 | UC:273-280; yaml `addMember` 403 | CODE-ONLY |
| Previously removed member → `UserExcluded` | IS:130-164 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs:91-103 | TEST-CONFIRMED [run: PASS] |
| Use limit reached → `QuotaFailed` | IS:292-297, 445-450 | CODE-ONLY |
| Expired / Invalid (expiration, foreign key, creator disabled or removed) | IS:272-290; IV:54-69, 191-218 ; unusable key: products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationLinkCheckTests.cs:105-113 | TEST-CONFIRMED [run: PASS] (unusable key → `Invalid`) / CODE-ONLY (expiration, creator disabled or removed) |
| Paid role for User / Guest lowered to highest free role, `QuotaFailed` when none | IS:165-182 (`ProcessForAgent`, `TrySetHighFreeRole`), 336-349, 424-431 | CODE-ONLY |
| Guest into an AI agent with a creator role → Viewer | IS:403-422 | CODE-ONLY |
| Guest into an AI project through its link → `QuotaFailed`, not added | FT/03_Rooms/AiHub/AiProjectGuestInviteTests.cs:81-103; IS:165-171, 403-413 (`ProcessForAgent` returns false for a Guest and an AI project) | TEST-CONFIRMED [run: PASS] |
| Individual link: password set → `UserExisted`; disabled or gone → `Invalid` | IV:143-150 | CODE-ONLY |
| Individual link visited too long ago → `Expired` | IV:151-160 | CODE-ONLY |
| Key from the confirmation cookie | `web/ASC.Web.Api/Api/AuthenticationController.cs::CheckConfirm` | CODE-ONLY |
| IP restriction → 403 | IS:70-73; yaml `checkConfirm` 403 | CODE-ONLY |

The yaml describes `checkConfirm` as "read-only: it neither accepts the invitation nor signs anyone in".
For a signed-in account that follows a room invitation link this is not what the server does: the check
itself writes the share (IS:183, `ProcessShare`) and the audit event. The spec follows the server.

## Invitation settings

| Claim | Source | Status |
|---|---|---|
| Defaults both on | WT/02_Settings/Common/InvitationSettingsTests.cs:45-55; `common/ASC.Core.Common/Tenants/TenantUserInvitationSettings.cs:43-50` | TEST-CONFIRMED [run: PASS] |
| Anonymous read (200), 304 on `If-Modified-Since` | InvitationSettingsTests.cs::GetInvitationSettings_Anonymous_ReturnsSettings (anonymous 200); `SettingsController.cs::GetTenantUserInvitationSettings`; yaml | TEST-CONFIRMED [run: PASS] (anonymous read) / CODE-ONLY (304) |
| Update needs the portal-settings right: Owner and DocSpace admin 200 and the read reflects the values, User 403, anonymous 401 | InvitationSettingsTests.cs::UpdateInvitationSettings_OwnerDisablesBoth_ReadBackConfirms, UpdateInvitationSettings_DocSpaceAdmin_Succeeds, UpdateInvitationSettings_User_ThrowsForbidden, UpdateInvitationSettings_Anonymous_ThrowsUnauthorized; `SettingsController.cs::UpdateInvitationSettings` | TEST-CONFIRMED [run: PASS] |
| Omitted switch is stored as off (a body with `allowInvitingGuests` only resets `allowInvitingMembers` to false) | InvitationSettingsTests.cs::UpdateInvitationSettings_FieldOmitted_ResetsItToFalse (raw body); `SettingsController.cs::UpdateInvitationSettings` (a new settings object from the two booleans, no merge) | TEST-CONFIRMED [run: PASS] |
| Members off blocks invite by email, direct add, invitation links (CRUD), legacy link | UC:467-471, 302-307; PC:188-192, 234-238, 311-315, 366-370, 434-438 ; links create, update, delete: web/ASC.Web.Api.Tests/Tests/04_Portal/Users/InvitationLinkRulesTests.cs:73-105; invite by email: products/ASC.People/Tests/Tests/01_Profiles/InviteUsersRulesTests.cs:84-95 | TEST-CONFIRMED [run: PASS] (invite by email; link create, update, delete) / CODE-ONLY (direct add, legacy link) |
| Guests off blocks email entries in a room invitation and guest creation | VRC `SetRoomSecurity`; UC:148-152, 295-300 ; products/ASC.Files/Tests/Tests/03_Rooms/Invitations/RoomInvitationByEmailTests.cs:99-123 | TEST-CONFIRMED [run: PASS] (email entries in a room invitation) / CODE-ONLY (guest creation) |
| Stored link cannot be accepted while its type is blocked | UC:292-312 (settings checked after the link resolved the type) | CODE-ONLY |

`InvitationSettingsTests` toggles the switches but no test exercises an invitation while a switch is off; the
effect rows above stay code-only.

## Invitation quota

| Claim | Source | Status |
|---|---|---|
| Sending reduces `invitationLimit` by one | PT/00_Regressions/InvitationLimitTest.cs:42-72; `web/ASC.Web.Core/Notify/StudioNotifyService.cs:205-208` (`ReduceLimit`) | TEST-CONFIRMED [run: PASS] (returns early when the limit is unlimited, which is the default) |
| Quota exceeded → 400 "Invitation limit is exceeded" | InvitationLimitTest.cs:79-93; `common/ASC.Api.Core/Model/EmailInvitationDto.cs:64-88` | TEST-CONFIRMED [run: PASS] (same caveat) |
| Following the link gives one back, capped at the limit | UC:321-325; `web/ASC.Web.Core/Users/UserInvitationLimitHelper.cs:97-124` | CODE-ONLY |
| Config keys `web:invitation-limit` (unlimited by default) and `web:invitation-limit-duration` (24 hours), exposed in settings | `web/ASC.Web.Core/SetupInfo.cs:140-141`; InvitationLimitTest.cs:47-51; release notes, technical changes v2.6 | CODE-ONLY |

## Daily email invitation rate limit

| Claim | Source | Status |
|---|---|---|
| Per-portal fixed one-day window (`core:hosting:rateLimiterOptions:maxEmailInvitationsPerDay`), each address one permit, no address not counted, 429 | `common/ASC.Api.Core/Core/BaseStartup.cs:257-323`; `RateLimiterPolicy.cs:39`; UC `[EnableRateLimiting(EmailInvitationApi)]` on `POST invite`; VRC on `PUT {id}/share`; release notes, technical changes v2.6 | CODE-ONLY |

## Paid-user limit when inviting

| Claim | Source | Status |
|---|---|---|
| Room manager for User / Guest → 403, not added | RoomSharePermissionsTests.cs:218-237; FS:293-299 (`AvailableUserAccesses`) | TEST-CONFIRMED [run: PASS] |
| Paid type beyond the quota → 402 (email invite; link create / read) | UC:487-498; PC:265, 327; InvitationLinkGetTests.cs:122-150 (self-skips) | CODE-ONLY |
| Direct creation with no free seat → User | UC:398-404 | CODE-ONLY |

Release notes v2.0 describe a warning and a downgrade to Editor when a User is invited to a room with a
paid role; the server today refuses the request (403, role not available) and only the link-follow path
downgrades (IS:165-182). The spec
follows the server.

## Sharing a guest with another manager

| Claim | Source | Status |
|---|---|---|
| Owner / DocSpace admin / own Room admin get a `/s/` link | WT/04_Portal/Guests/GuestSharingLinkTests.cs:47-130 | TEST-CONFIRMED [run: PASS] |
| Room admin or User for the owner's guest → 403 | WT/04_Portal/Guests/GuestSharingLinkPermissionsTests.cs:48-63 | TEST-CONFIRMED [run: PASS] |
| Target not a guest → 400; unknown → 404 | UC:946-984 | CODE-ONLY |
| Approve: relation created, profile returned, idempotent; User / Guest → 403 | UC:995-1041; yaml `approveGuestShareLink` | CODE-ONLY (needs a browser-set confirm cookie, see PT/11_Guests/GuestsApiTests.cs:39-41) |

## Guest relations decide whose guest it is

| Claim | Source | Status |
|---|---|---|
| Room admin removes own guests; they leave its room | PT/11_Guests/GuestsApiTests.cs:46-81 | TEST-CONFIRMED [run: PASS] |
| Owner, DocSpace admin, User, guest, non-inviting Room admin → 403 (bug 80628) | PT/11_Guests/GuestsPermissionsTests.cs:44-137 | TEST-CONFIRMED [run: PASS] |
| Invited by email then made a Guest: only the inviter may remove it | PT/11_Guests/GuestsPermissionsTests.cs:156-186 | TEST-CONFIRMED [run: PASS] |

## Encrypted email in confirmation links

| Claim | Source | Status |
|---|---|---|
| Links carry `encemail`, not `email` | `web/ASC.Web.Core/Utility/CommonLinkUtility.cs:256-273`; release notes v3.5 | CODE-ONLY |
| `encemail` accepted and decrypted on check and consume | `web/ASC.Web.Api/Api/AuthenticationController.cs::CheckConfirm`; `common/ASC.Api.Core/Security/EmailValidationKeyModelHelper.cs:84, 102, 364-367`; UC:1019-1025 | CODE-ONLY |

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
