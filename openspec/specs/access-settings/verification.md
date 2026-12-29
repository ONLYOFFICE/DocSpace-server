# access-settings — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

> Revision 2026-11-14 (09d4de0768..6fb6dfb17a): the yaml now documents 403 for `tfaAppGenerateSetupCode` and 401/403 for `saveMobilePhone`, so both difference rows are gone; `getIsAuthentificated` specified.

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

Revision 2026-11-09 (bb406b409b..6fb013e745)


Every requirement of `spec.md` with where it was checked. Paths are relative to the repo root (`server/`). `yaml` is
`sdk/docspace-api-spec/docspace-backend.yaml`. Code: `Sec` = `web/ASC.Web.Api/Api/Settings/SecurityController.cs`,
`Ip` = `web/ASC.Web.Api/Api/Settings/IpRestrictionsController.cs`, `Tfa` = `web/ASC.Web.Api/Api/Settings/TfaappController.cs`,
`Sso` = `web/ASC.Web.Api/Api/Settings/SsoController.cs`, `Set` = `web/ASC.Web.Api/Api/Settings/SettingsController.cs`,
`Auth` = `web/ASC.Web.Api/Api/AuthenticationController.cs`, `User` = `products/ASC.People/Server/Api/UserController.cs`,
`Wrap` = `common/ASC.Api.Core/Middleware/ResponseWrapper.cs`. Tests: `S/` = `web/ASC.Web.Api.Tests/Tests/02_Settings/`,
`A/` = `web/ASC.Web.Api.Tests/Tests/03_Authentication/`, `P/` = `products/ASC.People/Tests/Tests/05_Password/`,
`B/` = `web/ASC.Web.Api.Billing.Tests/Tests/` (SaaS stack, profile `integration-test-billing`, portal on the free plan).

No test was run for this document. **TEST-CONFIRMED** means a test asserts the claim, not that it was seen passing;
**CODE-ONLY** means read from code or the yaml. Assertions were read from a dump of every assertion line of those folders,
and from the method body where a row needed the request; test line numbers point at the test method.

## Requirement rows

| Claim | Source | Status |
|---|---|---|
| **Reading module access** | | |
| 200 for owner, user; empty list with no ids on this build | `S/Security/WebItemSecurityReadTests.cs::GetWebItemSettingsSecurityInfo_Owner_NoIds_ReturnsEmptyList, GetWebItemSettingsSecurityInfo_User_CanRead` | TEST-CONFIRMED [run: PASS] |
| Unknown id reads disabled | `S/Security/WebItemSecurityReadTests.cs::GetWebItemSettingsSecurityInfo_UnknownId_DefaultsToDisabled` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401; malformed id 400 (bug 83186) | `S/Security/WebItemSecurityReadTests.cs::GetWebItemSettingsSecurityInfo_Anonymous_ThrowsUnauthorized, GetWebItemSettingsSecurityInfo_MalformedId_ThrowsValidationError` | TEST-CONFIRMED [run: PASS] |
| `users` filtered by what the caller may view (bugs 83192, 83193) | `S/Security/WebItemSecurityReadTests.cs::GetWebItemSettingsSecurityInfo_Guest_DoesNotSeeSubjectProfile, GetWebItemSettingsSecurityInfo_User_DoesNotSeeSubjectProfile`; `Sec::GetWebItemSettingsSecurityInfo` | TEST-CONFIRMED [run: PASS] |
| Absent `ids` = all registered modules | `Sec::GetWebItemSettingsSecurityInfo`. Unreachable: this build registers no module in `WebItemManager`, so "all" is the empty list the row above already asserts | CODE-ONLY |
| **Checking a module and listing enabled modules** | | |
| Unknown id false; user may call | `S/Security/WebItemSecurityReadTests.cs::GetWebItemSecurityInfo_UnknownId_ReturnsFalse, GetWebItemSecurityInfo_User_CanCheckAvailability` | TEST-CONFIRMED [run: PASS] |
| Enabled modules empty on this build; anonymous 401 | `S/Security/EnabledModulesTests.cs::GetEnabledModules_Owner_ReturnsEmptyList, GetEnabledModules_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| True only for a registered, readable module | `Sec::GetWebItemSecurityInfo`. Unreachable: no module is registered on this build, so the true branch has no id to ask about | CODE-ONLY |
| **Changing module access** | | |
| Owner, admin 200, state read back | `S/Security/WebItemSecurityWriteTests.cs::SetWebItemSecurity_Owner_DisablesWebItem, SetWebItemSecurity_DocSpaceAdmin_CanSetSecurity` | TEST-CONFIRMED [run: PASS] |
| Bulk set | `S/Security/WebItemSecurityWriteTests.cs::SetAccessToWebItems_Owner_SetsMultipleItems` | TEST-CONFIRMED [run: PASS] |
| Malformed id 400 (bugs 83187, 83190) | `S/Security/WebItemSecurityWriteTests.cs::SetWebItemSecurity_MalformedId_ThrowsValidationError, SetAccessToWebItems_MalformedId_ThrowsValidationError` | TEST-CONFIRMED [run: PASS] |
| Roles below admin 403 | `S/Security/WebItemSecurityWriteTests.cs::SetWebItemSecurity_NonAdminMember_ThrowsAccessDenied, SetAccessToWebItems_User_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| 403 on an open portal | `web/ASC.Web.Core/WebItemSecurity.cs::SetSecurityAsync`; yaml `setWebItemSecurity`. Unreachable: no API sets `TenantAccessSettings.Anyone` | CODE-ONLY |
| **Reading product administrators** | | |
| Owner alone by default; grows on promotion; member 403 | `S/Security/ProductAdministratorTests.cs::GetProductAdministrators_Owner_IncludesOwnerByDefault, GetProductAdministrators_GrowsAfterPromotingDocSpaceAdmin, GetProductAdministrators_NonAdminMember_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| Administrator flag for owner, user, promoted; user caller 403 | `S/Security/ProductAdministratorTests.cs::GetIsProductAdministrator_Owner_IsAdministratorByDefault, GetIsProductAdministrator_PlainUser_IsNotAdministrator, GetIsProductAdministrator_PromotedDocSpaceAdmin_IsConfirmed, GetIsProductAdministrator_User_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| **Changing product administrators** | | |
| Admin may not demote admin (bug 80586) or promote to admin | `S/Security/ProductAdministratorTests.cs::SetProductAdministrator_DocSpaceAdmin_CannotDemoteAnotherDocSpaceAdmin, SetProductAdministrator_DocSpaceAdmin_CannotPromoteRoomAdminToDocSpaceAdmin`; `web/ASC.Web.Core/WebItemSecurity.cs::SetProductAdministrator` | TEST-CONFIRMED [run: PASS] |
| Owner promotes | `S/Security/ProductAdministratorTests.cs::GetProductAdministrators_GrowsAfterPromotingDocSpaceAdmin` | TEST-CONFIRMED [run: PASS] |
| 402 on a hosted free plan | `B/Settings/FreePlanSettingsTests.cs::SetProductAdministrator_FreePlan_ThrowsPaymentRequired` | TEST-CONFIRMED [run: PASS] |
| **Password policy** | | |
| Defaults 8/false; user reads; anonymous 401 | `S/Security/PasswordSettingsTests.cs::GetPasswordSettings_Owner_ReturnsDefaultSettings, GetPasswordSettings_User_CanRead, GetPasswordSettings_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| 304 | `S/Security/PasswordSettingsRangeTests.cs::GetPasswordSettings_IfModifiedSinceIsTheLastModifiedHandedOut_ReturnsNotModified` | TEST-CONFIRMED [run: PASS] |
| **Changing the password policy** | | |
| Owner, admin update; read back | `S/Security/PasswordSettingsTests.cs::UpdatePasswordSettings_Owner_UpdatesSettings, UpdatePasswordSettings_DocSpaceAdmin_UpdatesSettings` | TEST-CONFIRMED [run: PASS] |
| 999 and -5 give 400 naming `MinLength`; roles below admin 403 | `S/Security/PasswordSettingsTests.cs::UpdatePasswordSettings_OutOfRangeMinLength_ThrowsValidationError, UpdatePasswordSettings_NonAdminMember_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| Lower end from the installation key `web:password:min` (default 8), upper end 30 | `S/Security/PasswordSettingsRangeTests.cs::UpdatePasswordSettings_MinLengthAtEitherEndOfRange_IsStored, UpdatePasswordSettings_MinLengthJustOutsideRange_ThrowsBadRequestNamingMinLength` (8 and 30 stored, 7 and 31 refused). A non-default `web:password:min` stays CODE-ONLY: the stand cannot change the key | TEST-CONFIRMED [run: PASS] |
| **Failed sign-in limits** | | |
| Defaults, read roles, anonymous, member refused | `S/Login/LoginSettingsGetTests.cs::GetLoginSettings_Owner_ReturnsDefaultSettings, GetLoginSettings_DocSpaceAdmin_ReturnsDefaultSettings, GetLoginSettings_Anonymous_ThrowsUnauthorized, GetLoginSettings_Member_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Update persisted, `isDefault` false; roles | `S/Login/LoginSettingsUpdateTests.cs::UpdateLoginSettings_Owner_SavesCustomValues, UpdateLoginSettings_DocSpaceAdmin_SavesCustomValues, UpdateLoginSettings_Anonymous_ThrowsUnauthorized, UpdateLoginSettings_Member_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Reset; roles | `S/Login/LoginSettingsResetTests.cs::SetDefaultLoginSettings_Owner_RestoresDefaults, SetDefaultLoginSettings_DocSpaceAdmin_RestoresDefaults, SetDefaultLoginSettings_Anonymous_ThrowsUnauthorized, SetDefaultLoginSettings_Member_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| 304 | `S/Login/LoginSettingsConditionalGetTests.cs::GetLoginSettings_IfModifiedSinceIsTheLastModifiedHandedOut_ReturnsNotModified, GetLoginSettings_IfModifiedSinceOlderThanTheChange_ReturnsSettings` | TEST-CONFIRMED [run: PASS] |
| **Range of the sign-in limits** | `S/Login/LoginSettingsUpdateTests.cs::UpdateLoginSettings_ValueExceedsUiLimit_ThrowsValidationError` (message asserted) | TEST-CONFIRMED [run: PASS] |
| **Sign-in block** | `S/Login/LoginLockoutTests.cs::AuthenticateMe_TooManyFailedAttempts_LocksOutOnlyThatAccount` (401 per attempt, 403 and message, owner unaffected, login-history event) | TEST-CONFIRMED [run: PASS] |
| **Reading IP restrictions** | | |
| Anonymous 401, members 403 for both | `S/IpRestrictions/IpRestrictionsGetPermissionsTests.cs::GetIpRestrictions_Anonymous_ThrowsUnauthorized, GetIpRestrictions_NonAdminMember_ThrowsAccessDenied, ReadIpRestrictionsSettings_Anonymous_ThrowsUnauthorized, ReadIpRestrictionsSettings_NonAdminMember_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| Owner, admin 200; `lastModified` present | `S/IpRestrictions/IpRestrictionsGetTests.cs::GetIpRestrictions_Owner_ReturnsRestrictions, GetIpRestrictions_DocSpaceAdmin_ReturnsRestrictions, ReadIpRestrictionsSettings_Owner_ReturnsSettings, ReadIpRestrictionsSettings_DocSpaceAdmin_ReturnsSettings` | TEST-CONFIRMED [run: PASS] |
| 304 on `If-None-Match` (first) and `If-Modified-Since` (second) | `S/IpRestrictions/IpRestrictionsRulesTests.cs::GetIpRestrictions_IfNoneMatchIsTheETagHandedOut_ReturnsNotModified, ReadIpRestrictionsSettings_IfModifiedSinceIsTheLastModifiedHandedOut_ReturnsNotModified`; an ETag from before a change of the addresses or of a `forAdmin` flag alone gets 200 (AC-11): `S/IpRestrictions/IpRestrictionsRulesTests.cs::GetIpRestrictions_ListChangedAfterTheETag_ReturnsList, GetIpRestrictions_OnlyForAdminChangedAfterTheETag_ReturnsList` | TEST-CONFIRMED |
| **Saving IP restrictions** | | |
| Anonymous 401, members 403 for both | `S/IpRestrictions/IpRestrictionsSavePermissionsTests.cs::SaveIpRestrictions_Anonymous_ThrowsUnauthorized, SaveIpRestrictions_NonAdminMember_ThrowsAccessDenied, UpdateIpRestrictionsSettings_Anonymous_ThrowsUnauthorized, UpdateIpRestrictionsSettings_NonAdminMember_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| Owner, admin save `enable` false; echo | `S/IpRestrictions/IpRestrictionsSaveTests.cs::SaveIpRestrictions_Owner_SavesDisabledRestrictions, SaveIpRestrictions_DocSpaceAdmin_SavesDisabledRestrictions` | TEST-CONFIRMED [run: PASS] |
| Explicit null list binds to an empty array; absent property 400 (comment at :84-85) | `S/IpRestrictions/IpRestrictionsSaveTests.cs::UpdateIpRestrictionsSettings_Owner_DisablesRestrictions, UpdateIpRestrictionsSettings_DocSpaceAdmin_DisablesRestrictions` | TEST-CONFIRMED [run: PASS] |
| Omitted `enable`; `enable` true with empty list 400; entry not an address 400 | `S/IpRestrictions/IpRestrictionsRulesTests.cs::SaveIpRestrictions_EnableOmittedWithAddresses_SwitchesRestrictionOn, UpdateIpRestrictionsSettings_EnableOmittedWithEmptyList_LeavesRestrictionOff, SaveIpRestrictions_EnableTrueWithEmptyList_ThrowsBadRequest, SaveIpRestrictions_EntryNotASingleAddress_ThrowsBadRequestAndStoresNothing` (both routes; a CIDR block and a range are refused too) | TEST-CONFIRMED [run: PASS] |
| **Enforcing IP restrictions** | `S/IpRestrictions/IpRestrictionsEnforcementTests.cs::SignedInMember_FromAddressNotListed_ThrowsForbidden, SignedInMember_FromListedAddress_IsServed, Owner_FromAddressNotListed_IsServed, ForAdminEntry_FromThatAddress_ServesDocSpaceAdminAndRefusesUser, SignedInMember_RestrictionSavedSwitchedOff_IsServedFromAnyAddress` (caller address set with `X-Forwarded-For`, trusted from 127.0.0.1) | TEST-CONFIRMED [run: PASS] |
| **Listing two-factor methods** | `S/Tfa/TfaGetSettingsTests.cs::GetTfaSettings_Owner_ReturnsConfigurationsList`; `S/Tfa/TfaSettingsPermissionsTests.cs::GetTfaSettings_Anonymous_ThrowsUnauthorized`; fields `Tfa::GetTfaSettings` | TEST-CONFIRMED [run: PASS] |
| **Changing the two-factor policy** | | |
| Owner, admin enable and disable | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_Owner_EnablesApp_ReturnsTrue, UpdateTfaSettings_Owner_DisablesTfa_Returns200, UpdateTfaSettings_DocSpaceAdmin_EnablesApp_ReturnsTrue, UpdateTfaSettings_DocSpaceAdmin_DisablesTfa_Returns200` | TEST-CONFIRMED [run: PASS] |
| SMS without provider 405 (bug 82970) | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_NoSmsProviderConfigured_ShouldReturn405` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401, roles below admin 403 | `S/Tfa/TfaSettingsPermissionsTests.cs::UpdateTfaSettings_Anonymous_ThrowsUnauthorized, UpdateTfaSettings_NonAdmin_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Enabling one method switches the other off | `TfaappController.cs::UpdateTfaSettings`. Unreachable: SMS cannot be switched on without a provider, so neither direction can be observed | CODE-ONLY |
| **Validation of the two-factor policy** | | |
| Malformed `mandatoryUsers` 400 | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_MalformedMandatoryUsersId_ReturnsValidationError` | TEST-CONFIRMED [run: PASS] |
| Malformed `trustedIps` 400, sign-in keeps working (bug 82994) | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_MalformedTrustedIpsEntry_ShouldNotCrashSubsequentLogin` | TEST-CONFIRMED [run: PASS] |
| Nonexistent user and group ids accepted | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_NonExistentMandatoryUsersId_IsIgnored_ReturnsFalse, UpdateTfaSettings_NonExistentMandatoryGroupsId_IsIgnored_ReturnsFalse` | TEST-CONFIRMED [run: PASS] |
| `type` outside the enum or missing 400 (missing: `tfaapp` and `tfaappwithlink`), the policy kept; a method's name is read as its value | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_OutOfRangeType_Returns400AndKeepsThePolicy, UpdateTfaSettings_WithoutType_Returns400AndKeepsThePolicy, UpdateTfaSettings_TypeAsMethodName_SwitchesTheMethodOn` | TEST-CONFIRMED |
| Owner named while `id` is not the caller's: 403 | `S/Tfa/TfaOwnerGuardTests.cs::UpdateTfaSettings_DocSpaceAdminNamesOwnerInMandatoryUsers_ThrowsForbidden, UpdateTfaSettings_DocSpaceAdminSendsOwnersId_ThrowsForbidden, UpdateTfaSettings_OwnerNamesThemselvesWithOwnId_IsAccepted` (the owner listing themselves without `id` is refused too: AC-8, bug 79262) | TEST-CONFIRMED [run: PASS] |
| **Switching a two-factor method on ends sessions** | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_EnablingApp_InvalidatesOwnersOwnToken, UpdateTfaSettings_EnablingApp_InvalidatesEveryPortalSession`; `TfaappController.cs::UpdateTfaSettings` | TEST-CONFIRMED [run: PASS] |
| **Who must pass the second factor** | `S/Tfa/TfaSettingsUpdateTests.cs::UpdateTfaSettings_MandatoryUser_ForcesTfaSetupOnLogin`; `S/Tfa/TfaTrustedIpsOverrideTests.cs::MandatoryUsers_OverridesTrustedIps_ForcesTfaForListedUserOnly, MandatoryGroups_OverridesTrustedIps_ForcesTfaForMemberOnly`; `web/ASC.Web.Core/Sms/TfaSettingsBase.cs::TfaEnabledForUserAsync` | TEST-CONFIRMED [run: PASS] |
| **Mandatory roles of the two-factor policy** | | |
| An account of a listed type is challenged at a trusted address, another type is not (DocSpaceAdmin, RoomAdmin, User, Guest; a DocSpace admin is not a RoomAdmin) | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_OverrideTrustedIps_ForAccountsOfTheListedRoleOnly`; `web/ASC.Web.Core/Sms/TfaSettingsBase.cs::TfaEnabledForUserAsync` | TEST-CONFIRMED |
| The owner counts as `DocSpaceAdmin` | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_DocSpaceAdmin_TakesInTheOwner` | TEST-CONFIRMED |
| The list is returned and replaced whole | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_Saved_AreListedAndALaterRequestWithoutThemClearsThem` | TEST-CONFIRMED |
| `All`, 0, 5, 99, an unknown name and names joined in one string (`RoomAdmin, Guest`, `DocSpaceAdmin,RoomAdmin`, `All, User`): 400, nothing stored | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_NotAUserType_Returns400AndStoresNothing`; `web/ASC.Web.Api/ApiModels/RequestsDto/TfaRequestsDto.cs::UserTypeListJsonConverter` | TEST-CONFIRMED |
| The same on `updateTfaSettingsLink` (`All`) | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_NotAUserType_OnTheRouteWithALink_Returns400AndStoresNothing` | TEST-CONFIRMED |
| A type name in another letter case (`user`) and its number (4) are stored as that type | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_ATypeNameInAnotherCaseOrItsNumber_IsStoredAsThatType` | TEST-CONFIRMED |
| A DocSpace admin who is not the owner may list `DocSpaceAdmin`, which takes in the owner: the owner guard of `mandatoryUsers` is not applied to a role | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_DocSpaceAdminListedByAnAdminWhoIsNotTheOwner_IsSavedAndTakesInTheOwner` | TEST-CONFIRMED |
| A policy stored before the field existed is listed with an empty `mandatoryRoles` | `TfaappController.cs::GetTfaSettings` | CODE-ONLY |
| The same list is kept for the SMS method | `TfaappController.cs::UpdateTfaSettings` (`SetSettingsProperty`). Unreachable: SMS cannot be switched on without a provider | CODE-ONLY |
| On `updateTfaSettingsLink`, a caller of a listed type at a trusted address is not exempt and gets their link | `S/Tfa/TfaMandatoryRolesTests.cs::MandatoryRoles_OnTheRouteWithALink_GiveACallerOfAListedTypeTheirLinkAtATrustedAddress` | TEST-CONFIRMED |
| **The address a sign-in is decided by** | | |
| A trusted address the request names for itself does not skip the second factor | `A/AuthenticationSpoofedIpTests.cs::AuthenticateMe_TrustedAddressNamedOnlyInAHeader_DoesNotSkipTheSecondFactor, AuthenticateMe_TrustedAddressNamedOnlyInTheQuery_DoesNotSkipTheSecondFactor`; `common/ASC.MessagingSystem/Core/MessageSettings.cs::GetIP`; `common/Tests/ASC.Core.Common.Tests/MessageSettingsClientAddressTests.cs::GetIP_AddressNamedInTheQueryOfAnyRequest_IsNotBelieved` | TEST-CONFIRMED |
| Failed sign-ins that name different addresses are counted together: 403 after `attemptCount` of them | `A/AuthenticationSpoofedIpTests.cs::AuthenticateMe_FailedLoginsFromDifferentHeaderAddresses_StillLockTheAccount, AuthenticateMe_FailedLoginsFromDifferentQueryAddresses_StillLockTheAccount`; `web/ASC.Web.Core/BruteForceLoginManager.cs::AttemptAsync` | TEST-CONFIRMED |
| The login history does not record the address the request names | `A/AuthenticationSpoofedIpTests.cs::AuthenticateMe_AddressInTheQuery_IsNotTheAddressTheLoginHistoryRecords` | TEST-CONFIRMED |
| The connection's address is the one the trusted proxies forward (`forwardedHeadersOptions:knownProxies`) | `S/IpRestrictions/IpRestrictionsEnforcementTests.cs::SignedInMember_FromListedAddress_IsServed` (sets the address with `X-Forwarded-For` from the loopback, a trusted proxy of the stack); no test sends the header from an address that is not a trusted proxy | CODE-ONLY |
| **Policy change with a confirmation link** | | |
| Link returned; 405; refused callers | `S/Tfa/TfaSettingsLinkTests.cs::UpdateTfaSettingsLink_Owner_EnablesApp_ReturnsConfirmationUrl, UpdateTfaSettingsLink_NoSmsProviderConfigured_ShouldReturn405`; `S/Tfa/TfaSettingsPermissionsTests.cs::UpdateTfaSettingsLink_Anonymous_ThrowsUnauthorized, UpdateTfaSettingsLink_NonAdmin_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Empty string when off or exempt | `S/Tfa/TfaOwnerGuardTests.cs::UpdateTfaSettingsLink_TypeNone_ReturnsEmptyString, UpdateTfaSettingsLink_AppWithCallerOnTrustedAddress_ReturnsEmptyString` | TEST-CONFIRMED [run: PASS] |
| **Confirmation data of the second factor** | | |
| Linked account; anonymous 401 | `S/Tfa/TfaConfirmDataTests.cs::GetTfaConfirmData_AlreadyLinkedAccount_ReturnsConfirmationData`; `S/Tfa/TfaSettingsPermissionsTests.cs::GetTfaConfirmData_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Empty body when nothing applies | `S/Tfa/TfaOwnerGuardTests.cs::GetTfaConfirmData_TfaOff_ReturnsEmptyBody, GetTfaConfirmData_CallerOnTrustedAddress_ReturnsEmptyBody` | TEST-CONFIRMED [run: PASS] |
| Activation link otherwise; SMS branch has no cookie | `Tfa::GetTfaConfirmData`. Unreachable: a signed-in session of an account that must link an application cannot exist (switching the method on and unlinking both end sessions), and SMS cannot be switched on | CODE-ONLY |
| **Authenticator setup and code validation take a confirmation link** | | |
| Ordinary token 403 (bug 82972); anonymous 401 | `S/Tfa/TfaAppGenerateSetupCodeTests.cs::TfaAppGenerateSetupCode_TfaAppDisabled_RequiresConfirmToken, TfaAppGenerateSetupCode_AlreadyLinkedAccount_ThrowsForbidden`; `S/Tfa/TfaValidateAuthCodeTests.cs::TfaValidateAuthCode_BearerToken_AlreadyLinked_ThrowsForbidden`; `S/Tfa/TfaSettingsPermissionsTests.cs::TfaAppGenerateSetupCode_Anonymous_ThrowsUnauthorized, TfaValidateAuthCode_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Through the link: 200, 405, 400 | `S/Tfa/TfaActivationLinkTests.cs::TfaAppGenerateSetupCode_ThroughActivationLink_ReturnsSetupCode, TfaAppGenerateSetupCode_ThroughActivationLink_AfterTheAppIsLinked_ThrowsMethodNotAllowed, TfaValidateAuthCode_ThroughActivationLink_WrongCode_ThrowsBadRequest` (link query in the `confirm` header, key from the sign-in answer's cookie) | TEST-CONFIRMED [run: PASS] |
| **Backup codes** | | |
| Owner, admin read and regenerate; every lower role | `S/Tfa/TfaAppCodesTests.cs::GetTfaAppCodes_Owner_AlreadyLinkedAccount_ReturnsCodes, UpdateTfaAppCodes_Owner_RegeneratesCodes, GetTfaAppCodes_DocSpaceAdmin_AlreadyLinkedAccount_ReturnsCodes, UpdateTfaAppCodes_DocSpaceAdmin_RegeneratesCodes`; `S/Tfa/TfaAppCodesRoleTests.cs::Member_CanManageOwnTfaAppData_OnceLinked` | TEST-CONFIRMED [run: PASS] |
| Not linked 405 (bugs 82976, 82978); anonymous 401 | `S/Tfa/TfaAppCodesTests.cs::GetTfaAppCodes_TfaAppDisabled_ShouldReturn405, UpdateTfaAppCodes_TfaAppDisabled_ShouldReturn405`; `S/Tfa/TfaSettingsPermissionsTests.cs::GetTfaAppCodes_Anonymous_ThrowsUnauthorized, UpdateTfaAppCodes_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| **A backup code signs in once** | `S/Tfa/TfaAppCodesTests.cs::Authentication_BackupCode_AuthenticatesInPlaceOfTotpCode_AndIsSingleUse` | TEST-CONFIRMED [run: PASS] |
| **Unlinking an authenticator application** | | |
| Owner unlinks another, session 401 | `S/Tfa/TfaUnlinkAppTests.cs::UnlinkTfaApp_Owner_UnlinksAnotherUsersTfaApp_InvalidatesThatUsersSession` | TEST-CONFIRMED [run: PASS] |
| Other roles 403 with the message; anonymous 401 | `S/Tfa/TfaUnlinkAppPermissionsTests.cs::UnlinkTfaApp_Anonymous_ThrowsUnauthorized, UnlinkTfaApp_NonOwner_CannotUnlinkAnotherUsersTfaApp` | TEST-CONFIRMED [run: PASS] |
| No `id` 403; malformed and empty 400; not linked 405 (bug 82983) | `S/Tfa/TfaUnlinkAppTests.cs::UnlinkTfaApp_Owner_CannotUnlinkTheirOwnAppThisWay, UnlinkTfaApp_MalformedId_ReturnsValidationError, UnlinkTfaApp_EmptyId_ReturnsValidationError, UnlinkTfaApp_TfaAppDisabled_ShouldReturn405` | TEST-CONFIRMED [run: PASS] |
| Caller's own `id` gives an activation link; another person's gives an empty string | `S/Tfa/TfaActivationLinkTests.cs::UnlinkTfaApp_OwnerSendsOwnId_ReturnsActivationLink, UnlinkTfaApp_OwnerUnlinksAnotherPerson_ReturnsEmptyString` | TEST-CONFIRMED [run: PASS] |
| Letter to the person | `TfaappController.cs::UnlinkTfaApp`. Unreachable: the suite cannot read the letter | CODE-ONLY |
| **Reading single sign-on settings** | | |
| Owner, anonymous, members | `S/Sso/SsoReadTests.cs::GetSsoSettings_Owner_ReturnsSettingsWithDefaultLoginLabel, GetSsoSettings_Anonymous_ReturnsOnlyHideAuthPage`; `S/Sso/SsoPermissionsTests.cs::GetSsoSettings_NonAdmin_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| 402 for an administrator; anonymous `false` without the plan | `B/Settings/FreePlanSettingsTests.cs::GetSsoSettings_OwnerOnFreePlan_ThrowsPaymentRequired, GetSsoSettings_AnonymousOnFreePlan_ReturnsAuthPageNotHidden` | TEST-CONFIRMED [run: PASS] |
| **Single sign-on template and constants** | `S/Sso/SsoReadTests.cs::GetDefaultSsoSettings_Owner_ReturnsBuiltInTemplate, GetSsoSettingsConstants_Owner_ReturnsSamlFieldConstants`; `S/Sso/SsoPermissionsTests.cs::GetDefaultSsoSettings_NonAdmin_ThrowsAccessDenied, GetDefaultSsoSettings_DocSpaceAdmin_ReturnsSettings, GetDefaultSsoSettings_Anonymous_ThrowsUnauthorized, GetSsoSettingsConstants_User_ReturnsConstants, GetSsoSettingsConstants_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| **Saving single sign-on settings** | | |
| Stored and read back; label cut; type normalised (unrecognised to 4, 1 and 3 kept); empty 400; roles | `S/Sso/SsoSaveTests.cs::SaveSsoSettings_ValidConfiguration_IsStoredAndReadBack, SaveSsoSettings_LoginLabelOver100Characters_IsCutTo100, SaveSsoSettings_UnrecognizedUsersType_IsNormalizedToUser, SaveSsoSettings_RecognizedUsersType_IsKept, SaveSsoSettings_EmptySerializeSettings_ThrowsBadRequest`; `S/Sso/SsoPermissionsTests.cs::SaveSsoSettings_NonAdmin_ThrowsAccessDenied, SaveSsoSettings_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| **Required single sign-on fields** | | |
| 400 for missing entity ID, SSO URL, field mapping, IdP settings, malformed SLO URL, invalid JSON (f3a52c35dd) | `S/Sso/SsoSaveTests.cs::SaveSsoSettings_MissingEntityId_ThrowsBadRequest, SaveSsoSettings_MissingSsoUrl_ThrowsBadRequest, SaveSsoSettings_IncompleteFieldMapping_ThrowsBadRequest, SaveSsoSettings_MalformedSloUrl_ThrowsBadRequest, SaveSsoSettings_MissingFieldMapping_ThrowsBadRequest, SaveSsoSettings_MissingIdpSettings_ThrowsBadRequest, SaveSsoSettings_NotValidJson_ThrowsBadRequest` | TEST-CONFIRMED [run: PASS] |
| Stored settings do not change | `S/Sso/SsoRefusedSaveTests.cs::SaveSsoSettings_RefusedForMissingIdpField_KeepsStoredSettings, SaveSsoSettings_RefusedForMissingFieldMapping_KeepsStoredSettings` | TEST-CONFIRMED [run: PASS] |
| **Switching single sign-on off** | | |
| Reset restores defaults; roles | `S/Sso/SsoResetTests.cs::ResetSsoSettings_SavedConfiguration_RestoresDefaults`; `S/Sso/SsoPermissionsTests.cs::ResetSsoSettings_NonAdmin_ThrowsAccessDenied, ResetSsoSettings_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Accounts converted to ordinary | `Sso::SaveSsoSettingsV2, ResetSsoSettingsV2, ConverSsoUsersToOrdinaryAsync`. Unreachable: a single sign-on account is created only by a sign-in through an identity provider, which the stack has none of | CODE-ONLY |
| **Third-party service keys** | `S/Authorization/GetAuthServicesTests.cs::GetAuthServices_Owner_AfterSavingS3Keys_ReturnsSavedValues, GetAuthServices_DocSpaceAdmin_AfterOwnerSavesS3Keys_ReturnsSavedValues`; `S/Authorization/GetAuthServicesPermissionsTests.cs::GetAuthServices_Anonymous_ThrowsUnauthorized, GetAuthServices_NonAdminMember_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| **Saving third-party service keys** | | |
| Owner, admin 200 true; roles | `S/Authorization/SaveAuthKeysTests.cs::SaveAuthKeys_Owner_SavesS3Keys_ReturnsTrue, SaveAuthKeys_DocSpaceAdmin_SavesS3Keys_ReturnsTrue`; `S/Authorization/SaveAuthKeysPermissionsTests.cs::SaveAuthKeys_Anonymous_ThrowsUnauthorized, SaveAuthKeys_NonAdminMember_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| Clear on all-empty; 403 unknown provider; 402 | `S/Authorization/AuthServiceRulesTests.cs::SaveAuthKeys_AllValuesEmpty_ClearsStoredKeys, SaveAuthKeys_UnknownProvider_ThrowsForbidden`; `B/Settings/FreePlanSettingsTests.cs::SaveAuthKeys_PaidProviderOnFreePlan_ThrowsPaymentRequired` | TEST-CONFIRMED [run: PASS] |
| Rejected keys cleared and 400; 403 not settable | `Set::SaveAuthKeys`; yaml. Rejected keys unreachable: every key-validating provider asks its outside service. Not settable: not attempted, it needs a consumer with preset keys in the installation config | CODE-ONLY |
| **Testing an external database connection** | | |
| Failure answer; roles | `S/Authorization/TestExternalDatabaseConnectionTests.cs::TestExternalDatabaseConnection_Owner_InvalidCredentials_ReturnsFailure, TestExternalDatabaseConnection_DocSpaceAdmin_InvalidCredentials_ReturnsFailure`; `S/Authorization/TestExternalDatabaseConnectionPermissionsTests.cs::TestExternalDatabaseConnection_Anonymous_ThrowsUnauthorized, TestExternalDatabaseConnection_NonAdminMember_ThrowsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| SQLite refused on hosted; success path | `B/Settings/FreePlanSettingsTests.cs::TestExternalDatabaseConnection_SqliteOnHostedPortal_IsRefused`; `S/Authorization/AuthServiceRulesTests.cs::TestExternalDatabaseConnection_ReachableMySql_ReturnsSuccess` (the stack's MySQL), `S/Authorization/AuthServiceRulesTests.cs::TestExternalDatabaseConnection_SqliteOnStandalone_IsTriedNotRefused` (standalone tries SQLite) | TEST-CONFIRMED [run: PASS] |
| **Sign-in with a second-factor code** | `A/AuthenticateWithCodeTests.cs::AuthenticateMeFromBodyWithCode_Owner_ReturnsToken, AuthenticateMeFromBodyWithCode_Member_ReturnsToken, AuthenticateMeFromBodyWithCode_Owner_ReAuthenticating_GetsNewToken, AuthenticateMeFromBodyWithCode_TfaNotEnabled_ThrowsUnauthorized, AuthenticateMeFromBodyWithCode_WrongCredentials_ThrowsUnauthorized, AuthenticateMeFromBodyWithCode_EmptyBody_ThrowsUnauthorized`; every exception becomes 401 at `Auth::AuthenticateMeFromBodyWithCode` | TEST-CONFIRMED [run: PASS] |
| **Sign-in with a third-party profile** | | |
| Profile of another portal or of none 401 "User authentication failed"; profile of this portal without a link 401 "User with this email is already registered" | `A/AuthenticateBySerializedProfileTests.cs::AuthenticateMe_ProfileWrittenOnAnotherPortalOrOnNone_IsRefusedBeforeAnyAccount, AuthenticateMe_ProfileWrittenOnThePortal_ReachesTheAccountItsEmailNames` | TEST-CONFIRMED |
| **Registering a mobile phone** | | |
| Anonymous 401; ordinary token 403, phone unchanged | `A/SaveMobilePhonePermissionsTests.cs::SaveMobilePhone_Anonymous_ReturnsUnauthorized, SaveMobilePhone_Owner_ReturnsForbiddenAndKeepsPhone` | TEST-CONFIRMED [run: PASS] |
| 200 body through the link | `Auth::SaveMobilePhone`. Unreachable: SMS cannot be enabled on a test portal (no provider) | CODE-ONLY |
| **Resending the SMS code** | | |
| 401 in the four cases | `A/SendSmsCodeTests.cs::SendSmsCode_WrongPassword_ReturnsUnauthorized, SendSmsCode_UnknownUser_ReturnsUnauthorized, SendSmsCode_EmptyCredentials_ReturnsUnauthorized, SendSmsCode_EmptyBody_ReturnsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| 200 body with SMS on | `Auth::SendSmsCode`. Unreachable: SMS cannot be enabled on a test portal (no provider) | CODE-ONLY |
| 405 for valid credentials with SMS off (f5f2735e30) | `A/SendSmsCodeTests.cs::SendSmsCode_ValidCredentialsWhileSmsDisabled_IsNotInternalError` | TEST-CONFIRMED [run: PASS] |
| **Password reminder for a signed-in caller** | | |
| Own account and admin for member | `P/PasswordReminderTests.cs::SendUserPassword_ForAllowedPairs_ReturnsSuccessMessage` with the pairs at P/PasswordReminderTests.cs::AllowedPairs | TEST-CONFIRMED [run: PASS] |
| Refused pairs (bug 80157) | `P/PasswordReminderPermissionsTests.cs::SendUserPassword_DocSpaceAdminTargetingOwnerOrAdmin_ReturnsAccessDenied, SendUserPassword_ForDisallowedPairs_ReturnsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| Owner for an administrator | `P/PasswordReminderRulesTests.cs::SendUserPassword_OwnerForDocSpaceAdmin_ReturnsSuccessMessage` | TEST-CONFIRMED [run: PASS] |
| **Password reminder from the sign-in page** | | |
| Conditional message | `P/PasswordReminderTests.cs::SendUserPassword_Anonymous_ReturnsGenericSuccessMessage` | TEST-CONFIRMED [run: PASS] |
| Same form whether or not the account exists | `P/PasswordReminderRulesTests.cs::SendUserPassword_AnonymousForUnknownAddress_ReturnsSameGenericMessage` | TEST-CONFIRMED [run: PASS] |
| CAPTCHA 403 | `UserController.cs::SendUserPassword`. Unreachable: the stand configures no CAPTCHA keys | CODE-ONLY |
| **Changing a password through a confirmation link** | `UserController.cs::ChangeUserPassword`; yaml `changeUserPassword`. Unreachable: the `PasswordChange` key exists only in the letter, which the suite cannot read | CODE-ONLY |

## Differences between the yaml and the server

| Operation | yaml | Server |
|---|---|---|
| `getTfaSettings`, `updateTfaSettings`, `updateTfaSettingsLink` | no `mandatoryRoles` (the documents and the SDKs are not regenerated yet) | `TfaappController.cs::GetTfaSettings, UpdateTfaSettings` take and return it |
| `getTfaAppCodes`, `updateTfaAppCodes` | no 403 | `TfaappController.cs::GetTfaAppCodes, UpdateTfaAppCodes` can answer 403 for an outsider account |
| `authenticateMeFromBodyWithCode`, `sendSmsCode` | 404 for no matching user | With a password, an unknown account gets 401 (`SendSmsCodeTests.cs::SendSmsCode_UnknownUser_ReturnsUnauthorized`, `BruteForceLoginManager.cs::AttemptAsync`); 404 was not traced to a reachable path |
| Routes | `settings/security/loginsettings` | Code declares `loginSettings`; tests reach it through the SDK with the yaml spelling |

A comment at `S/Tfa/TfaAuditTrailTests.cs::TfaAuditTrailTests` says that disabling two-factor invalidates the session. `Tfa::UpdateTfaSettings` resets
sessions only when a method was switched on, so the spec states only that. The test name
`UnlinkTfaApp_Owner_CannotUnlinkTheirOwnAppThisWay` (`TfaUnlinkAppTests.cs::UnlinkTfaApp_Owner_CannotUnlinkTheirOwnAppThisWay`) sends no `id`; the spec describes what it
asserts, the request without an identifier.

## Left out

| Item | Reason |
|---|---|
| Operations of the owned tags | None left out: all 39 are in a requirement |
| `authenticateMe`, `checkConfirm`, `logout`, the check of the current session | Not in the absent list; `authenticateMe` is named only for the block and the second-factor answer |
| The audit events of two-factor actions | `TfaAuditTrailTests.cs` asserts them for `history-and-audit`; mostly commented out there |
| `03_Authentication/ThirdPartyOAuth` | Third-party account linking, `people-and-groups` |

## Suspected defects

No test was run. "Red by code reading" means the code as read would fail that test's assertion.

| # | Where | What the server does | Evidence | Evidence kind |
|---|---|---|---|---|
| AC-1 | `saveSsoSettingsV2` | No IdP entity ID, no SSO URL, a malformed SLO URL or an incomplete field mapping answers 500; the tests expect 400 (bug 84685) | `SsoSaveTests.cs::SaveSsoSettings_MissingEntityId_ThrowsBadRequest`; `Sso::SaveSsoSettingsV2`; `Wrap` default branch | FIXED (f3a52c35dd): refused as a bad request; also missing `idpSettings` and invalid JSON — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| AC-2 | `saveSsoSettingsV2` | Missing or invalid SSO URL answers 500; the test expects 400 (bug 84686) | `SsoSaveTests.cs::SaveSsoSettings_MissingSsoUrl_ThrowsBadRequest`; `Sso::SaveSsoSettingsV2` | FIXED (f3a52c35dd): refused as a bad request — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| AC-3 | `saveSsoSettingsV2` | Incomplete field mapping answers 500; the test expects 400 (bug 84687) | `SsoSaveTests.cs::SaveSsoSettings_IncompleteFieldMapping_ThrowsBadRequest`; `Sso::SaveSsoSettingsV2` | FIXED (f3a52c35dd): refused as a bad request, missing `fieldMapping` too — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| AC-4 | `saveSsoSettingsV2` | Malformed SLO URL answers 500; the test expects 400 (bug 84688) | `SsoSaveTests.cs::SaveSsoSettings_MalformedSloUrl_ThrowsBadRequest`; `Sso::SaveSsoSettingsV2` | FIXED (f3a52c35dd): refused as a bad request — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| AC-5 | `sendSmsCode` | Valid credentials with SMS off for the account answer 500: the thrown exception type has no mapping; the test requires anything but 500 (bug 84503) | `SendSmsCodeTests.cs::SendSmsCode_ValidCredentialsWhileSmsDisabled_IsNotInternalError`; `web/ASC.Web.Core/Sms/SmsManager.cs::PutAuthCodeAsync`; `Wrap` default branch | FIXED (f5f2735e30): 405 with "SMS settings are not available", asserted by `SendSmsCodeTests.cs::SendSmsCode_ValidCredentialsWhileSmsDisabled_IsNotInternalError` (run 2026-11-28: PASS) — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| AC-8 | `updateTfaSettings` | The 403 for naming the owner depends on the `id` field, not on the caller's role. An owner listing themselves in `mandatoryUsers` with no `id` gets 403 | `TfaappController.cs::UpdateTfaSettings`; `S/Tfa/TfaOwnerGuardTests.cs::UpdateTfaSettings_OwnerNamesThemselvesWithoutId_IsAccepted` (red with bug 79262) | confirmed by test (the spec states this rule); bug 79262 |
| AC-9 | `unlinkTfaApp` | NOT A DEFECT (a dead branch; the call is refused either way). The branch that treats an empty `id` as the caller is not reached: a missing `id` or an empty GUID resolves to no account and answers 403 first, and an empty string is refused with 400 before the action | `TfaappController.cs::UnlinkTfaApp`; `TfaUnlinkAppTests.cs::UnlinkTfaApp_Owner_CannotUnlinkTheirOwnAppThisWay` (missing id, 403), `UnlinkTfaApp_EmptyId_ReturnsValidationError` (empty string, 400) | the empty GUID by code reading |
| AC-10 | `updateTfaAppCodes` | Does not check that the method is on at portal level, while `getTfaAppCodes` does; with the method off and an application still linked the two disagree | `TfaappController.cs::GetTfaAppCodes` vs `TfaappController.cs::UpdateTfaAppCodes`; `TfaAppCodesTests.cs::UpdateTfaAppCodes_AppLinkedThenTfaAppDisabled_ShouldReturn405` | by code reading; bug 86398 (observed: with an app linked and the method switched off, GET tfaappcodes 405, PUT tfaappnewcodes 200 with a new set) |
| AC-11 | `getIpRestrictions` | The ETag was the MD5 of zero bytes for every list, so a client holding any earlier ETag got 304 after the list changed. The ETag is now computed from the addresses with their `forAdmin` flags, and that of `getSupportedCultures` from the language codes | `S/IpRestrictions/IpRestrictionsRulesTests.cs::GetIpRestrictions_ListChangedAfterTheETag_ReturnsList, GetIpRestrictions_OnlyForAdminChangedAfterTheETag_ReturnsList`; `common/ASC.IPSecurity/Services/IPRestrictionsService.cs::EtagOf`; `common/Tests/ASC.Core.Common.Tests/EtagTests.cs::CalculateEtag_DifferentLists_GetDifferentTags`; `common/ASC.Common/Caching/HttpContextExtension.cs::CalculateEtag` | FIXED (134ab01719; the `forAdmin` flags went into the ETag with 7a91d74182), bug 86009 |

## Revision 2026-11-14 (09d4de0768..6fb6dfb17a)

Login history and active connections (`getIsAuthentificated` aside, the operations `getAllActiveConnections`, `logOut*`, `getLastLoginEvents`, `getLoginEventsByFilter`, `*LoginHistoryReport`) stay in `history-and-audit`, as the header of `spec.md` says.

| Claim | Source | Status |
|---|---|---|
| `tfaAppGenerateSetupCode` 403 for an ordinary token and `saveMobilePhone` 401 and 403 now documented; the two rows of "Differences between the yaml and the server" are removed | `TfaappController.cs::TfaAppGenerateSetupCode`; `web/ASC.Web.Api/Api/AuthenticationController.cs::SaveMobilePhone`; yaml at `ce37da4` (`c096f23fa9`, `893c80e16c`) | READ |
| Documented 500 removed from `tfaValidateAuthCode` (empty code) and `saveSsoSettingsV2`: the SSO part matches AC-1..AC-4, already FIXED; an empty code still answered 500 until `488d081cbc`, now 400 "Validation code field cannot be empty" | `c096f23fa9`; `web/ASC.Web.Api.Tests/Tests/02_Settings/Tfa/TfaValidateEmptyCodeTests.cs` | TEST-CONFIRMED (empty code, prove-red 2026-11-24) |
| **Checking whether a request is signed in**: Owner and each member type `true`, anonymous `false` | `web/ASC.Web.Api.Tests/Tests/03_Authentication/AuthCheckTests.cs::GetIsAuthentificated_Owner_ReturnsTrue, GetIsAuthentificated_Member_ReturnsTrue, GetIsAuthentificated_Anonymous_ReturnsFalse` | TEST-CONFIRMED [run: PASS] |
| Malformed Basic credentials (not base64, no colon) answer 200 with `false` (bug 84500, was 500) | `web/ASC.Web.Api.Tests/Tests/03_Authentication/AuthCheckInvalidCredentialsTests.cs::GetIsAuthentificated_MalformedBasicHeader_ReturnsFalse`; `common/ASC.Api.Core/Auth/BasicAuthHandler.cs::HandleAuthenticateAsync` | TEST-CONFIRMED [run: PASS] (run 2026-11-20; `bcd633ce64`, prove-red 2026-11-24) |
| Unpaid portal still answers | `web/ASC.Web.Api/Api/AuthenticationController.cs::GetIsAuthentificated` (`AllowNotPayment`) | CODE-ONLY |
