# Design

## Context

Today (read in `common/ASC.Identity`, the portal API and `../client`):

- The Java service does not authenticate the user. It trusts the `x-signature` JWT the portal API issues
  (`generateJwtToken`, HS256 on the machine key, 5 minutes) and takes the user, the tenant and the portal
  address from it. The login and consent pages belong to the web client's `login` application.
- An access token is a JWT signed with a per-region key (`identity_certs`); `iss` and `aud` come from the
  portal address in the signature, not from the request host. The portal API validates it through the
  discovery document and the key set, then calls introspection and reads only `active`. It reads `sub` from
  the token and expects `scope` as separate claims, that is, a JSON array.
- In SaaS a code and a refresh token start with `region:`; the access token carries `region`. Any region
  answers any token: it reads and writes the home region's authorization, reads its client and its signing
  key over RabbitMQ RPC.
- Clients are in `identity_clients` (and child tables), in SaaS in a DynamoDB table with no region attribute.
  Secrets and token values are encrypted with AES-128-GCM (PBKDF2-HmacSHA256, 1200 iterations, layout
  `iv(12) | salt(16) | ciphertext`, Base64) under a secret of the Java service's own.
- MySQL events delete authorizations and consents not modified for 30 days, daily.
- Nothing in the portal API reads `identity_*` at run time; backup and the migration model know the tables.

Constraints set for this change: .NET with OpenIddict; open-source libraries only; the installation's single
entry host for third-party applications stays; other projects change as little as possible; tokens in force
may be lost; several nodes per region and several regions are supported.

## Goals / Non-Goals

**Goals**

- One .NET service answering every route of the Java services with the same contract.
- No change in `JwtBearerAuthHandler`, `ScopesAuthorizationHandler`, `IdentityClient`,
  `DynamicCorsPolicyProvider` and the web client.
- Regions independent of each other's databases and keys.
- Clients, secrets, scopes and consents carried over.

**Non-Goals**

- Keeping tokens issued by the Java service valid (a bridge to `identity_authorizations` can be added later).
- Automatic key rotation.
- A client registry replicated between regions.
- The Java service's per-method rate limits.

## Decisions

### 1. OpenIddict with its EF Core stores, one service

`OpenIddict.Server.AspNetCore` and `OpenIddict.EntityFrameworkCore` 7.10.1 (Apache-2.0, targets net11.0). The
application entity is extended with tenant, creator, logo, links, allowed origins, enabled and visibility.
The authorization and token endpoints run in pass-through mode: the service's own actions read the
`x-signature`, decide on consent and hand the principal to OpenIddict.

The model is in the library `common/ASC.Identity.Core` (`IdentityDbContext`), so that the migration tooling
and the backup tests reach it without the service host. The tables are `identity_oauth_applications`,
`identity_oauth_authorizations`, `identity_oauth_scopes` and `identity_oauth_tokens`: the Java tables
`identity_scopes` and `identity_authorizations` stay until the following release, so their names are taken.
Beyond the application, the authorization carries the tenant of its user and the moment of its last change
(`getConsents` pages by it), and the scope its group and type. The secret is kept twice: the hash OpenIddict
checks and an encrypted copy for `getClient`. Every foreign key cascades, the ones OpenIddict leaves without a
delete rule included, so that removing a portal removes its rows
(`IdentityDbContextModelTests.cs::EveryForeignKey_Cascades_SoAPortalIsRemovedWithItsRows`).

Alternative rejected: keeping two services. The split exists in Java for deployment reasons that the DocSpace
host does not have.

### 2. Access token: plain JWT, our claims, `scope` as an array

Access-token encryption is switched off. `sub`, `tid`, `cid`, `region` are claims with the access-token
destination; the portal address travels in the code and the refresh token as a claim without a destination.
A handler before the token is serialized sets `iss` to the portal address plus `/oauth2` and replaces
`scope` with an array.

Characterized: `OpenIddictCharacterizationTests.cs::AccessToken_IsSignedEs256Jwt_WithTheClaimsOfTheJavaService`,
`Scope_ByDefault_IsOneSpaceSeparatedString`, `Scope_WithOurHandler_IsJsonArray_WithoutOfflineAccess`.

### 3. One internal issuer for codes and refresh tokens

By default OpenIddict binds a code to the host that issued it: a code issued on the portal host is refused on
another host (`CodeIssuedOnPortalHost_ExchangedOnSharedHost_ByDefault_IsRejected_BecauseTheCodeIsBoundToItsHost`).
The service therefore sets one fixed issuer for its own codes and refresh tokens and overrides the issuer of
the access token (decision 2) and of the discovery document per request
(`CodeIssuedOnPortalHost_ExchangedOnSharedHost_WithOneInternalIssuer_IsAccepted`,
`Issuer_WithOurHandler_IsThePortal_WhenTheCodeIsExchangedOnTheSharedHost`,
`Issuer_WithOurHandler_StaysThePortal_AfterRefreshOnTheSharedHost`,
`Discovery_AnswersOnEveryConfiguredPath_WithTheRequestHost`).

The discovery document of the characterization tests names the bare host as `issuer`; the service names
the host plus `/oauth2`, the value the access token carries.

### 4. Refresh tokens without `offline_access` in the contract

OpenIddict returns a refresh token only when `offline_access` is granted
(`RefreshToken_ByDefault_IsNotReturned_WithoutOfflineAccess`); the Java service returns one for every code
exchange. The service grants `offline_access` itself on the authorization-code flow and leaves it out of the
`scope` claim, of the token response and of the scope catalogue.

### 5. Developer token as a custom grant

`personal_access_token` is registered as a custom flow; the token action builds the principal from the
signature and the authenticated client and grants no `offline_access`
(`PersonalAccessTokenGrant_ReturnsAnAccessTokenWithOurClaims`).

### 6. Regions: a prefix and a forwarded request

- The node adds `region:` to a code and a refresh token after OpenIddict generated them and removes it before
  OpenIddict validates them (`CodeAndRefreshToken_CarryTheRegionPrefix_AndAreAcceptedWithIt`). A refresh token
  keeps the region of its code, as today.
- A middleware in front of OpenIddict reads the prefix of the `code` or `refresh_token` of a token request,
  and of the token of an introspection or revocation request (for an access token, its `region` claim). When
  it names another region the request is sent there unchanged (YARP, MIT) and the answer returned
  (`CrossRegionTests.cs::CodeOfAnotherRegion_IsForwardedByItsPrefix_AndSignedByTheHomeRegion`,
  `RefreshTokenOfAnotherRegion_IsForwardedByItsPrefix`,
  `WrongClientSecret_IsRejectedByTheHomeRegion_ThroughForwarding`). Without forwarding the other region
  cannot read the code (`CodeOfAnotherRegion_WithoutForwarding_IsRejected`).
- A forwarded request is marked so that it is never forwarded twice. A timeout, a dropped connection or a 5xx
  of the home region is answered 502, not as a refusal of the grant; the code is validated only in the home
  region, so a forward that never arrived does not spend it.
- Each region keeps its own signing keys. Private keys and client secrets no longer cross regions.
- A client of another region, needed by `authorizeOAuth` and by the public client information, is read from
  the other regions over the internal address and cached (FusionCache, per the caching rule). Disabling or
  deleting a client reaches the other region when that cache entry expires.

Alternative rejected: repeating the Java scheme (remote stores over RabbitMQ RPC). It needs custom OpenIddict
stores for authorizations and tokens and moves private keys between regions.

### 7. Consent is an OpenIddict authorization

`submitConsent` creates a permanent authorization for the user, the client and the scopes; `authorizeOAuth`
looks for one before sending the user to the consent page; `getConsents` lists them and `revokeUserClient`
revokes the authorization with its tokens.

### 8. Several nodes per region

All state is in the region's database; nothing is kept in memory between requests. Signing keys are read from
the database (stored encrypted); the first key set is created under a distributed lock. The pruning job
(`PruneAsync`, authorizations and tokens not used for 30 days and orphaned ones) runs under the same kind of
lock. `PruneAsync` removes an old authorization only when it is ad-hoc without tokens or no longer valid; a
consent is a valid permanent one and stays
(`EfStoreCharacterizationTests.cs::Prune_RemovesOldAdHocAndRevokedAuthorizations_AndKeepsAValidPermanentOne`),
so the job also deletes the consents unchanged for 30 days itself.

The stores get their context from the scope with tracking switched on. DocSpace contexts do not track by
default, and a store then inserts the application of a new authorization a second time
(`ScopedContextTests.cs::ScopedContext_Tracks_AndThePoolHandsTheSameContextOutUntrackedAgain`). Not tested
yet: an authorization OpenIddict creates by itself (an ad-hoc one at sign-in) is built without the tenant
column the model requires; the flow of section 4 has to show whether the service must create every
authorization it signs in with. Client and scope lookups are cached through FusionCache with its backplane.

### 9. Audit

Client and token events are sent through `MessageService` with the existing `MessageAction` codes 9901–9909
and 1028, after the action took effect.

### 10. Data migration

An idempotent migrator, run per region and automatically on a standalone upgrade:

1. Clients from `identity_clients` and its child tables, in SaaS from DynamoDB; the owner is resolved by
   `created_by` and `tenant_id` in the region's database, and a client whose owner is not in this region is
   skipped here.
2. Secrets: decrypted with the Java parameters, stored as the hash OpenIddict checks and as an encrypted copy
   the client API returns from `getClient`.
3. Scopes of the catalogue.
4. Consents (`identity_consents`, `identity_consent_scopes`) as permanent authorizations.
5. `identity_authorizations` and `identity_certs` are not read.

The old tables stay until the release that removes the Java service. Their MySQL events are dropped at the
switch-over.

### 11. The signature is an authentication scheme of its own

`SignatureAuthenticationHandler` (scheme `Signature`) reads the cookie `x-signature` and, when the request has
no such cookie, the header (`SignatureAuthenticationTests.cs::Cookie_IsReadBeforeTheHeader`,
`SignatureInTheCookie_AuthenticatesTheCaller_WhateverTheCaseOfItsName`). `SignatureReader` accepts HS256 on the
machine key only, with an expiry and 60 seconds of clock allowance, and does not check issuer and audience
(`SignatureReaderTests.cs::SignatureOfAnotherAlgorithmOnTheSameKey_IsRefused`, `UnsignedToken_IsRefused`,
`SignatureWithoutExpiry_IsRefused`, `ExpiredSignature_IsRefused_OnceTheClockSkewIsOver`,
`SignatureOfAnotherMachineKey_IsRefused`). The role is the Java one: admin; otherwise guest when `is_guest` is
set or `is_public` is not; otherwise user (`Role_FollowsTheFlagsOfTheSignature`, `MissingOrUnreadableFlag_IsFalse`).

An action takes the scheme through `[SignatureAuthorize(roles)]`. A missing or refused signature and a role
that is not allowed all answer 403, with a portal session too
(`SignatureAuthenticationTests.cs::NoSignature_Answers403_AlsoWithAPortalSession`, `InvalidSignature_Answers403`,
`Role_DecidesWhichOperationsAnswer`). The attribute names the scheme and the roles itself: the host's policy
provider reads a policy name as a list of API scopes, and adds its default policy, an API scope, to an attribute
that names a scheme alone. An action without the attribute is not opened by a signature
(`ActionWithoutTheAttribute_IsNotOpenedByASignature`).

Narrower than the Java filter: `user_id` has to be a non-empty GUID, where Java asks for a non-blank string
(`SignatureWithoutAValidClaim_IsRefused_AndNamesTheClaim`). The host's global filters work on the portal of
the request host, while the application API takes the portal from the signature; decision 12 settles them.

### 12. The client operations

**No portal filters.** The service takes the host's global filters for tenant status, payment, the AI feature,
IP restriction, product security and API key scopes off its MVC options; the filter that requires an
authenticated caller stays (`ClientAccessTests.cs::PortalFilters_AreRemoved_AndTheAuthenticatedCallerFilterStays`).
The Java service runs none of these checks, and a signature is issued only by the portal API, behind them.
Not settled: the host's tenant middleware still runs and resolves a portal from the request host; no test
runs the operations on `BaseStartup`.

**Answers in the Java format.** The controller turns the response wrapper off and writes snake_case JSON
with nulls and UTC dates ending in `Z`; `client_secret` is left out when there is none
(`ClientAccessTests.cs::Json_WritesNulls_UtcDatesWithZ_AndLeavesOutAMissingSecret`). An error is a problem
document with `detail`, `instance` and, for field errors, `errors[]`
(`ClientsApiTests.cs::AnotherUsersClient_Is404ForAUser_ReachedByAnAdmin_AndClosedToAGuest`,
`InvalidBody_UnknownScope_AndUrlWithoutScheme_Answer400`). The fields, codes and messages of the field checks
are the Java ones (`ClientValidatorTests.cs`).

**Who reaches a client.** An administrator reaches every client of the signature's portal, a user the ones
they created; anything else, an unknown id included, is 404
(`ClientAccessTests.cs::Client_IsReached_ByAnAdminOfItsPortal_AndByTheUserWhoCreatedIt`,
`UnknownClient_IsTheSame404_AsAClientOutOfReach`). Deleting the portal's clients is for administrators
(`ClientsApiTests.cs::DeleteTenantClients_IsForAdmins_AndDeletesEveryClientOfThePortal`).

**Writes go through the OpenIddict manager.** The client id is a new GUID and the secret 36 letters and
digits. OpenIddict stores its hash; the secret itself is kept encrypted with `InstanceCrypto`, because the
API returns it on every read
(`ClientsApiTests.cs::Secret_IsStoredAsAHashOpenIddictChecks_AndRegenerationReplacesIt`,
`Create_AnswersTheStoredClient_AndGetAndInfoReadItBack`). Scopes are permissions with the `scp:` prefix and
must be in the scope catalogue. An update leaves the id, the secret and the website, terms, policy and logout
addresses (`Update_ChangesTheMutableSettings_AndLeavesTheRest`). A concurrent change answers 400 with the Java
text and is not retried (CODE-ONLY: `ClientService.cs::SaveAsync`).

**Limits.** `identity:limits:clientsPerTenant` and `identity:limits:clientsPerUser`, 30 and 10 when not set,
brought into 1..10000 (`IdentitySettingsTests.cs::ClientLimits_Are30PerPortalAnd10PerMember_WhenNotConfigured`,
`ClientLimit_IsBroughtInto1To10000_AndAnUnreadableOneIsTheDefault_WithAWarning`). A create at the limit is
refused with today's text (`ClientsApiTests.cs::UserLimit_RefusesTheClientAfterTheLast_WithTodaysText`,
`TenantLimit_RefusesAnyMember_WithTodaysText`). This differs from Java in one place: Java enforces the limits
only in its DynamoDB repository, the SaaS one, so a standalone installation had none and now has them; kept
for both on the product owner's decision of 2026-12-11. The
count is read before the insert without a lock, so requests that arrive together can pass a limit
(CODE-ONLY: `ClientService.cs::CreateAsync`).

### 13. Lists, consents, the scope catalogue, public information

**Client lists.** `limit` is 1 to 50, 30 when `getClients` gets none and required on `getClientsInfo`; a
`last_created_on` that is not a date-time is 400 (`PagingTests.cs`, `ClientsApiTests.Lists.cs::PagingParameters_AreChecked`).
A page is read with one row more than asked for; when that row exists, `last_client_id` and `last_created_on`
are those of the page's last client, otherwise both are null. The order is `created_on`, then `client_id`,
both descending, and the next page continues after both values. Java continues after `created_on` alone and
ignores `last_client_id`; here the stored moments have whole seconds on MySQL, so clients of one second
would be skipped (`List_PagesByKeyset_NewestFirst_AlsoThroughClientsOfOneSecond`). For the same reason
`ClientService` cuts the moments it writes to whole seconds (CODE-ONLY: `ClientService.cs::Now`). An
administrator lists the portal, a user their own, a guest gets 403
(`Lists_ShowAUserTheirOwn_AnAdminThePortal_AndOnlyTheFullOneCarriesSecrets`).

**Consents.** A consent is a valid permanent authorization of the caller in the caller's portal, with the user
id as subject. `getConsents` and `revokeUserClient` are open to every role, a guest included; the list pages
by `last_modified_on` alone, as Java does (`Consents_AreTheCallersOwn_LastChangedFirst_InPages_ForAGuestToo`).
Revoking deletes every authorization the caller holds for the client, tokens by cascade, and answers 200
when there is none or no such client (`Revoke_DeletesTheCallersConsentForTheClient_AndNothingElse`). The two
calls no longer cross a service boundary, so the 503 of an unreachable authorization service has no
counterpart.

**Scope catalogue.** Read from the database on every call, ordered by name without case with `openid` last,
for any role (`PagingTests.cs::Scopes_AreOrderedByNameWithoutCase_OpenIdLast`,
`ClientsApiTests.Lists.cs::ScopeCatalogue_IsOpenToEveryRole_WithGroupAndType`). Java keeps it in a cache; this
one has none yet.

**Public information.** `getPublicClientInfo` answers without a signature, for a client of any portal, a
disabled one too (`PublicInfo_NeedsNoSignature_AndShowsNoSecret`). Not carried over: the Java rate limiters
(`globalRateLimiter`, `publicRateLimiter`). Not checked: that the real host lets an unsigned request reach
the action.

### 14. Error bodies

Every answer the actions of the application API give to a failure is the Java problem document: `type`,
`title`, `status`, `detail`, `instance` with the request path, and `errors[]` of `field`, `code`, `message`
only for field errors (`ProblemFilterTests.cs::Refusal_IsAProblemWithItsStatusDetailAndFieldErrors`,
`ProblemWithoutFieldErrors_HasNoErrorsProperty`).

- A `limit` out of range is a field error with code `ErrorName`; one that is not a number, or a moment that
  is not a date-time, is `Invalid value for parameter '<name>'`; a missing required `limit` carries the Spring
  text (`PagingTests.cs`, `ClientsApiTests.Lists.cs::PagingParameters_AreChecked`).
- A valid signature whose role the action does not allow gets 403 with `Access denied`; a missing or refused
  signature gets 403 without a body, as the Java filter answers
  (`RoleThatIsNotAllowed_Gets403AccessDenied_AndAMissingSignature403WithoutABody`).
- An exception nothing else names is 500 `Something went wrong`, a database one 500 `A database error
  occurred`; neither carries the cause, which goes to the log. A request the caller aborted is left to the
  host (`ProblemFilterTests.cs::UnexpectedException_Is500_AndNamesNoCause`,
  `DatabaseException_Is500_WithTheDatabaseText`, `CancellationByTheCaller_IsLeftAlone`).

Different on purpose: a body that is missing or not JSON answers 400 here. The Java service has no handler
for it and answers 500 `Something went wrong`
(`ClientsApiTests.cs::InvalidBody_UnknownScope_AndUrlWithoutScheme_Answer400`). Outside this decision: what
the host answers before an action runs, to an unknown route, a wrong method or media type.

### Existing behaviour the design relies on

- `oauth2-applications` / "Identity signature for the calling member" and "Signature required by the
  application API": the signature stays the only way the service learns who the caller is.
- `oauth2-applications` / "Keyset paging of client lists": kept as it is; the `page` parameter the web client
  sends is ignored, as today.
- `oauth2-applications` / "Clients follow their owner and portal": the two delete routes `IdentityClient`
  calls keep their paths and answers.
- `oauth2-applications` / "Developer tools setting gates applications": read from the signature, as today.
- The backup module declaration is replaced, per the backup-tables rule.

No requirement is listed under "Breaks current behaviour" as modified; for existing data the migrator keeps
every client reachable under its `client_id` with its secret, and every consent the Java cleanup has not
deleted yet.

## Risks / Trade-offs

- **Regions must reach each other over HTTP.** If they cannot, forwarding has to go over the shared RabbitMQ
  and decision 6 grows.
- **Tokens in force are lost at the switch-over.** Accepted; mitigated by carrying consents over.
- **The characterization tests run without stores.** One-time use of a code under two concurrent exchanges, revocation and
  introspection on the EF stores are not characterized yet; they are the first tests of the implementation.
- **Manual key rotation** needs every node to reload keys; until that exists a rotation is a restart.
- **A cached foreign client** stays usable in another region until its cache entry expires.
- **The migrator needs the Java encryption secret** of each environment.

## Known limitations

- Identity data of a backup made before the switch-over is not restored after it.
- The Java per-method rate limits are not kept.

## Migration Plan

1. Deploy the new service next to the Java one, not routed.
2. Run the migrator per region.
3. Switch the nginx upstreams of a region to the new service; drop the Java MySQL events.
4. Rollback: switch the upstreams back. The old tables are untouched; clients created after the switch are
   not in them.
5. Remove the Java service and the old tables in the following release.

## Open Questions

1. Can the identity nodes of one region reach those of another over HTTP?
2. How does the shared host choose the region a request lands in?
3. Is the DynamoDB client table shared by the regions, and are tenant ids unique across regions? If the table
   is shared and ids overlap, the owner of a client cannot be told from `tenant_id` and `created_by` alone.
4. Is token validation switched on in SaaS (`core:oidc:disableValidateToken`)? If so introspection runs on
   every API request and its latency matters.
5. Does moving a portal to another region carry its applications today?
