# Tasks

The spike that preceded this change (27 tests, OpenIddict 7.10.1 without stores) now lives in
`common/Tests/ASC.Identity.Tests/Characterization`; its own project is deleted.

## 1. Project and host

- [x] 1.1 Create the `ASC.Identity` .NET service on the standard DocSpace host (`AddStandardHttpClients`,
      health checks, logging), in a folder that does not collide with the Java sources, and add it to
      `ASC.Web.slnx`
- [x] 1.2 Add `OpenIddict.EntityFrameworkCore` and YARP to `Directory.Packages.props`; build with zero new
      warnings
- [x] 1.3 Read the service settings (region name, peer regions, internal issuer, token lifetimes) through
      `ConfigurationValueExtensions` with bounds and safe defaults
- [x] 1.4 Move the characterization tests the service relies on into the service's unit-test project, on the
      EF stores with the options the service uses; delete the spike project
      The tests are in `ASC.Identity.Tests/Characterization` and the spike project is deleted. `TestIdentityNode`
      takes the service's own stores (`ServiceCollectionExtensions.cs::AddIdentityStores`, which the service calls
      too) on the database of IDENTITY_TESTS_MYSQL, with the lifetimes of `IdentitySettings`: OpenIddict checks the
      client, its redirect address, permissions and secret against a stored application, and a code rests on a stored
      authorization of its own with the portal, as the service ties it. They run in the identity database collection and are
      skipped without the database. Degraded mode put back turns 20 of the 27 red, a code without its consent 14.
      The node keeps its own key per region and the spike's region handlers; 5.1-5.4 replace them.

## 2. Storage

- [x] 2.1 EF model: OpenIddict entities with the extended application entity; precompiled queries for the DAO
- [x] 2.2 Migrations for MySQL, SaaS and Standalone (`db-migrations` skill); PostgreSQL left out
      Closed for MySQL on the product owner's decision of 2026-12-15: PostgreSQL is not migrated in this change and
      follows the rest of the repository, whose PostgreSQL migrations stopped at 2025-02-12. MySQL has one
      migration, `MigrationContext_Upgrade116` (the six `identity_oauth_*` tables and the scope catalogue), after
      the base's `MigrationContext_Upgrade115`. The seven migrations the change was built with
      (`Upgrade115` to `Upgrade121` of 2026-12-11 to 2026-12-15) were folded into it on 2026-12-16; its model
      snapshot is the one they left. The Standalone project needs none, it holds only data of its own and runs
      after the SaaS migrations. PostgreSQL has no migration: `migrations/postgre/SaaS` stops at the initial
      migration of 2025-02-12, so generating one now would carry every schema change since then, and
      `migrations/postgre/Standalone` has no migrations at all. The scope catalogue is seeded by the
      model and `MigrationContext_Upgrade116`: the
      nine rows `identity_scopes` held after the Java migrations V1_3 and V1_10 (which name 13 and delete 4),
      with the groups of the .NET seed of that table, which the local stand has: `accounts`, not the Java
      `contacts`. The base later added `ai:read` and `ai:write` to `identity_scopes` (its own
      `20261204160528_MigrationContext_Upgrade115`); `MigrationContext_Upgrade116` seeds them in the new catalogue
      (`IdentityDbContextModelTests.cs::ScopeCatalogue_IsSeededWithTheElevenScopesOfTheJavaService`), and
      `IdentityScopeCatalogueTests.cs::OAuthScopeCatalogue_HoldsTheScopesOfTheJavaCatalogue` fails when the two
      catalogues differ.
      The same migration creates the keys table of 2.4 and the move record of 6.2 (`identity_oauth_java_moves`),
      keeps the moments of clients and authorizations in microseconds, as the Java columns, and gives the
      authorizations and tokens no foreign key to the applications (10.3).
- [x] 2.3 Declare the new tables in the backup module next to the `identity_*` ones, which stay until the Java
      tables are dropped; update `BackupCoverageTests`
      `identity_oauth_applications` and `identity_oauth_authorizations` are declared (decision 23); tokens, keys and
      the scope catalogue are in `BackupCoverageTests._intentionallySkipped` with the reasons. The `identity_*`
      declarations stay until those tables are dropped with the Java service, which is not "in place of": a backup
      made before the switch-over restores as before. Tests: `IdentityModuleSpecificsTests.cs`; seven one-step
      mutations of the declaration turn them red. Not run: a backup and a restore of a real portal.
- [x] 2.4 Signing keys stored encrypted in the database, the first set created under a distributed lock.
      Design decision 22. Table `identity_oauth_keys`, MySQL SaaS migration `MigrationContext_Upgrade116`;
      no PostgreSQL and no Standalone migration, as for the other
      tables (2.2). Tests in `ASC.Identity.Tests/Stores/ServerKeysTests.cs` and
      `Clients/ClientsApiTests.Endpoints.cs` (need `IDENTITY_TESTS_MYSQL`). The table is not declared in the
      backup module (2.3). The lock of the tests is the in-memory one.
- [x] 2.5 Characterization tests on the EF stores: two concurrent exchanges of one code give one success;
      a revoked token is inactive at introspection; pruning removes an authorization unused for 30 days
      `EfStoreCharacterizationTests.cs` pins the stores at the level of the OpenIddict managers, on
      MySQL or PostgreSQL, with the service's registration: a token redeemed from two scopes is redeemed once, a revoked token
      is not valid for another scope, and pruning removes old ad-hoc and revoked authorizations but keeps a valid
      permanent one, so the service needs a purge of its own for consents (design decision 8). They run only
      with IDENTITY_TESTS_MYSQL or IDENTITY_TESTS_POSTGRESQL set and are skipped otherwise; they move to a suite on the AppHost with 7.1.
      Over HTTP: two exchanges of one code at the same moment give tokens once
      (`ClientsApiTests.Token.cs::Code_ExchangedTwiceAtTheSameMoment_GivesTokensOnce`, green in three runs), and a
      revoked token is inactive at introspection
      (`ClientsApiTests.Endpoints.cs::Revocation_ByTheTokensClient_MakesTheTokenInactive_AndNobodyElseRevokesIt`).
- [x] 2.6 Tests of the rows each compiled query of `IdentityDbContext` returns, on a database with the tables
      of 2.2 (2.1 checks only that the queries translate, `IdentityDbContextModelTests.cs::CompiledQuery_Translates`);
      no `WarmupBaseDbContextStartupTask` warning for them in `identity.log`
      `Stores/IdentityQueriesTests.cs`: a test of the rows of each compiled query on the stand database, and
      `Warmup_RunsEveryCompiledQuery_WithoutAWarning`, which runs the warm-up task of the host over the context;
      a query that does not translate turns it red. Seven one-step mutations of the queries turn the tests red.
      Not checked in the `identity.log` of a running service.
- [x] 2.7 Pruning job of design decision 8, which no task carried and the service did not have: under a
      distributed lock, on a schedule, `PruneAsync` of authorizations and tokens, and the consents unchanged
      for 30 days, as the Java service's hourly cleanup; the proposal relies on it at the switch-over
      ("older consents were already deleted"). Period and age read with both bounds.
      Done as `GrantPruningService` and `GrantPruner` (decision 8): a pass at start and every
      `identity:prune:period` (an hour, 1 minute to 1 day), the age `identity:lifetime:unusedGrant` (30 days).
      Tokens go by a compiled query of the service, OpenIddict's token pruning fails on MySQL; authorizations too,
      since OpenIddict's keeps an authorization while it has a token row, a revoked one included
      (`EfStoreCharacterizationTests.cs::Prune_KeepsAnOldAuthorization_WhileItHasAToken_ARevokedOneIncluded`). Tests:
      `GrantPrunerTests.cs`, `IdentitySettingsTests.cs::PrunePeriod_IsBroughtInto1MinuteTo1Day_AndAnUnreadableOneIsAnHour_WithAWarning`.
      Not run on the real host nor with a Redis or ZooKeeper lock; the period itself is CODE-ONLY.

## 3. Application API (`/api/2.0/oauth2/clients|scopes`)

- [x] 3.1 Signature authentication from the `x-signature` header and cookie, including the developer tools
      restriction it carries
      The scheme and `[SignatureAuthorize]` are registered (design decision 11); no action carries the attribute
      until 3.2. The tests run it behind a copy of the host's authorization set-up, not on `BaseStartup` itself.
- [x] 3.2 Client create, read, update, activation, regenerate secret, delete, delete of a user's and of a
      tenant's clients; the per-tenant and per-user limits with today's error texts. Design decision 12.
      `ClientsController` on `api/2.0/oauth2/clients`; tests in `ASC.Identity.Tests/Clients/`. The tests over
      HTTP need `IDENTITY_TESTS_MYSQL` and run behind a copy of the host's authorization set-up, not on
      `BaseStartup`. A database without `MigrationContext_Upgrade116` has no scopes,
      and every create there is refused with `ErrorInvalidScope`.
- [x] 3.3 Lists with keyset paging, consents, revoke, scope catalogue, public client information. Design
      decision 13. Lists in `ClientsController`; `ConsentsController`, `ScopesController`,
      `PublicClientsController`; tests in `ASC.Identity.Tests/Clients/` (`ClientsApiTests.Lists.cs` needs
      `IDENTITY_TESTS_MYSQL`, `PagingTests.cs` does not). Left to later tasks: nothing writes a consent yet, the
      tests store permanent authorizations themselves; the purge of consents unchanged for 30 days.
- [x] 3.4 Error bodies as today: `detail`, `errors[]` with `field` and `code`. Design decision 14;
      `ProblemFilterTests.cs`, `PagingTests.cs`, `ClientsApiTests.Lists.cs`. Kept different on purpose: a body
      that is missing or not JSON answers 400, where the Java service answers 500. Not covered: the answers of
      the host itself to an unknown route, a wrong method or a wrong media type.
- [x] 3.5 The same routes without the `/oauth2` segment, as nginx and `DynamicCorsPolicyProvider` use them.
      Each controller of the application API carries both prefixes
      (`ClientsApiTests.Lists.cs::EveryOperation_AnswersTheSameWithoutTheOAuth2Segment`, needs
      `IDENTITY_TESTS_MYSQL`). Not checked behind nginx: the service is not routed yet (7.2).
- [x] 3.6 Audit through `MessageService` (codes 9901–9907), after the action took effect. Design decision 15.
      Sent: 9901–9905 and 9907; 9906 has no operation here, as in the Java controller. Tests in
      `ASC.Identity.Tests/Clients/ClientsApiTests.Audit.cs` (need `IDENTITY_TESTS_MYSQL`, record through a
      substitute of `IClientAudit`) and `ClientAuditTests.cs`. Not checked: a row in `audit_events` (design
      decision 16).
- [x] 3.7 Run `08_OAuth2` unchanged against the new service; every test green or its failure
      explained against the baseline run of the Java service. Run on 2026-12-14, 159 tests each: the Java
      service 158 passed and 1 failed, the new service (then `IDENTITY_DOTNET=true`, design decision 16) the same.
      The one failure is the same test on both, `GetConsentsTests.cs::GetConsents_Guest_ThrowsForbidden`, the
      red test of bug 81729 that deviation OA3 keeps open. With the switch only the registration container is
      replaced; the Java authorization container still runs, and `08_OAuth2` does not use it (7.1).
- [x] 3.8 Deleting a member's clients (`DELETE clients`, which People calls when a member is deleted or
      reassigned) also deletes the authorizations and tokens that member granted to other clients of the
      portal, as the Java service does (`AuthorizationMessagingCleanupService.onUserRemoved`: grants by the
      user and grants to the user's clients, `AuthorizationServiceIT`
      `givenUserWithManyGrants_whenRemoveUserGrants_thenGrantsByAndToUserAreRemoved`).
      `ClientService.DeleteUserClientsAsync` runs the new compiled query `DeleteSubjectAuthorizationsAsync`
      after deleting the clients. Tests: `ClientsApiTests.cs::DeleteUserClients_AlsoDeletesTheConsentsTheCallerGave_AndNoOtherMembers`
      (red before the fix) and `IdentityQueriesTests.cs::DeleteSubjectAuthorizationsAsync_DeletesEveryAuthorizationTheUserHolds_AndNoOtherOne`;
      of three mutations two are red, the portal filter of the query survives (one portal in the tests):
      CODE-ONLY. The Java cutoff for a cleanup that arrives late does not apply: the delete runs inside the
      request. The two deletes are not one transaction; a failure between them answers 500 and the call can be
      repeated. Not done: the same test in `08_OAuth2`, which needs a consent made through the flow (4.10).
      The consents the users of a portal gave clients of another portal are deleted with the portal's clients
      (product owner's decision of 2026-12-15;
      `ClientsApiTests.cs::DeleteTenantClients_AlsoDeletesWhatThePortalsUsersGrantedOtherPortals_AndNothingOfOtherPortals`).
- [x] 3.9 Port to `08_OAuth2` the scenarios of the Java `AbstractRegistrationServiceIT` that suite does
      not drive, so the baseline run of 3.7 compares them too: the signature in the header alone and in
      the cookie alone (the suite sends both), a signature that is not valid (403), a client id that is not
      a UUID (404), an empty redirect URI list (400). The new service has unit or HTTP tests for each of
      them (`SignatureAuthenticationTests`, `ClientAccessTests`, `ClientValidatorTests`); the Java service
      has no run of them through the router.
      Passed 2026-12-15 on the `integration-test` stack (.NET service): `ScopeManagementTests.cs::GetScopes_SignatureInTheHeaderOrTheCookieAlone_ReturnsScopeCatalog`,
      `GetScopes_SignatureNotValid_ThrowsForbidden`; `GetClientTests.cs::GetClient_ClientIdNotAUuid_ThrowsNotFound`;
      `CreateClientTests.cs::CreateClient_EmptyRedirectUris_ThrowsBadRequest`

## 4. OAuth flow

- [x] 4.1 `authorizeOAuth`: redirects to login and consent, the `client_state` and
      `x-redirect-authorization-uri` cookies, `X-Disable-Redirect` / `X-Redirect-URI`, the error keys the login
      page matches. Design decision 17. Tests in `ASC.Identity.Tests/Clients/ClientsApiTests.Authorize.cs` (need
      `IDENTITY_TESTS_MYSQL`).
      Not run on `BaseStartup`.
- [x] 4.2 `submitConsent`: the consent stored as a permanent authorization; a denial when no scope is sent.
      Design decision 18. Tests `Consent_*` in `ASC.Identity.Tests/Clients/ClientsApiTests.Authorize.cs` (need
      `IDENTITY_TESTS_MYSQL`). New setting `identity:lifetime:consentRequest`. Not run on `BaseStartup` and not
      with the real consent page. Two consents sent at once by one user for one client store one row, under a
      distributed lock (`ConsentForms_SubmittedAtTheSameMoment_StoreOneConsent`).
- [x] 4.3 `exchangeToken` for `authorization_code` (with and without PKCE), `refresh_token` and
      `personal_access_token`; access-token claims and issuer per decision 2 and 3 of the design.
      Design decision 19. Tests in `ASC.Identity.Tests/Clients/ClientsApiTests.Token.cs` (need
      `IDENTITY_TESTS_MYSQL`). No region prefix (5.1). Not run on `BaseStartup`.
- [x] 4.4 Introspection, revocation, userinfo, key set, both discovery paths. Design decision 20. Tests in
      `ASC.Identity.Tests/Clients/ClientsApiTests.Endpoints.cs` (need `IDENTITY_TESTS_MYSQL`). Not run on
      `BaseStartup` nor against the portal API (4.11).
- [x] 4.5 Audit and login history (codes 9908, 9909, 1028). Design decision 21. Tests in
      `ASC.Identity.Tests/Clients/ClientsApiTests.Audit.cs` (need `IDENTITY_TESTS_MYSQL`, behind a recording
      `IClientAudit`) and `ClientAuditTests.cs`. That a row reaches `login_events` and `audit_events` is not
      tested.
4.6–4.10 are tests of the AppHost suite in `web/ASC.Web.Api.Tests`, next to `08_OAuth2`, run first against the
Java service and then against the new one, as 3.7: the service itself already has in-process tests of these
scenarios (`ASC.Identity.Tests/Clients/ClientsApiTests.Token.cs`, `.Authorize.cs`, `.Endpoints.cs`); these tasks
are the comparison with the Java service through the router.

- [x] 4.6 Integration tests for "Refreshing an access token": valid refresh, unknown refresh token
      Passed 2026-12-14 on the `integration-test` stack (.NET service): `08_OAuth2/Flow/RefreshTokenTests.cs`
- [x] 4.7 Integration tests for "Developer token": owner of a client, wrong secret
      Passed 2026-12-14 on the `integration-test` stack (.NET service): `08_OAuth2/Flow/DeveloperTokenTests.cs`
- [x] 4.8 Integration tests for "Contents of an access token": token from a code exchange, token after a
      refresh
      Passed 2026-12-14 on the `integration-test` stack (.NET service): `08_OAuth2/Flow/AccessTokenContentsTests.cs`, with the key set at
      `oauth2/jwks`
- [x] 4.9 Integration tests for "Token request on a host other than the portal's": code exchanged on the
      shared host, refresh on the shared host
      Passed 2026-12-14 on the `integration-test` stack (.NET service): `08_OAuth2/Flow/SharedHostTests.cs`; the shared host is another `Host`
      header without the portal's `Origin`
- [x] 4.10 Integration tests for the existing flow requirements no .NET test drives today ("Authorization
      request", "Submitting a consent", "Exchanging an authorization code"), from the scenarios of the Java
      `AuthorizationServiceIT`, and the two consent scenarios of `AbstractRegistrationServiceIT` that need
      a consent made through the flow: the consent list with an entry and a revoke that removes it
      (`08_OAuth2` drives both only without a consent)
      Passed 2026-12-14 on the `integration-test` stack (.NET service): `08_OAuth2/Flow/AuthorizeOAuthTests.cs`, `SubmitConsentTests.cs`,
      `ExchangeCodeTests.cs`; `GetConsentsTests.cs::GetConsents_AfterAConsent_ListsTheClient`,
      `RevokeUserClientTests.cs::RevokeUserClient_AfterAConsent_RemovesIt_AndTheNextAuthorizationAsksAgain`. The
      "Invalid form answers 400" scenario is not tested: both services redirect (design.md decision 17)
- [ ] 4.11 End-to-end test: a token from the flow calls the portal API with token validation switched on —
      accepted, limited by its scope, refused after revocation, CORS allows a registered origin
      Not done, on the product owner's decision of 2026-12-15: the Java service had no such run
      either, the AppHost stacks read `core:oidc:disableValidateToken: true` from buildtools. Switching it on there
      would also need `JwtBearerAuthHandler` to stop taking an absolute `core:oidc:authority` (the router's
      `api/2.0/oauth2`, set for `IdentityClient`) as the issuer, while a token's issuer is the portal's address.
      Installations leave the authority empty, where both agree. The check moves to the walk-through of 8.1

## 5. Regions

- [x] 5.1 Region prefix on codes and refresh tokens, `region` claim, inherited through refresh
      `TokenRegionPrefixHandler` and `TokenRegionStripHandler`; also a standalone installation, as `local:`.
- [x] 5.2 Forwarding of token, introspection and revocation requests to the home region; no second hop;
      unknown answer of the home region is 502
      `RegionForwardingMiddleware` over YARP's `IHttpForwarder` (decision 6). Not run between real regions.
- [x] 5.3 A client of another region for `authorizeOAuth`, the consent and the public client information,
      read from DynamoDB (decision 25). Refused as an unknown client until then; the refusal decided on
      2026-12-13 is withdrawn by decision 25 (2026-12-14). Depends on 10.1–10.4. No code of its own: with the
      clients in the table every lookup by client id reads the shared item (10.4); a client whose portal and
      creator this region does not have is served through the public information, the consent, the code and
      token exchange, the consents list and the revocation, and its portal's operations answer 404
      (`ClientsApiDynamoDbTests.cs::ClientOfAnotherRegion_IsServed_ByItsClientId`, DynamoDB local). With the
      clients in the database a region has only its own
- [x] 5.4 Tests for "Token request that reaches another region": code exchanged in another region, wrong
      secret in another region, issuing region cannot be reached. A two-region stand does not exist in the
      AppHost; until it does these run as unit tests on two in-process hosts, as `CrossRegionTests.cs` does
      `ClientsApiTests.Regions.cs`: the three scenarios, plus a region without a peer and an already
      forwarded request that cannot read the code, and introspection and revocation through forwarding.

## 6. Data migration

- [x] 6.1 Decryption of the Java ciphertext, with a unit test on a value the Java service encrypted
- [x] 6.2 Migrator: the clients of a standalone installation with their child tables, secrets and scopes, and
      the consents of every installation; idempotent. Done for the MySQL tables (design.md decision 10, "As
      built"). It records what it moved and does not move it again (`identity_oauth_java_moves`). It runs
      at every start of the service, on one node at a time, with the Java secret the
      installations already have (product owner's decision of 2026-12-15; decision 10, "Where it runs"). In SaaS the clients stay in DynamoDB (decision 25), so no
      DynamoDB source is built; with `identity:clients:store` `dynamodb` the migrator moves the consents only
- [ ] 6.3 Test on a copy of a database: client counts, every secret authenticates at the token endpoint, a
      second run changes nothing; in SaaS, every client of the DynamoDB table authenticates at the token
      endpoint of each region

## 7. Hosting

- [x] 7.1 AppHost: the service as a project in place of the two containers; resource names of the test
      harness. Done (design decision 16): the .NET service is the default, `IDENTITY_JAVA=true` starts the Java
      containers. Run on 2026-12-14: with no variable the stack came up without a Java container; after
      the migration that keeps the moments in microseconds (now part of `MigrationContext_Upgrade116`; two list-order tests had found clients of one second ordered by their ids) `08_OAuth2`
      passed 156 of 159. Failed: the OA3 test, and the two tests of a member's deletion, which failed the same
      with `IDENTITY_JAVA=true`: People got a refused connection to the test router (`core:oidc:authority`),
      whose container Docker never created in these runs (docker events of the 14:30 and 14:36 runs). Not a
      change of this task; the cause is not established
- [ ] 7.2 nginx: one upstream in place of two, the path rules kept. The AppHost's router sends both maps to the
      one service (7.1). The installations keep their two services, ports 8080 and 9090 and the nginx
      configuration; buildtools branch `feature/identity-dotnet` runs `ASC.Identity.dll` under both in place of
      the jars (deb, rpm, systemd, Docker, Windows) and drops the Maven build. The service publishes through
      `Properties/PublishProfiles/ReleaseProfile.pubxml`. Open: a package, image and MSI build, and an update
      of an installation with the Java services on it
- [x] 7.3 ASC.Monolith: add the service (design.md decision 24)
- [x] 7.4 Emit the service's OpenAPI document; regenerate and compare with the operations of
      `sdk/docspace-api-spec/docspace-backend.yaml`. Compared (decision 24); the SDK spec still takes the
      Java operations from `SDK/json/oauth.json` until the switch-over. Emitted again on 2026-12-16 with the
      bodies the service sends: no portal envelope on a success, `ProblemDto` as `application/problem+json` on a
      failure of the application API (`ClientAccessTests.cs::Document_UnwrapsTheSuccessBodies_AndDeclaresTheProblemBodyForTheApplicationErrors`)

## 8. Web client

- [x] 8.1 Run the `login` tests (`oauth2.spec.ts`, `oauth2Consent.spec.ts`) and walk through: create an
      application, issue and revoke a developer token, authorize a third-party application, revoke it under
      Authorized apps
      With `core:oidc:disableValidateToken: false` on the stand (moved from 4.11): a token from the flow calls the
      portal API and is accepted, a call outside its scopes is refused, a revoked token is refused, a preflight
      from a registered origin gets the CORS headers
      Done on the stand on 2026-12-15, the service on 8080 and 9090 behind the stand's nginx. The `login` tests
      answer every request from mocks (`route.fulfill`) and never reach the service, so they say nothing about
      it and were not run. The walk-through in the portal UI: create (audit 9901), developer token (9909 and a
      login event) and its revocation (`introspect` inactive), consent (9908, the token holds only the granted
      scopes), a second authorization without the consent page, refresh with rotation, a replayed code or
      refresh token revoking the chain while the consent stays (since the product owner's decision of 2026-12-16 a
      replayed refresh token revokes nothing, and a replayed code only its own tokens: design decision 19), revocation under Authorized apps (9907, both
      authorizations of the client gone). With token validation on, Web.Api accepted a token of the flow,
      refused a call outside its scopes (403), a token with a broken signature, one issued for another host
      and a revoked one (401: Web.Api asks the service's introspection endpoint). The service answers a
      preflight with `Access-Control-Allow-Origin: *` for any origin, as the Java service did
      (`AuthorizationServerConfiguration.corsConfigurationSource`)

## 9. Specs

- [ ] 9.1 Sync the delta into `openspec/specs/oauth2-applications/spec.md` and add the `verification.md` rows,
      each citing its test as `File.cs::Method`. The delta adds six requirements and modifies eight: the
      authorization request and the consent form, which redirect where the current spec says 400 (4.1, 4.2),
      the deletion of a caller's clients and of a tenant's clients, which revoke consents too (3.8; the tenant's, product owner's decision of 2026-12-15),
      the field checks on create, the secret regeneration, the deletion of a client and the consents listing
- [x] 9.2 Update `openspec/deviations.md` for OA4 from the run of 3.7
- [ ] 9.3 `openspec validate --specs --no-interactive` and
      `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec oauth2-applications`;
      the change adds the operationIds `getUserInfo` and `postUserInfo`, both called by
      `ClientsApiTests.Endpoints.cs::UserInfo_GivesEveryClaimOfAnOpenIdToken_AndRefusesAnythingElse`

## 10. Clients of SaaS in DynamoDB (design decision 25)

- [ ] 10.1 With operations: the table is shared by every region, tenant ids are unique across regions, the
      cleanup exchange reaches other regions or another channel is needed (Open Question 3); the table name,
      endpoint and credentials of each environment
- [x] 10.2 `AWSSDK.DynamoDBv2` in `Directory.Packages.props`; settings `identity:clients:store` and
      `identity:dynamodb:*` read through `ConfigurationValueExtensions`; DynamoDB local in the AppHost for the
      SaaS stacks, with the Java table schema
      Done: the package was pinned already (4.0.107.3, for `ApiSystemHelper`) and the service references it.
      `identity:clients:store` reads `database` or `dynamodb`; any other value stops the start, naming the key.
      `identity:dynamodb:timeout` (5 s, 1 s to 1 min) and `maxRetries` (2, 0 to 10). `identity:dynamodb:table` (default `RegisteredClient`), `region` (empty: the SDK's own),
      `serviceUrl` (empty: AWS), `accessKey` and `secretKey` (both or neither) and `createTable` (only with a
      `serviceUrl`), each bad value a warning and the default (`IdentitySettingsTests.cs`). The AppHost starts
      DynamoDB local 3.0.0 only with `IDENTITY_DYNAMODB=true` on a SaaS stack, not by default; the service then
      creates the table with the schema of `schema_v2.json` (`DynamoClientTable.cs::CreateRequest`), checked on
      DynamoDB local 3.0.0 on 2026-12-14 (`DynamoClientTableTests.cs`, address in `IDENTITY_TESTS_DYNAMODB`).
      Not run: an AppHost stack with `IDENTITY_DYNAMODB=true`.
- [x] 10.3 Authorizations and tokens refer to their client by id: stores of the service's own, the two foreign
      keys dropped (a migration for MySQL and PostgreSQL), a client's authorizations and tokens deleted
      explicitly with it; the existing tests stay green on the EF store
      Done in `Stores/IdentityAuthorizationStore.cs`, `IdentityTokenStore.cs`, `IdentityApplicationStore.cs`
      and `MigrationContext_Upgrade116`, which creates no foreign key to the applications (MySQL SaaS; PostgreSQL waits on 2.2). The consents page reads the
      clients through the application manager and leaves out a consent whose client is gone; revoking a
      consent looks the client up by its id first. Tests: `IdentityStoresTests.cs` and the query tests of
      `IdentityQueriesTests.cs`. What a portal removal through the database no longer removes: design.md,
      Known limitations.
- [x] 10.4 DynamoDB application store in the Java item format: lookups, keyset lists through both indexes,
      create, update, activation, visibility, secret, deletion; the secret encrypted with the Java parameters
      and checked by decryption; cached through FusionCache. Built: `DynamoApplicationStore`, `DynamoClients`,
      `JavaClientItem`, `IClientDirectory` (the API's lists, counts, reads and bulk deletes), the manager
      `IdentityApplicationManager`, `ClientSecrets`; `identity:dynamodb:encryption` and `encryptionSecret`.
      The portal of a client is its `tenant_id`, as in the Java service (decision 25). Checked on DynamoDB
      local 3.0.0 on 2026-12-14 (`DynamoClientsTests.cs`, `DynamoApplicationStoreTests.cs`), the item format by
      `JavaClientItemTests.cs`, a secret this service encrypted decrypted by the Java `AesEncryptionService`
      (`JavaCiphertextTests.cs`). Not run: the client API and flow suites on this store (10.6).
- [x] 10.5 Deleting a client, a member's or a portal's clients deletes the consents and tokens in every region;
      removing a portal deletes its items. Decided 2026-12-15 by the product owner: no event between regions;
      each region removes the grants of a client its lookups no longer find, as the Java `RemovedClientReporter`
      does, and the node that deleted a client runs the cleanup once more after the grace (design.md decision 25).
      A delete on the DynamoDB store leaves a record of the removal in place of the item; a region removes grants
      only on that record or after its own delete, never because a client is merely not found.
      Built: `RemovedClientCleaner`, `RemovedClientLookupHandler`; tests `ClientsApiTests.RemovedClients.cs` and
      `ClientsApiDynamoDbTests.cs::TokenRequest_ForAClientGone_RemovesItsGrantsOlderThanTheGrace`,
      `AuthorizationRequest_ForAClientGone_RemovesItsGrantsOlderThanTheGrace`
- [x] 10.6 Tests: the client API and flow suites on both stores; the Java format both ways (an item the Java
      service wrote, read here; an item written here, read by the Java mapper). Done 2026-12-14:
      `ClientsApiDynamoDbTests` runs every test of `ClientsApiTests` on the table (DynamoDB local 3.0.0, the
      stand database); the Java `CoreDynamoClientRepository` read an item this service wrote (a one-off run,
      design.md decision 25). `08_OAuth2` on a stack with DynamoDB is dropped (product owner, 2026-12-14): the
      Java service's own stacks never ran it on DynamoDB either, and `IDENTITY_DYNAMODB` creates the table
      without switching the service's store

## Follow-up (not part of this change)

- Removing the Java sources, their images and the `identity_*` tables, in the release after the switch-over
- A bridge that accepts refresh tokens of the Java service, if losing them proves unacceptable
- Automatic key rotation with a reload on every node
- A two-region stand in the AppHost
