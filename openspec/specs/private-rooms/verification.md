# private-rooms — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

Revision 2026-11-09 (bb406b409b..6fb013e745)


Every requirement of `spec.md`, with where it was verified. Paths are relative to the repo root (`server/`). `yaml` is
`sdk/docspace-api-spec/docspace-backend.yaml` (submodule `baf28cf`, 2026-11-06). Code read at `0ebdbb7c84`. `T/` is
`products/ASC.Files/Tests/Tests/08_Private/`. `Helper` is `products/ASC.Files/Core/Core/Entries/EncryptionKeyPairDto.cs`,
`Controller` is `products/ASC.Files/Server/Api/PrivacyRoomController.cs`, `Login` is
`common/ASC.FederatedLogin/LoginProviders/EncryptionLoginProvider.cs`, `Sharing` is `products/ASC.Files/Core/Utils/FileSharing.cs`,
`Storage` is `products/ASC.Files/Core/Core/FileStorageService.cs`.

Status: **TEST-CONFIRMED** means a test asserts it and its assertion was read (via a digest of the `Should()` lines, with the bodies
read where the name was unclear). **CODE-ONLY** means it was read from the code, the commit or the yaml with no test. No test was run for
this document, so nothing here says that a test passed. Several `[Trait("Bug", ...)]` tests in `T/` still carry comments saying the API
answers 200 (bugs 82544, 82545, 82546, 82551, 82552, 82553, 82554, 82800, 82802, 82803); the assertions and the code (`Controller:78`, `:267`;
`Helper:84-87`, `:103-106`, `:135-151`; `Login:64-67`) say the fixed behaviour, which is what is cited. Those comments are stale.

| Claim | Source | Status |
|---|---|---|
| Creating a key: 201, new id adds a pair | T/SetKeysTests.cs::SetKeys_NewId_CreatesAdditionalKeyWithoutOverwritingTheFirst, SetKeys_Create_ShouldReturn201 | TEST-CONFIRMED [run: PASS] |
| Refused material: blank, missing, no body on create | T/SetKeysTests.cs::SetKeys_BlankPublicKey_Rejected, SetKeys_InvalidInput_Rejected, SetKeys_NoRequestBody_Rejected | TEST-CONFIRMED [run: PASS] |
| Refused material: partial, blank, no body on rotation | T/ReplaceKeyTests.cs::ReplaceKey_DestructiveInput_MustNotOverwriteStoredKey, ReplaceKey_NoRequestBody_MustNotWipeStoredKey, ReplaceKey_OnlyPublicKeySupplied_MustNotEraseStoredPrivateKey | TEST-CONFIRMED [run: PASS] |
| Oversized key 400, other pairs survive, 8192 stored | T/SetKeysTests.cs::SetKeys_LongPublicKey_StoredIntact, SetKeys_OversizedPublicKey_MustNotBeSilentlyDropped; T/ReplaceKeyTests.cs::ReplaceKey_OversizedPublicKey_MustNotDestroyTheCallersEntireKeySet | TEST-CONFIRMED [run: PASS] |
| Malformed id 400 | T/SetKeysTests.cs::SetKeys_MalformedId_Rejected400; T/ReplaceKeyTests.cs::ReplaceKey_MalformedId_Rejected400 | TEST-CONFIRMED [run: PASS] |
| Repeated id 409, stored pair unchanged | T/SetKeysTests.cs::SetKeys_DuplicateId_RejectedWithConflict | TEST-CONFIRMED [run: PASS] |
| Rotation: one pair, 404, all-zero id | T/ReplaceKeyTests.cs::ReplaceKey_UpdatesStoredKeyAndDropsTheOldValue, ReplaceKey_UpdatesOnlyTheTargetedKey, ReplaceKey_RepeatedOnSameId_UpdatesInPlaceWithoutAccumulating, ReplaceKey_NoExistingKey_Rejected | TEST-CONFIRMED [run: PASS] |
| Reading own keys: fields, empty set | T/KeyFieldsAndIsolationTests.cs::GetUserKeys_Initially_ReturnsEmptySet, GetUserKeys_EveryFieldOfTheKeyDto_IsFilledInCorrectly, GetUserKeys_ReturnsEveryKeyTheUserHolds | TEST-CONFIRMED [run: PASS] |
| Delete: 204, others remain, 404, repeat, 400, 405 | T/DeleteKeysTests.cs::DeleteKeys_ExistingKey_ShouldReturnNoContent, DeleteKeys_ValidButNonExistentKey_ShouldReturnNotFound, DeleteKeys_MalformedId_ShouldReturnBadRequest, DeleteKeys_WithoutId_ReturnsMethodNotAllowed, DeleteKeys_AlreadyDeletedKey_ShouldReturnNotFoundOnSecondDelete, DeleteKeys_DeletesOnlyTheTargetedKey_OthersRemain | TEST-CONFIRMED [run: PASS] |
| Keys are personal | T/CrossUserIsolationTests.cs::User_CannotReplaceAnotherUsersKey, User_CannotDeleteAnotherUsersKey, DocSpaceAdmin_CannotReplaceAnotherUsersKey, DocSpaceAdmin_CannotDeleteAnotherUsersKey, User_HoldingOwnKey_NeverSeesAnotherUsersKey; T/KeyFieldsAndIsolationTests.cs::GetUserKeys_AreIsolatedPerUser | TEST-CONFIRMED [run: PASS] |
| Guests refused, read empty; anonymous 401; other roles manage own | T/KeyAccessPermissionsTests.cs | TEST-CONFIRMED [run: PASS] |
| Sign-in links kept | T/KeysAndLoginLinksTests.cs::SetKeys_UserWithLoginLink_KeepsTheLink, ReplaceKey_UserWithLoginLink_KeepsTheLinkAndStoresTheNewKey, DeleteKeys_UserWithLoginLink_KeepsTheLink | TEST-CONFIRMED [run: PASS] |
| Old-format key | T/LegacyKeysFormatTests.cs::GetUserKeys_LegacySingleObject_ReadAsOneKeyWithEmptyId, GetUserKeys_LegacySingleObject_ReportsTheSameDateOnEveryRead, SetKeys_OverLegacySingleObject_KeepsTheLegacyKey, DeleteKeys_EmptyIdOverLegacySingleObject_RemovesTheLegacyKey | TEST-CONFIRMED [run: PASS] |
| Room access keys: set per member, own private half only | T/RoomAccessKeysPermissionsTests.cs::GetUserKeysForRoom_MemberWithAccess_ReadsTheRoomsKeySet, GetUserKeysForRoom_RoomAdminInvitedAsRoomManager_ReadsTheRoomsKeySet, GetUserKeysForRoom_DocSpaceAdminWhoIsAMember_ReadsTheRoomsKeySet, GetUserKeysForRoom_EveryMemberReceivesOtherMembersPrivateKeyEnc; T/RoomAccessKeysTests.cs::GetUserKeysForRoom_PrivateRoom_ReturnsAccessKeys, GetUserKeysForRoom_EveryKeyTheCallerHolds_IsReturned, GetUserKeysForRoom_RotatingOneOfSeveralKeys_OthersUntouched, GetUserKeysForRoom_DeletingOneOfSeveralKeys_DropsOnlyThatKey | TEST-CONFIRMED [run: PASS] |
| Membership change and rotation reach the set | T/PrivacyRoomIntegrationTests.cs::AddingThenRemovingAMember_UpdatesTheRoomsAccessKeySet, ReplacingTheActiveKey_UpdatesTheRoomsAccessKeys | TEST-CONFIRMED [run: PASS] |
| Archived private room still answers | T/RoomAccessKeysTests.cs::GetUserKeysForRoom_ArchivedPrivateRoom_StillReturnsAccessKeys | TEST-CONFIRMED [run: PASS] |
| Refusals: non-member, admin 403; no key 403 | T/RoomAccessKeysPermissionsTests.cs::GetUserKeysForRoom_NonMember_CannotReadKeys, GetUserKeysForRoom_DocSpaceAdminNotAMember_CannotReadTheRoomsE2EKeys, GetUserKeysForRoom_Anonymous_Unauthorized; T/RoomAccessKeysTests.cs::GetUserKeysForRoom_CreatorDeniedAfterDeletingAllKeys | TEST-CONFIRMED [run: PASS] |
| Refusals: ordinary 400, Trash and unknown 404 | T/RoomAccessKeysTests.cs::GetUserKeysForRoom_DeletedPrivateRoom_ReturnsNotFound, GetUserKeysForRoom_NonPrivateRoom_RejectedWithCleanClientError, GetUserKeysForRoom_NonExistentOrOutOfRangeRoomId_ReturnsNotFound | TEST-CONFIRMED [run: PASS] |
| Candidates: public half only, left-outs, duplicates | T/RoomCandidateKeysTests.cs::Owner_GetsThePublicKeyOfANonMember_AndCanInviteThem, CallerAmongTheCandidates_DoesNotGetTheirOwnPrivateHalf, UserWithoutKeys_IsAbsentFromTheAnswer, SameUserTwice_IsReportedOnce, NoUsers_AnswersAnEmptyList, KeysOfSomebodyOutsideThePortal_AreNotReturned, Guest_IsAbsentFromTheAnswer, TerminatedUser_IsAbsentFromTheAnswer | TEST-CONFIRMED [run: PASS] |
| Candidates: who may ask, refusals | T/RoomCandidateKeysTests.cs::RoomManager_MayAsk, MemberWhoCannotManageAccess_IsRefused, NonMember_IsRefused, Anonymous_IsUnauthorized, ArchivedRoom_IsRefused, OrdinaryRoom_IsABadRequest, SubfolderOfAPrivateRoom_IsABadRequest, UnknownRoom_IsNotFound, MalformedUserId_IsABadRequest | TEST-CONFIRMED [run: PASS] |
| Missing keys: answer shape | T/PrivateRoomFileKeysTests.cs::Missing_NamesTheFileOfTheListedUser_UntilTheKeyIsWritten, Missing_WithoutUsers_CoversTheMembersOfTheRoom, Missing_PlainFile_IsNotReported | TEST-CONFIRMED [run: PASS] |
| Missing keys: refusals | T/PrivateRoomFileKeysTests.cs::Missing_SomebodyOutsideThePortal_IsNotReported, Missing_MemberWhoCannotManageAccess_IsRefused, Missing_AdminWhoIsNotAMember_IsRefused, Missing_ArchivedRoom_IsRefused, Missing_OrdinaryRoom_IsABadRequest, Missing_UnknownRoom_IsNotFound, Missing_Anonymous_IsUnauthorized, Missing_MalformedUserId_IsABadRequest | TEST-CONFIRMED [run: PASS] |
| Issuing file keys: skipped, history | T/PrivateRoomFileKeysTests.cs::WriteKeys_ARecipientWhoCannotRead_IsSkippedAndTheOthersAreStored, WriteKeys_EveryRecipientGone_StoresNothingAndRecordsNothing, WriteKeys_IsRecordedInTheFileHistory | TEST-CONFIRMED [run: PASS] |
| File keys of an archived room | T/PrivateRoomContentBoundaryTests.cs::ArchivedRoom_FileAccessKeys_AreReadable | TEST-CONFIRMED [run: PASS] |
| New owner must hold keys | T/PrivateRoomFileKeysTests.cs::ChangeOwner_NewOwnerWithoutAFileKey_IsAConflict, ChangeOwner_FileInASubfolderWithoutAKey_IsAConflict, ChangeOwner_AfterTheMissingKeyIsWritten_Succeeds, ChangeOwner_RoomWithNoEncryptedFile_Succeeds, ChangeOwner_KeepsTheKeysOfTheNewOwner; Storage::SetEncryptionInfoAsync | TEST-CONFIRMED [run: PASS] |
| Reassign of a deleted user: a private room goes to a key holder, else stays and is named in `keptPrivateRoomIds` (change private-rooms-server-followups, 2026-11-20, archived into spec.md 2026-12-04) | T/PrivateRoomReassignTests.cs::ReassignOfADeletedUser_IsNotStoppedByAMissingFileKey, RemovalStartedByAKeyHolder_GivesThemThePrivateRoom, RemovalWhenNobodyHoldsAKey_KeepsThePrivateRoomWithItsOwner, KeptPrivateRoom_IsHandedOverByAMemberAdministrator | TEST-CONFIRMED [run: PASS] |
| Leaving revokes file keys; audit record; access change keeps | T/PrivateRoomFileKeysTests.cs::RemovingAMember_DeletesTheirKeysAndKeepsTheOthers, RemovingAMember_ReachesTheFilesInSubfolders, ChangingTheAccessOfAMember_KeepsTheirKeys | TEST-CONFIRMED [run: PASS] |
| Revocation does not depend on a client being online: the removal is a server-side API call with no client connected, and the next read already reports the key missing, also in a subfolder (run 2026-11-11) | T/PrivateRoomFileKeysTests.cs::RemovingAMember_DeletesTheirKeysAndKeepsTheOthers, RemovingAMember_ReachesTheFilesInSubfolders; Sharing:RevokeFileKeysAsync; commit cc60512acd | TEST-CONFIRMED [run: PASS] |
| Issuing file keys: 403 for a Read, removed or other-room member and for an archived room; the role decides; unknown or outside accounts skipped | `T/PrivateRoomFileKeysMembershipTests.cs::RemovedMember_CanNeitherReadNorIssueFileKeys`, `ChangingAMembersRole_ChangesWhatTheyMayIssue_AndARefusalStoresNothing`, `MemberOfOneRoom_CannotReadOrIssueKeysForAFileInAnother`, `FileOfAnArchivedPrivateRoom_CanBeReadButNoKeyCanBeIssued`, `KeyForAnAccountThatDoesNotExist_IsSkipped_AndNothingIsStored`, `KeyForAnAccountOutsideTheFilesRoom_IsSkipped_AndNothingIsStored` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| Reading file keys: own pair and own file keys only | `T/PrivateRoomFileKeysMembershipTests.cs::Member_SeesOnlyTheirOwnKeyPairAndFileKeys`, `MemberWhoDeletedTheirKey_GetsNoKeyPairBack` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| Public keys of a file: own `privateKeyEnc` only; 403 for a non-member and for an anonymous caller without a link session (the call is open without signing in for link visitors, change private-rooms-external-links), 404, 415 | `T/PrivateRoomPublicKeysTests.cs::Owner_ReadsEveryMemberAndOnlyTheirOwnPrivateHalf`, `ReadMember_GetsTheirOwnPrivateHalfAndNotTheOwners`, `Anonymous_WithoutALinkSession_Gets403`, `UserWhoIsNotAMember_Gets403`, `NonExistentFile_Is404`, `FileOutsideAPrivateRoom_IsRejectedAsAnUnsupportedRequest` | TEST-CONFIRMED (run 2026-11-29: PASS) |
| Clearing access: member and owner | T/PrivateRoomLeaveTests.cs::MemberLeaving_LosesTheirKeysAndTheOthersKeepTheirs, OwnerClearingTheAccess_RemovesTheKeysOfTheMembersAndKeepsTheirOwn | TEST-CONFIRMED [run: PASS] |
| Clearing access: a manager revokes everyone but the owner, repeat is 200; a Read member leaves alone | `T/PrivateRoomLeaveAndClearTests.cs::AManagerOrTheOwner_WhoClearsTheAccess_RevokesEveryoneButTheOwner`, `AMemberBelowManager_WhoLeaves_LeavesAlone` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| Owner keeps the room and keys | T/PrivateRoomLeaveTests.cs::OwnerClearingTheAccess_StaysTheOwnerOfTheRoom, OwnerSettingTheirOwnAccessToNone_StaysAndKeepsTheirKeys, ManagerSettingTheOwnersAccessToNone_LeavesTheOwnerAndTheirKeys, OwnerWithAShareRowOfTheirOwn_KeepsTheirKeysWhenItIsRemoved | TEST-CONFIRMED [run: PASS] |
| Non-member admin cannot clear; ordinary room can | T/PrivateRoomLeaveTests.cs::AdminOutsideTheRoom_CannotClearTheAccess, AdminOutsideAnOrdinaryRoom_StillClearsTheAccess | TEST-CONFIRMED [run: PASS] |
| Deleting a user deletes file keys | T/PrivateRoomReassignTests.cs::DeletingAUser_DeletesTheirKeys | TEST-CONFIRMED [run: PASS] |
| Keys and file keys not backed up | common/Tests/ASC.Data.Backup.Core.Tests/BackupCoverageTests.cs::_intentionallySkipped, _knownGaps | TEST-CONFIRMED [run: NOT-IN-RUN] |
| Room types that can be private; 400 otherwise, before anything is saved (change private-rooms-server-followups, 2026-11-20, archived into spec.md 2026-12-04) | T/PrivateRoomCreateTests.cs::CreateRoom_PrivateSupportedType_Created, CreateRoom_Private_FlagPersistsInRoomInfo, CreateRoom_PrivateUnsupportedType_IsABadRequestThatLeavesNothing, CreateRoom_PrivateUnsupportedType_RaisesNoRoomCreatedWebhook, CreateRoom_PrivateWithoutEncryptionKeys_Forbidden | TEST-CONFIRMED [run: PASS] |
| Empty key set counts as no key | T/PrivateRoomContentRulesTests.cs::EmptyKeySet_CountsAsNoKeys; Login::ThrowIfKeysAreNotSetAsync, HasKeysAsync | TEST-CONFIRMED [run: PASS] |
| A Public or Form filling private room is refused with 400 and leaves no room behind (deviation PR7, fixed by the change private-rooms-server-followups) | `T/PrivateRoomPlanningAndTypesTests.cs::APrivateRoomOfATypeThatCannotBePrivate_IsRefusedAndLeavesNoRoomBehind` | TEST-CONFIRMED (run 2026-11-29: PASS) |
| Editors without the library: 403 create, 415 open | Storage:DemandPrivateRoomCanBeCreatedAsync; DocumentServiceHelper hunk of b562fc3fb1; yaml openEditFile 415 | CODE-ONLY (unreachable: the test stack's document server serves the library, `docServiceEncryptionSupported` is true, and the stack cannot switch it off) |
| `docServiceEncryptionSupported` true on the test stack | T/PrivateRoomEditorTests.cs::FilesSettings_SayWhetherTheEditorsCanEncrypt | TEST-CONFIRMED [run: PASS] |
| Connected storage refused 400 (test skipped unless Nextcloud is configured) | products/ASC.Files/Tests/Tests/03_Rooms/ThirdParty/ThirdPartyPrivateRoomTests.cs::PrivateRoom_IsRefusedWithOrWithoutKeys_AndTheConnectionStaysFree | TEST-CONFIRMED [run: PASS] |
| Settings refused, off and rename allowed; a private room from a template is 400 (change private-rooms-server-followups, 2026-11-20, archived into spec.md 2026-12-04) | T/PrivateRoomSettingsTests.cs::UpdateRoom_TurningTheSettingsOff_IsAllowed, CreateFromTemplate_Private_IsRefusedBeforeAnythingStarts, UpdateRoom_Rename_IsAllowed | TEST-CONFIRMED [run: PASS] |
| Inviting needs a key; guest always refused | T/PrivacyRoomIntegrationTests.cs::UserWithoutEncryptionKeys_CannotBeInvitedToPrivateRoom; T/RoomAccessKeysPermissionsTests.cs::Invite_GuestToPrivateRoom_AlwaysRefused; T/PrivacyRoomTest.cs::Invite_PrivateRoom_WithUserKeys_ThrowsException | TEST-CONFIRMED [run: PASS] |
| Links of a private item need key material (change private-rooms-external-links, archived into spec.md 2026-12-04) | T/PrivateRoomContentBoundaryTests.cs::SetRoomLink_WithoutKeyMaterial_IsRefused, SetFolderLink_WithoutKeyMaterial_IsRefused, SetFileLink_WithoutKeyMaterial_IsRefused | TEST-CONFIRMED [run: PASS] |
| Revoking an existing link stays possible: a revocation (`access: None`) passes the private-room check, invitation and external (run 2026-11-11) | T/PrivateRoomContentBoundaryTests.cs::SetRoomLink_RevokingAnInvitationLink_IsNotRefused, SetRoomLink_RevokingAnExternalLink_PassesThePrivateRoomCheck; Sharing::ValidatePrivateLinksAsync (`ValidatePrivateLinksAsync` checks only links with `Access != None`) | TEST-CONFIRMED [run: PASS]; on a room a revocation names an unknown id; revoking an existing link of a file or a folder of a private room is tested by T/ExternalLinks/PrivateItemSharingGuardTests.cs (change private-rooms-external-links, 2026-11-17) |
| No duplicate, no template, `security` flags | T/PrivateRoomContentBoundaryTests.cs::DuplicateRoom_MakesNoCopy, RoomSecurity_ReportsNoDuplicateNoCopyNoIndexExport, CreateTemplateFromTheRoom_IsRefused | TEST-CONFIRMED [run: PASS] |
| Copy across the border 403 | T/PrivacyRoomTest.cs::CopyFolder_FromPrivateRoom_ReturnsError | TEST-CONFIRMED [run: PASS] |
| Move across the border and inside | T/PrivateRoomContentBoundaryTests.cs::MoveSubfolderOut_LeavesItInTheRoom, MoveOpenFolderIn_LeavesItOutside, MoveSubfolderWithinTheRoom_IsAllowed | TEST-CONFIRMED [run: PASS] |
| Copy-as refused | T/PrivateRoomContentBoundaryTests.cs::CopyAs_OutOfTheRoom_IsRefused, CopyAs_IntoTheRoom_IsRefused, CopyAs_IntoASubfolderOfTheRoom_IsRefused | TEST-CONFIRMED [run: PASS] |
| A group is refused with a 4xx, an address without an account joins nobody; an ordinary room takes the group | `T/PrivateRoomRoomOperationsTests.cs::AGroupAndAnAddressWithNoAccount_AreRefusedAsMembersOfAPrivateRoom` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| Copy and move between private rooms, to and from an ordinary room or My documents, and a copy inside the room: 403, nothing queued, keys kept; a move inside keeps the file key | `T/PrivateRoomCopyMoveTests.cs::ACopyOrMoveThatTouchesAPrivateRoom_IsRefusedWith403_AndChangesNothing`, `MovingAFileIntoAFolderOfTheSamePrivateRoom_Succeeds_AndKeepsItsFileKey` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| Plaintext: createFile and session 403; ordinary room accepts | T/PrivateRoomContentRulesTests.cs::CreateFile_InTheRoom_IsRefused, CreateFile_InASubfolderOfTheRoom_IsRefused, Session_WithoutTheEncryptedFlag_IsRefused, OrdinaryRoom_KeepsAcceptingOpenFilesAndAnyName | TEST-CONFIRMED [run: PASS] |
| Who may upload: 403 Read, removed, non-member, owner outside an admin's room, archived room; 401 anonymous; 404 unknown or deleted folder; 400 negative size or empty name | `T/PrivateRoomUploadPermissionsTests.cs::Account_WithoutTheRightToAddContent_CannotUpload`, `PortalOwnerWhoIsNotAMemberOfAnAdminsPrivateRoom_CannotUpload`, `AnonymousCaller_CannotUpload`; `T/PrivateRoomUploadValidationTests.cs::UploadIntoAnArchivedPrivateRoom_IsRefused`, `UploadIntoAFolderThatDoesNotExist_IsAnsweredAsNotFound`, `UploadIntoAFolderDeletedFromTheRoom_IsAnsweredAsNotFound`, `ANegativeSize_IsRejectedWhenTheSessionOpens`, `ASessionWithoutAFileName_IsRejected` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| Sessions: only the opener aborts (403 others, 401 anonymous, session stays usable); a session stores into the folder it was opened for | `T/PrivateRoomUploadSessionTests.cs::OnlyTheMemberWhoOpenedASession_MayCancelIt`, `OnlyTheOpenerCancelsASession_AndTheAttemptsOfEverybodyElseLeaveItIntact`, `ASession_ReachesTheFolderItWasOpenedFor_WhateverFolderTheRouteNames` | TEST-CONFIRMED (run 2026-11-28: PASS) |
| Generated names | T/PrivateRoomContentRulesTests.cs::Session_WithAReadableName_IsABadRequest, Session_WithAGeneratedName_IsAccepted; products/ASC.Files/Core/Utils/FileUploader.cs regex of cc60512acd | TEST-CONFIRMED [run: PASS] |
| Abort bound to folder | T/PrivateRoomContentRulesTests.cs::AbortSession_ThroughAnotherFolder_IsNotFoundAndKeepsTheSession | TEST-CONFIRMED [run: PASS] |
| Save callback refused and allowed; saveediting | T/PrivateRoomEditorTests.cs::SaveCallback_WithoutTheEncryptedFlag_IsRefusedAndWritesNoVersion, SaveCallback_OfAFormSubmit_IsRefused, SaveCallback_OfSomebodyWhoNeverHadAccess_IsRefused, SaveCallback_OfAMemberRemovedFromTheRoom_IsRefused, SaveCallback_OfAMemberWithTheFlag_GoesOnToDownloadTheFile, SaveEditing_WithoutTheFlag_IsRefused | TEST-CONFIRMED [run: PASS] |
| Restore, reference data, start filling, form flag | T/PrivateRoomEditorTests.cs::RestoreVersion_ByUrl_IsRefused, ReferenceData_OfAFileInAPrivateRoom_IsRefused, StartFilling_OfAnEncryptedForm_IsRefused, EncryptedForm_ReportsNoFilling | TEST-CONFIRMED [run: PASS] |
| Public document address | T/PrivateRoomEditorTests.cs::EncryptedFile_IsOfferedOnThePublicAddress | TEST-CONFIRMED [run: PASS] |
| Archived: non-member refused; ordinary unchanged | T/ArchivedPrivateRoomSecurityTests.cs::NonMemberAdmin_CannotReadTheContent, PortalOwnerNotAMember_CannotReadTheContent, NonMemberAdmin_CannotDeleteTheRoom, NonMemberAdmin_CannotUnarchiveTheRoom, OrdinaryArchivedRoom_AdminBypassIsUnchanged | TEST-CONFIRMED [run: PASS] |
| Archived: no copy; creator and member rights | T/ArchivedPrivateRoomSecurityTests.cs::Creator_KeepsTheRoomButCannotCopyOutOfIt, MemberAdmin_KeepsReadButNotCopy, Member_CannotCopyAFileOutOfTheRoom; T/PrivateRoomContentBoundaryTests.cs::ArchivedRoom_SubfolderCopyLeavesNoEmptyTreeOutside | TEST-CONFIRMED [run: PASS] |
| Section split by area and filter | T/PrivateRoomSectionTests.cs::RoomsArea_LeavesPrivateRoomsOut, PrivateRoomsArea_ListsOnlyPrivateRooms, PrivacyFilterOnTheRoomsArea_StillSplitsTheRooms | TEST-CONFIRMED [run: PASS] |
| Section endpoint, root, browse by id | T/PrivateRoomSectionTests.cs::SectionEndpoint_ListsOnlyPrivateRooms, BrowsingTheRootById_ListsTheSameRooms, RootFolders_ExposeTheSection | TEST-CONFIRMED [run: PASS] |
| App off | T/PrivateRoomSectionTests.cs::AppTurnedOff_HidesTheRootAndTheEndpoint | TEST-CONFIRMED [run: PASS] |
| Non-member not listed; invited listed (in the section only the DocSpace admin is asserted; the Owner only on the default Active area) | T/PrivateRoomSectionTests.cs::AdminOutsideTheRoom_DoesNotSeeItInTheSection, Member_SeesTheRoomInTheSectionAndNotInRooms; T/PrivateRoomVisibilityTests.cs::GetRoomsFolder_DocSpaceAdminNotAMember_MustNotSeePrivateRoom, GetRoomsFolder_OwnerNotAMember_MustNotSeePrivateRoom | TEST-CONFIRMED [run: PASS] |
| Archived in the Archive area | T/PrivateRoomSectionTests.cs::ArchivedPrivateRoom_LeavesTheSectionForTheArchive | TEST-CONFIRMED [run: PASS] |
| New marks | T/PrivateRoomSectionTests.cs::NewItems_CountInTheSectionAndNotInRooms | TEST-CONFIRMED [run: PASS] |
| Recent 400 | T/PrivateRoomSectionTests.cs::RecentWithThePrivateRoomsArea_IsABadRequest | TEST-CONFIRMED [run: PASS] |
| Groups of the section | T/PrivateRoomSectionTests.cs::Group_TakesRoomsOfItsOwnSectionOnly | TEST-CONFIRMED [run: PASS] |
| Audit trail hides titles, keeps record and user names | web/ASC.Web.Api.Tests/Tests/05_Security/AuditTrail/AuditPrivateRoomTitleTests.cs::RoomCreated_KeepsTheRecordAndNamesTheRoomNeutrally, RoomRenamed_HidesTheOldTitleAndTheNewOne, FolderCreatedAndMoved_HideTheFoldersAndTheRoom, MemberInvited_KeepsTheNameOfTheMemberAndHidesTheRoom, RoomQuotaChanged_HidesTheRoomInTheList, OrdinaryRoom_KeepsItsTitle | TEST-CONFIRMED [run: PASS] |
| History keeps titles for members | same file:203-222 | TEST-CONFIRMED [run: NO-LINK] |
| Letters use the neutral title (tags of the action, not rendered pushes) | common/Tests/ASC.Notify.Tests/Invites/PrivateRoomTitleInLettersTests.cs::InvitationLetters_WithNoTitle_NameTheRoomNeutrally, RoleChangedLetters_WithNoTitle_NameTheRoomNeutrally, PrivateRoom_IsNamedNeutrally, OrdinaryRoom_KeepsItsTitle | TEST-CONFIRMED [run: PASS] |
| Webhooks: outsider gets nothing | web/ASC.Web.Api.Tests/Tests/02_Settings/Webhooks/WebhookPrivateRoomAccessTests.cs::RoomCreated_AdminOutsideThePrivateRoom_GetsNothing, FolderCreated_AdminWalkedAfterAMember_GetsNothing | TEST-CONFIRMED [run: PASS] |
| Webhook contract: the room-type values of the payloads include the Private rooms section type (d8b46d2b9a); documentation only, no spec change | `sdk/docspace-api-spec/webhooks/docspace-webhooks.yaml` `components.schemas` room-type descriptions | CODE-ONLY (documentation, not stack behaviour; that the committed yaml matches what the generator emits is guarded by common/Tests/ASC.Core.Common.Tests/Webhooks/WebhookContractTests.cs, not run here) |

## Differences between the yaml and the server

| Operation | yaml | Server |
|---|---|---|
| deleteKeys | No 405 | A call without an id reaches the collection route, which has no DELETE: 405 (T/DeleteKeysTests.cs::DeleteKeys_WithoutId_ReturnsMethodNotAllowed). Framework behaviour, not a contract promise |
| getRoomCandidateKeys, getRoomMissingFileKeys | "owner or a room manager" | Decided by the right to change access, which also applies the archived refusal; matches, stated more narrowly in the yaml |
| getPrivateRoomsFolder | Tagged Files / Folders, not Rooms / Privacy room | Named here because this spec describes the section; another spec may own the tag |

No other difference was found in the seven operations of the tag. Their status codes in the yaml match the `[SwaggerResponse]`s and the tests.

## Left out

All seven operations of `Rooms / Privacy room` are in requirements. These facts are left out of `spec.md`:

| What | Why |
|---|---|
| The section as default start page; used space staying in the Rooms counter; private room's group link kept but not shown in a Rooms group | From commit c866c055e1 only, not read in code or tests |
| The 30-second memory of an unresponsive document server; the development setting that assumes editor support | Configuration detail, not API behaviour |
| Dropping an editor session when a member is removed; socket recipients; the hidden submit button of a form | The commits say the test stack cannot observe them; not checked in code |
| Audit report and history report outputs | Commit b562fc3fb1 says no test of their own; the API events are covered |
| How wrapped keys are bound to ids | Client behaviour (see PR4) |

## Suspected defects

| # | Where | What the server does | Evidence | Evidence kind |
|---|---|---|---|---|
| PR1 | Deleting a subfolder of a private room | It still goes to Trash | Commit c866c055e1 "Not addressed here" | per commit message |
| PR2 | Favorites | Fixed in `a77956ac1c`: `addFavorites` skips a private room and its folders, and the Favorites listing leaves out a room marked before it became private | `T/PrivateRoomContentGatesTests.cs::Favorites_SkipAPrivateRoomAndItsFolder, Favorites_HideARoomMarkedBeforeItWasPrivate` | tests green, run 2026-11-20 |
| PR4 | Backup and restore | Key pairs and file keys are skipped, and a module restore assigns new user and file ids, so a restored private room's content cannot be opened. Nothing in what was read warns about this | BackupCoverageTests.cs::_intentionallySkipped, _knownGaps; notes of 2026-11-05 from code reading, no live restore | red by code reading |
| PR6 | Letters | The neutral title exists in the default culture only, so a letter in another language names the room in that default language | Commit 1259577f63 | per commit message |
| PR8 | Inviting the owner's own id | The owner is listed twice in the room's security info | `T/PrivateRoomInviteTests.cs::InvitingTheOwnersOwnId_DoesNotListTheOwnerTwice` | red test, run 2026-11-28 |
| PR11 | Removing a member | Their file keys go first, their access record after, in two writes; if the second fails, they stay a member without keys until a member issues them again | `Sharing::RevokeFileKeysAsync`, `Sharing::SetAceObjectAsync` | red by code reading |

## Not verified

- Settled by the change private-rooms-server-followups (2026-11-20, archived into spec.md 2026-12-04): a group is refused in a private room (`T/PrivateRoomMembershipKeyTests.cs::Group_IsRefusedByARuleOfItsOwn`), and an old group record can still be revoked (`T/PrivateRoomRefusalEffectsTests.cs::GroupRecordFromBeforeTheRule_IsRevoked`).
- `getUserKeysForRoom` with a subfolder id: the code has no room check there, unlike `candidates` and `missing` (`Helper:299` against `Helper:421`). No test.
- `setEncryptionInfo` refusals (403 for missing rights and for a file outside a private room): read in the yaml only.

## Points for other specs

- `room-types` says room groups take `Active` or `Forms` and that a private room can be grouped: the area `PrivateRooms` now exists, and a private room in an `Active` group answers 400 (`T/PrivateRoomSectionTests.cs::Group_TakesRoomsOfItsOwnSectionOnly`).
