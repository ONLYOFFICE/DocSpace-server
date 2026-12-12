# portal-settings — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

Revision 2026-11-18 (c8bb15c779, no product change): line citations that no longer pointed at the code their row describes were moved to it (most shifted with the longer controller remarks); no row status or claim changed, except where a quoted remark or a removed attribute is noted in the row.

Revision 2026-11-14 (09d4de0768..6fb6dfb17a): added "Sign-in methods of the portal" for `getPortalCapabilities`, which no spec named. The yaml no longer documents the 500s of `configureDeepLink`, `configureCsp` and `saveDnsSettings` (`c096f23fa9`) and declares the 401/403 of `getPortalTimeZones` and `getPortalHostname` that the spec already stated; the code of this capability did not change, so PS-3, PS-4 and PS-5 stay open. Rows added carry no run mark.

Every requirement of `spec.md`, with where it was verified. The rows closed on 2026-11-11 cite tests that were run
class by class on the integration-test stack (the `Hosted/` class on integration-test-billing); the rest of the
document was written without a run. Paths are relative to the repo root; `yaml` is `sdk/docspace-api-spec/docspace-backend.yaml`. Tests:
`Common/`, `Cookies/`, `Banners/` are `web/ASC.Web.Api.Tests/Tests/02_Settings/{Common,Cookies,BannersVisibility}/`;
`Portal/` is `web/ASC.Web.Api.Tests/Tests/04_Portal/`; `Hosted/` is `web/ASC.Web.Api.Billing.Tests/Tests/Settings/` (the SaaS
stack of profile `integration-test-billing`); `AiSkills/` is `products/ASC.AI/ASC.AI.Tests/Tests/SkillTests/`;
`Csp/`, `SecBanners/` are `web/ASC.Web.Api.Tests/Tests/05_Security/{Csp,BannersVisibility}/`; `Unit/` is
`common/ASC.AI.Chat/app/` (vitest). Code: `Settings` is `web/ASC.Web.Api/Api/Settings/SettingsController.cs`,
`Message` is `web/ASC.Web.Api/Api/Settings/MessageSettingsController.cs`, `Security` is
`web/ASC.Web.Api/Api/SecurityController.cs`, `Dns` is `web/ASC.Web.Api/Core/DnsSettings.cs`, `Cookies` is
`web/ASC.Web.Core/CookiesManager.cs`, `Confirm` is `common/ASC.Api.Core/Auth/ConfirmAuthHandler.cs`, `Module` is
`web/ASC.Web.Api/Api/ModuleEventsController.cs`, `Skills` is `common/ASC.AI.Chat/app/skills/generateSkill.ts`,
`SkillsCtl` is `common/ASC.AI.Chat/app/controllers/skillsController.ts`. `TS` is
`../tests/api-tests/src/tests/settings/common/common.settings.spec.ts` (its comments are claims, not proof).

Status: **TEST-CONFIRMED** (the assertion was read in a test of this repository), **CODE-ONLY** (read from the
code or the yaml, no test). No row is cited by test name alone. Exception mapping from the `billing` verification
(`common/ASC.Api.Core/Middleware/ResponseWrapper.cs::TryHandleAsync`): `ArgumentException` 400, `SecurityException` and
`InvalidOperationException` 403, `BillingException` 402, anything unmapped 500. `CustomHttpException` answers the status it carries, 502 among them for a service behind the portal that fails (logged as critical); a failing DocsCloud, accounting service or AI gateway is 502, and `DistributedLockException` (a busy lock) 503 with `Retry-After`.

## Requirement rows

| Claim | Source | Status |
|---|---|---|
| **Setting the deep link mode** | | |
| Owner Web, ProvideChoice: 200, mode echoed, `lastModified` set | `Common/DeepLinkConfigureTests.cs::ConfigureDeepLink_Owner_WebMode_IsSaved, ConfigureDeepLink_Owner_ProvideChoiceMode_IsSaved` | TEST-CONFIRMED [run: PASS] |
| DocSpace admin App: 200 | `Common/DeepLinkConfigureTests.cs::ConfigureDeepLink_DocSpaceAdmin_AppMode_IsSaved` | TEST-CONFIRMED [run: PASS] |
| Other roles 403, unknown mode 400 | `Common/DeepLinkRulesTests.cs::ConfigureDeepLink_MemberWithoutSettingsRight_ThrowsForbiddenAndModeStays, ConfigureDeepLink_ModeOutsideTheEnum_ThrowsBadRequestAndModeStays`; `SettingsController.cs::ConfigureDeepLink` | TEST-CONFIRMED [run: PASS] |
| **Reading the deep link mode** | | |
| Owner and DocSpace admin 200 with a mode | `Common/DeepLinkGetTests.cs::GetDeepLinkSettings_Owner_ReturnsHandlingMode, GetDeepLinkSettings_DocSpaceAdmin_ReturnsHandlingMode` | TEST-CONFIRMED [run: PASS] |
| Anonymous allowed; 304 on unchanged | `Common/DeepLinkRulesTests.cs::GetDeepLinkSettings_Anonymous_ReturnsTheStoredMode, GetDeepLinkSettings_IfModifiedSinceIsTheLastModifiedHandedOut_ReturnsNotModifiedWithEmptyBody, GetDeepLinkSettings_ModeChangedAfterTheLastModified_ReturnsTheNewMode`; `SettingsController.cs::GetDeepLinkSettings` | TEST-CONFIRMED [run: PASS] |
| **Trusted mail domains** | | |
| Right, Custom validation, audit, message; `domains` read only for Custom; tenant saved only after the checks | `Common/MailDomainSettingsTests.cs::SaveMailDomainSettings_CustomType_StoresDomainsTrimmedAndLowerCasedAndConfirms, SaveMailDomainSettings_CustomTypeWithMalformedDomain_ThrowsBadRequestAndStoredDomainsStay, SaveMailDomainSettings_CustomTypeWithEmptyDomains_ThrowsBadRequestAndTypeStays, SaveMailDomainSettings_NoneTypeWithMalformedDomains_IgnoresDomainsAndReturnsOk, SaveMailDomainSettings_MemberWithoutSettingsRight_ThrowsForbidden, SaveMailDomainSettings_Saved_WritesTrustedMailDomainSettingsUpdatedAuditEvent`; `SettingsController.cs::SaveMailDomainSettings` | TEST-CONFIRMED [run: FAIL-BUG] — all pass except `SaveMailDomainSettings_CustomTypeWithMalformedDomain_ThrowsBadRequestAndStoredDomainsStay`: after a refused Custom list the portal reports the entries read before the fault, see PS-7 |
| Type `All` with empty `domains` answers 200 | `Common/MailDomainSettingsTests.cs::SaveMailDomainSettings_AllTypeWithEmptyDomains_ReturnsOk` | TEST-CONFIRMED [run: PASS] |
| **Time zone list** | | |
| Owner: 200, non-empty, id and name set | `Common/TimeZonesTests.cs::GetTimeZones_Owner_ReturnsFullList` | TEST-CONFIRMED [run: PASS] |
| DocSpace admin 200; User and Guest 403; anonymous 401 | `Common/TimeZonesTests.cs::GetTimeZones_DocSpaceAdmin_ReturnsList, GetTimeZones_NonAdmin_ThrowsForbidden, GetTimeZones_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| UTC added, ordered by offset; confirmation link accepted | `Common/TimeZonesRulesTests.cs::GetTimeZones_Owner_ListHoldsUtc, GetTimeZones_Owner_ListIsOrderedByBaseUtcOffset, GetTimeZones_SetupWizardLinkWithoutSession_ReturnsList`; `SettingsController.cs::GetTimeZones` | TEST-CONFIRMED [run: PASS] — the link tested is the setup Wizard link of a portal registered without a password; a link with the Administrators role stays CODE-ONLY (`Confirm::HandleAuthenticateAsync`) |
| **Host name during setup** | | |
| Wizard role only; a session without a link passes the scheme but holds no such role, so 403; value is the request host | `Common/TimeZonesRulesTests.cs::GetPortalHostname_OrdinarySession_ThrowsForbidden, GetPortalHostname_OwnerOrdinarySession_ThrowsForbidden, GetPortalHostname_SetupWizardLink_ReturnsTheRequestHost, GetPortalHostname_Anonymous_ThrowsUnauthorized`; `SettingsController.cs::GetPortalHostname` | TEST-CONFIRMED [run: PASS] |
| **Custom domain of a self-hosted portal** | | |
| Anonymous 401 | `Common/EmailActivationAndDnsSettingsTests.cs::SaveDnsSettings_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Self-hosted check first (415), then visibility, then right; normalisation; clearing; refusal; audit | `Hosted/HostedPortalSettingsTests.cs::SaveDnsSettings_OwnerOfHostedPortal_ThrowsUnsupportedMediaType, SaveDnsSettings_UserOfHostedPortal_ThrowsUnsupportedMediaTypeBeforeTheRight`; `Common/DnsSettingsTests.cs::SaveDnsSettings_Owner_MapsTheNameTrimmedAndLowerCased, SaveDnsSettings_EnableFalse_IgnoresTheNameAndClearsTheMapping, SaveDnsSettings_EmptyName_ClearsTheMapping, SaveDnsSettings_MemberWithoutSettingsRight_ThrowsForbiddenAndMappingStays, SaveDnsSettings_NameUnderTheBaseDomain_IsRefusedAndMappingStays, SaveDnsSettings_NameMappedByAnotherPortal_IsRefusedAndMappingStays, SaveDnsSettings_Mapped_WritesDnsSettingsUpdatedAuditEvent`; `Dns::SaveDnsSettingsAsync, CheckCustomDomainAsync` | TEST-CONFIRMED [run: FAIL-BUG] — all pass except `Common/DnsSettingsTests.cs::SaveDnsSettings_NameMappedByAnotherPortal_IsRefusedAndMappingStays`: a name another portal maps is refused and not stored, but the portal then reports it as its mapping, see PS-7. The hidden-section check stays CODE-ONLY (installation configuration) |
| **Content Security Policy follows the domain**: rename called after the save; the rename method was read in part. Not testable here: the moved value is only a Redis cache entry the router reads, no operation reads it back | `Dns::SaveDnsSettingsAsync`; `products/ASC.Files/Core/Helpers/CspSettingsHelper.cs` (`RenameDomainAsync`) | CODE-ONLY |
| **Dismissing the administrator helper** | `Common/AdminHelperTests.cs::CloseAdminHelper_DocSpaceAdmin_MarksViewedForThatAdminOnly, CloseAdminHelper_Owner_ReturnsOk, CloseAdminHelper_NotAnAdministrator_ThrowsUnsupportedMediaTypeAndStoresNothing`; `Hosted/HostedPortalSettingsTests.cs::CloseAdminHelper_OwnerOfHostedPortal_ThrowsUnsupportedMediaType`; `SettingsController.cs::CloseAdminHelper`. The stored flag is read from `webstudio_settings` | TEST-CONFIRMED [run: PASS] — custom mode stays CODE-ONLY (installation configuration) |
| **Personal start page** | | |
| Owner saves two sections, portal settings follow | `Common/DefaultFolderSaveTests.cs::SaveDefaultFolder_Owner_SavesAndPortalSettingsReportIt` | TEST-CONFIRMED [run: PASS] |
| User's choice does not move the owner's | `Common/DefaultFolderSaveTests.cs::SaveDefaultFolder_User_DoesNotMoveOwnersLandingPage` | TEST-CONFIRMED [run: PASS] |
| Room admin and Guest save; anonymous 401 | `Common/DefaultFolderPermissionsTests.cs::SaveDefaultFolder_Member_SetsOwnRoomsListAsStartPage, SaveDefaultFolder_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Allowed list, Guest and My documents 400, audit | `Common/DefaultFolderRulesTests.cs::SaveDefaultFolder_SectionOnTheAllowedList_IsSavedAndReported, SaveDefaultFolder_SectionOffTheAllowedList_ThrowsBadRequestAndChoiceStays, SaveDefaultFolder_GuestChoosesMyDocuments_ThrowsBadRequest, SaveDefaultFolder_Saved_WritesDefaultStartPageSettingsUpdatedAuditEvent` | TEST-CONFIRMED [run: PASS] |
| **E-mail confirmation reminder** | | |
| Owner false, User true, anonymous 401 | `Common/EmailActivationAndDnsSettingsTests.cs::UpdateEmailActivationSettings_Owner_ReturnsSettingsAsSubmitted, UpdateEmailActivationSettings_User_Succeeds, UpdateEmailActivationSettings_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| Stored per member | `Common/EmailActivationStorageTests.cs::UpdateEmailActivationSettings_TwoMembers_EachKeepsTheirOwnValue` (rows of `webstudio_settings`, no operation reads the value back) | TEST-CONFIRMED [run: PASS] |
| **Reading the socket settings**: asserts a body only, see PS-1 | `Common/SocketSettingsTests.cs::GetSocketSettings_Owner_ReturnsSettings, GetSocketSettings_Member_ReturnsSettings` | TEST-CONFIRMED [run: PASS] |
| **Configuring the Content Security Policy** | | |
| Owner and DocSpace admin 200, domain and header | `Csp/CspConfigureTests.cs::ConfigureCsp_Owner_ConfiguresDomains, ConfigureCsp_DocSpaceAdmin_ConfiguresDomains` | TEST-CONFIRMED [run: PASS] |
| Anonymous 401; Room admin, User, Guest 403 "Access denied" | `Csp/CspConfigureTests.cs::ConfigureCsp_Anonymous_ReturnsUnauthorized, ConfigureCsp_ByRole_ReturnsAccessDenied` | TEST-CONFIRMED [run: PASS] |
| **Domains of the Content Security Policy** | `Csp/CspDomainsRulesTests.cs::ConfigureCsp_EntryWithOrWithoutSchemeOrWildcard_IsAccepted, ConfigureCsp_EntryNotAnAsciiAddress_ThrowsBadRequestAndDomainsStay, ConfigureCsp_HeaderLargerThanAllowed_ThrowsForbiddenAndDomainsStay` | TEST-CONFIRMED [run: PASS] |
| **Reading the Content Security Policy** | | |
| All roles and anonymous read configured domain and header | `Csp/CspGetTests.cs::GetCspSettings_Owner_ReturnsConfiguredDomains, GetCspSettings_ByRole_ReturnsConfiguredDomains, GetCspSettings_Anonymous_ReturnsConfiguredDomains` | TEST-CONFIRMED [run: PASS] |
| 304; empty list when nothing is stored | `Csp/CspGetRulesTests.cs::GetCspSettings_NothingConfigured_ReturnsEmptyDomainsAndDefaultHeader, GetCspSettings_IfModifiedSinceIsTheLastModifiedHandedOut_ReturnsNotModifiedWithEmptyBody` | TEST-CONFIRMED [run: PASS] |
| `blob:` in `frame-src`, not in `frame-ancestors` of the test stack (bug 82674) | `Csp/CspGetTests.cs::GetCspSettings_Header_FrameSrcAllowsBlob` | TEST-CONFIRMED |
| **Reading the session lifetime** | | |
| Owner and admin 200, anonymous 401, others 403 "Access denied" | `Cookies/CookieSettingsGetTests.cs::GetCookieSettings_Owner_ReturnsSettings, GetCookieSettings_DocSpaceAdmin_ReturnsSettings, GetCookieSettings_Anonymous_ThrowsUnauthorized, GetCookieSettings_Member_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Body carries `lifeTime` and `enabled` | `Cookies/CookieSettingsUpdateTests.cs::UpdateCookieSettings_LifeTimeExceedsMaximum_IsClampedTo9999`; `Message::GetCookieSettings` | TEST-CONFIRMED [run: PASS] |
| **Changing the session lifetime** | | |
| Owner, admin 200 with the message; anonymous 401; others 403 | `Cookies/CookieSettingsUpdateTests.cs::UpdateCookieSettings_Owner_SavesSettings, UpdateCookieSettings_DocSpaceAdmin_SavesSettings, UpdateCookieSettings_Anonymous_ThrowsUnauthorized, UpdateCookieSettings_Member_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Clamp to 9999 read back | `Cookies/CookieSettingsUpdateTests.cs::UpdateCookieSettings_LifeTimeExceedsMaximum_IsClampedTo9999` | TEST-CONFIRMED [run: PASS] |
| 0 or less clears; 402 when hidden; audit | `Cookies/CookieSettingsRulesTests.cs::UpdateCookieSettings_LifeTimeZeroOrLess_ClearsTheLifeTime, UpdateCookieSettings_Saved_WritesCookieSettingsUpdatedAuditEvent`; `Message::UpdateCookieSettings` | TEST-CONFIRMED [run: PASS] — the 402 of a hidden section stays CODE-ONLY (installation configuration) |
| **Sessions after a lifetime change** | `Cookies/CookieSettingsRulesTests.cs::UpdateCookieSettings_PositiveLifeTime_TokenIssuedBeforeIsRejected, UpdateCookieSettings_ChangedByDocSpaceAdmin_OwnersEarlierTokenIsRejected` (the token held before is refused with 401, for `enabled` true and false and after a DocSpace admin's change; a new sign-in works) | TEST-CONFIRMED [run: PASS] — the logout of active connections with `enabled` true stays CODE-ONLY |
| **Reading the banner flag** | `Banners/BannersVisibilityGetTests.cs::GetTenantBannerSettings_Owner_ReturnsSettings, GetTenantBannerSettings_Member_ReturnsSettings`; `Banners/BannersVisibilityGetPermissionsTests.cs::GetTenantBannerSettings_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| **Sign-in methods of the portal** | | |
| Anonymous, `[AllowNotPayment]`, also at `capabilities.json`; LDAP on standalone or with the visible setting and the `ldap` quota; providers only with `oauthEnabled` (standalone or the `oauth` quota), sorted by the IP country, enabled ones, Facebook / Apple ID dropped for mobile apps on standalone; SSO URL `/sso/login` and label when SSO is on; each block in its own `try` that logs and leaves the method off; identity server by visible setting | `web/ASC.Web.Api/Api/CapabilitiesController.cs::_log, GetPortalCapabilities`; `web/ASC.Web.Api/ApiModels/ResponseDto/CapabilitiesDto.cs::CapabilitiesDto`; yaml `getPortalCapabilities` | CODE-ONLY |
| Scenario "Anonymous login screen": anonymous and owner 200 with `providers` | `web/ASC.Web.Api.Tests/Tests/01_Capabilities/CapabilitiesTests.cs::GetCapabilities_Anonymous_ReturnsCapabilities, GetCapabilities_Owner_ReturnsCapabilities` | TEST-CONFIRMED [run: PASS] |
| **Setting the banner flag** | | |
| Anonymous 401 | `SecBanners/BannersVisibilitySetPermissionsTests.cs::SetTenantBannerSettings_Anonymous_ThrowsUnauthorized` | TEST-CONFIRMED [run: PASS] |
| 402 outside Enterprise before the right; 403; save and audit | `SecBanners/BannersVisibilitySetEditionTests.cs::SetTenantBannerSettings_NotEnterprise_ThrowsPaymentRequiredBeforeTheRight, SetTenantBannerSettings_OwnerNotEnterprise_ThrowsPaymentRequiredAndFlagStays`; `SettingsController.cs::SetTenantBannerSettings` | TEST-CONFIRMED [run: PASS] for the 402 before the right; the 403, the save and the audit on Enterprise stay CODE-ONLY (the stand has no license file) |
| **Module key of a module event** | `Portal/ModuleEvents/ModuleEventKeyTests.cs::SendModuleEvent_MissingOrUnknownKey_ThrowsUnauthorized, SendModuleEvent_UnknownKeyWithSignedInOwner_ThrowsUnauthorized`; `Module::SendModuleEvent, FindModule, TryParseHash, IsAllowed` | TEST-CONFIRMED [run: PASS] for the 401 of a missing or unknown key; the 403 of another portal's key stays CODE-ONLY (the stand configures no module key) |
| **Addressee of a module event** | `Portal/ModuleEvents/ModuleEventKeyTests.cs::SendModuleEvent_BodyOver64Kb_ThrowsPayloadTooLarge`; `Module::SendModuleEvent` | TEST-CONFIRMED [run: PASS] for the 413 of a body over 64 KB, refused before the key; the 400 and 404 stay CODE-ONLY (they follow a valid key, which the stand does not configure) |
| **Delivery of a module event**: needs a configured module key, which the stand does not have | `Module::SendModuleEvent`; `common/ASC.Core.Common/Notify/Signalr/PluginSocketManager.cs::SendAsync` | CODE-ONLY |
| **Reading one skill file** | | |
| Foreign file id: 404, file not fetched | `Unit/storage/__tests__/roomSkills.test.ts:123-129` (unit test) | TEST-CONFIRMED [run: NO-LINK] |
| 400 for a missing parameter | `AiSkills/SkillReadRulesTests.cs::GetRoomSkill_MissingRoomOrSkill_ThrowsBadRequest` | TEST-CONFIRMED [run: PASS] |
| 256 KiB cut | `AiSkills/SkillReadRulesTests.cs::GetRoomSkill_FileLargerThan256KiB_IsCutAt256KiB` | TEST-CONFIRMED [run: PASS] |
| **Requests to generate a skill** | | |
| Other folder 400 before the model | `Unit/skills/__tests__/generateSkill.test.ts` "refuses a folder that is not an Instructions room before calling the model" | TEST-CONFIRMED [run: NO-LINK] |
| Control characters only: 400, model not called | `Unit/skills/__tests__/generateSkill.test.ts` "refuses a description of control characters only before calling the model" | TEST-CONFIRMED [run: NO-LINK] |
| Access first; field limits; 404; 403 | `AiSkills/SkillGenerateRulesTests.cs::GenerateSkill_GuestWithInvalidBody_ThrowsForbiddenBeforeTheBodyIsRead, GenerateSkill_FieldOutOfLimits_ThrowsBadRequest, GenerateSkill_FolderThatDoesNotExist_ThrowsNotFound, GenerateSkill_MemberWhoCannotCreateInTheRoom_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| **Result of generating a skill** | | |
| Frontmatter rebuilt, tag dropped, nothing saved | `Unit/skills/__tests__/generateSkill.test.ts` "writes the frontmatter itself and returns the file without saving it" | TEST-CONFIRMED [run: NO-LINK] |
| Name folding and 64 characters | `Unit/skills/__tests__/generateSkill.test.ts` "lower-cases the title and folds everything else into single hyphens" | TEST-CONFIRMED [run: NO-LINK] |
| Fallback description | `Unit/skills/__tests__/generateSkill.test.ts` "falls back to the user's words when the model wrote no description" | TEST-CONFIRMED [run: NO-LINK] |
| **Failures of generating a skill** | | |
| No profile: error type asserted; the 503 comes from that type | `Unit/skills/__tests__/generateSkill.test.ts` "answers 503 without a profile"; `Skills::NoSkillProfileError` | TEST-CONFIRMED [run: NO-LINK] |
| `empty_answer` 502; `providerMessage` filter | `AiSkills/SkillGenerateRulesTests.cs::GenerateSkill_ModelAnswersNothing_ThrowsBadGatewayWithEmptyAnswerCode, GenerateSkill_ProviderRefusesTheKey_DoesNotRelayTheProviderText, GenerateSkill_ProviderRateLimit_RelaysTheProviderText` (a blank answer; a 401 whose text is not relayed; a 429 whose text is) | TEST-CONFIRMED [run: PASS] — the lack-of-credit and spending-limit branches of the filter stay CODE-ONLY |

## Covered by other specifications

| Operation | Covered by |
|---|---|
| `aiPromptsCreate`, `aiPromptsUpdate`, `aiPromptsMove`, `aiPromptsDelete`, `aiPromptsList`, `aiPromptsGetById`, `aiPromptsCreateFolder`, `aiPromptsRenameFolder`, `aiPromptsDeleteFolder`, `aiPromptsListFolders`, `aiPromptsExport` | `ai-agents`, "Prompt library" (it names them as "the `aiPrompts*` operations: create, update, move, delete, get-by-id and list ...") |
| `terminateCustomerOperationsReport`, `createCustomerServiceUsageReport`, `getCustomerServiceUsageReport`, `terminateCustomerServiceUsageReport`, `createCustomerMonthlyUsageReport`, `getCustomerMonthlyUsageReport`, `terminateCustomerMonthlyUsageReport` | `billing`, "Wallet usage per service and per month, and their reports" ("Each of the three reads SHALL have a report trio") |
| `getTotalServiceLimit`, `getGlobalServiceLimit`, `getParticipantServiceLimits`, `setParticipantServiceLimits`, `disableParticipantServiceLimits` | `billing`, "Managing the AI spending limits" (the operations under `portal/payment/servicelimit`) |
| `getAuditTrailTypes`, `getAuditTrailMappers` | `history-and-audit`, scenario "Types and mappers catalogues" (`audit/types`, `audit/mappers`) |
| `getLoginEventsByFilter` | `history-and-audit`, "Reading the login history" (`login/filter`) |

These specifications name the operations in words or by route, so `coverage.py`, which looks for the operationId,
keeps listing them.

## Differences between the yaml and the server

| Operation | yaml | Server | Source |
|---|---|---|---|
| `getTimeZones` | "not for a normal logged-in session": needs a confirmation link | An ordinary session of the owner or a DocSpace admin gets 200: a request with no link passes the scheme if signed in, and the role decides | `SettingsController.cs::GetTimeZones`; `Confirm::HandleAuthenticateAsync`; `Common/TimeZonesTests.cs::GetTimeZones_Owner_ReturnsFullList, GetTimeZones_DocSpaceAdmin_ReturnsList` |
| `saveDnsSettings` | 200 "Confirmation that the DNS mapping was updated", a string | The code returns null, so there is no confirmation text | `SettingsController.cs::SaveDnsSettings`; `Dns::SaveDnsSettingsAsync` |
| `saveDnsSettings` | 400 when the name "is reserved or already used by another portal" (until this branch: 500 when it is "already the alias or mapped domain of a portal, this one included") | A refused name answers 400 (`ArgumentException`; a plain `Exception`, 500, before); the portal's own default address (alias plus base domain) is accepted before that check, which the new text, naming another portal, allows | `SettingsController.cs::SaveDnsSettings`; `Dns::CheckCustomDomainAsync` |
| `getTenantBannerSettings`, `setTenantBannerSettings` | The flag "only takes effect on" a self-hosted installation; on hosted portals banners are always shown | No server code found that reads the flag apart from these two operations, per the CodeGraph index, not LSP. Any such rule would be in the client, which was not read, so the spec does not state it | `SettingsController.cs::GetTenantBannerSettings, SetTenantBannerSettings` |
| `getSocketSettings` | "Base URL of the portal's real-time notification hub" | See PS-1 | `SettingsController.cs::GetSocketSettings` |
| `aiContextGetRoomSkill` | 403 mentions "the room named by `entityId`" | The operation has no `entityId`; its parameters are `cloud`, `roomId`, `skillId` | yaml `aiContextGetRoomSkill`; `common/ASC.AI.Chat/app/controllers/contextController.ts:65-73` |
| `sendModuleEvent` | Route spelled `portal/moduleevents`, header parameter `x-Module-Key` | Code spells `portal/moduleEvents` and `X-Module-Key`; assumed to make no difference to a caller, since ASP.NET routes and HTTP headers are case-insensitive | `Module::ModuleEventsController` |

## Left out

No operation of the owned tags is left out: 19 are in requirements and 26 are listed under "Covered by". Details
left out on purpose: the directives of the policy `header` (installation configuration), which browsers enforce it
(not a server rule), and what the socket service does with an event after the hand-over (it belongs to the
Node service).

## Suspected defects

| # | Where | What the server does | Evidence | Evidence kind |
|---|---|---|---|---|
| PS-1 | `getSocketSettings`, `SettingsController.cs::GetSocketSettings` | Reads the configuration key `web:hub`, which in the default configuration is a section holding `url` and `internal`, so it has no value of its own and the answer's `url` is empty. The two reads of the same setting for `getPortalSettings` use `web:hub:url`. The test asserts only that a body came back | `SettingsController.cs::GetPortalSettings, GetSocketSettings`; `../buildtools/config/appsettings.json:190-193`; `common/ASC.AppHost/Configuration/ProjectConfigurator.cs::AddProjectWithDefaultConfiguration, AddProjectDocker` sets only `web:hub:internal`; `Common/SocketSettingsTests.cs::GetSocketSettings_Owner_ReturnsSettings`. Deployment environments that set a flat `web:hub` were not checked | red by code reading |
| PS-2 | `saveMailDomainSettings`, `SettingsController.cs::SaveMailDomainSettings` | Stores the request's `inviteUsersAsVisitors` in a setting named `InviteAsUsers`, an opposite meaning, and the CodeGraph index shows no reader of that setting (LSP not run) | `SettingsController.cs::SaveMailDomainSettings`; `web/ASC.Web.Core/StudioTrustedDomainSettings.cs::StudioTrustedDomainSettings` | red by code reading |
| PS-3 | `configureDeepLink`, `SettingsController.cs::ConfigureDeepLink` | A body without `deepLinkSettings` fails on a null reference: 500 for a request fault. The yaml documented the 500 until `c096f23fa9` removed it; the code is unchanged | `SettingsController.cs::ConfigureDeepLink` | FIXED `488d081cbc`: 400 (`DeepLinkMissingSettingsTests.cs`, prove-red 2026-11-24) |
| PS-4 | `configureCsp`, `SecurityController.cs::ConfigureCsp` | A `null` entry in `domains` fails on a null reference: 500 for a request fault. The yaml documented the 500 until `c096f23fa9` removed it; on `feature/personal-plugins` the address check moved to `CspSettings.IsValidDomain`, which still reads the entry without a null check | `SecurityController.cs::ConfigureCsp`; `CspSettings.cs::IsValidDomain` | FIXED `488d081cbc`: 400 (`CspNullDomainTests.cs`, prove-red 2026-11-24); `ConfigureCsp` now refuses a null entry before it reaches `CspSettings.IsValidDomain`, which still has no null check of its own |
| PS-5 | `saveDnsSettings`, `Dns::SaveDnsSettingsAsync` | A malformed or taken name and a hidden section answer 500 through plain exceptions, not 400 or 402 as the sibling settings do. The yaml documented the 500 until `c096f23fa9` removed it; the code is unchanged | `Dns::SaveDnsSettingsAsync`; `SettingsController.cs::SaveDnsSettings`; compare `Message::UpdateCookieSettings` | FIXED `488d081cbc`: 400 for the name (`DnsSettingsValidationTests.cs`, prove-red 2026-11-24), 402 for a hidden section (not tested) |
| PS-6 | `closeAdminHelper`, `SettingsController.cs::CloseAdminHelper` | A signed-in non-administrator of a self-hosted portal gets 415 instead of 403, one branch for a role and for an edition. The yaml documents it | `SettingsController.cs::CloseAdminHelper` | red by code reading |
| PS-7 | `saveMailDomainSettings`, `SettingsController.cs::SaveMailDomainSettings`; `saveDnsSettings`, `Dns::SaveDnsSettingsAsync` | Both change the current tenant object before the check that can refuse the request: the mail domains clear and refill `TrustedDomains`, the DNS save sets `MappedDomain` before `SaveTenantAsync` refuses a name another portal maps. The refusal is answered (400, 500) and the database keeps the old value, but that object is the cached tenant, so the portal then reports the refused value: the entries read before the malformed one, or the other portal's domain as its own mapping | `Common/MailDomainSettingsTests.cs::SaveMailDomainSettings_CustomTypeWithMalformedDomain_ThrowsBadRequestAndStoredDomainsStay`; `Common/DnsSettingsTests.cs::SaveDnsSettings_NameMappedByAnotherPortal_IsRefusedAndMappingStays` (reads `tenants_tenants.mappeddomain`: unchanged) | red in a test run — red test, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
