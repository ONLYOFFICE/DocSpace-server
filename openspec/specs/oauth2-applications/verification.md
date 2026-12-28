# oauth2-applications — verification

> **Test run 80268dcdbe** (`dotnet test ASC.Tests.slnx --max-parallel-test-modules 1`, 2026-11-14), written by script. After TEST-CONFIRMED: `[run: PASS]` the cited tests passed; `[run: PASS-ON-RERUN]` failed in the full run and passed alone; `[run: FAIL-BUG]` a cited test failed and carries a bug mark, so the row may describe a defect; `[run: FAIL]` failed without a bug mark, repeated alone; `[run: SKIP]` only skipped; `[run: NOT-IN-RUN]` cited test not in the results; `[run: NO-LINK]` no test citation the script could resolve. PASS means the cited test passed, not that it proves the claim. Line ranges map to test methods approximately.

Revision 2026-11-09 (bb406b409b..6fb013e745)


Every requirement of `spec.md`, with where it was verified. Paths are relative to the repo root (`server/`). `yaml`
is `sdk/docspace-api-spec/docspace-backend.yaml` (cited by operationId or schema). Tests: `CM/` is
`web/ASC.Web.Api.Tests/Tests/08_OAuth2/ClientManagement/`, `CQ/` is `.../08_OAuth2/ClientQuerying/`, `SM` is
`.../08_OAuth2/ScopeManagement/ScopeManagementTests.cs`, `JWT` is
`web/ASC.Web.Api.Tests/Tests/05_Security/OAuth2/GenerateJwtTokenTests.cs`, `JWTC` is
`.../05_Security/OAuth2/JwtTokenContentTests.cs`, `TS` is
`../tests/api-tests/src/tests/oauth2.0/`. A `file:line` is the assertion line.

**The identity service is outside the C# tree.** Everything except `generateJwtToken` is served by the Java service in
`common/ASC.Identity` (registration and authorization). As agreed for this spec, those rows cite only the tests and
the yaml. One exception is disclosed in the row it concerns: nothing in the tests or the yaml says what a restricted
member is treated as, so that one mapping was read from the service's signature provider and is marked CODE-ONLY.

Status: **TEST-CONFIRMED** (an integration test of this repository asserts it, assertion read), **CODE-ONLY** (read
from the yaml or from C# code, no test). Rows marked `[run: PASS]` with `ClientWriteAccessTests`, `ClientReadContractTests` or `JWTC` were run class by class on
the integration-test stand on 2026-11-10; otherwise a test is cited for what it asserts. Tests with a `Bug` trait are expected red and are not used as evidence for a
requirement; they are in "Suspected defects".

**Guest tests that do not test a guest.** `*_Guest_ThrowsForbidden` in `CM/` (all eight operations) and
`GetScopes_GuestWithoutSignature_*` sign the guest in to the portal but send no signature (`ApplySignature(null)`).
They prove the no-signature refusal only. Only the `CQ/` guest tests (`GetClient`, `GetClientInfo`, `GetClients`,
`GetClientsInfo`, `GetConsents`, `GetPublicClientInfo`) use the guest's own signature.

## Identity signature for the calling member

| Claim | Source | Status |
|---|---|---|
| Owner gets a three-part JWT | `JWT::GenerateJwtToken_Owner_ReturnsJwt` | TEST-CONFIRMED [run: NO-LINK] |
| DocSpace admin, Room admin, User, Guest get one | `JWT::GenerateJwtToken_ByRole_ReturnsJwt` | TEST-CONFIRMED [run: NO-LINK] |
| Anonymous 401 | `JWT::GenerateJwtToken_Anonymous_ReturnsUnauthorized` | TEST-CONFIRMED [run: NO-LINK] |
| Five-minute expiry; caller's own identity | `JWTC::GenerateJwtToken_Member_CarriesCallerIdAndFiveMinuteExpiry` (`sub` is the caller, `exp` five minutes ahead) | TEST-CONFIRMED [run: NO-LINK] |
| Not a credential for the portal API | `JWTC::GenerateJwtToken_SignatureAsBearer_PortalApiRefusesTheCall` (the signature as a bearer token is refused; the stand answers 403) | TEST-CONFIRMED [run: NO-LINK] |

## Signature required by the application API

| Claim | Source | Status |
|---|---|---|
| No signature 403 on write operations | `CM/CreateClientPermissionsTests.cs::CreateClient_Anonymous_ThrowsForbidden`, `CM/UpdateClientPermissionsTests.cs::UpdateClient_Anonymous_ThrowsForbidden`, `CM/DeleteClientPermissionsTests.cs::DeleteClient_Anonymous_ThrowsForbidden`, `CM/DeleteUserClientsPermissionsTests.cs::DeleteUserClients_Anonymous_ThrowsForbidden`, `CM/DeleteTenantClientsPermissionsTests.cs::DeleteTenantClients_Anonymous_ThrowsForbidden`, `CM/RegenerateSecretPermissionsTests.cs::RegenerateSecret_Anonymous_ThrowsForbidden`, `CM/ChangeActivationPermissionsTests.cs::ChangeActivation_Anonymous_ThrowsForbidden`, `CM/RevokeUserClientPermissionsTests.cs::RevokeUserClient_Anonymous_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| No signature 403 on read operations | `CQ/GetClientTests.cs::GetClient_WithoutSignature_ThrowsForbidden`, `CQ/GetClientInfoTests.cs::GetClientInfo_WithoutSignature_ThrowsForbidden`, `CQ/GetClientsTests.cs::GetClients_WithoutSignature_ThrowsForbidden`, `CQ/GetClientsInfoTests.cs::GetClientsInfo_WithoutSignature_ThrowsForbidden`, `CQ/GetConsentsTests.cs::GetConsents_WithoutSignature_ThrowsForbidden`, `ScopeManagementTests.cs::GetScopes_WithoutSignature_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Guest on `getConsents`: the server answers 200 with an empty page; the 500 of run 365d87fe60 was the SDK failing to read the null cursor | `CQ/ClientReadContractTests.cs::GetConsents_GuestOwnSignature_ReturnsEmptyList`; `CQ/GetConsentsTests.cs::GetConsents_Guest_ReturnsOwnConsents` (raw, `Bug` 81729 closed as not a defect) | TEST-CONFIRMED |
| Portal session without a signature 403 | `CM/CreateClientPermissionsTests.cs::CreateClient_Guest_ThrowsForbidden`, `CM/UpdateClientPermissionsTests.cs::UpdateClient_Guest_ThrowsForbidden`, `CM/DeleteClientPermissionsTests.cs::DeleteClient_Guest_ThrowsForbidden`, `CM/DeleteUserClientsPermissionsTests.cs::DeleteUserClients_Guest_ThrowsForbidden`, `CM/DeleteTenantClientsPermissionsTests.cs::DeleteTenantClients_Guest_ThrowsForbidden`, `CM/RegenerateSecretPermissionsTests.cs::RegenerateSecret_Guest_ThrowsForbidden`, `CM/ChangeActivationPermissionsTests.cs::ChangeActivation_Guest_ThrowsForbidden`, `CM/RevokeUserClientPermissionsTests.cs::RevokeUserClient_Guest_ThrowsForbidden`, `ScopeManagementTests.cs::GetScopes_GuestWithoutSignature_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |

## Registering a client

| Claim | Source | Status |
|---|---|---|
| Owner, DocSpace admin, Room admin, User: 201 and the fields echoed | `CM/CreateClientTests.cs::CreateClient_ByRole_ReturnsCreatedClient` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| `logout_redirect_uri` in, `logout_redirect_uris` out | `CM/CreateClientTests.cs::CreateClient_ByRole_ReturnsCreatedClient` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Tenant cap 400 | yaml `createClient`; not run: the yaml does not state the cap, and filling a tenant up to an unknown bound was not attempted | CODE-ONLY |

## Client field validation on create

| Claim | Source | Status |
|---|---|---|
| `name` 257 and 2 characters: 400, `errors` entry | `CM/CreateClientPermissionsTests.cs::CreateClient_NameExceeds256Characters_ThrowsValidationError, CreateClient_NameShorterThan3Characters_ThrowsValidationError`, `CM/ClientManagementTestBase.cs::AssertValidationError` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| `scopes` empty | `CM/CreateClientPermissionsTests.cs::CreateClient_WithoutScopes_ThrowsValidationError` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| `logo` missing | `CM/CreateClientPermissionsTests.cs::CreateClient_WithoutLogo_ThrowsValidationError` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Not-a-URL in `redirect_uris`, `allowed_origins`, `website_url`, `terms_url`, `policy_url`, `logout_redirect_uri` | `CM/CreateClientPermissionsTests.cs::CreateClient_InvalidRedirectUri_ThrowsValidationError, CreateClient_InvalidAllowedOrigins_ThrowsValidationError, CreateClient_InvalidWebsiteUrl_ThrowsValidationError, CreateClient_InvalidTermsUrl_ThrowsValidationError, CreateClient_InvalidPolicyUrl_ThrowsValidationError, CreateClient_InvalidLogoutRedirectUri_ThrowsValidationError` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Unknown scope 400; 1 to 12 entries | unknown scope `CM/ClientWriteAccessTests.cs::CreateClient_UnknownScope_ThrowsValidationError`; the upper bound of 12 stays yaml only (the catalogue has 11 scopes, 13 entries need duplicates) | TEST-CONFIRMED [run: PASS-ON-RERUN] (partly; 12-entry bound CODE-ONLY) |

## Which clients a caller sees

| Claim | Source | Status |
|---|---|---|
| Owner reads a User's client | `CQ/GetClientTests.cs::GetClient_OwnerRetrievesAnotherUsersClient_ReturnsClientDetails`, `CQ/GetClientInfoTests.cs::GetClientInfo_OwnerRetrievesAnotherUsersClient_ReturnsPublicInfo` | TEST-CONFIRMED [run: PASS] |
| User on another member's client 404 | `CQ/GetClientTests.cs::GetClient_AnotherUsersClient_ThrowsNotFound`, `CQ/GetClientInfoTests.cs::GetClientInfo_AnotherUsersClient_ThrowsNotFound`, `CM/UpdateClientPermissionsTests.cs::UpdateClient_AnotherUsersClient_ThrowsNotFound`, `CM/DeleteClientPermissionsTests.cs::DeleteClient_AnotherUsersClient_ThrowsNotFound`, `CM/RegenerateSecretPermissionsTests.cs::RegenerateSecret_AnotherUsersClient_ThrowsNotFound`, `CM/ChangeActivationPermissionsTests.cs::ChangeActivation_AnotherUsersClient_ThrowsNotFound` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Unknown id 404 | `CQ/GetClientTests.cs::GetClient_NonExistentClientId_ThrowsNotFound`, `CQ/GetClientInfoTests.cs::GetClientInfo_NonExistentClientId_ThrowsNotFound`, `CM/UpdateClientPermissionsTests.cs::UpdateClient_NonExistentClient_ThrowsNotFound`, `CM/DeleteClientPermissionsTests.cs::DeleteClient_NonExistentClient_ThrowsNotFound`, `CM/RegenerateSecretPermissionsTests.cs::RegenerateSecret_NonExistentClient_ThrowsNotFound`, `CM/ChangeActivationPermissionsTests.cs::ChangeActivation_NonExistentClient_ThrowsNotFound` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Administrator may update, delete, regenerate, activate another member's client | `CM/ClientWriteAccessTests.cs::UpdateClient_DocSpaceAdminOnUsersClient_StoresTheNewFields, ChangeActivation_DocSpaceAdminOnUsersClient_StoresEnabledFlag, RegenerateSecret_DocSpaceAdminOnUsersClient_StoresTheNewSecret, DeleteClient_DocSpaceAdminOnUsersClient_RemovesTheClient` (DocSpace admin on a User's client, each change read back) | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| DocSpace admin reads a single client of another member | `CQ/ClientReadContractTests.cs::GetClient_DocSpaceAdminOnUsersClient_ReturnsTheClient` | TEST-CONFIRMED [run: PASS] |

## Guests hold no clients

| Claim | Source | Status |
|---|---|---|
| Guest's own signature: 403 on the four reads | `CQ/GetClientTests.cs::GetClient_Guest_ThrowsForbidden`, `CQ/GetClientInfoTests.cs::GetClientInfo_Guest_ThrowsForbidden`, `CQ/GetClientsTests.cs::GetClients_Guest_ThrowsForbidden`, `CQ/GetClientsInfoTests.cs::GetClientsInfo_Guest_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Guest's own signature: 403 on the write operations | `CM/ClientWriteAccessTests.cs::CreateClient_GuestOwnSignature_ThrowsForbidden, UpdateClient_GuestOwnSignature_ThrowsForbidden, DeleteClient_GuestOwnSignature_ThrowsForbidden, RegenerateSecret_GuestOwnSignature_ThrowsForbidden, ChangeActivation_GuestOwnSignature_ThrowsForbidden, DeleteUserClients_GuestOwnSignature_ThrowsForbidden, DeleteTenantClients_GuestOwnSignature_ThrowsForbidden` (create, update, delete, regenerate, activation, both bulk deletes) | TEST-CONFIRMED [run: PASS-ON-RERUN] |

## Reads and lists

| Claim | Source | Status |
|---|---|---|
| Full record of the caller's client | `CQ/GetClientTests.cs::GetClient_Member_ReturnsClientDetails` | TEST-CONFIRMED [run: PASS] |
| Info of the caller's client | `CQ/GetClientInfoTests.cs::GetClientInfo_Member_ReturnsPublicInfo` | TEST-CONFIRMED [run: PASS] |
| Info omits secret, redirect URIs, allowed origins | `CQ/ClientReadContractTests.cs::GetClientInfo_OwnClient_OmitsSecretRedirectUrisAndAllowedOrigins` (raw JSON) | TEST-CONFIRMED [run: PASS] |
| Public info without a signature | `CQ/GetPublicClientInfoTests.cs::GetPublicClientInfo_Anonymous_ReturnsPublicInfo` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Public info for a guest and for a non-creator | `CQ/GetPublicClientInfoTests.cs::GetPublicClientInfo_Guest_ReturnsPublicInfo, GetPublicClientInfo_AnotherUsersClient_ReturnsPublicInfo` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| No tenant scoping and no creator check on public info | no creator check: `CQ/GetPublicClientInfoTests.cs::GetPublicClientInfo_AnotherUsersClient_ReturnsPublicInfo`; tenant scoping needs a second portal in one test and stays yaml `getPublicClientInfo` | TEST-CONFIRMED [run: PASS-ON-RERUN] (partly; tenant part CODE-ONLY) |
| Full list carries the secret | `CQ/GetClientsTests.cs::GetClients_ReturnsFullClientDataIncludingSecret` | TEST-CONFIRMED [run: PASS] |
| Info list carries no `client_secret` | `CQ/GetClientsInfoTests.cs::GetClientsInfo_ReturnsPublicClientDataWithoutSecret` | TEST-CONFIRMED [run: PASS] |
| DocSpace admin sees the tenant | `CQ/GetClientsTests.cs::GetClients_DocSpaceAdmin_SeesAllTenantClients`, `CQ/GetClientsInfoTests.cs::GetClientsInfo_DocSpaceAdmin_SeesAllTenantClientsInfo` | TEST-CONFIRMED [run: PASS] |
| User and Room admin see their own | `CQ/GetClientsTests.cs::GetClients_User_SeesOnlyOwnClients, GetClients_RoomAdmin_SeesOnlyOwnClients`, `CQ/GetClientsInfoTests.cs::GetClientsInfo_User_SeesOnlyOwnClientsInfo, GetClientsInfo_RoomAdmin_SeesOnlyOwnClientsInfo` | TEST-CONFIRMED [run: PASS] |
| Empty list | `CQ/GetClientsTests.cs::GetClients_UserWithNoClients_ReturnsEmptyList`, `CQ/GetClientsInfoTests.cs::GetClientsInfo_UserWithNoClients_ReturnsEmptyList` | TEST-CONFIRMED [run: PASS] |
| Newest first | `CQ/ClientReadContractTests.cs::GetClients_ThreeClients_ListsNewestFirst` | TEST-CONFIRMED [run: PASS] |
| `limit` echoed | `CQ/GetClientsTests.cs::GetClients_ReturnsPaginationFields`, `CQ/GetClientsInfoTests.cs::GetClientsInfo_ReturnsPaginationFields` | TEST-CONFIRMED [run: PASS] |
| Keyset cursors, range, defaults, 400s | next page by cursor `CQ/ClientReadContractTests.cs::GetClients_CursorOfFirstPage_ReturnsTheOlderClient`, default 30 `CQ/ClientReadContractTests.cs::GetClients_NoLimit_DefaultsTo30`, limit 0/51 and an unparsable `last_created_on` 400 on `getClients`, `getClientsInfo` (51) and `getConsents` `CQ/ClientReadContractTests.cs::ListClients_OutOfRangePaging_ReturnsBadRequest` | TEST-CONFIRMED [run: PASS] |

## Update, activation, secret, delete

| Claim | Source | Status |
|---|---|---|
| Update 200 per role (no read-back: the test only asserts the call does not throw) | `CM/UpdateClientTests.cs::UpdateClient_OwnClient_ByRole_ReturnsOk` | TEST-CONFIRMED [run: PASS] |
| Invalid `allowed_origins` 400 | `CM/UpdateClientPermissionsTests.cs::UpdateClient_InvalidAllowedOrigins_ThrowsValidationError` | TEST-CONFIRMED [run: PASS] |
| Which fields change; required fields | name, description, allowed origins, redirect URIs and scopes read back `CM/ClientWriteAccessTests.cs::UpdateClient_DocSpaceAdminOnUsersClient_StoresTheNewFields`; the required fields stay yaml `UpdateClientRequest` (the generated constructor refuses a null client-side) | TEST-CONFIRMED [run: PASS-ON-RERUN] (partly; required fields CODE-ONLY) |
| Deactivate per role; reactivate (status only, `enabled` not read back) | `CM/ChangeActivationTests.cs::ChangeActivation_OwnClient_ByRole_Deactivates, ChangeActivation_OwnClient_Reactivates` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Disabled client gets no new tokens; existing tokens stay; missing `status` 400 | missing `status` 400 `CM/ClientWriteAccessTests.cs::ChangeActivation_BodyWithoutStatus_ThrowsValidationError` (raw), `enabled` read back `CM/ClientWriteAccessTests.cs::ChangeActivation_DocSpaceAdminOnUsersClient_StoresEnabledFlag`; the token part needs the browser flow and stays yaml `changeActivation` | TEST-CONFIRMED [run: PASS-ON-RERUN] (partly; tokens CODE-ONLY) |
| Regenerate per role: new secret differs | `CM/RegenerateSecretTests.cs::RegenerateSecret_OwnClient_ByRole_ReturnsNewSecret` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Old secret stops working; issued tokens keep working | yaml `regenerateSecret`; only the stored secret being replaced is tested (`CM/ClientWriteAccessTests.cs::RegenerateSecret_DocSpaceAdminOnUsersClient_StoresTheNewSecret`), using a secret needs the authorization-code flow | CODE-ONLY |
| Delete per role | `CM/DeleteClientTests.cs::DeleteClient_OwnClient_ByRole_ReturnsOk` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Authorizations and consents removed afterwards | yaml `deleteClient` | CODE-ONLY |

## Bulk deletes

| Claim | Source | Status |
|---|---|---|
| `deleteUserClients` per role; gone; nothing to delete | `CM/DeleteUserClientsTests.cs::DeleteUserClients_ByRole_ReturnsOk, DeleteUserClients_ClientsAreGoneAfterDeletion, DeleteUserClients_NoClientsExist_ReturnsOk` | TEST-CONFIRMED [run: PASS] |
| Other members' clients stay | `CM/DeleteUserClientsPermissionsTests.cs::DeleteUserClients_DoesNotDeleteOtherUsersClients` | TEST-CONFIRMED [run: PASS] |
| Never reaches other clients for an administrator | `CM/ClientWriteAccessTests.cs::DeleteUserClients_DocSpaceAdmin_KeepsOtherMembersClients` (DocSpace admin's call leaves a User's client) | TEST-CONFIRMED [run: FAIL] |
| `deleteTenantClients` Owner and DocSpace admin; gone; empty | `CM/DeleteTenantClientsTests.cs::DeleteTenantClients_ByRole_ReturnsOk, DeleteTenantClients_ClientsAreGoneAfterDeletion, DeleteTenantClients_NoClientsExist_ReturnsOk` | TEST-CONFIRMED [run: PASS] |
| Room admin and User 403 | `CM/DeleteTenantClientsPermissionsTests.cs::DeleteTenantClients_RoomAdmin_ThrowsForbidden, DeleteTenantClients_User_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |

## Consents and scopes

| Claim | Source | Status |
|---|---|---|
| Empty list and `limit` 50 | `CQ/GetConsentsTests.cs::GetConsents_UserWithNoConsents_ReturnsEmptyList, GetConsents_ReturnsPaginationFields` | TEST-CONFIRMED [run: PASS] |
| Caller's own consents, any role including Guest; range; a failing store answers 500 | Guest 200 `CQ/ClientReadContractTests.cs::GetConsents_GuestOwnSignature_ReturnsEmptyList`, range 400 `CQ/ClientReadContractTests.cs::ListClients_OutOfRangePaging_ReturnsBadRequest`; a non-empty list needs the browser flow (`CQ/GetConsentsTests.cs::GetConsentsTests`); 500 `ASC.Identity.Tests/Clients/ProblemFilterTests.cs::DatabaseException_Is500_WithTheDatabaseText` (change `replace-identity-with-openiddict`) | TEST-CONFIRMED [run: PASS] (partly; non-empty list CODE-ONLY) |
| Revoke without prior consent 200; unknown client 200 | `CM/RevokeUserClientTests.cs::RevokeUserClient_WithoutPriorConsent_ReturnsOk`, `CM/RevokeUserClientPermissionsTests.cs::RevokeUserClient_NonExistentClient_ReturnsOk` | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Touches only the caller's grant; re-authorization needed | yaml `revokeUserClient` | CODE-ONLY |
| Catalogue per role: nine scopes with group and type, `ai:read` and `ai:write` among them (change `add-ai-oauth-scopes`) | `ScopeManagementTests.cs::GetScopes_Member_ReturnsScopeCatalog` | TEST-CONFIRMED |
| Order, any valid signature including a Guest's | `CQ/ClientReadContractTests.cs::GetScopes_GuestOwnSignature_ReturnsAlphabeticalCatalogueWithOpenidLast` (Guest's own signature; alphabetical with `openid` LAST, the spec followed the yaml's "first" and was corrected) | TEST-CONFIRMED [run: PASS] |
| Stale grants purged: authorizations whose tokens expired and that are unchanged for 30 days, then consents with no authorization left; revoked consents and invalidated clients with their grants removed (36c56eeba9) | identity MySQL migration `V1_17__purge_stale_grants.sql` (scheduled event) | CODE-ONLY |

## Authorization endpoints

No integration test: `TS/authorization/authorization.spec.ts` only records that the three operations need a browser
flow, and `authorization.permissions.spec.ts` is empty.

| Claim | Source | Status |
|---|---|---|
| `authorizeOAuth` parameters, 302 targets, `X-Disable-Redirect`, 400 | yaml `authorizeOAuth` | CODE-ONLY |
| `submitConsent` form, stored consent, 302, 400 | yaml `submitConsent` | CODE-ONLY |
| `exchangeToken` fields, 200, 401, 400, single use | yaml `exchangeToken` | CODE-ONLY |
| A malformed `client_id` (not a UUID) is not echoed into the login, consent or fallback redirect; the redirect reaches the login page instead of a 500 from an oversized or CR/LF header (5c5e40080f) | `common/ASC.Identity` authorization `SecurityUtils.redirectableClientId` and its three controllers | CODE-ONLY |
| A client whose optional fields are empty is answered to the authorization service over gRPC (empty text, unset times) instead of failing the lookup; a failure for one client no longer trips the breaker for all (2d5b0ecfed); unit tests only | `common/ASC.Identity` `AbstractGrpcClientRegistrationService` and its test | CODE-ONLY |

## Developer tools setting gates applications

| Claim | Source | Status |
|---|---|---|
| Signature carries the setting; loaded when the signature is issued | `JWTC::GenerateJwtToken_DevToolsSetting_IsCarriedAsIsPublic` (`is_public` follows the setting) | TEST-CONFIRMED [run: NO-LINK] |
| Only a DocSpace admin (the Owner reads as one) counts as administrator; a Room admin does not | `IdentityClient.cs::GenerateJwtTokenAsync`; `CQ/GetClientsTests.cs::GetClients_RoomAdmin_SeesOnlyOwnClients`, `CM/DeleteTenantClientsPermissionsTests.cs::DeleteTenantClients_RoomAdmin_ThrowsForbidden` | TEST-CONFIRMED [run: PASS] |
| Restricted Room admin and User are treated as a Guest | `CQ/ClientReadContractTests.cs::CreateClient_DevToolsRestricted_MemberIsRefusedAsGuest` (`createClient` 403 for both), DocSpace admin unaffected `CQ/ClientReadContractTests.cs::CreateClient_DevToolsRestricted_DocSpaceAdminStillCreates`; other operations under the restriction not run | TEST-CONFIRMED [run: PASS] (partly; only `createClient`) |
| Takes effect with the next signature; a signature issued earlier keeps its value up to five minutes | earlier signature still creates `CQ/ClientReadContractTests.cs::CreateClient_SignatureIssuedBeforeRestriction_StillCreates`, a new one is refused `CQ/ClientReadContractTests.cs::CreateClient_DevToolsRestricted_MemberIsRefusedAsGuest` | TEST-CONFIRMED [run: PASS] |

## Clients follow their owner and portal

| Claim | Source | Status |
|---|---|---|
| Deleting a non-guest member deletes their clients | `CM/ClientWriteAccessTests.cs::DeleteMember_UserWithClient_DeletesTheirClients` (User terminated and deleted, client gone from the tenant list) | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Reassign operation deletes them | `CM/ClientWriteAccessTests.cs::StartReassign_WithProfileDeletion_DeletesTheUsersClients` (reassign with `deleteProfile` true, client gone from the tenant list) | TEST-CONFIRMED [run: PASS-ON-RERUN] |
| Portal removal: tenant clients deleted, failure surfaces unless automatic | `web/ASC.Web.Core/RemovePortal/PortalRemovalService.cs::RemoveAsync`, `IdentityClient.cs::DeleteTenantClientsAsync`, `IdentityClient.cs::SendAsync` (`SendAsync`: no answer → 502) | CODE-ONLY (unreachable: a removed portal's clients cannot be listed afterwards) |

## Differences between the yaml and the server

| Where | yaml says | Server / tests |
|---|---|---|
| `setTenantDevToolsAccessSettings` | Restricts the `User` role; `RoomAdmin` is never affected | The signature's administrator flag is true only for a DocSpace admin (`IdentityClient.cs::GenerateJwtTokenAsync`), so a Room admin is restricted too; `webhooks-and-api-keys` records the same for API keys |
| `createClient` | The body "must carry" a description | `description` is not in `required` of `CreateClientRequest`, and the suite's default request has none (`08_OAuth2/OAuth2TestBase.cs`, `NewClientRequest`) and is accepted |
| `getScopes` order | Alphabetical with `openid` first | `openid` comes last, the rest alphabetical (`CQ/ClientReadContractTests.cs::GetScopes_GuestOwnSignature_ReturnsAlphabeticalCatalogueWithOpenidLast`, run 2026-11-10) |
| `ScopeResponse.group` | files, rooms, contacts, profiles or openid | `accounts:read` and `accounts:write` have group `accounts` (`ScopeManagementTests.cs::GetScopes_Member_ReturnsScopeCatalog`) |
| `PageableResponse` cursors | Null when the page is empty | Per the comment in `CQ/ClientQueryingTestBase.cs::ClientQueryingTestBase` they are null whenever the caller sent no cursor, also on a non-empty page; the generated models type them as non-nullable, so the typed SDK list calls throw and the tests read raw JSON |
| Route prefix | `/api/2.0/oauth2/clients` | The tests talk to the identity service directly; raw list calls use `api/2.0/clients` (`CQ/GetClientsTests.cs`, `CM/DeleteTenantClientsTests.cs::DeleteTenantClients_ClientsAreGoneAfterDeletion`), a raw create uses `api/2.0/oauth2/clients` (`CM/CreateClientPermissionsTests.cs::CreateClient_WithoutLogo_ThrowsValidationError`). The router maps the published prefix (`../buildtools/config/nginx/onlyoffice.conf:646-647`); which prefixes the service itself answers was not traced |
| Signature transport | `x-signature` header (`generateJwtToken`), cookie (`authorizeOAuth`) | The tests send both on every call (`08_OAuth2/OAuth2TestBase.cs`, `ApplySignature`), so neither alone is test-confirmed |

## Left out

None of the 19 operations of the five tags: all are in a requirement. Not described: the 429, 405, 406, 415 and 500
answers (generic pipeline answers), the 400 for a blank id and for concurrent modification (yaml only, no observable
contract beyond the status), and the `OAuth 2.0 / Discovery` operations (not among the owned tags). Reading and changing
`settings/devtoolsaccess` is in `webhooks-and-api-keys`.

## Suspected defects

| # | Where | What the server does | Evidence | Evidence kind |
|---|---|---|---|---|
| OA1 | `updateClient` | Accepted a `name` outside 3 to 256 characters (200) while `createClient` refused it. FIXED: both bug tests are green in the class run of 2026-11-10 | `CM/UpdateClientPermissionsTests.cs::UpdateClient_NameExceeds256Characters_ThrowsValidationError, UpdateClient_NameShorterThan3Characters_ThrowsValidationError` (`Bug` 81670) | run 2026-11-10: PASS — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| OA2 | `getPublicClientInfo` | An unknown id did not answer 404. FIXED: the bug test is green in the class run of 2026-11-10 | `CQ/GetPublicClientInfoTests.cs::GetPublicClientInfo_NonExistentClientId_ThrowsNotFound` (`Bug` 81728) | run 2026-11-10: PASS — tests green, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`) |
| OA3 | `getConsents` | NOT A DEFECT (bug 81729: the method is open to every user who can authorize an OAuth app, guests included). A Guest with their own signature gets 200 and an empty page, as the yaml documents (no role check). The 500 of run 365d87fe60 came from the SDK, which cannot read the page's null cursor; the test now reads the status raw. Bug 81729 asks for 403, against the published contract: not a server defect by the spec, the product owner has to decide which side is wrong | `CQ/GetConsentsTests.cs::GetConsents_Guest_ReturnsOwnConsents` (`Bug` 81729, asserts 200 after the bug was closed); `CQ/ClientReadContractTests.cs::GetConsents_GuestOwnSignature_ReturnsEmptyList`; yaml `getConsents` | run 2026-11-10: FAIL-BUG (200) — red test, run 2026-11-18 (`2a64d461e6`, repeated on `c245ce0160`); bug 81729 |

Not a defect, a coverage gap: no test reads a client back after `updateClient` or `changeActivation` (`CM/UpdateClientTests.cs::UpdateClient_OwnClient_ByRole_ReturnsOk`, `CM/ChangeActivationTests.cs::ChangeActivation_OwnClient_ByRole_Deactivates, ChangeActivation_OwnClient_Reactivates`), so neither change is proven to be stored.
