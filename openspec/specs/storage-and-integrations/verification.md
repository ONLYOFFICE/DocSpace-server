# storage-and-integrations — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

Revision 2026-11-14 (09d4de0768..6fb6dfb17a)

> **Revision 2026-11-09 (bb406b409b..6fb013e745).** The new billing suite `web/ASC.Web.Api.Billing.Tests` (SaaS stack, billing, accounting and Docs Connect answered by a WireMock in the test process) covers the Docs Connect rows marked below; they are TEST-CONFIRMED by reading, without a run mark. `BT/` = `web/ASC.Web.Api.Billing.Tests/Tests/DocsCloud/`.


Paths are relative to the repo root (`server/`). `yaml` is `sdk/docspace-api-spec/docspace-backend.yaml`. Aliases:
`TP/` = `products/ASC.Files/Tests/Tests/03_Rooms/ThirdParty/`; `FS/` = `products/ASC.Files/Tests/Tests/07_Settings/Storage/`;
`ST/` = `web/ASC.Web.Api.Tests/Tests/02_Settings/Storage/`; `DC/` = `web/ASC.Web.Api.Tests/Tests/02_Settings/DocsCloud/`;
`OA/` = `web/ASC.Web.Api.Tests/Tests/03_Authentication/ThirdPartyOAuth/`; `TS-TP` =
`../tests/api-tests/src/tests/rooms/thirdparty/thirdparty.permission.spec.ts`; `FC` =
`products/ASC.Files/Server/Api/ThirdpartyController.cs`; `FSS` = `products/ASC.Files/Core/Core/FileStorageService.cs`;
`PAD` = `products/ASC.Files/Core/Core/Thirdparty/ProviderAccountDao.cs`; `TC` =
`products/ASC.Files/Core/Helpers/ThirdpartyConfiguration.cs`; `SC` = `web/ASC.Web.Api/Api/Settings/StorageController.cs`;
`MSC` = `common/ASC.Data.Storage/Migration/MigrateServiceClient.cs`; `DCC` =
`web/ASC.Web.Api/Api/Settings/DocsCloudController.cs`; `PH` = `web/ASC.Web.Api/Core/PaymentHelper.cs`; `TPC` =
`web/ASC.Web.Api/Api/ThirdPartyController.cs`; `BS/` = `web/ASC.Web.Api.Billing.Tests/Tests/Storage/`.


Status: **TEST-CONFIRMED** = a .NET test's assertion was read and states the claim. **CODE-ONLY** = read from the code or
the OpenAPI text, no .NET test; where the TypeScript suite asserts it, `TS-TP:line` is added (only its status line was
read, it is a claim). No test was run for this document: a test-confirmed row says what the test asserts, not that it
passes today. Nextcloud-gated tests (`RequireNextcloud`) run only where the Nextcloud settings are published; the
`integration-test` profile does that. The Docs Connect behind `settings/docscloud` and the billing service are absent
from the test host, so only guards and validation are tested there; the billing suite (`BT/`) answers them from a
WireMock and tests the behaviour. `DocsCloudClient` itself was not read, except `CreateExceptionAsync` and `DocsCloudBadRequestException` for the refused configuration update.

## Requirement rows

| Claim | Source | Status |
|---|---|---|
| **Storage services a portal offers** | | |
| Known names, non-empty name and key | `TP/ThirdPartyProvidersTests.cs::GetAllProviders_Owner_ListsKnownProvidersWithCompleteEntries` | TEST-CONFIRMED [run: PASS] |
| Nextcloud key `WebDav`, oauth false | `TP/ThirdPartyProvidersTests.cs::GetAllProviders_Nextcloud_IsReportedUnderProviderKeyWebDav` | TEST-CONFIRMED [run: PASS] |
| kDrive `requiredConnectionUrl` true | `TP/ThirdPartyKDriveConnectBugTests.cs::GetAllProviders_KDrive_RequiresConnectionUrl` | TEST-CONFIRMED [run: PASS] |
| Configured OAuth service has redirect URL and client id (skips where not configured) | `TP/ThirdPartyProvidersTests.cs::GetAllProviders_OAuthProviders_ExposeRedirectUrlAndClientId` | TEST-CONFIRMED [run: SKIP] |
| All five presets share key `WebDav`; which require the address | `TP/ThirdPartyAccessRefusalTests.cs::GetAllProviders_WebDavPresets_ShareKeyWebDavAndAllButYandexRequireAddress` (kDrive, WebDav, Nextcloud, ownCloud; Yandex is not enabled on the stand, so its entry without an address stays CODE-ONLY, `TC::GetAllProviders`) | TEST-CONFIRMED [run: PASS] |
| **WebDAV family can be left out** | `TP/ThirdPartyProvidersTests.cs::GetAllProviders_ExcludeWebDav_KeepsOnlyOAuthServices, GetAllProviders_ExcludeWebDavFalse_SameAsDefault` | TEST-CONFIRMED [run: PASS] |
| **Provider lists need a signed-in non-guest** | | |
| Anonymous 401 on both | `TP/ThirdPartyProvidersTests.cs::GetAllProviders_Anonymous_Unauthorized, GetCapabilities_Anonymous_Unauthorized` | TEST-CONFIRMED [run: PASS] |
| Guest or switch off: 200 and `[]` | `TP/ThirdPartyAccessRefusalTests.cs::GetAllProviders_Guest_ReturnsEmptyList, GetCapabilities_Guest_ReturnsEmptyList, ProviderLists_ThirdPartySwitchOff_ReturnEmptyListsToOwner` | TEST-CONFIRMED [run: PASS] |
| **Compact list** | | |
| `WebDav` and `kDrive` as first items | `TP/ThirdPartyProvidersTests.cs::GetCapabilities_Owner_ListsWebDavFamilyKeys` | TEST-CONFIRMED [run: PASS] |
| OAuth elements add client id and redirect URL | `TC::GetProviders`; unreachable: no OAuth application is configured on the stand | CODE-ONLY |
| **Connecting a third-party account** | | |
| Credentials checked before the insert | `TP/ThirdPartyAccessRefusalTests.cs::SaveThirdParty_UnreachableWebDavAddress_RefusedAndNothingStored`, `TP/ThirdPartyBackupAccessTests.cs::SaveThirdPartyBackup_DocSpaceAdminUnreachableWebDavAddress_NoBackupAccountStored` (an unreachable WebDAV address is refused and no account is stored) | TEST-CONFIRMED [run: PASS] |
| `providerId` > 0 and listed | `TP/ThirdPartyCredentialIsolationTests.cs::SaveThirdParty_WrongPasswordAfterCorrectConnection_AccessDenied` (arrange assertion), `TP/ThirdPartyCredentialIsolationTests.cs::GetThirdPartyAccounts_ConnectedAccount_HasNoCredentials` | TEST-CONFIRMED [run: PASS] |
| Admin and room admin 200; user and guest 403; anonymous 401 | `TP/ThirdPartyAccessRefusalTests.cs::SaveThirdParty_UserOrGuest_ThrowsForbiddenBeforeContactingService, SaveThirdParty_Anonymous_ThrowsUnauthorized` (user and guest 403 "You don't have enough permission to create", anonymous 401), `TP/ThirdPartyAccessRefusalTests.cs::SaveThirdParty_UnreachableWebDavAddress_RefusedAndNothingStored` (DocSpace admin and room admin pass the access check); the 200 needs a live service and stays CODE-ONLY | TEST-CONFIRMED [run: PASS] (partly) |
| Switch off: 403 (the requirement is in `files-settings`) | `FS/ThirdPartyAccessTests.cs::ChangeAccessToThirdparty_ConnectingThirdPartyStorageFailsWhenDisabled` | TEST-CONFIRMED [run: PASS] |
| Always room storage: the controller sets it, no request field | `FC::SaveThirdParty`; needs a live service | CODE-ONLY |
| **Rejected credentials store nothing** | | |
| Wrong password 403 "Access denied" | `TP/ThirdPartyCredentialIsolationTests.cs::SaveThirdParty_WrongPassword_AccessDenied` | TEST-CONFIRMED [run: PASS] |
| No session carried over; title not saved (bug 83399) | `TP/ThirdPartyCredentialIsolationTests.cs::SaveThirdParty_WrongPasswordAfterCorrectConnection_AccessDenied` | TEST-CONFIRMED [run: PASS] |
| Invalid Box code below 500 (bug 83265) | `TP/ThirdPartyProviderConnectBugTests.cs::SaveThirdParty_BoxWithFakeToken_ShouldReturnControlledError` | TEST-CONFIRMED [run: PASS] |
| **Server address of a new connection** (bug 84672) | `TP/ThirdPartyKDriveConnectBugTests.cs::SaveThirdParty_KDriveWithoutValidUrl_BadRequest` (kDrive only; other WebDAV presets by comment `PAD::ToProviderInfo`) | TEST-CONFIRMED [run: PASS] |
| **Re-authenticating and renaming** | | |
| Rename (bug 83303) | `TP/ThirdPartyProviderConnectBugTests.cs::SaveThirdParty_ReSaveWithExistingProviderId_ShouldRenameAccount` | TEST-CONFIRMED [run: PASS] |
| Another member 403 | `FSS::SaveThirdPartyAsync`; needs a connected account | CODE-ONLY |
| Unknown id 404 | `TP/ThirdPartyAccessRefusalTests.cs::SaveThirdParty_UnknownProviderId_ThrowsNotFound` | TEST-CONFIRMED [run: PASS] |
| Room account keeps its address | `PAD::UpdateRoomProviderInfoAsync`; needs a connected account | CODE-ONLY |
| Account without address not refused for the address | `TP/ThirdPartyKDriveConnectBugTests.cs::SaveThirdParty_ReauthenticateLegacyKDrive_NotRefusedForAddress` | TEST-CONFIRMED [run: PASS] |
| **A member's list** | | |
| No `auth_data` property | `TP/ThirdPartyCredentialIsolationTests.cs::GetThirdPartyAccounts_ConnectedAccount_HasNoCredentials` | TEST-CONFIRMED [run: PASS] |
| Own accounts only, no backup account | `products/ASC.Files/Core/Core/EF/Queries/ProviderAccountQueries.cs::ThirdPartyAccountsByFilterAsync`; needs connected accounts | CODE-ONLY |
| Empty for a user; anonymous 401 | `TP/ThirdPartyAccessRefusalTests.cs::GetThirdPartyAccounts_User_ReturnsEmptyList, GetThirdPartyAccounts_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| **Disconnecting** | | |
| Returned folder id, delete rights check, removal of security, tags and group links | `FC::DeleteThirdParty`, `FSS::DeleteThirdPartyAsync`, `PAD::RemoveProviderInfoAsync`; needs a connected account | CODE-ONLY |
| Unrelated user 403; anonymous 401 | `TP/ThirdPartyAccessRefusalTests.cs::DeleteThirdParty_Anonymous_ThrowsUnauthorized` (anonymous 401); the unrelated user's 403 needs a connected account and stays CODE-ONLY (`FSS::DeleteThirdPartyAsync`) | TEST-CONFIRMED [run: PASS] (partly) |
| Unknown id 404 | `TP/ThirdPartyAccessRefusalTests.cs::DeleteThirdParty_UnknownProviderId_ThrowsNotFound` | TEST-CONFIRMED [run: PASS] |
| Room group still listed (bug 83264) | `TP/ThirdPartyProviderDeletionBugTests.cs::GetRoomGroups_DanglingThirdPartyRoomReference_ShouldNotFail` | TEST-CONFIRMED [run: PASS] |
| **Account behind a room** (bug 83305) | `TP/ThirdPartyProviderDeletionBugTests.cs::DeleteThirdParty_ProviderBehindActiveRoom_ShouldBeRefusedAndKeepRoom` | TEST-CONFIRMED [run: PASS] |
| **Legacy Common section** | `TP/ThirdPartyProvidersTests.cs::GetCommonThirdPartyFolders_NoLegacyConnections_ReturnsEmptyList` | TEST-CONFIRMED [run: PASS] |
| **Backup storage account** | | |
| Admin-only | `TP/ThirdPartyBackupAccessTests.cs::SaveThirdPartyBackup_NotDocSpaceAdmin_ThrowsForbidden, SaveThirdPartyBackup_Anonymous_ThrowsUnauthorized` (room admin, user, guest 403; anonymous 401) | TEST-CONFIRMED [run: PASS] |
| Switch off 403, single account, update path checks credentials | `TP/ThirdPartyBackupAccessTests.cs::SaveThirdPartyBackup_ThirdPartySwitchOff_ThrowsForbidden` (switch off 403); the single account and the update path need a connected account and stay CODE-ONLY (`FSS::SaveThirdPartyBackupAsync`, `PAD::UpdateBackupProviderInfoAsync`) | TEST-CONFIRMED [run: PASS] (partly) |
| **Reading the backup account** | `TP/ThirdPartyBackupAccessTests.cs::GetBackupThirdPartyAccount_NoneConnected_ReturnsNothing` (none connected: empty answer); reading a connected one stays CODE-ONLY (`FSS` `GetBackupThirdPartyAsync`, `FC::GetBackupThirdPartyAccount`) | TEST-CONFIRMED [run: PASS] (partly) |
| **Backup account removes its schedule** | `FC::DeleteThirdParty`; needs a connected backup account | CODE-ONLY |
| **Content of a connected account** | | |
| New file fields | `TP/ThirdPartyFileTests.cs::CreateFile_InThirdPartyFolder_ReturnsThirdPartyFile` | TEST-CONFIRMED [run: PASS] |
| Delete final, then 404 | `TP/ThirdPartyFileTests.cs::DeleteFile_StringId_RemovesFileFromStorage` | TEST-CONFIRMED [run: PASS] |
| Copy from My documents | `TP/ThirdPartyFileTests.cs::CopyBatchItems_FromMyDocumentsToThirdPartyFolder_CopiesFile` | TEST-CONFIRMED [run: PASS] |
| **Connected account out of space** (Nextcloud user with a one-byte quota) | | |
| `createFile` 400 with the exact message | `TP/ThirdPartyStorageQuotaTests.cs::CreateFile_InFullThirdPartyStorage_Returns400WithReadableReason` | TEST-CONFIRMED (not in a recorded run; passed on the branch) |
| `createRoomThirdParty` with `createAsNewFolder` 400, not 403 | `TP/ThirdPartyStorageQuotaTests.cs::CreateRoomAsNewFolder_InFullThirdPartyStorage_Returns400WithReadableReason` | TEST-CONFIRMED (not in a recorded run; passed on the branch) |
| `copyBatchItems` finishes with the message as `error` | `TP/ThirdPartyStorageQuotaTests.cs::CopyBatchItems_IntoFullThirdPartyStorage_ReportsReadableReason` | TEST-CONFIRMED (not in a recorded run; passed on the branch) |
| Chunk handler `success` false with the message | `TP/ThirdPartyStorageQuotaTests.cs::ChunkedUpload_IntoFullThirdPartyStorage_ReportsReadableReason` | TEST-CONFIRMED (not in a recorded run; passed on the branch) |
| Box, Dropbox, Google Drive and OneDrive answers read as out of space | `common/Tests/ASC.Core.Common.Tests/ThirdPartyStorageQuotaDecisionTests.cs::IsDropboxError_ReadsTheSpaceReasonOfEachWriteRoute, IsGoogleDrive_MatchesTheQuotaReasonOnly, IsGoogleDrive_ErrorWithoutDetails_IsNotOutOfSpace, IsGoogleDriveResponse_ReadsTheReasonFromTheBody, IsOneDrive_MatchesTheQuotaCodeOr507, IsOneDrive_QuotaCodeOfAnInnerError_IsOutOfSpace, IsOneDriveResponse_ReadsThe507OrTheCodeOfTheBody, IsBox_MatchesTheStorageLimitCode, IsWebDav_Matches507Only` (the stand mints no OAuth tokens, so only the decisions are tested) | TEST-CONFIRMED (unit) |
| A later item failing otherwise keeps the message | `common/Tests/ASC.Core.Common.Tests/ThirdPartyStorageQuotaDecisionTests.cs::KeepReason_OutOfSpaceRefusalStaysOverLaterErrors, OperationError_OutOfSpaceRefusalWinsOverLaterItemsAndTheOtherPart` (the decision); the wiring into move, copy and duplicate is read from the code only: the stand makes no later item fail for another reason | TEST-CONFIRMED (unit), wiring CODE-ONLY |
| Cancelled after a refusal for space: the cancellation in `error` | `common/Tests/ASC.Core.Common.Tests/ThirdPartyStorageQuotaDecisionTests.cs::OperationError_CancellationWinsOverAnOutOfSpaceRefusal` (the decision); the wiring through the token of the operation is read from the code only | TEST-CONFIRMED (unit), wiring CODE-ONLY |
| SharePoint keeps its own answer | `products/ASC.Files/Core/Core/Thirdparty/SharePoint/` has no translation of the refusal | CODE-ONLY |
| **Recent section** (bug 84528) | | |
| Removal | `TP/ThirdPartyRecentDeleteTests.cs::DeleteRecent_ThirdPartyFile_RemovesFileFromRecent` | TEST-CONFIRMED [run: PASS] |
| Missing from the service | `TP/ThirdPartyRecentDeleteTests.cs::DeleteRecent_ThirdPartyFileMissingFromStorage_Succeeds` | TEST-CONFIRMED [run: PASS] |
| `openEditFile` not failing | `TP/ThirdPartyRecentMissingFileTests.cs::OpenEditFile_RecentHoldsThirdPartyFileMissingFromStorage_OpensDocument` | TEST-CONFIRMED [run: PASS] |
| **OAuth consent URL** | | |
| Owner and user 200 with the consent address; anonymous 401 | `OA/ThirdPartyOAuthGetCodeTests.cs::GetThirdPartyCode_OwnerGoogle_ReturnsConsentUrl`, `OA/ThirdPartyOAuthGetCodePermissionsTests.cs::GetThirdPartyCode_User_ReturnsConsentUrl, GetThirdPartyCode_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Other provider 200 no URL; out of range 400 | `OA/ThirdPartyOAuthGetCodeTests.cs::GetThirdPartyCode_OwnerProviderWithoutUrl_ReturnsNoUrl, GetThirdPartyCode_OwnerOutOfRangeProvider_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |
| `desktop` state | `OA/ThirdPartyOAuthGetCodeTests.cs::GetThirdPartyCode_OwnerDesktop_CopiesQueryStringIntoCallbackState` | TEST-CONFIRMED [run: PASS] |
| The seven providers | `OA/ThirdPartyOAuthProvidersTests.cs::GetThirdPartyCode_SupportedProvider_ReturnsConsentUrlOfThatService` (Google, Dropbox, Box, OneDrive: URL on the service's host); `OA/ThirdPartyOAuthProvidersTests.cs::GetThirdPartyCode_SupportedProviderWithoutOAuthApplication_DoesNotFailWithServerError` Docusign, Wordpress, Github, which the stand does not register, answered 500 before `488d081cbc` and now 200 without a URL (SI11; `ThirdPartyOAuthUnregisteredProviderTests.cs`, prove-red 2026-11-24) | TEST-CONFIRMED [run: PASS] (4 of 7 PASS) |
| **Access to the storage settings** | | |
| Anonymous 401 on all six | `ST/StoragePermissionsTests.cs::InstallationGatedEndpoint_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Hosted portal 403 for the owner | `BS/HostedStorageTests.cs::GetAllStorages_HostedOwner_ThrowsAccessDenied, GetAllCdnStorages_HostedOwner_ThrowsAccessDenied, UpdateStorage_HostedOwner_ThrowsAccessDeniedBeforeModuleCheck` (`getAllStorages`, `getAllCdnStorages`, `updateStorage` before the module check) | TEST-CONFIRMED [run: PASS] |
| A user 403 on the six operations | `ST/StorageAccessTests.cs::StorageSettingsEndpoint_User_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| **Data storages** | | |
| Owner gets a list (non-null only) | `ST/StorageReadTests.cs::GetAllStorages_Owner_ReturnsStorages` | TEST-CONFIRMED [run: PASS] |
| Fields and meaning of no `current` entry | `ST/StorageAccessTests.cs::GetAllStorages_FreshPortal_EveryEntryNamedAndNoneCurrent` (id, title, properties on every entry; none current on a fresh portal) | TEST-CONFIRMED [run: PASS] |
| **Switching the data storage** | | |
| Not configured 400 | `ST/StorageUpdateTests.cs::UpdateStorage_UnconfiguredModule_ThrowsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Empty body 400, both routes | `ST/StorageUpdateTests.cs::UpdateStorage_EmptyBody_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |
| A module name that names no storage 400, both routes | `ST/StorageAccessTests.cs::UpdateStorage_ModuleNamingNoStorage_ThrowsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Same module no-op; other: Migrating and request published | `SC::UpdateStorage`, `SC::StartMigrateAsync`; unreachable: no module is configured on the stand, and switching is installation-wide | CODE-ONLY |
| **Returning to built-in storage** | `SC::ResetStorageToDefault`; deliberately not called (it switches the storage) | CODE-ONLY |
| **Migration progress** | | |
| User 403, anonymous 401 | `ST/StoragePermissionsTests.cs::GetStorageProgress_User_ThrowsAccessDenied, GetStorageProgress_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Hosted -1; lapsed portals allowed | `BS/HostedStorageTests.cs::GetStorageProgress_HostedOwner_ReturnsMinusOne` (-1 on the SaaS stack); lapsed portals stay CODE-ONLY (`SC::GetStorageProgress`) | TEST-CONFIRMED [run: PASS] (partly) |
| Server installation, no migration remembered: owner 500 (SI3) | `ST/StorageAccessTests.cs::GetStorageProgress_OwnerNoMigrationStarted_DoesNotFail` | TEST-CONFIRMED [run: FAIL-BUG] (bug 86231) |
| **CDN storages** | `ST/StorageReadTests.cs::GetAllCdnStorages_Owner_ReturnsStorages`; `SC::GetAllCdnStorages` | TEST-CONFIRMED [run: PASS] |
| **Selecting a CDN** | | |
| Not configured 400 | `ST/StorageUpdateTests.cs::UpdateCdnStorage_UnconfiguredModule_ThrowsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Empty body 400 | `ST/StorageUpdateTests.cs::UpdateStorage_EmptyBody_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Same module no-op; publish | `SC::UpdateCdnStorage`, `MSC::UploadCdnAsync`; unreachable: no module is configured, and switching the CDN is installation-wide | CODE-ONLY |
| **Clearing CDN** | `SC::ResetCdnToDefault`; not called successfully (installation-wide); the user's 403 is in `ST/StorageAccessTests.cs::StorageSettingsEndpoint_User_ThrowsAccessDenied` | CODE-ONLY |
| **Amazon S3 regions** | `ST/StorageReadTests.cs::GetAmazonS3Regions_Owner_ReturnsCompiledInRegions`; `ST/StoragePermissionsTests.cs::GetAmazonS3Regions_User_ReturnsRegions, GetAmazonS3Regions_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| **Starting storage encryption** | `ST/EncryptionAccessTests.cs::StartStorageEncryption_NonAdministrator_ThrowsAccessDenied, StartStorageEncryption_Anonymous_ThrowsUnauthorized` (room admin, user, guest 403; anonymous 401), `BS/HostedStorageTests.cs::StartStorageEncryption_HostedOwner_ThrowsAccessDenied` (hosted owner 403); a start by an administrator is never called (it encrypts every portal) | TEST-CONFIRMED [run: PASS] (refusals only) |
| **What a started encryption does** | `SC::StartEncryptionAsync`; never started (installation-wide) | CODE-ONLY |
| **Reading the encryption settings** | | |
| Owner: empty `password` | `ST/EncryptionSettingsGetTests.cs::GetStorageEncryptionSettings_Owner_PasswordIsEmpty` | TEST-CONFIRMED [run: PASS] |
| Any failure answers 200 empty | `ST/EncryptionAccessTests.cs::GetStorageEncryptionSettings_User_ThrowsAccessDenied` (a user gets 200 with an empty body; the test asserts 403, SI10) | TEST-CONFIRMED [run: FAIL-BUG] |
| **Encryption progress** | `ST/EncryptionAccessTests.cs::GetStorageEncryptionProgress_OwnerNoRunInFlight_ReturnsNothing` (owner, no run: empty), `BS/HostedStorageTests.cs::GetStorageEncryptionProgress_HostedOwner_ThrowsUnsupportedMediaType` (hosted: 415) | TEST-CONFIRMED [run: PASS] |
| **Access to Docs Connect tenant operations** | | |
| 403 "Access denied" for the three roles, 401 anonymous | `DC/DocsCloudTrialPermissionsTests.cs::StartDocsCloudTrial_NonAdminMember_ThrowsAccessDenied, StartDocsCloudTrial_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudTenantGetPermissionsTests.cs::GetTenant_NonAdminMember_ThrowsAccessDenied, GetTenant_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudTenantInfoPermissionsTests.cs::GetTenantInfo_NonAdminMember_ThrowsAccessDenied, GetTenantInfo_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudTenantConfigGetPermissionsTests.cs::GetTenantConfig_NonAdminMember_ThrowsAccessDenied, GetTenantConfig_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudTenantConfigUpdatePermissionsTests.cs::UpdateTenantConfig_NonAdminMember_ThrowsAccessDenied, UpdateTenantConfig_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudTenantQuotaPermissionsTests.cs::GetTenantQuota_NonAdminMember_ThrowsAccessDenied, GetTenantQuota_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudQuotaReportCreatePermissionsTests.cs::CreateTenantQuotaReport_NonAdminMember_ThrowsAccessDenied, CreateTenantQuotaReport_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudQuotaReportGetPermissionsTests.cs::GetTenantQuotaReport_NonAdminMember_ThrowsAccessDenied, GetTenantQuotaReport_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudQuotaReportTerminatePermissionsTests.cs::TerminateTenantQuotaReport_NonAdminMember_ThrowsAccessDenied, TerminateTenantQuotaReport_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudTenantUsagePermissionsTests.cs::GetTenantUsage_NonAdminMember_ThrowsAccessDenied, GetTenantUsage_Anonymous_ThrowsUnauthorized`; assertions in `DC/DocsCloudTestBase.cs` | TEST-CONFIRMED [run: PASS] |
| **Docs Connect trial** | `BT/DocsCloudTrialTests.cs::StartDocsCloudTrial_PortalPaysForDocsCloud_ThrowsQuotaAlreadySet` (a portal paying for Docs Connect: 400 "Quota is already set"); `BT/GracePeriod/GracePeriodPaymentsTests.cs::StartDocsCloudTrial_GraceWithSepa_GrantsTheTrial, StartDocsCloudTrial_GraceWithCard_ThrowsPaymentRequiredWithoutAskingBilling` (grace period: granted with SEPA, 402 "Tariff is not paid" with a card and billing not asked); the tenant read and the CSP change stay CODE-ONLY (`DCC::StartDocsCloudTrial`, `DCC::ReadTrialTenantAsync`) | TEST-CONFIRMED [run: PASS] (partly), TEST-CONFIRMED (the grace period) |
| Unreadable billing answer gives false and clears the caches | `common/Tests/ASC.Core.Common.Tests/TariffServiceDocsCloudTrialTests.cs::GetDocsCloudTrial_AnswerUnreadable_ClearsTheCachedTariff` (unit test) | TEST-CONFIRMED [run: PASS] |
| **Moving to Dev Pack** | | |
| Anonymous 401 | `DC/DocsCloudCalculateDevPackPermissionsTests.cs::CalculateDevPack_Anonymous_ThrowsUnauthorized`, `DC/DocsCloudSwitchToDevPackPermissionsTests.cs::SwitchToDevPack_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| No billing service 403 for every signed-in caller | `DC/DocsCloudDevPackUnconfiguredTests.cs::DevPack_OwnerWithoutBillingService_ThrowsTariffServiceNotConfigured` (owner, both operations, 403 "Tariff service is not configured"); other roles by `PH::EnsureCustomerAndAdminRightsAsync` | TEST-CONFIRMED [run: PASS] |
| Preconditions and minimum: a restricted tariff 402 "Tariff is not paid" (a grace period with a card; with SEPA the switch is priced), no subscription 400 "DocsCloud subscription is not active"; below the minimum 400 "Invalid quantity", no billing call | `BT/DocsCloudDevPackTests.cs::CalculateDevPack_NoDocsCloudSubscription_ThrowsBadRequest, CalculateDevPack_FewerSeatsThanTheMinimum_ThrowsBadRequest`; `BT/GracePeriod/GracePeriodPaymentsTests.cs::CalculateDevPack_GraceWithSepa_ReturnsTheSwitchBillingCalculates, CalculateDevPack_GraceWithCard_ThrowsPaymentRequiredWithoutAskingBilling` (`calculateDevPack` in a grace period); `DCC::PrepareSwitchAsync` (`PrepareSwitchAsync`) | TEST-CONFIRMED [run: PASS], TEST-CONFIRMED (the grace period) |
| Calculate and switch send the product ids and quantity to billing | `BT/DocsCloudDevPackTests.cs::CalculateDevPack_DocsCloudSubscriber_ReturnsTheSwitchBillingCalculates, CalculateDevPack_NoDocsCloudSubscription_ThrowsBadRequest, CalculateDevPack_FewerSeatsThanTheMinimum_ThrowsBadRequest, SwitchToDevPack_DocsCloudSubscriber_AsksBillingToSwitchTheSubscription` | TEST-CONFIRMED [run: PASS] |
| A DocSpace admin who is not the owner may calculate and switch | `BT/DocsCloudDevPackTests.cs::CalculateDevPack_DocSpaceAdministratorWhoIsNotTheOwner_ReturnsTheSwitch, SwitchToDevPack_DocSpaceAdministratorWhoIsNotTheOwner_SwitchesTheSubscription` | TEST-CONFIRMED [run: PASS] |
| Non-administrators 403 "Access denied", nothing charged | `BT/DocsCloudDevPackTests.cs::CalculateDevPack_NotAnAdministrator_ThrowsForbidden, SwitchToDevPack_NotAnAdministrator_ThrowsForbiddenWithoutCharging` | TEST-CONFIRMED [run: PASS] |
| Serialized switches | `DCC::SwitchToDevPack`; not done: needs concurrent calls against the billing stub | CODE-ONLY |
| **Reading the tenant** | `DCC::GetTenant`, `DCC::GetTenantInfo`, `DCC::GetTenantConfig`, `DCC::GetTenantQuota`, `DCC::GetTenantUsage`, yaml | |
| `getTenant` asked for the portal; null when never activated | `BT/DocsCloudTenantTests.cs::GetTenant_ActivatedTenant_ReturnsItAskedForThePortal, GetTenant_NeverActivated_ReturnsNothing` | TEST-CONFIRMED [run: PASS] |
| Trial licence shown; not trial once the portal pays; `getTenantInfo` without a tenant 400 "DocsCloud resource not found" | `BT/DocsCloudTenantTests.cs::GetTenantInfo_TrialLicense_IsShownAsTrial, GetTenantInfo_TrialLicenseOfAPortalPayingForDocsCloud_IsNotShownAsTrial, GetTenantInfo_NeverActivated_ThrowsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Tenant quota: editors and viewers of the period | `BT/DocsCloudTenantTests.cs::GetTenantQuota_ReturnsTheEditorsAndViewersOfThePeriod` | TEST-CONFIRMED [run: PASS] |
| `refresh=true` and the cache times | `DCC` only; not done | CODE-ONLY |
| **Updating the configuration** | | |
| 256 characters 400 naming the field (bug 83327) | `DC/DocsCloudTenantConfigValidationTests.cs::UpdateTenantConfig_TenantNameTooLong_ReturnsBadRequest, UpdateTenantConfig_SecuritySecretTooLong_ReturnsBadRequest, UpdateTenantConfig_SecurityHeaderTooLong_ReturnsBadRequest, UpdateTenantConfig_IpFilterAddressTooLong_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |
| 9999999999 gives 400 (bug 83326) | `DC/DocsCloudTenantConfigValidationTests.cs::UpdateTenantConfig_FileSizeLimitAboveInt32Range_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Converter limit below 1 gives 400 naming the field (bug 71310) | `DC/DocsCloudTenantConfigValidationTests.cs::UpdateTenantConfig_ConverterLimitBelowOne_ReturnsBadRequest` | TEST-CONFIRMED |
| Update refused with a `text/plain` reason gives 400 with it, at most its first 512 characters (bug 71310) | `BT/DocsCloudTenantTests.cs::UpdateTenantConfig_ConverterLimitDocsCloudRefuses_ReturnsBadRequestWithItsReason`; `common/Tests/ASC.Core.Common.Tests/DocsCloudClientTests.cs::UpdateTenantConfig_RefusedByDocsCloud_IsReportedAsBadRequest, UpdateTenantConfig_RefusedWithLongAnswer_ShowsItsFirst512Characters` (unit tests: the client against an HTTP stub, its exception through the real `CustomExceptionHandler`) | TEST-CONFIRMED |
| Update refused without a plain-text reason gives 400 without it and a warning whose exception holds the body (bug 71310) | `common/Tests/ASC.Core.Common.Tests/DocsCloudClientTests.cs::UpdateTenantConfig_RefusedWithoutPlainTextReason_IsReportedWithoutTheAnswer, UpdateTenantConfig_RefusedWithAnswerOfAnotherContentType_IsReportedWithoutTheAnswer, UpdateTenantConfig_RefusedWithoutPlainTextReason_LogsTheAnswerAsAWarning` (unit tests, as above) | TEST-CONFIRMED |
| **Converter limits** | | |
| Five limits of 1 or more reach Docs Connect alone and come back in the answer and the next read (bug 71310) | `BT/DocsCloudTenantTests.cs::UpdateTenantConfig_ConverterLimits_ReachDocsCloudAndComeBack` | TEST-CONFIRMED |
| A limit left out of a sent section is not sent | `common/Tests/ASC.Core.Common.Tests/DocsCloudClientTests.cs::UpdateTenantConfig_SendsOnlyTheConverterLimitsThatAreSet` (unit test) | TEST-CONFIRMED |
| Docs Connect replaces the stored section with the one it receives, keeps it when the request has none, and clears every limit for an empty one | not done: behaviour of Docs Connect, observed on its development stand on 2026-12-22; the stub of the billing suite stores the body it is sent | CODE-ONLY |
| No `converter` in the request when the update has none, an empty one when it has an empty one | `BT/DocsCloudTenantTests.cs::UpdateTenantConfig_ConverterLeftOutOrEmpty_ReachesDocsCloudThatWay`; `common/Tests/ASC.Core.Common.Tests/DocsCloudClientTests.cs::UpdateTenantConfig_WithoutConverterOrWithAnEmptyOne_SendsItThatWay` (unit test of the client) | TEST-CONFIRMED |
| `converter` null in the read while no limit was ever sent | `common/Tests/ASC.Core.Common.Tests/DocsCloudClientTests.cs::GetTenantConfig_ConverterNeverSet_IsNull` (unit test of the client; that the response DTO keeps the null is read from its mapper) | TEST-CONFIRMED |
| Valid update answered with the stored configuration; the next read sees it | `BT/DocsCloudTenantTests.cs::UpdateTenantConfig_ChangesTheConfigTheNextReadReturns` | TEST-CONFIRMED [run: PASS] |
| Audit entry | `PH::UpdateTenantConfigAsync`; not done: the billing suite has no audit reader | CODE-ONLY |
| **Quota report** | | |
| Start, owner and admin | `DC/DocsCloudQuotaReportCreateTests.cs::CreateTenantQuotaReport_Owner_StartsReport, CreateTenantQuotaReport_DocSpaceAdmin_StartsReport` | TEST-CONFIRMED [run: PASS] |
| Cancel, owner and admin | `DC/DocsCloudQuotaReportTerminateTests.cs::TerminateTenantQuotaReport_Owner_TerminatesReport, TerminateTenantQuotaReport_DocSpaceAdmin_TerminatesReport` | TEST-CONFIRMED [run: PASS] |
| Own job only; no tenant check at start | `DC/DocsCloudQuotaReportOwnershipTests.cs::GetTenantQuotaReport_JobOfAnotherAdministrator_ReturnsNothing` (another admin reads none, the starter reads the job); the start without a Docs Connect tenant by `DC/DocsCloudQuotaReportCreateTests.cs::CreateTenantQuotaReport_Owner_StartsReport` | TEST-CONFIRMED [run: PASS] |

## Differences between the yaml and the server

| Operation | Yaml says | Server does | Evidence |
|---|---|---|---|
| `getThirdPartyAccounts` | `auth_data` comes back empty | the property is absent | `TP/ThirdPartyCredentialIsolationTests.cs::GetThirdPartyAccounts_ConnectedAccount_HasNoCredentials` |
| `updateStorage`, `resetStorageToDefault` | "starts an asynchronous migration" | publishes a request nothing in this repository consumes (SI1) | LSP references, `MSC::MigrateAsync` |
| `updateCdnStorage` | "saved"; upload "handed to the storage service" | not saved, and no consumer (SI2) | `SC::UpdateCdnStorage`, `MSC::UploadCdnAsync` |
| `getStorageProgress` | "the call fails" for an unknown migration | yes, by a null dereference: 500 (SI3) | `MSC::GetProgress`, `MSC` `ServiceClientListener.GetProgress` |
| `startStorageEncryption` | declares 402 "pricing plan does not include" | no code path answers 402 in the action | `SC::StartStorageEncryption, StartEncryptionAsync` |
| `startStorageEncryption` | 403 only for rights | on a hosted portal the answer is 403 before the rights check | `SC::StartEncryptionAsync` |
| `getAllProviders` vs `getCapabilities` | "take `providerKey` from providers" | kDrive and Yandex have key `WebDav` there, own keys in capabilities (SI5) | `TC::GetAllProviders`, `TP/ThirdPartyKDriveConnectBugTests.cs` |
| `getThirdPartyCode` | any other value 200, no URL | a value outside the enumeration is 400 | `OA/ThirdPartyOAuthGetCodeTests.cs::GetThirdPartyCode_OwnerOutOfRangeProvider_ReturnsBadRequest` |

## Left out

| Item | Why |
|---|---|
| `getAllBackupStorages` | owned by `backup-and-restore` |
| Permission switch `changeAccessToThirdparty` | `files-settings` |
| `createRoomThirdParty` and room errors (`TP/ThirdPartyRoomTests.cs`, `TP/ThirdPartyRoomCreationBugTests.cs`, `TP/ThirdPartyPrivateRoomTests.cs`) | `room-types`, `private-rooms` |
| File and folder tests beyond the three scenarios (`TP/ThirdPartyFolderTests.cs`, rename, upload, move; `products/ASC.Files/Tests/Tests/06_Operations/Move/ThirdPartyMoveBugTests.cs`) | same ordinary operations as `file-operations` |
| How encryption runs inside (password, workers, order of files) | the brief limits this to the API |
| Wordpress operations in `FC` and `GetThirdPartyProviderCode` | hidden from the OpenAPI document |

No operation of the owned tags is left out: all 31 are named in a requirement.

## Suspected defects

| # | Where | What the server does | Evidence | Evidence kind |
|---|---|---|---|---|
| SI1 | `updateStorage`, `resetStorageToDefault` | Puts the portal into Migrating and publishes a request no code in this repository subscribes to. The only code that moves data and restores Active has no caller. The portal looks stuck in Migrating and the settings are never saved. | `SC::StartMigrateAsync`; LSP `findReferences` on the message type: only the class and the publishing client (`MSC::ServiceClient, CacheMigrationNotify, MigrateAsync, StopMigrateAsync`); on `StorageUploader.StartAsync`: declaration only. A consumer outside this repository cannot be excluded. | red by code reading; bug 86231 |
| SI2 | `updateCdnStorage` | Answers with the new `module` and `props`, but the action never saves them, the message omits `props`, and nothing subscribes to the message. | `SC::UpdateCdnStorage`; `MSC::UploadCdnAsync`; LSP references on the message type | red by code reading; bug 86231 |
| SI3 | `getStorageProgress` on a server installation | With no migration remembered the cache returns null and the value is dereferenced: 500. With SI1 no progress is ever published, so this is every call. | `MSC::GetProgress`; `ST/StorageAccessTests.cs::GetStorageProgress_OwnerNoMigrationStarted_DoesNotFail` | red test — red test, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`); bug 86231 |
| SI4 | Migration operation, if it were started | On failure the task is marked failed but the portal status stays Migrating. | `common/ASC.Data.Storage/StorageUploader.cs::DoJob` | red by code reading; bug 86231 |
| SI5 | `getAllProviders` Yandex entry | NOT A DEFECT (bug 61709: Yandex is not enabled in the default configuration, so the list does not offer it; an installation that enables the `yandex` key still gets this entry, `TC::GetAllProviders`). Key `WebDav` without `requiredConnectionUrl`, while a WebDAV connection without an address is refused. A client following the document cannot connect Yandex that way. The refusal itself was read only as a comment. | `TC::GetAllProviders`; `PAD::ToProviderInfo` comment | red by code reading; bug 61709 |
| SI7 | `updateStorage`, `updateCdnStorage` | `props` is not required, but is read unconditionally: a configured module with no `props` gives a null dereference, 500 instead of 400. | `SC::UpdateStorage`, `SC::UpdateCdnStorage`; `web/ASC.Web.Api/ApiModels/RequestsDto/StorageRequestsDto.cs::Props` | red by code reading; bug 86231 |
| SI8 | `saveThirdPartyBackup` second call | The new title is stored without the invalid-character cleaning a new account gets. | `PAD::UpdateBackupProviderInfoAsync` vs `FSS::SaveThirdPartyBackupAsync`; `ThirdPartyBackupTitleTests.cs::SaveThirdPartyBackup_ReSaveWithInvalidChars_StoresCleanedTitle` | red by code reading; bug 86402 (observed: the first save stores "Autotest Backup_<guid>_", a re-save keeps "Autotest Backup:<guid>?") |
| SI9 | `startStorageEncryption` | A running backup is reported by a bare exception: 500 with no message, though the condition is an expected one. STILL OPEN after 09d4de0768..6fb6dfb17a: `StorageController.cs::StartEncryptionAsync` still throws `new Exception()`; the range only removed the documented 500, so it is now undeclared. | `SC::StartEncryptionAsync` | FIXED `488d081cbc`: 409 "A backup of one of the portals is still running" (commit read, not run: a race on the stand would encrypt the installation) |
| SI10 | `getStorageEncryptionSettings` | Catches every exception, so missing rights, a hosted portal and real failures all look like 200 with an empty body. The yaml documents this. | `SC::GetStorageEncryptionSettings`; `ST/EncryptionAccessTests.cs::GetStorageEncryptionSettings_User_ThrowsAccessDenied` | red test — red test, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`); bug 86091 |
| SI11 | `getThirdPartyCode` for Docusign, Wordpress, Github | On an installation without their OAuth application the consent URL is not built: a null dereference (Wordpress, Github) or an unparsable address (Docusign) answers 500, where a provider outside the seven answers 200 without a URL. It may depend on configuration, but the failure is unhandled. | `OA/ThirdPartyOAuthProvidersTests.cs::GetThirdPartyCode_SupportedProviderWithoutOAuthApplication_DoesNotFailWithServerError`; `TPC::GetThirdPartyCode` | FIXED `488d081cbc`: 200 with no URL (`web/ASC.Web.Api.Tests/Tests/03_Authentication/ThirdPartyOAuth/ThirdPartyOAuthUnregisteredProviderTests.cs`, prove-red 2026-11-24) |

## Not verified

- Apart from the 2026-11-10 run, no test was run for this document; bug-numbered tests were read, not executed.
- Re-saving an account of another section through `saveThirdParty`, which passes room storage as the folder type (`FSS::SaveThirdPartyAsync`, `PAD::UpdateProviderInfoAsync` unread).
- Whether a second DocSpace admin can read the backup folder: if not, `getBackupThirdPartyAccount` answers empty and `saveThirdPartyBackup` would create a second account (`FSS::SaveThirdPartyBackupAsync`), and later `SingleOrDefault` calls would fail.
- `DocsCloudClient` itself and its cache times; the 400 without a tenant is now asserted by `BT/DocsCloudTenantTests.cs::GetTenantInfo_NeverActivated_ThrowsBadRequest`.
- Rows that need a connected account were left out of the 2026-11-10 run on purpose, although the `integration-test` profile starts a Nextcloud container: another member's 403, the room storage flag, the address kept on re-saving, the list filter, the disconnect details and the backup account's update path.
- The serialized Dev Pack switches, the `refresh=true` cache times and the audit entry of a configuration update.

## Revision 2026-11-14 (`09d4de0768..6fb6dfb17a`)

| Claim | Source | Status |
|---|---|---|
| Documented 500 removed from `saveThirdParty` (`POST files/thirdparty`), `saveThirdPartyBackup` (`POST files/thirdparty/backup`) and `startStorageEncryption`; no other code of these operations changed | `fcd31cbadf`, `0ff3031b59`, `c096f23fa9`; per-action `[SwaggerResponse]` diff | READ; the spec kept "500 while a portal's backup runs" while the code answered it; since `488d081cbc` it is 409 (SI9) |
| No behaviour of third-party storage, storage modules or encryption changed in the range | `git log 09d4de0768..6fb6dfb17a` on the controllers: description commits only | READ |

