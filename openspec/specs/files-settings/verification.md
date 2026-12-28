# files-settings — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

Revision 2026-11-14 (09d4de0768..6fb6dfb17a)

Revision 2026-11-09 (bb406b409b..6fb013e745)


Every requirement of `spec.md` with where it was verified. No test was run for this document: TEST-CONFIRMED means a
test of this repository asserts the claim (read at the cited lines, or "by name" where only its name was read), not that
the test is green. Many cited tests carry a numbered `Bug` trait; it may mark an open bug or a regression guard, and the
two are told apart below only where stated. CODE-ONLY means read in the product code or the contract, no test.

Paths: `T/` is `products/ASC.Files/Tests/Tests/`, `S` is `products/ASC.Files/Server/Api/SettingsController.cs`, `E` is
`products/ASC.Files/Server/Api/EditorController.cs`, `Fi` is `products/ASC.Files/Server/Api/FilesController.cs`, `Fo` is
`products/ASC.Files/Server/Api/FoldersController.cs`, `Sec` is `products/ASC.Files/Server/Api/SecurityController.cs`,
`FSS` is `products/ASC.Files/Core/Core/FileStorageService.cs`, `DT` is
`products/ASC.Files/Core/Configuration/DefaultTemplateSettings.cs`, `Tags` is
`products/ASC.Files/Core/Core/VirtualRooms/CustomTagsService.cs`, `Trk` is `products/ASC.Files/Core/Utils/FileTracker.cs`,
`yaml` is `sdk/docspace-api-spec/docspace-backend.yaml`.

Operations that fit an existing capability and are described here because that capability does not name them:
`file-operations`: `saveFileAsPdf`, `createHtmlFileInMyDocuments`, `createEditSession`, `getFolderPath`, `getFolders`,
`setFilesOrder`, `startEditFile`, `trackEditFile`, `getEditDiffUrl`, `getProtectedFileUsers`. `room-types`:
`changeRoomCover`, `deleteRoomLogo`, `createRoomTag`, `deleteCustomTags`, `hasTagLinks` (its tag and cover requirements
cover the room fields, not these operations). `file-sharing` / `shared-links`: the link operations of files and
folders, `getGroupsMembersWith*Security`, `applyExternalSharePassword`. `private-rooms`: `getEncryptionInfo`.
None of those specs was edited.

## Requirement rows

| Claim | Source | Status |
|---|---|---|
| **Personal file settings switches** | | |
| Hide-cancel, room-lifetime, keep-name, same-tab: returns value, both ways, idempotent, `{}` = false, in settings, per user, every role, 401 anonymous/terminated | `T/07_Settings/Editor/SettingsToggleTestBase.cs::Toggle_ReturnsSetValue, Toggle_OnThenOff_ChangesBothWays, Toggle_RepeatedCall_IsIdempotent, Toggle_WithoutBody_BindsToDefaultSetFalse, Toggle_StateIsReflectedInGetFilesSettings, Toggle_IsIsolatedPerUser, Toggle_Anonymous_Unauthorized, Toggle_EveryRole_CanChangeOwnSetting, Toggle_TerminatedUser_Unauthorized`, derived by `HideConfirmCancelOperationTests`, `HideConfirmRoomLifetimeTests`, `KeepNewFileNameTests`, `SetOpenEditorInSameTabTests` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| A change of `keepNewFileName` or `displayFileExtension` listed in the audit trail | `T/07_Settings/Editor/PersonalSettingsAuditTests.cs::PersonalSettingsChanged_AreListedInTheAuditTrail` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| `displayRecent`: same behaviours; `{}` answers a boolean | `T/07_Settings/Storage/DisplayRecentTests.cs::DisplayRecent_SetsRequestedState, DisplayRecent_TogglesOnAndOff, DisplayRecent_SettingTwiceIsIdempotent, DisplayRecent_NoBody_ReturnsBoolean, DisplayRecent_ReflectedInGetFilesSettings, DisplayRecent_IsIsolatedPerUser` (85-96 read, others by name), `DisplayRecentPermissionsTests.cs::DisplayRecent_Anonymous_Unauthorized, DisplayRecent_Owner_CanChangeSetting, DisplayRecent_AnyRole_CanChangeOwnSetting, DisplayRecent_TerminatedUser_Unauthorized` by name | TEST-CONFIRMED [run: PASS] |
| `displayFileExtension` | `T/07_Settings/Storage/DisplayFileExtensionTests.cs::DisplayFileExtension_SetsRequestedState, DisplayFileExtension_TogglesOnAndOff, DisplayFileExtension_SettingTwiceIsIdempotent, DisplayFileExtension_NoBody_ReturnsBoolean, DisplayFileExtension_ReflectedInGetFilesSettings, DisplayFileExtension_IsIsolatedPerUser`, `DisplayFileExtensionPermissionsTests.cs::DisplayFileExtension_Anonymous_Unauthorized, DisplayFileExtension_Owner_CanChangeSetting, DisplayFileExtension_AnyRole_CanChangeOwnSetting, DisplayFileExtension_TerminatedUser_Unauthorized` by name | TEST-CONFIRMED [run: PASS] |
| `storeOriginal` | `T/07_Settings/Storage/StoreOriginalTests.cs::StoreOriginal_SetsRequestedState, StoreOriginal_TogglesOnAndOff, StoreOriginal_SettingTwiceIsIdempotent, StoreOriginal_NoBody_ReturnsBoolean, StoreOriginal_ReflectedInGetFilesSettings, StoreOriginal_IsIsolatedPerUser` (84-95 read), `StoreOriginalPermissionsTests.cs::StoreOriginal_Anonymous_Unauthorized, StoreOriginal_Owner_CanChangeSetting, StoreOriginal_AnyRole_CanChangeOwnSetting, StoreOriginal_TerminatedUser_Unauthorized` by name | TEST-CONFIRMED [run: PASS] |
| `changeDeleteConfirm` | `T/07_Settings/SharingDefaults/ChangeDeleteConfirmTests.cs::ChangeDeleteConfirm_SetsValueAndReflectsInSettings, ChangeDeleteConfirm_RepeatedCall_IsIdempotent, ChangeDeleteConfirm_NoBody_ReturnsBoolean, ChangeDeleteConfirm_IsIsolatedPerUser, ChangeDeleteConfirm_Anonymous_Unauthorized, ChangeDeleteConfirm_EveryRole_CanChangeOwnSetting, ChangeDeleteConfirm_TerminatedUser_Unauthorized` (84-94 read, others by name) | TEST-CONFIRMED [run: PASS] |
| **Switches for quick actions and room grouping** | | |
| Stored per account, boolean answer | `T/07_Settings/Editor/ShowQuickActionsTests.cs`, `OrganizeRoomsGroupingTests.cs` (both derive the `SettingsToggleTestBase.cs::Toggle_ReturnsSetValue, Toggle_OnThenOff_ChangesBothWays, Toggle_RepeatedCall_IsIdempotent, Toggle_WithoutBody_BindsToDefaultSetFalse, Toggle_StateIsReflectedInGetFilesSettings, Toggle_IsIsolatedPerUser, Toggle_Anonymous_Unauthorized, Toggle_EveryRole_CanChangeOwnSetting, Toggle_TerminatedUser_Unauthorized` matrix: value, both ways, idempotent, `{}`, settings field, per user, every role, 401) | TEST-CONFIRMED [run: PASS] |
| `getRoomsFolder` not affected by the grouping | `T/07_Settings/Editor/OrganizeRoomsGroupingTests.cs::OrganizeGrouping_OnOrOff_RoomsListingIsTheSame` (grouped and loose room, same ids with grouping on and off) | TEST-CONFIRMED [run: PASS] |
| A change of `showQuickActions` listed in the audit trail | `T/07_Settings/Editor/PersonalSettingsAuditTests.cs::PersonalSettingsChanged_AreListedInTheAuditTrail` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| **Deep link handling mode of the account** | | |
| Stored per account and answered, reported by `getFilesSettings`, `ProvideChoice` when never chosen, back to `ProvideChoice` | `T/07_Settings/Editor/DeepLinkHandlingModeTests.cs::SetMode_ReturnsTheStoredMode, SetMode_IsReflectedInGetFilesSettings, NeverSet_IsProvideChoice, SetMode_BackToProvideChoice_ResetsAStoredChoice` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| Missing or undefined mode 400, nothing changed | `T/07_Settings/Editor/DeepLinkHandlingModeTests.cs::SetMode_WithoutHandlingMode_Returns400AndKeepsTheStoredMode, SetMode_UndefinedValue_Returns400AndKeepsTheStoredMode` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| Isolated per user, every role, 401 | `T/07_Settings/Editor/DeepLinkHandlingModeTests.cs::SetMode_IsIsolatedPerUser, SetMode_EveryRole_CanChangeOwnSetting, SetMode_Anonymous_Unauthorized` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| `ProvideChoice` saved as the absence of a mode | `common/Tests/ASC.Core.Common.Tests/DeepLinkHandlingModeSaveTests.cs::ProvideChoice_IsSavedAsTheAbsenceOfAMode` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| No settings row kept for an account whose settings then equal the default | `common/ASC.Core.Common/Data/DbSettingsManager.cs::SaveAsync` (data equal to the serialized default removes the row) | CODE-ONLY |
| A refused save: 500, no audit record, no event, the old mode still read, a repeat tries the save again | `common/Tests/ASC.Core.Common.Tests/DeepLinkHandlingModeSaveTests.cs::SaveRefused_FailsWithoutAuditOrEvent_AndTheNextLoadReadsTheOldMode, SaveRefused_TheSameCallRepeated_TriesTheSaveAgain`; the settings cache hands out the instance it keeps: `common/Tests/ASC.Core.Common.Tests/SettingsCacheInstanceTests.cs::Load_Twice_HandsOutTheSameInstance, Load_AfterTheInstanceWasChanged_ReadsTheChangeAlthoughNothingWasStored` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| A changed mode is audited and listed in the audit trail | `T/07_Settings/Editor/PersonalSettingsAuditTests.cs::PersonalSettingsChanged_AreListedInTheAuditTrail`; `common/Tests/ASC.Core.Common.Tests/DeepLinkHandlingModeSaveTests.cs::ModeChanged_SavesAuditsAndAnnouncesOnce, SameMode_SavesAuditsAndAnnouncesNothing` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| `ProvideChoice` for an external-link visitor without a session | `S::GetFilesSettings` (answers a link visitor without a session); `products/ASC.Files/Core/Configuration/FilesSettings.cs::LoadForCurrentUser` (empty settings when not authenticated) | CODE-ONLY |
| Not combined with the portal mode | `products/ASC.Files/Core/Configuration/FilesSettings.cs::GetDeepLinkHandlingMode` (reads the account's settings only) | CODE-ONLY |
| **Deep link handling mode change is announced to the account** | | |
| `s:change-deep-link-handling-mode` with no payload to the account's own connections only, none when nothing changed | `T/05_Features/Socket/SocketDeepLinkHandlingModeEventsTests.cs::SetMode_ReachesTheUsersOtherConnectionsWithoutTheMode, SetMode_DoesNotReachAnotherUser, SetMode_SameModeAgain_SendsNothing` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| A failed announcement does not fail the stored, audited change; a warning is logged | `common/Tests/ASC.Core.Common.Tests/DeepLinkHandlingModeSaveTests.cs::AnnouncementFails_TheModeIsStoredAuditedAndAnswered_AndAWarningLogged` | TEST-CONFIRMED [run: NOT-IN-RUN] |
| **Conversion prompt can only be hidden** | | |
| Always true, two independent flags, `{}` true | `T/07_Settings/Editor/HideConfirmConvertTests.cs::HideConfirmConvert_AlwaysReturnsTrue, HideConfirmConvert_ReflectsSaveOrOpenFlag, HideConfirmConvert_SaveAndOpenAreIndependentFlags, HideConfirmConvert_WithoutBody_StillReturnsTrue` | TEST-CONFIRMED [run: PASS] |
| Isolated per user, every role, 401 | same file 120-168 by name | TEST-CONFIRMED [run: NO-LINK] |
| **Download archive format** | | |
| Value readable through `downloadTarGz`, per user | `T/07_Settings/SharingDefaults/DownloadTarGzTests.cs::ChangeDownloadZip_SetsValueAndReflectsInSettings`, 97 by name | TEST-CONFIRMED [run: PASS] |
| Answer object does not confirm the choice | `T/07_Settings/SharingDefaults/DownloadTarGzTests.cs::ChangeDownloadZip_AnswerIsTheSameEmptyObjectForBothFormats` (both formats answer an empty object) | TEST-CONFIRMED [run: PASS] |
| **Compatibility stubs store nothing** | | |
| `storeForcesave` equals the settings value | `T/07_Settings/Storage/ForceSaveTests.cs::StoreForcesave_StateIsReflectedInGetFilesSettings` | TEST-CONFIRMED [run: PASS] |
| `storeForcesave` returns the constant false | `T/07_Settings/Storage/CompatibilityStubsTests.cs::StoreForcesave_RepeatedCalls_AlwaysAnswerFalse` (two calls, three roles, settings false), 88 (401) | TEST-CONFIRMED [run: PASS] |
| `updateFileIfExist` returns the constant false | `T/07_Settings/Storage/CompatibilityStubsTests.cs::UpdateFileIfExist_EitherValue_AnswersFalse` (true, false, true, three roles), 88 (401) | TEST-CONFIRMED [run: PASS] |
| **Trash auto-clearing** | | |
| Enable with gap, disable, without gap, gap alone, `{}` | `T/07_Settings/Storage/AutoCleanupTests.cs::ChangeAutomaticallyCleanUp_EnablesWithGap, ChangeAutomaticallyCleanUp_Disables, ChangeAutomaticallyCleanUp_TogglesOnAndOff, ChangeAutomaticallyCleanUp_ChangesGapWhileEnabled, ChangeAutomaticallyCleanUp_EnablingTwiceWithSameGapIsIdempotent, ChangeAutomaticallyCleanUp_EnablingWithoutGap_Succeeds, ChangeAutomaticallyCleanUp_GapWithoutSet_UpdatesGap, ChangeAutomaticallyCleanUp_NoBody_ReturnsBoolean` | TEST-CONFIRMED [run: PASS] |
| Reflected in read and in settings, per user | same file 165-251 by name | TEST-CONFIRMED [run: NO-LINK] |
| Roles and 401 | `T/07_Settings/Storage/AutoCleanupPermissionsTests.cs::ChangeAutomaticallyCleanUp_Anonymous_Unauthorized, ChangeAutomaticallyCleanUp_AnyRole_CanChangeOwnSetting, ChangeAutomaticallyCleanUp_TerminatedUser_Unauthorized, GetAutomaticallyCleanUp_Anonymous_Unauthorized, GetAutomaticallyCleanUp_Owner_CanReadSetting, GetAutomaticallyCleanUp_AnyRole_CanReadOwnSetting, GetAutomaticallyCleanUp_TerminatedUser_Unauthorized` by name | TEST-CONFIRMED [run: PASS] |
| **Permission to connect third-party storages** | | |
| Answer and settings value | `T/07_Settings/Storage/ThirdPartyAccessTests.cs::ChangeAccessToThirdparty_SetsRequestedState, ChangeAccessToThirdparty_TogglesOnAndOff, ChangeAccessToThirdparty_SettingTwiceIsIdempotent, ChangeAccessToThirdparty_NoBody_ReturnsBoolean, ChangeAccessToThirdparty_ReflectedInGetFilesSettings` by name | TEST-CONFIRMED [run: PASS] |
| Non-admin 403; deleted/terminated/anonymous 401 | `T/07_Settings/Storage/ThirdPartyAccessPermissionsTests.cs::ChangeAccessToThirdparty_Anonymous_Unauthorized, ChangeAccessToThirdparty_NonAdmin_Forbidden, ChangeAccessToThirdparty_DeletedDocSpaceAdmin_Unauthorized, ChangeAccessToThirdparty_TerminatedDocSpaceAdmin_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| `saveThirdParty` refused when off | `T/07_Settings/Storage/ThirdPartyAccessTests.cs::ChangeAccessToThirdparty_ConnectingThirdPartyStorageFailsWhenDisabled` | TEST-CONFIRMED [run: PASS] |
| **Module description** | `T/07_Settings/Editor/GetFilesModuleTests.cs::GetFilesModule_ReturnsModuleWithExpectedFields`; 65-97 by name | TEST-CONFIRMED [run: PASS] |
| **Document Server address is readable without signing in** | | |
| `isDefault`, version true/false, anonymous read | `T/07_Settings/Editor/GetDocServiceUrlTests.cs::GetDocServiceUrl_FreshPortal_IsDefault, GetDocServiceUrl_WithVersionTrue_ReturnsVersionString, GetDocServiceUrl_WithVersionFalse_VersionIsEmpty, GetDocServiceUrl_Anonymous_CanRead` | TEST-CONFIRMED [run: PASS] |
| **Document Server address is changed with verification** | | |
| 403 "Access denied", 401 anonymous/terminated | `T/07_Settings/Editor/CheckDocServiceUrlTests.cs::CheckDocServiceUrl_Anonymous_Unauthorized, CheckDocServiceUrl_DeniedRole_Forbidden, CheckDocServiceUrl_TerminatedDocSpaceAdmin_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| Validation: query string and secret without header 400, nothing changed | `T/07_Settings/Editor/CheckDocServiceUrlTests.cs::CheckDocServiceUrl_QueryStringOrSecretWithoutHeader_BadRequestAndNothingChanged` | TEST-CONFIRMED [run: PASS] |
| Mixed content, rollback, 502 on failed verification (500 before `99da66e1ea`) | `E::CheckDocServiceUrl`, yaml `checkDocServiceUrl`; `T/07_Settings/Editor/CheckDocServiceUrlUnreachableTests.cs::CheckDocServiceUrl_NothingAnswersAtAddress_Returns502AndKeepsSettings` (an address where no Document Server answers: 502, and `docServiceUrl`, `docServiceUrlInternal` and `isDefault` read back as before the call; the class runs alone, since on standalone the addresses are stored for the whole installation) | TEST-CONFIRMED (502 and rollback; not run yet) / CODE-ONLY (mixed content: the stand is served over http, so it cannot arise) |
| **Default templates are read with the settings permission** | `T/07_Settings/SharingDefaults/DefaultTemplateReadResetTests.cs::GetDefaultTemplates_OwnerOrAdmin_ReadsEveryExtensionWithoutCustomBlank` (owner, administrator: every extension, `selectedFile` null), 72 (room admin, user, guest 403) | TEST-CONFIRMED [run: PASS] |
| **Default template from an existing file** | | |
| Missing `selectedFile` 400 | `T/07_Settings/SharingDefaults/DefaultTemplateTests.cs::SetDefaultTemplate_WithoutSelectedFile_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Administrator on owner's file 403 | same file 65-80 | TEST-CONFIRMED [run: NO-LINK] |
| Extension mismatch 400 | same file 98-109; `DT::CheckAndCopyFile` (throws the 400 exception; the test's "still red" comment is stale by that code) | TEST-CONFIRMED [run: NO-LINK] |
| Unknown file 404 | same file 119-128; `DT::CheckAndCopyFile` | TEST-CONFIRMED [run: NO-LINK] |
| Copy, previous file deleted, unknown extension is a silent 200 | `T/07_Settings/SharingDefaults/DefaultTemplateReadResetTests.cs::SetDefaultTemplate_ExistingFile_StoresACopyAndLeavesTheOriginal, SetDefaultTemplate_Replaced_DeletesThePreviousCustomBlank, SetDefaultTemplate_ExtensionOutsideBuiltInSet_SucceedsAndChangesNothing` | TEST-CONFIRMED [run: PASS] |
| **Default template from an upload** | | |
| Over 100 MB 400 with the message | `T/07_Settings/SharingDefaults/DefaultTemplateTests.cs::UploadDefaultTemplate_LargerThan100MB_ReturnsBadRequestWithErrorMessage`; `S::UploadDefaultTemplate` | TEST-CONFIRMED [run: PASS] |
| Declared extension contradicted 400 | same file 165-213; `DT::SetTemplateAsync` (the comments saying 403 are stale by that code) | TEST-CONFIRMED [run: NO-LINK] |
| PDF not a form 403; storing and previous file deleted | `T/07_Settings/SharingDefaults/DefaultTemplateReadResetTests.cs::UploadDefaultTemplate_PdfThatIsNotAForm_ReturnsForbidden, UploadDefaultTemplate_Replaced_StoresTheUploadAndDeletesThePreviousBlank` | TEST-CONFIRMED [run: PASS] |
| **Default template reset** | `T/07_Settings/SharingDefaults/DefaultTemplateReadResetTests.cs::ResetDefaultTemplate_CustomBlank_ClearsTheEntryAndDeletesTheBlank` (entry null, stored copy 404, original kept), 184 (repeated), 198 (room admin 403); extension outside the set by `DT::SetTemplateAsync` only | TEST-CONFIRMED [run: PASS] |
| **Editing a file alone** | | |
| Owner and invited manager get a key | `T/01_Files/Editing/EditingStartTests.cs::StartEditFile_OwnerAlone_ReturnsDocKey`, 73 by name | TEST-CONFIRMED [run: PASS] |
| Second claim 403 | same file 116-136 | TEST-CONFIRMED [run: NO-LINK] |
| 401 anonymous, 403 guest and read-only, 404 unknown | `T/01_Files/Editing/EditingStartPermissionsTests.cs::StartEditFile_Unauthenticated_ReturnsUnauthorized, StartEditFile_GuestWithReadAccess_Forbidden`, 84 by name; `EditingStartTests.cs::StartEditFile_NonExistentFile_NotFound` by name | TEST-CONFIRMED [run: PASS] |
| **Starting a shared editing session** | | |
| `{}` or false: 403 "File editing start error" | `T/01_Files/Editing/EditingStartCoAuthoringTests.cs::StartEditFile_EditingAloneFalse_Returns403, StartEditFile_RequestWithoutEditingAloneField_Returns403` (integration host has no Document Server tracking) | TEST-CONFIRMED [run: PASS] |
| Key on success | `FSS::StartEditAsync` | CODE-ONLY (unreachable: needs the Document Server to accept `StartTrackAsync`; the integration host does not) |
| **Tracking an editing session** | | |
| `key` true, empty `value` | `T/01_Files/Editing/EditingTrackTests.cs::TrackEditFile_ResponseStructure_HasKeyAndOptionalValue`; 51,81 | TEST-CONFIRMED [run: PASS] |
| 401, 403 guest/read, 404, administrator allowed | `T/01_Files/Editing/EditingTrackPermissionsTests.cs::TrackEditFile_Unauthenticated_ReturnsUnauthorized, TrackEditFile_GuestWithReadAccess_Forbidden, TrackEditFile_UserWithReadAccess_Forbidden, TrackEditFile_DocSpaceAdmin_ReturnsSuccess`, 85 by name; `EditingTrackTests.cs::TrackEditFile_NonExistentFile_NotFound` | TEST-CONFIRMED [run: PASS] |
| Stale `docKeyForTrack` 403; `isFinish` drops the tab | `T/01_Files/Editing/EditingTrackSessionTests.cs::TrackEditFile_KeyOfAnotherRevision_ReturnsForbidden` (a key the file never had; a key of a real older revision not built), 60 (claimed tab finished, editing mark gone), 76 (other tab, mark kept) | TEST-CONFIRMED [run: PASS] |
| **Users offered for document protection** | | |
| Guest 403 "Access denied" | `T/01_Files/Editing/ProtectUsersPermissionsTests.cs::GetProtectedFileUsers_UninvitedGuest_Forbidden` | TEST-CONFIRMED [run: PASS] |
| List content, unknown id 403 | `T/01_Files/Editing/ProtectUsersTests.cs::GetProtectedFileUsers_RoomFile_ListsTheMembersWithoutTheCaller, GetProtectedFileUsers_AsMember_ListsTheOwnerButNotTheCaller, GetProtectedFileUsers_UnknownFile_ReturnsForbidden` (room members without the caller; group expansion, deleted accounts and the order not asserted) | TEST-CONFIRMED [run: PASS] |
| **Address of a version's changes** | | |
| Latest is version 0, API-bumped and first version have no `previous` | `T/01_Files/EditDiff/GetEditDiffTests.cs::GetEditDiff_LatestVersion_ReturnsDiffUrl, GetEditDiff_VersionBumpedThroughApi_HasNoPreviousEditHistory, GetEditDiff_FirstVersion_HasNoPreviousVersionData` | TEST-CONFIRMED [run: PASS] |
| 404 message | same file 115-122 | TEST-CONFIRMED [run: NO-LINK] |
| Comment, no access, anonymous 403; read and guest | `T/01_Files/EditDiff/GetEditDiffPermissionsTests.cs::GetEditDiff_UserWithCommentRole_CannotGetDiffUrl, GetEditDiff_UserWithoutRoomAccess_CannotGetDiffUrl, GetEditDiff_Unauthenticated_CannotGetDiffUrl`; 124,181 by name | TEST-CONFIRMED [run: PASS] |
| **Chunked session overwriting a file** | | |
| Fields, without size, 404 | `T/01_Files/EditSession/EditSessionTests.cs::CreateEditSession_ValidFile_ReturnsFullSession, CreateEditSession_WithoutFileSize_ReturnsSuccess, CreateEditSession_NonExistentFile_NotFound` | TEST-CONFIRMED [run: PASS] |
| Read access and guest 403, anonymous 401 | `T/01_Files/EditSession/EditSessionPermissionsTests.cs::CreateEditSession_InvitedMemberWithReadAccess_Forbidden, CreateEditSession_Guest_Forbidden`, 129 by name | TEST-CONFIRMED [run: PASS] |
| **Bulk order of entries** | | |
| Entry fields, count | `T/01_Files/Order/FilesBulkOrderTests.cs::SetFilesOrder_SingleFileInVdrRoom_ReturnsOrderedEntry, SetFilesOrder_ResponseHasCorrectStructure` | TEST-CONFIRMED [run: PASS] |
| Reflected in content, equal values | same file 92,122,243 by name | TEST-CONFIRMED [run: NO-LINK] |
| Empty list, 0 is 400, maximum accepted, 404 unknown and wrong type | same file 172-181,192-205,226-239,264-294 | TEST-CONFIRMED [run: NO-LINK] |
| Guest and read 403, anonymous 401, room manager allowed | `T/01_Files/Order/FilesBulkOrderPermissionsTests.cs::SetFilesOrder_GuestWithReadAccess_Forbidden, SetFilesOrder_UserWithReadAccess_Forbidden`; 47,97 by name; `FSS::SetOrderAsync` | TEST-CONFIRMED [run: PASS] |
| **Saving a file as PDF** | | |
| Title ends with `.pdf` | `T/01_Files/Forms/IsFormPdfTests.cs::IsFormPDF_PdfSavedFromDocx_ReturnsFalse` | TEST-CONFIRMED [run: PASS] |
| 404, archived 403, nothing created | `T/01_Files/CopySave/SaveFileAsPdfTests.cs::SaveFileAsPdf_NonExistentSource_Returns404AndCreatesNothing, SaveFileAsPdf_NonExistentDestinationFolder_Returns404, SaveFileAsPdf_ArchivedDestinationRoom_Returns403AndCreatesNothing` | TEST-CONFIRMED [run: PASS] |
| No create access, other room 403; no access, anonymous | `T/01_Files/CopySave/SaveFileAsPdfPermissionsTests.cs::SaveFileAsPdf_MemberWithoutCreateAccess_Returns403AndCreatesNothing, SaveFileAsPdf_FileOfAnotherRoom_Returns403AndCreatesNothing`; 81,107 by name | TEST-CONFIRMED [run: PASS] |
| **HTML file in My documents** | | |
| Created, 400, true same id, omitted new id | `T/01_Files/Create/HtmlFileCreateTests.cs::CreateHtmlFileInMyDocuments_ValidContent_ReturnsNewHtmlFile, CreateHtmlFileInMyDocuments_MissingContent_Returns400, CreateHtmlFileInMyDocuments_CreateNewIfExistTrue_ReturnsExistingFile, CreateHtmlFileInMyDocuments_CreateNewIfExistOmitted_CreatesNewFileWithSuffix`; 128 by name | TEST-CONFIRMED [run: PASS] |
| Roles, guest 404, anonymous 401 | `T/01_Files/Create/HtmlFileCreatePermissionsTests.cs::CreateHtmlFileInMyDocuments_Guest_Returns404`; 47-88,115 by name | TEST-CONFIRMED [run: PASS] |
| `true` updates the content with a version | `T/01_Files/Create/HtmlFileCreateTests.cs::CreateHtmlFileInMyDocuments_CreateNewIfExistTrue_StoresTheContentAsANewVersion` (same id, version +1, new length, two versions) | TEST-CONFIRMED [run: PASS] |
| **Encryption data of a file** | | |
| Keys returned | `T/08_Private/PrivacyRoomTest.cs::SetFileAccess_PrivateRoom_WithUserKeys_ReturnsOk` | TEST-CONFIRMED [run: PASS] |
| Read access required | `T/08_Private/EncryptionInfoAccessTests.cs::GetEncryptionInfo_WithoutReadAccess_ReturnsForbidden` (no access 403), 59 (room reader 200, no file keys), 77 (unknown id 403) | TEST-CONFIRMED [run: PASS] |
| **Primary external link of a file** | | |
| Shape, lazily created | `T/01_Files/Links/FileLinkPrimaryTests.cs::GetPrimaryLink_OwnerFileInMyDocuments_ReturnsExpectedShape`; `FSS::GetPrimaryExternalLinkAsync` | TEST-CONFIRMED [run: PASS] |
| Same id, roles | same file 89,104-151 by name | TEST-CONFIRMED [run: NO-LINK] |
| Anonymous 401, no access 403 | same file 174-186,195-209 (the "currently 200" comment at 190 is stale by `FSS::GetPrimaryExternalLinkAsync`) | TEST-CONFIRMED [run: NO-LINK] |
| **Primary external link of a folder or room** | | |
| Shape, `count` 0, `startIndex` | `T/02_Folders/LinksPrimary/FolderLinkPrimaryGetTests.cs::GetPrimaryLink_Room_ReturnsExpectedShape, GetPrimaryLink_CountZero_Returns400, GetPrimaryLink_StartIndexParameter_DoesNotAffectResponse` | TEST-CONFIRMED [run: PASS] |
| Same link | `T/02_Folders/Links/FolderLinkCreateTests.cs::CreatePrimaryLink_CalledTwice_ReturnsSameLink` | TEST-CONFIRMED [run: PASS] |
| No `access`: 200, count 0 | same file 158-170 | TEST-CONFIRMED [run: NO-LINK] |
| Refusals, 404s | same file 189-200,277-290,339-355,382-398; 361,404,423 by name; `T/02_Folders/LinksPrimary/FolderLinkPrimaryPermissionsTests.cs::GetPrimaryLink_UserWithReadAccess_Returns403, GetPrimaryLink_Anonymous_ShouldBeUnauthorized`; `FolderLinkPrimaryGetTests.cs::GetPrimaryLink_IdZero_Returns404`, 118,132 by name | TEST-CONFIRMED [run: PASS] |
| **Revoked primary link stays revoked on read** | | |
| Folder: 404 after revoke | `T/02_Folders/LinksPrimary/FolderLinkPrimarySetTests.cs::GetPrimaryLink_AfterPrimaryLinkOfFolderIsDeleted_Returns404` | TEST-CONFIRMED [run: PASS] |
| Create after revocation: new primary link with a new id, read answers it (file and folder, 62419af921) | `T/01_Files/Links/FileLinkPrimaryTests.cs::CreatePrimaryLink_AfterThePrimaryLinkWasRevoked_CreatesItAgain`; `T/02_Folders/LinksPrimary/FolderLinkPrimarySetTests.cs::CreatePrimaryLink_AfterPrimaryLinkOfFolderIsDeleted_CreatesItAgain` | TEST-CONFIRMED [run: PASS] |
| File: same path; `primary` true clears the state; replaced in Public rooms | `T/01_Files/Links/FileLinkPrimaryRevocationTests.cs::GetFilePrimaryExternalLink_AfterRevocation_ReturnsNotFound, SetFileExternalLink_PrimaryTrueAfterRevocation_CreatesALinkTheReadAnswers, RevokeFilePrimaryExternalLink_InPublicRoom_IsReplacedByANewReadLink` | TEST-CONFIRMED [run: PASS] |
| File: replaced in Form filling rooms | `FSS::GenerateException` | CODE-ONLY (reachable, not done: needs a PDF form in a form-filling room, whose read goes through the room-link path `FSS::GetPrimaryExternalLinkAsync`) |
| **Setting an external link of a file** | | |
| Structure and fields | `T/01_Files/Links/FileLinkSetTests.cs::SetFileExternalLink_NonPrimary_CreatesNewLink, SetFileExternalLink_Primary_CreatesPrimaryLink, SetFileExternalLink_CreatedLink_HasCorrectStructure, SetFileExternalLink_DenyDownloadTrue_IsReflected, SetFileExternalLink_Internal_IsReflected, SetFileExternalLink_UpdateExistingLink_TitleIsChanged, SetFileExternalLink_WithExpirationDate_IsSetAndNotExpired, SetFileExternalLink_WithPassword_ShareLinkIsCreated` | TEST-CONFIRMED [run: PASS] |
| ReadWrite 403, unknown id creates, 404, 401, 403 | `T/01_Files/Links/FileLinkSetTests.cs::SetFileExternalLink_ReadWriteAccess_Returns403, SetFileExternalLink_NonExistentLinkId_CreatesLinkWithThatId, SetFileExternalLink_NonExistentFile_Returns404, SetFileExternalLink_Anonymous_Returns401, SetFileExternalLink_UserWithoutAccess_AnotherUsersPrivateFile_Returns403, SetFileExternalLink_DocSpaceAdminWithoutAccess_AnotherUsersPrivateFile_Returns403` | TEST-CONFIRMED [run: NO-LINK] |
| Roles | `T/01_Files/Links/FileLinkSetTests.cs::SetFileExternalLink_Owner_CanSetExternalLink, SetFileExternalLink_DocSpaceAdmin_CanSetExternalLinkForOwnFile, SetFileExternalLink_RoomAdmin_CanSetExternalLinkForOwnFile, SetFileExternalLink_User_CanSetExternalLinkForOwnFile` | TEST-CONFIRMED [run: NO-LINK] |
| **Setting an external link of a folder or room** | | |
| Revoke answer, past expiration, ReadWrite 403, unknown id | `T/02_Folders/LinksPrimary/FolderLinkPrimarySetTests.cs::SetPrimaryLink_AccessNoneWithLinkId_DeletesTheLink, SetPrimaryLink_PastExpirationDate_IsSilentlyIgnored, SetPrimaryLink_ReadWriteAccess_Returns403, SetPrimaryLink_NonExistentLinkId_CreatesLinkWithThatId` | TEST-CONFIRMED [run: PASS] |
| Fields, same id | `T/02_Folders/LinksPrimary/FolderLinkPrimarySetTests.cs::SetPrimaryLink_UpdatesAccessOfExistingLink, SetPrimaryLink_UpdatedLink_HasSameIdAsOriginal, SetPrimaryLink_TitleUpdate_IsReflectedInResponse, SetPrimaryLink_PasswordUpdate_IsReflectedInResponseAndGet, SetPrimaryLink_DenyDownloadUpdate_IsReflectedInResponse, SetPrimaryLink_InternalUpdate_IsReflectedInResponseAndGet, SetPrimaryLink_ExpirationDateUpdate_IsReflectedInResponse, SetPrimaryLink_MultipleFieldsUpdatedAtOnce, SetPrimaryLink_UpdatePersistsAfterSet` | TEST-CONFIRMED [run: NO-LINK] |
| Roles, 401, 404 | `T/02_Folders/LinksPrimary/FolderLinkPrimaryPermissionsTests.cs::SetPrimaryLink_Owner_Returns200, SetPrimaryLink_DocSpaceAdminWithRoomManagerAccess_Returns200, SetPrimaryLink_RoomAdminWithRoomManagerAccess_Returns200, SetPrimaryLink_UserWithContentCreatorAccess_Returns403, SetPrimaryLink_UserWithReadAccess_Returns403, SetPrimaryLink_Guest_Returns403, SetPrimaryLink_Anonymous_Returns401, SetPrimaryLink_RoomAdminWithoutRoomAccess_Returns403` by name; `FolderLinkPrimarySetTests.cs::SetPrimaryLink_NonExistentFolderId_Returns404, SetPrimaryLink_FolderIdZero_Returns404, SetPrimaryLink_NegativeFolderId_Returns404` | TEST-CONFIRMED [run: PASS] |
| **Listing the links of a file** | | |
| Empty, 401, 403 | `T/01_Files/Links/FileLinkListTests.cs::GetFileLinks_NewFileInMyDocuments_HasNoCustomExternalLinks, GetFileLinks_Anonymous_Returns401, GetFileLinks_UserWithoutAccess_AnotherUsersPrivateFile_Returns403` | TEST-CONFIRMED [run: PASS] |
| Paging, created link, roles | same file 76-190 by name | TEST-CONFIRMED [run: NO-LINK] |
| **Listing the links of a folder or room** | | |
| Empty, revoked, 404 zero id, read-only empty | `T/02_Folders/Links/FolderLinkListTests.cs::GetFolderLinks_RoomWithNoLinks_ReturnsEmptyArray, GetFolderLinks_LinkDisappearsAfterItIsRevoked, GetFolderLinks_IdZero_Returns404, GetFolderLinks_UserWithReadAccess_ReturnsEmptyList` | TEST-CONFIRMED [run: PASS] |
| 403, 401, other 404s | same file 263,291,374,396,417 by name | TEST-CONFIRMED [run: NO-LINK] |
| **Folder path** | | |
| Order, trash, 404, 403 message | `T/02_Folders/Read/FolderPathTests.cs::GetFolderPath_NestedFolder_ElementsAreOrderedFromRootToTarget, GetFolderPath_TrashVirtualFolder_ReturnsPathContainingTrash, GetFolderPath_NonExistentFolderId_Returns404`; `FolderPathPermissionsTests.cs::GetFolderPath_UserWithoutAccess_Returns403WithMessage` | TEST-CONFIRMED [run: PASS] |
| Room, section, archived, favourites, recent, 401 | `FolderPathTests.cs::GetFolderPath_Room_ReturnsPathContainingTheRoom, GetFolderPath_FolderInMyDocuments_PathIncludesFilesSection, GetFolderPath_FolderInArchivedRoom_ReturnsOkWithPath, GetFolderPath_TrashVirtualFolder_ReturnsPathContainingTrash, GetFolderPath_FavoritesVirtualFolder_ReturnsPathContainingFavorites, GetFolderPath_RecentVirtualFolder_ReturnsPathContainingRecent`, `FolderPathPermissionsTests.cs::GetFolderPath_Anonymous_ReturnsUnauthorized` by name | TEST-CONFIRMED [run: PASS] |
| **Subfolders** | | |
| Direct only, empty, count, virtual, 404, deleted | `T/02_Folders/Subfolders/SubfoldersTests.cs::GetSubfolders_FolderWithOnlyFiles_ReturnsEmptyArray, GetSubfolders_Returns10Subfolders, GetSubfolders_ReturnsOnlyDirectSubfolders_NotNested, GetSubfolders_VirtualFolder_Returns200, GetSubfolders_NonExistentFolderId_Returns404, GetSubfolders_DeletedFolder_Returns404, GetSubfolders_ReturnsAllSubfolders_WhenCountExceeds25` | TEST-CONFIRMED [run: PASS] |
| Public room 403; others | `T/02_Folders/Subfolders/SubfoldersPermissionsTests.cs::GetSubfolders_UserWithoutMembership_PublicRoom_Returns403`; 43,56,95,227,265 by name; `SubfoldersTests.cs::GetSubfolders_RoomType_Returns200, GetSubfolders_ArchivedRoom_OwnerReturns200` by name | TEST-CONFIRMED [run: PASS] |
| **Changing a room's cover** | | |
| Answer, twice, idempotent, template, private, 404, archived | `T/03_Rooms/Covers/RoomCoverChangeTests.cs::ChangeCover_ReturnsFullUpdatedRoom, ChangeCover_Twice_LastOneWins, ChangeCover_SamePayloadTwice_IsIdempotent, ChangeCover_RoomTemplate_Applied, ChangeCover_PrivateRoom_Applied, ChangeCover_NonExistentRoom_NotFound, ChangeCover_ArchivedRoom_ForbiddenAndCoverKept` | TEST-CONFIRMED [run: PASS] |
| Colour alone, cover alone, every type, every cover, survive archive, deleted | same file 89,106,213,263,323,375 by name | TEST-CONFIRMED [run: NO-LINK] |
| Too short colour 400, empty colour, empty body | `T/03_Rooms/Covers/RoomCoverValidationTests.cs::ChangeCover_TooShortColor_BadRequest, ChangeCover_EmptyColor_ResetsToDefault, ChangeCover_EmptyBody_LeavesCoverUnchanged`; 49,91 by name | TEST-CONFIRMED [run: PASS] |
| Foreign, invited user, anonymous | `T/03_Rooms/Covers/RoomCoverPermissionsTests.cs::ChangeCover_ForeignRoomWithoutInvitation_Forbidden, ChangeCover_InvitedUser_Forbidden, ChangeCover_Anonymous_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| **Removing a room's logo** | | |
| Removed, no logo, 404, archived, repeated, deleted, restores cover, template and derived room | `T/03_Rooms/Logos/RoomLogoDeleteTests.cs::DeleteLogo_ExistingLogo_Removed, DeleteLogo_RoomHasNoLogo_Accepted, DeleteLogo_NonExistentRoom_NotFound, DeleteLogo_ArchivedRoom_Forbidden, DeleteLogo_RepeatedDelete_ReturnsOkEachTime, DeleteLogo_DeletedRoom_NotFound, DeleteLogo_RestoresPreviousCover, DeleteLogo_TemplateFromRoomWithDeletedLogo_HasNoLogo, DeleteLogo_RoomFromTemplateWithDeletedLogo_HasNoCustomLogo` | TEST-CONFIRMED [run: PASS] |
| Sharing preserved (assertion is on the room id) | same file 360-375 | TEST-CONFIRMED [run: NO-LINK] |
| Foreign, anonymous, invited user, editor | `T/03_Rooms/Logos/RoomLogoDeletePermissionsTests.cs::DeleteLogo_ForeignRoomWithoutInvitation_Forbidden, DeleteLogo_Anonymous_Unauthorized, DeleteLogo_InvitedUser_Forbidden, DeleteLogo_RoomAdminWithEditorAccess_Forbidden` | TEST-CONFIRMED [run: PASS] |
| **Creating a tag in the catalogue** | | |
| Empty, blank, long 400; repeated once; case; recreated; missing/null/non-string | `T/03_Rooms/Tags/RoomTagCreateTests.cs` assertions at 123,142,206,216-223,237-240,264-275; 151-183 per index (BadRequest) | TEST-CONFIRMED [run: PASS] |
| Roles | `T/03_Rooms/Permissions/RoomTagCreatePermissionsTests.cs::CreateTag_AllowedRoles_Created, CreateTag_UserOrGuest_Forbidden, CreateTag_Anonymous_Unauthorized, CreateTag_TerminatedUser_Unauthorized` by name; `Tags::CreateTagAsync` | TEST-CONFIRMED [run: PASS] |
| **Deleting tags from the catalogue** | | |
| Attached, duplicates, unknown, long 400, similar names, reuse | `T/03_Rooms/Tags/RoomCustomTagDeleteTests.cs::DeleteCustomTags_DeletingTagRemovesItFromRoomWhereAttached, DeleteCustomTags_DuplicateNamesInArray_DeletesOnceWithoutError, DeleteCustomTags_DeletingNonExistentTag_IsIdempotent, DeleteCustomTags_VeryLongTagName_BadRequest, DeleteCustomTags_DoesNotDeleteTagsWithSimilarNamesOrPrefixes`; 308 by name | TEST-CONFIRMED [run: PASS] |
| Validation of the body | `T/03_Rooms/Permissions/RoomCustomTagValidationPermissionsTests.cs::DeleteCustomTags_BodyUsesNameInsteadOfNames_BadRequest, DeleteCustomTags_MalformedBody_BadRequest, DeleteCustomTags_BlankNameEntry_BadRequest, DeleteCustomTags_NullNameEntry_BadRequest` | TEST-CONFIRMED [run: PASS] |
| Roles | `T/03_Rooms/Permissions/RoomTagDeletePermissionsTests.cs::DeleteCustomTags_NonAdminRoles_Forbidden, DeleteCustomTags_Anonymous_Unauthorized, DeleteCustomTags_TerminatedUser_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| **Checking whether a tag is used** | | |
| Detached, deleted room, unknown/blank, query decides | `T/03_Rooms/Tags/RoomTagHasLinksTests.cs::HasTagLinks_DetachingTheOnlyLink_ReturnsFalseButTagStaysInCatalog, HasTagLinks_DeletingTheOnlyRoom_GarbageCollectsTagAndReturns404, HasTagLinks_NonExistentOrBlankTagName_Returns404, HasTagLinks_OnPathQueryMismatch_QueryParamDeterminesResult` | TEST-CONFIRMED [run: PASS] |
| Roles | `T/03_Rooms/Permissions/RoomTagDeletePermissionsTests.cs::HasTagLinks_Owner_ReturnsTrue, HasTagLinks_DocSpaceAdmin_ReturnsTrue, HasTagLinks_NonAdminRoles_Forbidden, HasTagLinks_Anonymous_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| **Group members with their access** | | |
| Guest 403 on the file operation | `T/04_Security/Sharing/GroupAndOwnerSharingTests.cs::GetGroupsMembersWithFileSecurity_GuestSharedOnly_Returns403, GetGroupsMembersWithFileSecurity_GuestSharedWithFileAndGroup_Returns403` | TEST-CONFIRMED [run: PASS] |
| Fields, paging, folder operation, empty list | `T/04_Security/Sharing/GroupMembersFolderSecurityTests.cs::GetGroupsMembersWithFolderSecurity_SharedFolder_ReportsGroupAndPersonalAccess, GetGroupsMembersWithFolderSecurity_CountAndStartIndex_ReturnOnePageWithTheFullTotal, GetGroupsMembersWithFolderSecurity_GroupNotSharedWithFolder_ReturnsEmptyList` | TEST-CONFIRMED [run: PASS] |
| **Unlocking a password-protected link** | | |
| `InvalidPassword`, `Ok` | `T/04_Security/RoomShareTests.cs::ExternalLinkWithPassword_CheckInvalidPassword_ReturnsOk` | TEST-CONFIRMED [run: PASS] |
| Attempt limit 403 | `T/04_Security/ExternalSharePasswordLimitTests.cs::ApplyExternalSharePassword_MoreWrongAttemptsThanAllowed_BlocksTheLinkWith403` (sixth wrong attempt and then the right password 403), `ApplyExternalSharePassword_RightPassword_IsNotCountedAsAnAttempt` (right passwords not counted) | TEST-CONFIRMED [run: PASS] |
| Scenario "Attempts that name different addresses": counted together, then 403 with the right password | `T/04_Security/ExternalSharePasswordLimitTests.cs::ApplyExternalSharePassword_WrongAttemptsFromDifferentQueryAddresses_StillBlockTheLink` | TEST-CONFIRMED |

## Differences between the yaml and the server

| Operation | yaml | Server |
|---|---|---|
| `getFolderLinks` | lists 200 and 404 only | Tests assert 403 for a person without room access (`T/02_Folders/Links/FolderLinkListTests.cs::GetFolderLinks_UserWithoutRoomAccess_Returns403, GetFolderLinks_GuestWithoutRoomAccess_Returns403`, by name) |
| `uploadDefaultTemplate` | description: a name with another extension answers 403; the 400 response in the same operation says 400 | 400 (`DT::SetTemplateAsync`) |
| `deleteCustomTags`, `hasTagLinks` | "matched exactly" | Case-insensitive in the tests (`RoomCustomTagDeleteTests.cs::DeleteCustomTags_TagDeletionIsCaseInsensitive`, `RoomTagHasLinksTests.cs::HasTagLinks_LookupIsCaseInsensitive`), on the MySQL stand; PostgreSQL not checked |
| `deleteCustomTags` | empty list is a no-op | Code agrees (`Tags`, `names.Count == 0`), the test accepts 200 or 400 (`RoomCustomTagValidationPermissionsTests.cs::DeleteCustomTags_EmptyNamesArray_KeepsTagsIntact`) |
| `createRoomTag` | no 500 listed | Name outside the BMP answers 500 (`RoomTagCreateTests.cs::CreateRoomTag_NameOutsideBmp_Rejected`) |
| `getEncryptionInfo` | text: a missing file is 403; responses also list 404 for it | Not checked in code |
| `createFilePrimaryExternalLink`, `createFolderPrimaryExternalLink` | documented 404 after revocation | Since `62419af921` the create makes a new link; the 404 entry now reads "does not exist" only, the document and the server agree (FX3 fixed) |

## Left out

None of the owned operations. All 51 operations of `Files / Settings`, `Files / Files`, `Files / Folders`, `Rooms` and
`Files / Sharing` listed in `coverage-absent.txt` are in a requirement. `Files / Third-party integration` was not
owned by this capability. `setDefaultTemplate` on third-party string ids was not described in detail.

## Suspected defects

| # | Where | What the server does | Evidence | Evidence kind |
|---|---|---|---|---|
| FX2 | `startEditFile` | A second person refused a claim is told "This document is being edited by you in another tab" | `T/01_Files/Editing/EditingStartTests.cs::StartEditFile_AlreadyEditingAlone_SecondUserForbidden` asserts that text for another account | pinned by a test; wording judged by reading; bug 86071 |
| FX3 | `createFilePrimaryExternalLink` (and the folder one, same path) | After a revocation the POST answers 404, because create shares the read path; the UI button cannot share the file again. `setFileExternalLink` with `primary` true still works | `T/01_Files/Links/FileLinkPrimaryTests.cs::CreatePrimaryLink_AfterThePrimaryLinkWasRevoked_CreatesItAgain` (Bug 84872), `FSS::GetPrimaryExternalLinkAsync` | FIXED (62419af921): the create request skips the revocation mark, asserted at `FileLinkPrimaryTests.cs::CreatePrimaryLink_AfterThePrimaryLinkWasRevoked_CreatesItAgain` and `FolderLinkPrimarySetTests.cs::CreatePrimaryLink_AfterPrimaryLinkOfFolderIsDeleted_CreatesItAgain` — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| FX4 | `get*PrimaryExternalLink`, `create*PrimaryExternalLink` | NOT A DEFECT (404 or 403 depending on revocation; the caller gets no access either way). The revocation check runs before the sharing right check, so a caller with no access to a revoked entry gets 404 rather than 403, while an unrevoked entry gives 403 | `FSS::GetPrimaryExternalLinkAsync` before `FSS::GetPrimaryExternalLinkAsync` | by code reading for `get*`, unchanged; for `create*` REFUTED since 62419af921 (the create skips the revocation check, so the sharing right check answers 403) |
| FX6 | `setFilesOrder` | Items are applied one at a time with no transaction, so a later item's 403 or 404 leaves earlier items reordered while the caller sees an error | `FSS::SetOrderAsync`; `FilesBulkOrderTests.cs::SetFilesOrder_LaterItemNotFound_LeavesEarlierItemsInPlace` | red test; bug 86385 (observed: 404 for the deleted item, the earlier item already moved) |
| FX7 | `createRoomTag` | NOT A DEFECT (bug 81682: characters outside the BMP are not supported, support needs a database schema change). A name with a character outside the BMP is refused by the database write with 500, not validated as 400 | `T/03_Rooms/Tags/RoomTagCreateTests.cs::CreateRoomTag_NameOutsideBmp_Rejected` (the refusal, 500) | `RoomTagCreateTests.cs::CreateRoomTag_NameOutsideBmp_Rejected` (500, nothing stored; green, run 2026-12-28 on `d32db9a188`) |
| FX8 | `setDefaultTemplate` | A numeric `selectedFile` that is not a 32-bit integer answers 500 (`GetInt32` in `DefaultTemplateSettings.cs::SetTemplateAsync`); STILL OPEN after 09d4de0768..6fb6dfb17a, which only removed the documented 500, so the 500 is now undeclared | `DT::SetTemplateAsync`, yaml `setDefaultTemplate` | FIXED `99da66e1ea`: 400 "Invalid ID: <number>" (`JsonIdNumberRangeTests.cs`, prove-red 2026-11-24) |
| FX9 | `getGroupsMembersWithFolderSecurity`, `getGroupsMembersWithFileSecurity` | `filterValue` with an uppercase letter matches nothing, per the yaml text | yaml `getGroupsMembersWithFolderSecurity`; not read in code | yaml text only; the code matches regardless of case (`SecurityDao.GetGroupMembersWithSecurityAsync`), the description is wrong; bug 86243 |

Stale test comments seen (assertions cited above are unaffected): `DefaultTemplateTests.cs::SetDefaultTemplate_FileExtensionMismatchesSelectedFile_ReturnsBadRequest, UploadDefaultTemplate_PdfFileDeclaredAsDocx_ReturnsBadRequest, UploadDefaultTemplate_DocxFileDeclaredAsXlsx_ReturnsBadRequest, UploadDefaultTemplate_XlsxFileDeclaredAsPptx_ReturnsBadRequest`
say the mismatches answer 403, `DT::SetTemplateAsync, CheckAndCopyFile` raise the 400 exception; `FileLinkPrimaryTests.cs::GetPrimaryLink_UserWithoutAccess_AnotherUsersPrivateFile_Returns403` and
`FolderLinkCreateTests.cs::CreatePrimaryLink_ArchivedRoom_Returns403` say "currently answers 200", while `FSS::GetPrimaryExternalLinkAsync` refuses and commits `021004d5bd` and
`cdddfed875` are titled as fixing bug 81575. Those tests pass (run 2026-11-18): the fix is `021004d5bd`, R4 of `room-role-permissions`.

## Revision 2026-11-14 (`09d4de0768..6fb6dfb17a`)

| Claim | Source | Status |
|---|---|---|
| `displayRecent` no longer documents 403: the yaml now matches "every role down to a guest may change its own value" | `3066a96517`, `0ff3031b59`; `SettingsController.cs` `[HttpPut("displayRecent")]` declares only 200 | CODE-ONLY (the spec text already said so; `DisplayRecentPermissionsTests.cs::DisplayRecent_Anonymous_Unauthorized, DisplayRecent_Owner_CanChangeSetting, DisplayRecent_AnyRole_CanChangeOwnSetting, DisplayRecent_TerminatedUser_Unauthorized` unchanged) |
| `setDefaultTemplate` no longer documents 500 | the same commits | FX8 STILL OPEN (see above) |
| No other status code cited by this spec changed in the range (Files `SettingsController`, `EditorController`, `TagsController`, `FoldersController` links: only documented 500s removed, or a 403/404 added where the spec already states it) | script diff of `[SwaggerResponse]` per action, 09d4de0768 vs 6fb6dfb17a | READ |

