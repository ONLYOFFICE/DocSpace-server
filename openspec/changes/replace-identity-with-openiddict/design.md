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
- Clients are in `identity_clients` (and child tables), in SaaS in the DynamoDB table `RegisteredClient`
  (`spring.cloud.aws.dynamodb.tables.registeredClient`), keyed by `client_id`, with the indexes
  `tenant-created-index` and `creator-created-index` (tenant or creator, then `created_on`) and no region
  attribute. The secret is stored encrypted and decrypted for `getClient` (`ClientQueryHandler`).
  Secrets and token values are encrypted with AES-128-GCM (PBKDF2-HmacSHA256, 1200 iterations, layout
  `iv(12) | salt(16) | ciphertext | tag(16)`, Base64) under a secret of the Java service's own
  (`spring.application.encryption.secret`), when `spring.application.encryption.type` is `aes`, the default; with
  `noop` they are stored as they are.
- A MySQL event (`identity_purge_stale_grants`, V1_17, hourly; daily events before it) deletes authorizations
  and consents not used for 30 days.
- Nothing in the portal API reads `identity_*` at run time; backup and the migration model know the tables.

Constraints set for this change: .NET with OpenIddict; open-source libraries only; the installation's single
entry host for third-party applications stays; other projects change as little as possible; tokens in force
may be lost; several nodes per region and several regions are supported.

## Goals / Non-Goals

**Goals**

- One .NET service answering every route of the Java services with the same contract.
- No change in `ScopesAuthorizationHandler`, `IdentityClient` and the web client. Two changes in the other hosts:
  `JwtBearerAuthHandler` reads the authority's discovery document and keys through `OidcConfigurationCache`, kept
  10 minutes in the memory cache and read again at most every 30 seconds when a token names a key the set lacks; a
  read that fails or takes longer than 10 seconds is an `InvalidOperationException`, and a failed refresh is answered
  to the next callers for those 30 seconds without a new read (`OidcConfigurationCacheTests.cs`). `DynamicCorsPolicyProvider`
  answers the OAuth endpoints, `/oauth2` and `/.well-known`, with the open policy the Java service had, without
  asking for an application (`DynamicCorsPolicyProviderTests.cs::OAuthEndpoint_WithTheAccessTokenOfAnyUser_GetsTheOpenPolicy_WithoutAskingForTheApp`).
- Regions independent of each other's databases and keys.
- Consents carried over in every installation, the clients of a standalone one with their secrets and
  scopes; the clients of SaaS stay in DynamoDB.

**Non-Goals**

- Keeping tokens issued by the Java service valid (a bridge to `identity_authorizations` can be added later).
- Automatic key rotation.
- Replicating clients between regions ourselves: in SaaS the DynamoDB table is the one registry.
- The Java service's per-method rate limits.

## Decisions

### 1. OpenIddict with its EF Core stores, one service

`OpenIddict.Server.AspNetCore` and `OpenIddict.EntityFrameworkCore` 7.10.1 (Apache-2.0, targets net11.0). The
application entity is extended with tenant, creator, logo, links, allowed origins, enabled and visibility.
The authorization and token endpoints run in pass-through mode: the service's own actions read the
`x-signature`, decide on consent and hand the principal to OpenIddict.

In SaaS the application store is DynamoDB and the authorizations and tokens refer to their client by id
without a foreign key (decision 25).

The model is in the library `common/ASC.Identity.Core` (`IdentityDbContext`), so that the migration tooling
and the backup tests reach it without the service host. The tables are `identity_oauth_applications`,
`identity_oauth_authorizations`, `identity_oauth_scopes` and `identity_oauth_tokens`: the Java tables
`identity_scopes` and `identity_authorizations` stay until the following release, so their names are taken.
Beyond the application, the authorization carries the tenant of its user and the moment of its last change
(`getConsents` pages by it), and the scope its group and type. The secret is kept twice: the hash OpenIddict
checks and an encrypted copy for `getClient`. Every foreign key cascades, the ones OpenIddict leaves without a
delete rule included, so that removing a portal removes its rows
(`IdentityDbContextModelTests.cs::EveryForeignKey_Cascades_SoAPortalIsRemovedWithItsRows`). Authorizations and
tokens hold their application by id with no foreign key (decision 25,
`IdentityDbContextModelTests.cs::AuthorizationsAndTokens_HoldTheApplicationByItsId_WithoutAForeignKey`).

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
  region, so a forward that never arrived does not spend it, while one that timed out after it arrived may have.
- Each region keeps its own signing keys. Private keys and client secrets no longer cross regions.
- A client of another region is read from the DynamoDB table every region shares (decision 25): every lookup
  by client id reads the shared item, so its public information, the consent, the code and token exchange, the
  consents list and the revocation serve it, and its portal's operations answer 404 in this region
  (`ClientsApiDynamoDbTests.cs::ClientOfAnotherRegion_IsServed_ByItsClientId`).

As built (5.1, 5.2, 5.4): `TokenRegionPrefixHandler` adds the node's `identity:region` to every code and
refresh token, `TokenRegionStripHandler` removes a prefix before the token, introspection and revocation
endpoints read the value; the access token carries `region` from the principal. Every installation prefixes,
a standalone one with the default region `local`; the Java service left the prefix out without a region.
`RegionForwardingMiddleware`, put in front of the host's pipeline by a startup filter, forwards a POST to
`oauth2/token`, `oauth2/introspect` or `oauth2/revoke` whose `code`, `refresh_token` or `token` names another
region by its prefix, or for an access token by its unvalidated `region` claim, to `identity:peers:<region>`
through YARP's `IHttpForwarder`, with the handler of the standard `customHttpClientNoCookie` client and a
30-second activity timeout (CODE-ONLY). A region without a peer entry answers itself, and cannot read the
token. A value that has the shape of a JWT and is not one, such as `a.b.c`, names no region and is answered here as
a token that is not valid, not with a 500 (`AuthorizationProtocolTests.cs::Token_ThatIsNotAJwtWithARegion_NamesNoRegion`). The forwarded request carries `X-Identity-Forwarded-From` and a request with it is never forwarded
again. A failed forward and a 5xx of the home region are answered 502 without a body. Tests:
`ClientsApiTests.Regions.cs`, on two in-process hosts over one database, the second with another instance key
and so with keys of its own. CODE-ONLY: that a timeout gives 502 and not YARP's 504, and that the marker is
sent (only a request that comes back to a region that forwarded it shows it).

With the database store, a region answers a client it does not hold as an unknown one
(`ClientsApiTests.Authorize.cs::Authorize_ForAnUnknownOrDisabledClient_GoesToTheLoginPageWithClientNotFound`,
`ClientsApiTests.Lists.cs::PublicInfo_NeedsNoSignature_AndShowsNoSecret`). The product owner's decision of
2026-12-13 to refuse such a client for good (task 5.3) is withdrawn by decision 25 (2026-12-14): with the client
in DynamoDB the consent is a row of the user's region that names the client by id, and the code is exchanged in
the user's region, which checks the secret from the same table.

Alternative rejected: repeating the Java scheme (remote stores over RabbitMQ RPC). It needs custom OpenIddict
stores for authorizations and tokens and moves private keys between regions.

### 7. Consent is an OpenIddict authorization

`submitConsent` creates a permanent authorization for the user, the client and the scopes; `authorizeOAuth`
looks for one before sending the user to the consent page; `getConsents` lists them and `revokeUserClient`
revokes the authorization with its tokens.

### 8. Several nodes per region

All state that decides is in the region's database, and in SaaS the clients in DynamoDB. The consent requests
waiting for a decision are in the default FusionCache: in Redis, or in the node's memory when there is no Redis (the
Monolith of a test stack). OpenIddict's entity cache lives in one request: the next request reads a client another
node changed or deleted again (`ApplicationCacheCharacterizationTests.cs`). What a node keeps in memory: the client
lookups of the DynamoDB store (30 seconds, evicted on every node by a write through this service, decision 25), the scope list of the discovery document (10 minutes, `TokenInspectionHandlers.cs::DiscoveryHandler`),
the audit records waiting in `ClientAuditQueue` (lost on a crash, decision 15) and the cleanups of removed clients
waiting for their grace (decision 25). Signing keys are read from
the database (stored encrypted); the first key set is created under a distributed lock.

The pruning job (`GrantPruningService`, task 2.7) runs a pass at start and then every `identity:prune:period`
(an hour by default, as the Java event; 1 minute to 1 day), under the distributed lock `identity:oauth:prune`.
A node that does not get the lock within its timeout skips the pass; a failed pass is logged and the next one
tries again (`GrantPrunerTests.cs::Pass_WhoseLockAnotherNodeHolds_IsSkipped_AndAFailedPass_DoesNotStopTheService`).
The cutoff is `identity:lifetime:unusedGrant` (30 days) before now. A pass deletes, in this order
(`GrantPrunerTests.cs::Prune_RemovesWhatNoTokenUsedWithinThirtyDays_AndKeepsTheRest`):

- tokens created before the cutoff that are redeemed, revoked or expired. A compiled query of the service, not
  the token manager's `PruneAsync`: its batched delete fails on MySQL
  (`GrantPrunerTests.cs::OpenIddictTokenPruning_FailsOnMySql`, which turns red once OpenIddict's works);
- authorizations created before the cutoff that are no longer valid, and the ad-hoc ones no token valid since
  then keeps alive, with their tokens: the authorization of a code or a developer token goes once its tokens are
  gone. A consent is a valid permanent one and stays. A query of its own, not the authorization manager's
  `PruneAsync`, which removes an old ad-hoc authorization with a refresh token that is still valid
  (`EfStoreCharacterizationTests.cs::Prune_RemovesAnOldAdHocAuthorization_WithATokenThatIsStillValid`;
  `GrantPrunerTests.cs::Prune_RemovesWhatNoTokenUsedWithinThirtyDays_AndKeepsTheRest`);
- consents unchanged since the cutoff for which the user holds no token of the client valid since then, or without
  an end. The tokens rest on authorizations of their own (decision 17), so the query looks for them by user and
  client (same test). A consent whose refresh token is used keeps it, as the Java event's
  `GREATEST(modified_at, … expires_at)` did.

Not as the Java event: it works in chunks of 1000 rows, the pass deletes in one statement each, over the indexes
on the moments of creation and on the type and change moment of an authorization; and the grants
of invalidated clients it removed do not exist here, a client is deleted with its authorizations. The period is
CODE-ONLY: no test waits for a second pass.

The stores get their context from the scope with tracking switched on. DocSpace contexts do not track by
default, and a store then inserts the application of a new authorization a second time
(`ScopedContextTests.cs::ScopedContext_Tracks_AndThePoolHandsTheSameContextOutUntrackedAgain`). Not tested
yet by a kept test: an authorization OpenIddict creates by itself (an ad-hoc one at sign-in) has no tenant,
so the service signs in only with an authorization of its own with the portal (decision 17; with that line
removed the tests that expect a code failed, in a mutation run on 2026-12-12).

### 9. Audit

Client and token events are sent through `MessageService` with the existing `MessageAction` codes 9901–9909
and 1028, after the action took effect.

### 10. Data migration

An idempotent migrator, run per region and automatically on a standalone upgrade:

1. Clients from `identity_clients` and its child tables, of a standalone installation; the owner is resolved
   by `created_by` and `tenant_id` in the installation's database. In SaaS the clients stay in DynamoDB and
   are not moved (decision 25); only the consents are.
2. Secrets: decrypted with the Java parameters, stored as the hash OpenIddict checks and as an encrypted copy
   the client API returns from `getClient`.
3. Scopes of the catalogue.
4. Consents (`identity_consents`, `identity_consent_scopes`) as permanent authorizations.
5. `identity_authorizations` and `identity_certs` are not read.

As built for step 2: `JavaCiphertext.Decrypt` in `ASC.Identity.Core/Migration` reads the `aes` layout above. Its
test values were encrypted by the Java service's own compiled `AesEncryptionService`, among them a secret and a
value outside ASCII and an empty value (`JavaCiphertextTests.cs::ValueTheJavaServiceEncrypted_IsDecrypted`); a
wrong secret, a damaged value, a value that is not Base64 and one shorter than the layout are refused with a
`CryptographicException` (`JavaCiphertextTests.cs::WrongSecret_OrADamagedValue_IsRefused`). Values the `noop` type
stored are read as they are by the migrator (6.2); it needs the type and the secret of each environment.

As built for the MySQL tables (`JavaDataMigrator`, `MySqlJavaDataSource` in `ASC.Identity/Migration`; tests
`JavaDataMigratorTests.cs`, on the stand database):

- A client keeps its client id, portal, creator, creation date, texts, addresses, origins, `is_public` and
  `is_enabled`; the `none` authentication method becomes PKCE. Its secret is decrypted with `JavaEncryption`
  (`aes` with the secret, or `noop`), checked by OpenIddict's hash and kept encrypted with the instance key
  (`Migrate_MovesTheClientsWithTheirSecretsAndTheConsents_AndASecondRunChangesNothing`).
- A deleted client (`is_invalidated`) is not read. A client whose creator is no user id (`NULL`, an e-mail the upgrade
  of `created_by` did not turn into one) or was removed from its portal moves at once with the portal's owner as its
  creator, logged at Warning with the former value
  (`JavaDataMigratorTests.cs::Client_WithoutACreator_IsMoved_WithThePortalOwnerAsItsCreator`,
  `Client_WhoseCreatorIsRemoved_IsMoved_WithThePortalOwnerAsItsCreator`). One whose creator is not a user of its portal
  here, but may still come (a restore, a portal move), waits, and once the wait has ended moves with the portal's owner
  (`Client_WhoseCreatorIsNotAUserOfItsPortal_Waits_ThenGetsThePortalOwner`); the owner is a user of the portal who is
  not removed, and a portal without one here keeps the client waiting. A client whose secret alone does not decrypt
  while others do (a damaged value, a client of another installation's archive) waits as well
  (`Client_WhoseSecretDoesNotDecrypt_AfterOthersWereMoved_StillWaits`). A waiting client is not recorded, and the next
  start reads it again. A row waits 30 days from the first run that found Java rows of its portal, which records that
  start as a row with an empty client id and the portal's id; a row still waiting from that moment on is refused for
  good and recorded (`WaitingRow_ThirtyDaysAfterTheFirstRunOfItsPortal_IsRefusedForGood`, a client of a portal without
  an owner), so a portal whose rows appear later, as one restored from an old archive, waits from its own first run
  (`WaitingRow_OfAPortalFoundAfterTheWaitOfAnotherEnded_StillWaits`). A consent waits from the start of its client's
  portal. A waiting client is logged at Warning with its client id, name, portal, reason and the end of its wait at
  every start, and once more when it is refused (CODE-ONLY). A run decides once whether the limit has passed, so a
  client and its consents are not split by it (CODE-ONLY).
- A redirect address with a fragment or an `iss` parameter, which the Java service took and OpenIddict does not
  store, is left out with a Warning that names it, and the client keeps its other addresses; a client left with
  none, and any other client the model refuses, is refused with a Warning that names it
  (`Client_WithARedirectAddressOpenIddictDoesNotStore_IsMovedWithoutIt_OrRefusedWhenNoneIsLeft`). Refused consents are
  counted per client and reason in one Warning per run (CODE-ONLY).
- A scope out of the catalogue is dropped from the client and from its consents, with a warning
  (`Migrate_DropsAScopeOutOfTheCatalogue_AndWithTheNoopType_TakesTheSecretAsItIs`).
- A consent becomes a permanent authorization of its user, in the portal of the user's row, since the Java consent
  does not name it. Its creation date is the Java `modified_at`; its change date, which the pruning of decision 8
  reads, is the moment it moved, so the pruning gives it its whole period from then
  (`JavaDataMigratorTests.cs::MovedConsent_LastChangedLongAgoInTheJavaService_OutlivesTheNextPruning`). A consent
  whose client is not here (refused, deleted here after it moved, or not a Java client any more) is refused
  (`JavaDataMigratorTests.cs::Migrate_DoesNotMoveAgainWhatWasDeletedHere_AndMovesWhatTheJavaServiceAddedLater`); one
  whose client waits, or whose user is not an active user here, waits as well.
- With `identity:clients:store` `dynamodb` the clients are not read: they are in the table already, and a consent
  refers to its client there by its client id
  (`DynamoApplicationStoreTests.cs::Migrator_MovesTheConsentsOnly_WhenTheClientsAreInTheTable`).
- A row created, found present (a client whose client id is here, a consent of the same user, portal and client) or
  refused for a reason that cannot change (a consent's user that is not a user id, a value the model does not take, a
  consent without its client) is recorded in `identity_oauth_java_moves` (`MigrationContext_Upgrade116`), in the
  transaction that creates the row (CODE-ONLY: no test fails the record), with the client and the user only. The queries read only rows not recorded,
  so a second run reads nothing, a client deleted here and a consent revoked here stay gone, and a row added to
  the Java tables later is moved by the next start
  (`JavaDataMigratorTests.cs::Migrate_MovesTheClientsWithTheirSecretsAndTheConsents_AndASecondRunChangesNothing`,
  `Migrate_DoesNotMoveAgainWhatWasDeletedHere_AndMovesWhatTheJavaServiceAddedLater`). A change to a row already
  recorded is not carried over: the Java service is stopped before this one first starts (product owner's
  decision of 2026-12-16). A row that fails, such as on an error of the database, or waits is not recorded and is
  read again at the next start, each failure logged at Warning with its exception. A row that still fails once its
  portal's wait has ended, on an error of its data (a value it holds, a database error of the SQL classes 22 and 23),
  is recorded as refused, in a transaction of its own, so a lasting error ends; a timeout or a lost connection is
  read again at every start (`JavaRowFailureTests.cs::Failure_IsARefusal_OnlyWhenItComesFromTheRowsData`,
  `DatabaseErrors_OfTheRealProvider_AreARefusal_OnlyForTheRowsData`; the recording itself CODE-ONLY: the stand
  cannot make a row fail at every attempt). Each attempt of the
  database's retry strategy runs in a scope of its own: after a transient error that follows the creation, the
  retry creates and records the client, and the same test fails with one scope for all attempts
  (`Row_WhoseAttemptFailsAfterTheCreation_IsCreatedAndRecordedByTheRetry`).
- A backup leaves the recorded Java rows out, and with a moved client its Java consents and authorizations, so the
  archive carries a moved client once, as its application, and a restore does not move it a second time
  (`IdentityModuleSpecificsTests.cs::JavaRow_TheServiceHasMoved_IsLeftOutOfTheArchive`). A Java authorization is
  still chosen by its user's portal, as before this change, so one may name a client of another portal that the
  archive does not carry.
- CODE-ONLY, with one portal and no removed user on the stand: that an existing consent of the user in another
  portal does not count as present, that a removed user is not active, and the separate refusal of a consent whose
  user is unknown (the creation refuses it as well, with a less precise reason in the log).

Where it runs (product owner's decision of 2026-12-15, 6.2): at every start of the service, as the Java service
applied its Flyway migrations at start (`JavaDataMigrationService`):

- Off the start path, on one node at a time under the distributed lock `identity:oauth:java-migration`; a node that
  gets the lock after the other skips the rows it recorded and tries the waiting ones again, and one that waits for
  the lock longer than its timeout (30 seconds, or the lock provider's minimum timeout when that is longer) skips
  this start (CODE-ONLY).
- Nothing is read when the tables `identity_clients` and `identity_consents` are not both there, as on a new
  installation (`JavaDataMigratorTests.cs::Start_WithoutTheJavaTables_ReadsNothing`).
- The Java secret is `identity:javaMigration:encryptionSecret`, else `SPRING_APPLICATION_ENCRYPTION_SECRET`, which the
  installations write for the Java service (`product-configuration`); `identity:javaMigration:encryption` is `aes`
  (the default) or `noop` (`IdentitySettingsTests.cs::JavaMigrationEncryption_IsAesWithItsOwnSecret_OrTheOneInstalledForTheJavaService`,
  `JavaMigration_CanBeSwitchedOff_AndTheNoopTypeNeedsNoSecret`;
  `JavaDataMigratorTests.cs::Start_MovesTheJavaData_WithTheSecretInstalledForTheJavaService`). Without a secret no
  client moves and an error counts the clients that wait for it, unless the clients are in the DynamoDB table, where
  the consents carry no secret. With the `aes` type, a secret under which no Java client decrypts, neither one read
  now nor one decided before, is not the installation's: an error counts the clients, nothing is recorded and no
  portal's wait starts, so they move with their consents once the secret is corrected
  (`JavaDataMigratorTests.cs::Start_WhereNoSecretDecrypts_IsAConfigurationError_AndStartsNoWait`). An installation whose
  only Java clients are damaged values is taken for a wrong secret too: they are never refused, and the error repeats at
  every start (CODE-ONLY). With no Java row left to move, as on a new installation whose migration created the
  empty Java tables, nothing is logged above Debug
  (`JavaDataMigratorTests.cs::Start_WithEmptyJavaTables_AndNoSecret_LogsNothingAboveDebug`). `identity:javaMigration:enabled`, true by default, switches it off
  (`JavaDataMigratorTests.cs::Start_MovesNothing_WithoutTheJavaSecret_OrWhenSwitchedOff`).
- A node the lock is refused to moves nothing and logs it at Debug
  (`JavaDataMigratorTests.cs::Start_WhileAnotherNodeHoldsTheLock_MovesNothing`). Any other failure is logged and the
  next start tries again; it never stops the host (CODE-ONLY).

The clients of a portal over its limits are moved anyway. A DynamoDB source is not needed (decision 25).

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
IP restriction, product security and API key scopes off its own actions, and off no other, since the monolith
hosts them next to every other API; the filter that requires an authenticated caller stays
(`ClientAccessTests.cs::PortalFilters_LeaveTheActionsOfThisService_AndNoOther_AndTheAuthenticatedCallerFilterStays`).
The Java service runs none of these checks, and a signature is issued only by the portal API, behind them.
Not settled: the host's tenant middleware still runs and resolves a portal from the request host; no test
runs the operations on `BaseStartup`.

**Answers in the Java format.** The controller turns the response wrapper off and writes snake_case JSON
with nulls and UTC dates ending in `Z`; `client_secret` is left out when there is none
(`ClientAccessTests.cs::Json_WritesNulls_UtcDatesWithZ_AndLeavesOutAMissingSecret`). An error is a problem
document with `detail`, `instance` and, for field errors, `errors[]`
(`ClientsApiTests.cs::AnotherUsersClient_Is404ForAUser_ReachedByAnAdmin_AndClosedToAGuest`,
`InvalidBody_UnknownScope_AndUrlWithoutScheme_Answer400`). The fields, codes and messages of the field checks
are the Java ones (`ClientValidatorTests.cs`), but for four: an address is at most 255 characters, what the Java
columns held (`SingleAddress_IsAtMost255Characters`, `AddressOfAList_IsAtMost255Characters_OnCreateAndUpdate`); a
redirect or logout address with a fragment or an `iss` parameter, which OpenIddict does not store, is refused under
its field (`Callback_WithAFragmentOrAnIssuerParameter_IsRefusedUnderItsField`); a description is refused over 65 535 bytes in UTF-8,
what its `text` column holds, with the field error `ErrorPattern` (`Description_IsUpTo65535BytesInUtf8`; product
owner's decision of 2026-12-16, after the review showed that a longer one failed with 500; it replaces that day's
earlier decision to accept any length, and a client that sends more now gets 400), and an address with a
port no address has is refused (`LogoutAddress_WithAPortNoAddressHas_CannotBeStored`). The name and the description
are kept in `utf8mb4`.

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
ignores `last_client_id`. The moments are kept in microseconds, as the Java columns (`datetime(6)`,
`MigrationContext_Upgrade116`), so clients made in one second are listed in the order they were made; until
2026-12-14 they were kept in whole seconds and such clients went by their ids, which `08_OAuth2` found
(`List_PagesByKeyset_NewestFirst_InTheOrderTheyWereMade`). `ClientService` cuts the moments it writes to
microseconds, so the answer of a write is what a read returns. An
administrator lists the portal, a user their own, a guest gets 403
(`Lists_ShowAUserTheirOwn_AnAdminThePortal_AndOnlyTheFullOneCarriesSecrets`).

**Consents.** A consent is a valid permanent authorization of the caller in the caller's portal, with the user
id as subject. `getConsents` and `revokeUserClient` are open to every role, a guest included; the list pages
by `last_modified_on` alone, as Java does (`Consents_AreTheCallersOwn_LastChangedFirst_InPages_ForAGuestToo`).
The creation and change moments of an authorization are kept in microseconds as well (`MigrationContext_Upgrade116`), and a
consent stores its moment so (`Consent_ToAPartOfTheScopes_StoresThatPart_AndASecondConsentWidensTheFirst`);
the same cut on the authorization of a developer token is CODE-ONLY (`AuthorizeService.cs::CreateAdHocAuthorizationAsync`).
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

Both prefixes: every operation answers on `api/2.0/oauth2/clients|scopes` and on `api/2.0/clients|scopes`.
nginx strips the segment before it proxies, so the short ones are the routes requests arrive on, and the
`instance` of a problem is the path as it arrived
(`ClientsApiTests.Lists.cs::EveryOperation_AnswersTheSameWithoutTheOAuth2Segment`).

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
- The backup module declares the new tables; the `identity_*` declarations stay until those tables are dropped
  (decision 23).

None of these is among the requirements the proposal lists under "Breaks current behaviour"; for existing data
the migrator keeps every client reachable under its `client_id` with its secret, and every consent the Java
cleanup has not deleted yet, except what decision 10 refuses.

### 15. Audit of the client operations

`ClientAudit` sends one message per change after it is stored: create (9901, no target, as the Java
controller builds it), update (9902), regenerate secret (9903), delete (9904), activation (9905) and revoke
(9907), the last five with the client id as the target
(`ClientsApiTests.Audit.cs::EachChangeOfAClient_IsRecordedOnce_ForTheCallerOfTheSignature`,
`DeleteOfAClient_IsRecordedAfterTheClientIsGone`; the order of the other five is CODE-ONLY). A refused
change sends nothing (`RefusedChange_AndARevokeOfNothing_AreNotRecorded`). Reads and the two bulk deletes
send nothing, as in the Java controller (`Reads_AndTheBulkDeletes_AreNotRecorded`). 9906 (visibility) has no
operation: the Java controller has none either.

The portal and the user of a message are the signature's. The request has no portal session, so
`MessageService` got an overload that takes them as `MessageUserData` and reads neither the current tenant
nor the current account (`ClientAuditTests.cs::Message_CarriesThePortalAndTheUserItIsGiven_AndTheRequestsAddressAgentAndPage`,
with a factory built without a tenant manager and an account). The initiator is the new
`MessageInitiator.IdentityService`; the Java service wrote its Spring application name there.

The change, which is already stored, does not wait for the record: `ClientAudit` builds the message in the
request and hands it to `ClientAuditQueue`, a background service that sends it
(`ClientAuditTests.cs::Send_WhileTheBusDoesNotAnswer_Returns_AndTheRecordsFollowOnceItDoes`,
`Send_WhenTheBusThrows_Returns_AndTheNextRecordIsSent`). The queue is in memory and bounded: a record is lost,
with a warning, when its lane is full (`FullLane_LosesTheRecordWithOneWarning_AndKeepsTheOnesItHolds`), when the
sender throws (`Record_TheSenderThrowsOn_IsLostWithOneWarning_AndTheNextIsSent`) and when the process stops
before it is sent (`Stop_WithASendThatDoesNotReturn_Ends_AndWarnsOfTheRecordsLeft`).

Different on purpose: a revoke that removed no authorization is not recorded. The call answers 200 for any
id, and the id becomes the target of the record; the Java controller publishes the message whenever the
authorization service reports success.

Not checked: that a row reaches `audit_events` (decision 16), and how the audit trail page shows the new
initiator.

### 16. The test stack and the real host

The AppHost starts `ASC.Identity` as a project under the resource name `onlyoffice-identity-registration`
and sends both router variables, `SERVICE_IDENTITY_API` (`clients`, `scopes`) and `SERVICE_IDENTITY`
(`oauth2/*`, `.well-known`), to its port (`Constants.IsDotNetIdentity`); no Java container starts.
`IDENTITY_JAVA=true` starts the two Java containers instead, for a run to compare with. In the Docker mode
(`Docker=true`) the service runs as a container of that name from its own `Dockerfile`, and the router reaches it
by that name (`NginxConfiguration.IdentityUrl`); CODE-ONLY, the Docker mode has not run. The `08_OAuth2` suite finds the service by the registration name, so it runs unchanged; the
Web.Api fixture waits for `onlyoffice-identity-authorization` only when the stack has it
(`AspireAppFixture.Resources`). Until 2026-12-14 the switch went the other way: `IDENTITY_DOTNET=true`
replaced the registration container alone and the Java authorization container still ran; the runs of 3.7
were made so. CODE-ONLY: the AppHost and the suite build; the default has not run yet (7.1). Not checked
on the stack: a token of the flow at the portal API, whose `core:oidc:authority` of the test stack points
at `api/2.0/oauth2` behind the router (4.11).

One manual run on the real host (`BaseStartup`, the service started with `dotnet run` next to the local
stand, 2026-12-11; no test keeps it): `/health` 200; no signature 403 with an empty body on both prefixes;
public information of an unknown client 404 in the problem format; with a signature of the stand's machine
key the scope list 200, create 201, list 200, regenerate 200, delete 200, read after delete 404. The three
audit sends logged no error. No row was seen in `audit_events`: `MessagesRepository` publishes these actions
to the event bus, and the only subscriber, Web.Studio, was not running.

### 17. The authorization request

The OpenIddict server is registered in the service with the authorization endpoint in pass-through mode,
the internal issuer and the lifetimes of `IdentitySettings`. Its keys are the stored ones of decision 22.
The token endpoint is declared,
because the code flow requires one; its actions are decision 19.

Two handlers of the service stand around OpenIddict's own check of the request
(tests in `ClientsApiTests.Authorize.cs`, each named below without the file):

- Before it, `AuthorizeSignatureHandler`, in the order of the Java filter. No `client_id`: the login page
  with `missing_client_id_error`, no cookie (`Authorize_WithoutAClientId_GoesToTheLoginPageWithItsErrorKey_AndSetsNoCookie`).
  Then the `x-redirect-authorization-uri` cookie with the request's URL, base64url, for 3650 days. No
  signature: `missing_asc_signature_error`
  (`Authorize_WithoutASignature_GoesToTheLoginPageWithTheClientId_AndLeavesTheUrlInACookie`); a signature
  that is not valid: `something_went_wrong_error`; a client that is unknown or disabled:
  `client_not_found_error`. A client that is not public is refused the same way, CODE-ONLY: no operation
  makes a client private. The login URL carries the client id only when it is a UUID
  (`Authorize_WithAClientIdThatIsNotAUuid_LeavesItOutOfTheLoginRedirect`).
- After it, `AuthorizeResponseHandler`. OpenIddict does not send a request it refused while checking it to
  the client. The handler sends the error and the state to the redirect address of the request when the
  client registered that address, and to the login page with the error otherwise
  (`Authorize_ForAScopeTheClientMayNotAsk_OrAnUnknownOne_GoesToTheClientWithTheErrorAndTheState`,
  `Authorize_WithARedirectAddressTheClientDidNotRegister_GoesToTheLoginPage_NotToThatAddress`). It removes
  the `iss` parameter OpenIddict adds, which would name the internal issuer. With `X-Disable-Redirect` an
  answer for the client is a 200 with the target in `X-Redirect-URI`
  (`Authorize_WithTheDisableRedirectHeader_Answers200_WithTheTargetInAHeader`); an answer for the login page
  stays a redirect, as in the Java service.

Between them the action looks for the caller's consent: a valid permanent authorization of the user for
the client that covers every requested scope, in the caller's portal (the portal check is CODE-ONLY: the
tests have one portal). A request without a scope asks for every scope of the client
(`Authorize_ForMoreScopesThanConsentedTo_GoesToTheConsentPage`). With a consent the code is issued on an ad-hoc
authorization of its own, with the portal, which holds the code and the tokens issued from it; without one the user goes to the login page with the client id, and the `client_state` cookie
carries the request (`Authorize_WithoutAConsent_GoesToTheConsentPage_WithTheRequestInTheClientStateCookie`).
As in the Java service, `prompt=none` on a request for `openid` without a consent answers `consent_required` to the
client instead of the consent page; on a request without `openid` it is not read
(`AuthorizationFailureTests.cs::Authorize_WithoutAConsent_GoesToTheConsentPage_ButWithPromptNoneOnAnOpenIdRequest_AnswersConsentRequired`,
`AuthorizationProtocolTests.cs::PromptNone_RefusesTheConsentPage_OnAnOpenIdRequestOnly`). A consent request the
distributed cache does not keep, a consent that cannot be read and an authorization that cannot be written answer
`server_error` to the client's redirect address with the state, not the consent page and not a 500
(`AuthorizationFailureTests.cs::Authorize_WhenTheConsentRequestIsNotKept_AnswersServerError_NotTheConsentPage`,
`Authorize_WhenTheConsentsAreNotRead_OrTheAuthorizationIsNotWritten_AnswersServerError`;
`ConsentStateFailureTests.cs::DistributedCache_ThatFailsTheWrite_FailsTheSave_AndKeepsNoRequest`). A code challenge
is S256 only, as in the Java service: OpenIddict takes `plain` too unless told otherwise
(`AuthorizationProtocolTests.cs::Server_TakesAnS256CodeChallengeOnly_WhereOpenIddictAlsoTakesAPlainOneByDefault`).
The answers the authorization endpoint gives once it extracts the request carry the headers of the Java service's answer:
`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `X-XSS-Protection: 1; mode=block`,
`Strict-Transport-Security: max-age=31536000; includeSubDomains`, `Content-Security-Policy: default-src 'self'` and
`Referrer-Policy: no-referrer` (`AuthorizationProtocolTests.cs::AuthorizationAnswer_CarriesTheHeadersOfTheJavaService`). The portal's own
authentication schemes do not read the requests of the OAuth endpoints, which OpenIddict or the signature
authenticate (`SelfAuthenticatedAttribute`, `AuthorizationProtocolTests.cs::OAuthEndpoints_AreSelfAuthenticated_AndTheApplicationApiIsNot`):
before, a userinfo Bearer token was introspected by a request of the service to itself and a client's Basic
credentials at the token endpoint were tried as a user's email and password.

`client_state` is a key of stored state, as in the Java service (product owner's decision of 2026-12-16): the
portal and 32 random bytes. The query of the request, the user, the portal and the moment are kept under it in the
default FusionCache, on its distributed level only, for `identity:lifetime:consentRequest`, so any node reads it
and the first decision takes it (`ConsentStateTests.cs::Request_SavedOnOneNode_IsTakenOnAnother_OnceOnly_AndNotFromTheFirstNodesMemory`);
a value that is not such a key, or names another portal, is no request (`Value_ThatIsNotAState_IsNoRequest`,
`Value_WithAnotherPortal_IsNoRequest`). The cookie lives as long as the state. Both cookies are written without
percent-encoding and without HttpOnly: the login page reads them raw in its script.

`openid` needs no consent: a request that asks for it alone goes to the client with a code, and a consent to
other scopes is looked for without it; a consent form that agrees to any scope grants `openid` with them when the
request asked for it. The code comes in the query of the redirect whatever `response_mode` the request names, as
in the Java service
(`Authorize_ForOpenIdAlone_GoesToTheClientWithoutAConsent_WithTheCodeInTheQuery`).

Library behaviour the handlers rest on, each seen in the tests above: `AttachIssuer` runs before the
response is written and the redirect address and `iss` are set by then; a request without `redirect_uri`
is answered on the one address the client registered
(`Authorize_WithoutARedirectAddress_UsesTheOneTheClientRegistered`); a scope outside the client's own is
`invalid_request` and an unknown scope `invalid_scope`.

Different from the Java service: the consent redirect goes straight to the login page, not through
`/oauth2/consent`; a scope the client may not ask is `invalid_request`, where Spring answers `invalid_scope`.
The main spec says invalid parameters answer 400; neither the Java handlers read for this change nor this
service answer 400 to an authorization request, they redirect. The spec row is CODE-ONLY, taken from the
yaml; it is left as it is until the product owner decides.

Decided elsewhere: the audit and the login event of an issued code (decision 21), the region prefix of the code
(decision 6), a client of another region (decision 25).

### 18. The consent form

`POST /oauth2/authorize` takes the form of the consent page: `client_id`, the `client_state` value as `state`
and one `scope` field per scope, multipart or URL-encoded
(`Consent_AsTheLoginPageSendsIt_MultipartWithTheDisableRedirectHeader_Answers200WithTheTarget`). OpenIddict
reads a posted authorization request only from a URL-encoded form and needs the whole request, so
`ConsentSubmissionHandler` runs before OpenIddict reads the request and puts the request the state carries
in the form's place, with the agreed scopes as its scope. OpenIddict and `AuthorizeSignatureHandler` then check
it as they checked the first request: the redirect address, the scopes against the client's own, the
signature, the client. Tests in `ClientsApiTests.Authorize.cs`, named below without the file.

- A state that is not stored, one of another client and one older than `identity:lifetime:consentRequest` (an
  hour by default, a minute to a day) go to the login page with `invalid_request` and the client id of the form;
  a body that is not a form, without one
  (`Consent_WithAStateOfAnotherUser_OfAnotherClient_OrNotAState_GoesToTheLoginPage_AndStoresNothing`,
  `Consent_AfterTheTimeTheSettingGives_IsRefused`).
- A state issued to another user goes to the login page with `something_went_wrong_error` (the same test). A
  state of another portal is refused by the same line, CODE-ONLY: the tests have one portal.
- No scope is a denial: the client gets `access_denied` and the state, nothing is stored
  (`Consent_WithoutAScope_RefusesTheRequest_AndStoresNothing`).
- A scope the request did not ask for: the client gets `invalid_scope`
  (`Consent_ToAScopeTheRequestDidNotAsk_GoesToTheClientWithInvalidScope_AndStoresNothing`). After a request
  without a scope, a scope the client does not have is refused by OpenIddict with `invalid_request`
  (`Consent_ToAScopeTheClientDoesNotHave_AfterARequestWithoutAScope_IsRefused_AndStoresNothing`).
- An agreement is one permanent authorization per user and client of a portal; a later agreement adds its
  scopes to it (`Consent_ToAPartOfTheScopes_StoresThatPart_AndASecondConsentWidensTheFirst`). The code is
  issued on an ad-hoc authorization of its own, as for a request that finds the consent. Two posts of the form
  at once, each with a state of its own (several tabs), store one consent: the store runs under a distributed lock
  per portal, user and client (`ConsentForms_SubmittedAtTheSameMoment_StoreOneConsent`), waited for 30 seconds, or the lock provider's minimum timeout when that is longer, after which the submission fails; each submission's code has an authorization of its
  own (`CodeOfTheConsentForm_UsedAgain_EndsItsOwnTokens_NotThoseOfASecondSubmission`).
- A state is answered once, as in the Java service: the first decision that passes the checks of the user and
  the client takes it under a distributed lock per state, and a later or concurrent one goes to the login page
  with `invalid_request` (`ConsentState_AnsweredOnce_RefusesTheNextDecision_AlsoOneSentAtTheSameMoment`). A
  decision for another client or of another user is refused without spending it
  (`ConsentState_RefusedForAnotherClientOrUser_IsNotSpent`). A decision that cannot get the lock within its timeout
  (as above), or whose read or removal of the state the distributed cache fails, goes to the login page with
  `temporarily_unavailable` (CODE-ONLY: no test drives the page) and leaves the state in place: the take throws and
  takes nothing (`ConsentStateTests.cs::DistributedCache_ThatFails_FailsThePeekAndTheTake_AndARemovalItFails`), and
  the auto-recovery of FusionCache does not remove it later (`RemovalThatFailed_IsNotRepeatedByTheAutoRecovery`).
  The warning is written once a minute per process (CODE-ONLY). The stored request is bounded by the request line
  the server accepts.
- A consent form does not set the `x-redirect-authorization-uri` cookie
  (`Consent_ToTheScopes_IsStored_AnswersWithACode_AndTheNextRequestSkipsTheConsentPage`).

An error answer to the client carries `error` and `state` only: the response handler removes OpenIddict's
`error_description` and `error_uri`, for a refusal of the action as for one of the check (same tests as the
denial and `invalid_scope`).

A consent that cannot be stored, or whose client cannot be read, answers `server_error` to the client with the
state, and the request the decision took is put back under the same state for what is left of its lifetime, so a
decision sent again is answered (`AuthorizationFailureTests.cs::Consent_WhenItIsNotStored_AnswersServerError_AndTheRequestItTookIsPutBack`,
`Consent_WhenTheClientIsNotRead_AnswersServerError_AndTheRequestItTookIsPutBack`;
`ConsentStateFailureTests.cs::Request_TakenAndPutBack_IsTakenAgainUnderTheSameState_Once`). A consent after a request
without a scope grants `openid` with the agreed scopes when the client has it, as the Java service did
(`AuthorizationFailureTests.cs::Consent_AfterARequestWithoutAScope_GrantsOpenIdWithTheAgreedScopes_WhenTheClientHasIt`).
The main spec says an invalid form answers 400; as with the authorization request (decision 17) the service
redirects (the delta's "Submitting a consent"). The audit record of a consent is decision 21.

### 19. The token endpoint

`POST /oauth2/token` is OpenIddict's token endpoint in pass-through mode with the custom grant
`personal_access_token`. Tests in `ClientsApiTests.Token.cs`, named below without the file.

**The client.** Every client is stored as a confidential one, with a secret. OpenIddict's own checks of the
client type and of the secret are removed for `ClientAuthenticationHandler`, because a client registered with
PKCE is both kinds at once. A client that is unknown or disabled, a secret that does not match and a
request without a secret answer 401 `invalid_client`, and the code stays good
(`Client_ThatIsUnknown_Disabled_WithAWrongSecret_OrWithoutOne_IsInvalidClient_AndTheCodeStaysGood`). Without
a secret only a client registered with PKCE is accepted, for a code with its verifier and for a refresh
token (`PkceClient_ExchangesTheCodeWithItsVerifier_WithoutTheSecret_AndRenewsWithoutIt`). The tokens of an
exchange without the secret carry a mark, a claim that does not reach the access token; a refresh without
the secret is accepted only for tokens with the mark
(`PkceClient_ThatExchangedWithItsSecret_DoesNotRenewWithoutIt`), as the Java service keeps the
authentication method on the authorization.

**The code and the refresh token.** A code works once, for the client and the redirect address that
obtained it (`Code_IsExchangedForABearerAccessTokenAndARefreshToken_Once_AndUsedAgainEndsItsTokensButNotTheConsent`,
`Code_WithAnotherRedirectAddress_OfAnotherClient_OrNotACode_IsInvalidGrant`). A refresh gives a new pair with
the same `iss`, `aud`, `sub`, `tid`, `cid` and `scope` (`RefreshToken_GivesANewPairForTheSameUserPortalAndClient`).
The reuse leeway of OpenIddict is set to zero. A code or a refresh token used again is refused by
`TokenReplayHandler` before OpenIddict sees it, whenever it was used: the handler does not compare the moment of
use, which the store keeps in whole seconds rounded by MySQL
(`EfStoreCharacterizationTests.cs::Token_RedemptionDate_IsRoundedToTheSecondOnMySql`), so OpenIddict's own check,
which revokes the authorization, is not reached. A refresh token used again revokes nothing, as in the Java service (product owner's
decision of 2026-12-16; `RefreshToken_UsedASecondTime_AtOnce_IsInvalidGrant_AndTheTokensItWasRenewedIntoKeepWorking`).
A code used again revokes its ad-hoc authorization first, as OpenIddict does, so tokens the first exchange is
issuing at that moment are refused with it, and then the tokens of that authorization
(`TokenReplayHandlerTests.cs::Code_UsedAgainByItsClient_RevokesItsAuthorization_AndThenItsTokens`); a consent is
never revoked by it (`Code_UsedAgain_OfAnAuthorizationThatIsAConsent_LeavesTheConsent`). The tokens of another code
of the same consent keep working, and the consent stays
(`Code_UsedAgain_EndsItsOwnTokens_NotThoseOfAnotherCodeOfTheSameConsent`). OpenIddict authenticates the client
before the handler reads the token (`UsedCode_SentWithItsClientIdAndAWrongSecret_IsInvalidClient_AndRevokesNothing`).
It revokes them only when the client that sends the code is the one it was issued to, so another client that obtained a used code ends nothing
(`UsedCode_SentByAnotherClient_IsRefused_AndRevokesNothingOfItsClient`); only with the client's secret or the
verifier of the code's challenge, which the handler checks itself since OpenIddict checks it later
(`UsedCode_SentByItsPkceClientWithAWrongVerifier_IsInvalidGrant_AndRevokesNothing_WithTheRightOneRevokes`); and only
at the token endpoint, so a used refresh token asked at introspection or revocation is inactive and nothing else
changes (`UsedRefreshToken_AskedAtIntrospectionOrRevocation_IsInactive_AndTheTokensItWasRenewedIntoKeepWorking`). A
revoked consent ends its refresh tokens (`RefreshToken_ThatIsUnknown_OfAnotherClient_OrOfARevokedConsent_IsInvalidGrant`).
Found on the stand by a manual pass on 2026-12-13.

**The access token** (`AccessToken_IsAnEs256Jwt_InTheNameOfTheUsersPortal_WithTheScopesAsAnArray`): ES256,
`iss` the user's portal plus `/oauth2` and `aud` the portal on whatever host the request arrived, `tid` a
number, `scope` an array without `offline_access`; the portal claim and the mark stay out of it. The token
response names the scopes without `offline_access`. `expires_in` follows
`identity:lifetime:accessToken`; the tests assert 3590 to 3600 for the default of an hour.

**The developer token** (`DeveloperToken_IsAnAccessTokenForTheSignedMember_WithoutARefreshToken_AndIsNotAConsent`,
`DeveloperToken_WithAWrongSecret_WithoutASignature_ForAGuest_OrForScopesNotOfTheClient_IsRefused`): the
client's secret, the scopes and a signature of a member. It rests on an ad-hoc authorization the service
creates with the portal, since OpenIddict's own would lack it; that authorization is not a consent. As in
the Java service any signed member may ask, not only the client's creator. Different from it: a member the
developer-tools setting restricts is refused as a guest is (`access_denied`); a signature that is not valid
answers `unauthorized_client` as a missing one does, where the Java converter answers `server_error`; a
scope the client does not have is `invalid_request`, not `invalid_scope`.

An error answer carries `error` only, without OpenIddict's description and link (`ShouldBeError` of every
refusal above).

Not covered: client credentials in a Basic header (CODE-ONLY: OpenIddict reads them into the same request
fields), an expired code or refresh token, two exchanges of one code at the same moment over HTTP
(`EfStoreCharacterizationTests.cs` pins it at the managers). The id token names the portal as its issuer, with
`/oauth2`, and as its audience, as the access token does (`IdentityToken_NamesThePortalAsItsIssuerAndAudience`).

### 20. Introspection, revocation, userinfo, the key set and discovery

All five are OpenIddict's endpoints; userinfo is in pass-through mode, the others are answered by the
library with handlers of the service around it. Tests in `ClientsApiTests.Endpoints.cs`, named below
without the file.

**Introspection** (`POST /oauth2/introspect`). The portal API sends the token alone
(`HttpClientTokenIntrospectionExtensions.cs::IntrospectTokenAsync`), as the Java endpoint allows, so the
server accepts requests without a client and `ClientAuthenticationHandler` lets only introspection through
without one (`Introspection_OfAnAccessToken_WithTheTokenAlone_SaysActive_AndNamesThePortalAsTheIssuer`). A
request that names a client needs its secret (`Introspection_ByAClient_NeedsItsSecret`). An access token
names the portal as its issuer, which OpenIddict would not take back: `AccessTokenIssuerHandler` accepts an
issuer that is the server's own or an http(s) address ending in `/oauth2`; the signature and the stored
entry decide as before. The answer names the portal plus `/oauth2` as `iss` and adds `tid` and `cid`. An
unknown token answers 200 with `active` false alone.

**Revocation** (`POST /oauth2/revoke`). The client is required: its secret, or none for a client registered
with PKCE (`Revocation_OfTheRefreshToken_ByAPkceClientWithoutItsSecret_EndsTheRefreshToken`). A request without `client_id`
is refused (`Revocation_ByTheTokensClient_MakesTheTokenInactive_AndNobodyElseRevokesIt`). Once the server
accepts requests without a client, OpenIddict does not authenticate a token request that names none, so a
handler of the service refuses it first
(`Client_ThatIsUnknown_Disabled_WithAWrongSecret_OrWithoutOne_IsInvalidClient_AndTheCodeStaysGood` in
`ClientsApiTests.Token.cs`). Another client's request answers 200 and revokes nothing. A revoked access token
is inactive at introspection and refused at userinfo; so is the access token of a revoked consent
(`RevokedConsent_MakesItsAccessTokenInactive`).

**Userinfo** (`GET` and `POST /oauth2/userinfo`, the access token as a Bearer header): every claim of the access
token, as the Java service returns them, but the `oi_*` claims OpenIddict keeps for itself; `aud` is an array and
`scope` an array without `offline_access`. A token without `openid` answers 403 with `insufficient_scope`, anything
but a valid access token 401 (`UserInfo_GivesEveryClaimOfAnOpenIdToken_AndRefusesAnythingElse`).

**The key set** (`GET /oauth2/jwks`): the public part of the ES256 key, and a token validates against it
with the portal's issuer and audience, the check `JwtBearerAuthHandler.cs::ValidateToken` makes
(`KeySet_PublishesThePublicKeyTheAccessTokenIsSignedWith`).

**Discovery** on `/oauth2/.well-known/openid-configuration` (the path the portal API reads),
`/.well-known/openid-configuration` and `/.well-known/oauth-authorization-server`
(`Discovery_AnswersForTheHostItWasAskedOn`): the issuer is the host of the request plus `/oauth2`, every
endpoint is on that host, the grant types are the three of the service, the scopes are the catalogue, and
the authentication methods are `client_secret_post` and `none` for the token and revocation endpoints and
`client_secret_post` for introspection, as the Java service declares them. The scope list is kept for 10 minutes
in each node's memory cache (CODE-ONLY). A bare `OPTIONS` of `/.well-known/oauth-authorization-server` answers 200,
as in the Java service (`Options_OfTheAuthorizationServerMetadata_Is200`).

Not covered: what the host of a request is behind the router (the forwarded headers, 7.2); an expired
token; the introspection of a refresh token; `AccessTokenIssuerHandler.cs::IsPortalIssuer` refusing a
foreign issuer is CODE-ONLY, since no test holds a token this server signed for another issuer.

### 21. Audit and login history of an issued code and developer token

A code that goes out to a client and a developer token each write two records, as the Java service does:
a login of the member (`LoginSuccessViaOAuth`, 1028) and an audit record with the client as its target
(`GenerateAuthorizationCodeToken`, 9908, or `GeneratePersonalAccessToken`, 9909). Both are for the portal
and the user of the signature. The consent page, a denial, a refused request, an exchange of a code and a
refresh write nothing (`ClientsApiTests.Audit.cs::CodeThatGoesOut_IsALoginAndAnAuditRecord_ForTheMemberAndTheClient_AndNothingElseOfTheFlowIs`,
`ClientsApiTests.Audit.cs::DeveloperToken_IsALoginAndAnAuditRecord_AndARefusedOneIsNeither`).

The records are written by two handlers of OpenIddict's response events (`IssuanceAuditHandlers.cs`), so a
code or token that was not produced leaves none. The login history shows the message's initiator as the login, here the
member's email, and the entry is not an active connection
(`ClientAuditTests.cs::LoginMessage_IsNamedByTheMembersEmail_AndIsNotAnActiveConnection`). The code or token
does not wait for the records: they go through the same queue as the audit of the client operations (decision 15),
the login in a lane of its own (`ClientAuditTests.cs::Login_IsNotHeldByAuditRecordsThatWait`); the Java service
writes both rows in one transaction and fails the request when it cannot.

CODE-ONLY, no test fails without them: `ClientAudit.cs::SendLogin` passing the email and not the name
(the HTTP tests see the caller, not the message), and `IssuanceAuditHandlers.cs::DeveloperTokenAuditHandler`
skipping a response without a token (every refusal the tests make happens before the caller is known).

Not covered: the rows themselves. The HTTP tests record the calls of `IClientAudit`; that the sender
stores the login in `login_events` and hands the audit record to the event bus is CODE-ONLY
(`MessagesRepository.cs::IsForceSave`).

### 22. The keys of the service

The service has two keys: an ES256 key that signs access tokens and a 256-bit symmetric key that encrypts
codes and refresh tokens. Both are rows of `identity_oauth_keys`, the private material encrypted with the
instance key (`InstanceCrypto`), and are read when the host starts (`ServerKeys.cs`). Tests in
`Stores/ServerKeysTests.cs`, named below without the file.

- A node that finds a key of either use missing creates it under the distributed lock
  `identity:oauth:keys` and reads the table again inside the lock, so nodes that start together on an empty
  table store one key of each use and all work with it
  (`NodesThatStartTogetherOnNoKeys_StoreOneSigningAndOneEncryptionKey_TheSameForAll`, four nodes on the
  in-memory lock). A node that starts later reads the same private keys and writes none
  (`NodeThatStartsLater_ReadsTheStoredKeys_WithTheSamePrivateKey_AndWritesNone`).
- Of several stored keys of one use the oldest is the one in use, then the lowest id; the others are not
  loaded (`OfSeveralStoredKeys_TheOldestOfEachUse_IsTheOneInUse`). Nodes whose lock is not shared (no Redis
  and no ZooKeeper, each node its own in-memory lock) may each write a key; a node reads the table back after
  it writes, so they take the same one unless a node read before the other's older row was written. That
  case is CODE-ONLY and ends at the next restart.
- A row that the instance key does not decrypt is skipped with a warning, as the Java service skips it; a
  node with another instance key therefore makes keys of its own
  (`StoredKey_IsEncryptedWithTheInstanceKey_AndANodeWithAnotherOneSkipsItAndMakesItsOwn`).
- What one node issues another reads: a second host over the same database publishes the same key set,
  exchanges the code of the first and its tokens are active on the first
  (`ClientsApiTests.Endpoints.cs::SecondNode_PublishesTheSameKey_ExchangesTheCodeOfTheFirst_AndKnowsItsTokens`).
- The keys are kept in memory for the life of the process (CODE-ONLY: without that a request would read the
  table). A node that cannot read or create them does not start (CODE-ONLY, `ServerKeys.cs::ServerKeysLoader`).

There is no rotation: the Java service makes a new key every 4 hours (proposal), this one keeps its keys until
a row is removed by hand and every node restarted.

Not covered: a real distributed lock (Redis, ZooKeeper); the host that fails to start without a database. The
table is not in a backup: its keys belong to the installation (decision 23).

### 23. Backup of the new tables

A portal's backup carries its applications and the consents of its users; the rest belongs to the installation.

- `identity_oauth_applications`: a new id and a new client id on restore, as the Java declaration gave one, since
  the old client id may still be in use on the installation. The creator and the last editor are mapped where the
  user is restored and kept otherwise. The secret the application API shows is carried in the form another
  installation reads and encrypted again on restore
  (`IdentityModuleSpecificsTests.cs::Secret_IsCarriedInTheFormAnotherInstallationReads_AndEncryptedAgainOnRestore`); the
  hash that checks the client is carried as it is (`ClientSecretHash_IsCarriedAndRestoredAsItIs`).
- `identity_oauth_authorizations`: the user is mapped; the consent of a user who is not restored is dropped. A
  consent of a user of the portal to an application of another portal is kept only where that application exists.
- Not carried (`BackupCoverageTests._intentionallySkipped`): the tokens, signed and encrypted with the keys of the
  installation that issued them; the keys; the scope catalogue, the same for every portal. A restored portal's
  users sign in to their applications again.
- The `identity_*` declarations stay until those tables are dropped with the Java service, so a backup made
  before the switch-over restores its Java rows, and the next start of the service moves them (decision 10). The
  Java rows the migrator has recorded, and the Java consents and authorizations of a moved client, are left out of a
  backup, so an archive carries a moved client once
  (`IdentityModuleSpecificsTests.cs::JavaRow_TheServiceHasMoved_IsLeftOutOfTheArchive`).
- In SaaS the clients are in the DynamoDB table, not in the archive: a restore carries no applications, and the
  consents to them are dropped, as with the Java service (product owner's decision of 2026-12-16).

Tests: `IdentityModuleSpecificsTests.cs`, each against one table row prepared for restore. Not run: a backup and a
restore of a real portal.

### 24. The monolith and the OpenAPI document

ASC.Monolith registers the service and its controllers like any other. The portal filters leave the actions of
this service only (decision 12). Built, not run: the host's other schemes, the OpenIddict server on `oauth2/*` and
`.well-known/*`, the region forwarding in front of every request and the key loading at start share one process
there for the first time. No route of the portal API collides: its `oauth2/token` is
`api/2.0/security/oauth2/token`, a GET.

The service writes `identity_2.0.json` next to the other documents (`ASC.Api.Documentation.slnx`). A document
filter (`IdentityDocumentFilter`) keeps one operation per route a client calls: it drops the short routes of
decision 14, which carried the same operation ids; it takes off the application routes the 401 the host adds to
every operation that needs a caller, since the signature scheme answers 403; and it names the POST of userinfo
`postUserInfo`, apart from the GET (`ClientAccessTests.cs::Document_DropsTheShortRoutes_AndTheHostsUnauthorized_AndNamesTheTwoUserInfoOperations`).

Against the 18 Java operations of `docspace-backend.yaml` (the routes with `/oauth2`), compared on 2026-12-13 by
method, path, operation id and status codes:

- The same 18 methods, paths and operation ids. The document adds `getUserInfo` and `postUserInfo`, which the
  Java document does not list.
- Not in this document: `OPTIONS /.well-known/oauth-authorization-server`, the CORS preflight of the Java service.
- Status codes the Java document lists and this one does not: 405, 406 and 415, the generic answers of Spring;
  400 on `deleteUserClients` and `deleteTenantClients`; 503 on `getConsents` and `revokeUserClient`; 400 on
  `authorizeOAuth`, where both services redirect (task 9.1). Every operation here lists 429, 500, 502 and 503
  from the host's filters.

The SDK spec is not regenerated from this document: the documentation tool still merges the Java operations
from its own `SDK/json/oauth.json`. Replacing that file is part of the switch-over.

### 25. Clients of SaaS in DynamoDB

The team's decision of 2026-12-14: in SaaS the clients stay in the Java service's DynamoDB table rather than
moving to the region's database. The table scales by itself, every region reads the same client, and as long as
the Java format is kept a rollback to the Java service needs no data moved back. A standalone installation keeps
the EF store of decision 1. Built: the settings and the table (10.2), grants without a foreign key (10.3), the
store (10.4), the API suites on this store (10.6) and the cleanup of a removed client's grants in each region
(10.5).

- **The store.** An `IOpenIddictApplicationStore` over the table, used when `identity:clients:store` is
  `dynamodb` (the default stays `database`; a value that names neither stops the start with a message that names
  the key, since the wrong store would hide every client,
  `IdentitySettingsTests.cs::ClientStore_ThatNamesNeitherStore_StopsTheStart_NamingTheKey`). Each request to the
  table ends after `identity:dynamodb:timeout` (5 seconds, 1 second to 1 minute) and is sent again at most
  `identity:dynamodb:maxRetries` times (2, 0 to 10) (`DynamoDbClient_IsGivenTheTimeoutAndTheRetriesOfTheSettings`,
  `DynamoDbClientCharacterizationTests.cs`); a conditional write refused when it is sent again after a lost answer
  is read back and counts as done when the table holds what it wrote
  (`DynamoClientsWriteTests.cs::AWrite_WhoseAnswerWasLost_AndThatIsRefusedWhenSentAgain_Succeeds`). It reads and writes the items as `ClientDynamoEntity` does: the
  same attribute names and types, `created_on` and `modified_on` as the Java strings, the scopes, methods,
  addresses and origins as string sets. Lists go through `tenant-created-index` and `creator-created-index`,
  newest first, with the keyset of decision 13. Built (10.4): `DynamoApplicationStore` and `DynamoClients`, the
  item format in `JavaClientItem` (`JavaClientItemTests.cs`, an item the Java mapper writes read and written
  back unchanged); the API's lists, counts, reads and bulk deletes go through `IClientDirectory`, with
  `DynamoClientDirectory` on this store and `DatabaseClientDirectory` on the database
  (`DynamoClientsTests.cs`, `DynamoApplicationStoreTests.cs`, on DynamoDB local). The application's `Id` is its
  client id: the Java item has no other. A client lookup reads the item consistently and is cached in the
  memory FusionCache for 30 seconds, the Java service's client cache default (CODE-ONLY,
  `DynamoClients.cs::CacheDuration`); a write through this service evicts it
  (`Lookup_IsCached_AndAWriteThroughTheTableEvictsIt`), on the other nodes through the cache notification
  (CODE-ONLY, `RemoveAndNotifyAsync`); a write by the Java service does not. The lists read
  the indexes, which DynamoDB updates shortly after a write. A write to a client deleted meanwhile is a
  concurrency failure (`Updating_AClientDeletedMeanwhile_IsAConcurrencyFailure`).
- **The portal of a client is its `tenant_id`**, as in the Java service: the product owner's decision of
  2026-12-14, taken while Open Question 3 is open. The API finds a client of the caller's portal by comparing
  it (`Directory_FindsTheClientOfThePortalOnly`); the portal index, the per-portal limit and the deletion of a
  portal's clients go by it.
- **The secret** is stored as the Java service stores it: encrypted with the Java parameters (`JavaEncryption`,
  decision 10). The secret check of OpenIddict is replaced for this store (`IdentityApplicationManager`): it
  decrypts the stored value and compares in constant time; a value of another key does not match
  (`CreatedClient_KeepsItsSecretEncryptedWithTheJavaParameters_AndTheManagerChecksIt`,
  `Secret_OfAnotherKey_DoesNotMatch`). What this service encrypts the Java `AesEncryptionService` decrypts
  (`JavaCiphertextTests.cs::ValueThisServiceEncrypted_HasTheJavaLayout`). The service therefore needs the Java
  encryption type and secret of each environment at run time: `identity:dynamodb:encryption` (`aes`, the
  default, or `noop`) and `identity:dynamodb:encryptionSecret`; without the secret the service logs an error
  (`IdentitySettingsTests.cs::ClientStore_DynamoDbWithoutTheJavaSecret_StaysDynamoDb_AndIsReported`), starts,
  and every operation on a secret fails (CODE-ONLY, `ClientSecrets.cs`).
- **No foreign key to the application.** The EF stores of OpenIddict load the application of an authorization or
  a token from the same database, which does not hold it here. Authorizations and tokens refer to their client by
  id with stores of the service's own, in both editions, so there is one code path; the foreign keys
  `identity_oauth_authorizations → identity_oauth_applications` and
  `identity_oauth_tokens → identity_oauth_applications` are dropped. Deleting a client deletes its
  authorizations and tokens explicitly, which the cascade did. Built (10.3): `IdentityAuthorizationStore`,
  `IdentityTokenStore` and `IdentityApplicationStore` override every method of the OpenIddict EF stores that
  reads the application; `MigrationContext_Upgrade116` creates neither key. A grant is stored and found for an
  application id no row holds (`IdentityStoresTests.cs::Authorization_ForAnApplicationKeptElsewhere_IsStoredWithItsId_AndFoundByIt`,
  `Token_ForAnApplicationKeptElsewhere_IsStoredWithItsId_AndFoundByIt`); deleting a client deletes its
  authorizations and tokens in one transaction, a token without an authorization included
  (`DeletingAnApplication_DeletesItsAuthorizationsAndTokens_AndNoOthers`). The bulk deletes of a member's and
  a portal's clients delete the consents others gave those clients
  (`ClientsApiTests.cs::DeleteUserClients_DeletesTheConsentsOthersGaveThoseClients`), grants first, so a
  failure leaves clients without grants and the call repeated deletes them (the order CODE-ONLY,
  `ClientService.cs::DeleteApplicationsAsync`). Setting the application of a grant no longer checks that it
  exists.
- **Deletion across regions.** A consent to a client is a row of the user's region. The Java service broadcasts
  the deletion of a client, a member's or a portal's clients over RabbitMQ (`RabbitAuthorizationRemoveMessagePublisher`,
  `RabbitUserClientsRemoveMessagePublisher`, `RabbitTenantClientsRemoveMessagePublisher`) and besides reports a
  client a lookup does not find while it left grants (`RemovedClientReporter`). This service sends no event (the
  product owner's decision of 2026-12-15, 10.5): each region removes the tokens and authorizations of a client
  that is gone when one of its lookups does not find it, as that reporter does. The lookups are the consents list
  on both stores, and the authorization request and a token, introspection or revocation request with the
  DynamoDB store only, the one that keeps a client's grants under its client id (the database store deletes a
  client and its grants in one transaction). The cleanup runs off the request, only when the last grant is at least
  `identity:removedClientGrace` old (1 minute by default, 30 seconds to 1 hour, never shorter than the 30 seconds of the
  client cache; `IdentitySettingsTests.cs::RemovedClientGrace_IsBroughtInto30SecondsTo1Hour_AndAnUnreadableOneIsAMinute_WithAWarning`,
  `RemovedClientGrace_IsNeverShorterThanTheClientCache`) and the store says the client was removed: on the
  DynamoDB store a delete writes a record of the removal in place of the item (`client_id`, `removed_on`,
  `removal_id`), read past the cache (`DynamoClientsWriteTests.cs::Delete_WritesTheRecordOfTheRemoval_InPlaceOfTheClient`,
  `Record_ReadsPastTheCachedAnswerThatThereIsNoClient`). A client that is merely not found, as with a wrong
  table or store, removes nothing unless this node deleted it
  (`RemovedClientCleanerTests.cs::GrantsGo_OnlyByARecordOfTheRemoval_OrAfterThisNodesOwnDelete`). Deleting a client runs it once more on the
  same node after the grace, without the age check, for a grant written while the delete ran, as does deleting all of
  a user's or a portal's clients (`DeleteUserClients_RemovesAGrantWrittenAfterIt_OnceTheGraceIsOver`); that run waits
  for one of the cleanup slots, and a restart in between loses it. Grants no lookup reaches are left to the pruning pass. Built: `RemovedClientCleaner`,
  `RemovedClientLookupHandler`; tests in `ClientsApiTests.RemovedClients.cs`, on both stores, and
  `ClientsApiDynamoDbTests.cs::TokenRequest_ForAClientGone_RemovesItsGrantsOlderThanTheGrace`,
  `AuthorizationRequest_ForAClientGone_RemovesItsGrantsOlderThanTheGrace`. CODE-ONLY: a node runs at most four
  cleanups at once, drops a report beyond them and takes a client again only after the grace
  (`RemovedClientCleaner.cs::Report`). Removing a portal deletes its items in the table through the portal
  removal's call to delete the portal's clients
  (`ClientsApiTests.cs::DeleteTenantClients_IsForAdmins_AndDeletesEveryClientOfThePortal`, on both stores).
- **Settings** (10.2): `identity:dynamodb:table`, `region`, `serviceUrl`, `accessKey`, `secretKey`; with no keys
  and no region the SDK chooses them, as the Java service's `region.auto` does. `identity:dynamodb:createTable`
  creates the table at start, only for a DynamoDB at `serviceUrl`, never in AWS.
- **Tests.** DynamoDB local in the AppHost with the Java table schema
  (`infrastructure-migration-runner/src/main/resources/migration/dynamodb/schema_v2.json`), started with
  `IDENTITY_DYNAMODB=true` on a SaaS stack. Built (10.6): the client API and flow tests of `ClientsApiTests` run
  again on the table in `ClientsApiDynamoDbTests`, which checks that a client the API creates is an item there
  (`CreatedClient_IsAnItemOfTheTable_WithTheJavaEncryptedSecret`); `JavaClientItemTests.cs` reads an item in the
  form the Java mapper writes. An item this service wrote was read by the Java `CoreDynamoClientRepository`
  (`findById`, both list queries) and its secret decrypted by `AesEncryptionService` on 2026-12-14, a run of the
  compiled Java classes against DynamoDB local, not a test of this repository.
- **Open**: Open Question 3 — whether the table is shared by every region and tenant ids are unique across
  regions. If ids overlap, `tenant-created-index` mixes portals of different regions.

Alternative rejected: a copy of each client in the region's database, filled from DynamoDB and kept in step by
events. It keeps the EF stores, but two copies of a client drift, and the copy needs the secret in each region.

## Risks / Trade-offs

- **Regions must reach each other over HTTP.** If they cannot, forwarding has to go over the shared RabbitMQ
  and decision 6 grows.
- **Tokens in force are lost at the switch-over.** Accepted; mitigated by carrying consents over.
- **The region tests run on two hosts over one database.** The service's prefix and forwarding are tested in
  `ClientsApiTests.Regions.cs`; regions with databases of their own and a real network between them are not.
  The characterization tests keep the spike's handlers in `TestIdentityNode`.
- **Manual key rotation** is the removal of the key's row and a restart of every node (decision 22); the
  tokens and codes of the removed key stop working.
- **Two application stores**, EF and DynamoDB, with one behaviour; the client tests run on both.
- **The Java format binds the store** as long as a rollback to the Java service is possible; a field the Java
  mapper does not know is lost when the Java service writes the item.
- **A change to a client** reaches another node or region when its cache entry expires or the backplane
  carries the eviction.
- **The migrator needs the Java encryption secret** of each environment.

## Known limitations

- A backup made before the switch-over brings a standalone portal's applications back only at the next start of
  the service, under new client ids, as a restore gave them before; in SaaS it carries no applications (decision 23).
- A restore gives an application a new client id, as the Java service did: a third-party application registered
  with the old one has to be registered again (product owner's decision of 2026-12-16).
- A consent to a client that is gone is not listed, as with the Java service (product owner's decision of
  2026-12-16).
- With the database store, a client registered in one region cannot be authorized by a user of a portal in
  another; with the DynamoDB store every region reads it (decision 25).
- The Java per-method rate limits are not kept.
- A Java client whose creator never becomes a user of its portal here belongs to the portal's owner after the move:
  at once when the creator is no user id or was removed, at the end of the portal's wait otherwise. A creator who
  appears only after that wait finds the client under the owner.
- The cursor of the consents listing is a `modified_on` alone, as the Java contract has it: consents changed at the
  same moment across a page boundary, as moved consents can be, are skipped: the next page starts strictly before
  the last date of the previous one.
- Removing a portal through the database no longer removes the consents users of other portals gave its
  clients, nor its clients' tokens without an authorization: no foreign key runs to the application
  (decision 25). The client is gone, so they are refused, and the pruning pass deletes them once unused or
  expired (`GrantPrunerTests.cs::Prune_RemovesWhatNoTokenUsedWithinThirtyDays_AndKeepsTheRest`). Deleting
  the portal's clients through the API deletes them at once.

## Migration Plan

1. Stop the Java service of a region before the new one first starts (product owner's decision of 2026-12-16):
   the migrator does not carry over a change the Java service makes to a row it has already moved.
2. Start the new service: at its start the migrator moves the consents, and on a standalone installation the
   clients (decision 10). Read its log: "Java data migrated" when everything moved; on the error that no Java
   client decrypts with the configured secret, set `identity:javaMigration:encryptionSecret` to the Java service's
   and start the service again; nothing was recorded, and no wait has started.
3. Switch the nginx upstreams of the region to the new service; drop the Java MySQL events.
4. Rollback: switch the upstreams back. The old tables are untouched; in SaaS the clients created after the
   switch are in DynamoDB and the Java service reads them, on a standalone installation they are not in the
   old tables.
5. Remove the Java service and the old tables in the following release.

## Open Questions

1. Can the identity nodes of one region reach those of another over HTTP?
2. How does the shared host choose the region a request lands in?
3. Is the DynamoDB client table shared by the regions, and are tenant ids unique across regions? Decision 25
   needs both. If ids overlap, the owner of a client cannot be told from `tenant_id` and `created_by` alone.
4. Is token validation switched on in SaaS (`core:oidc:disableValidateToken`)? If so introspection runs on
   every API request and its latency matters.
5. Does moving a portal to another region carry its applications today?
6. How many consents in production link a user of one region to a client of another? Decision 25 supports
   them; the number tells how many users the gap before it is built affects.
