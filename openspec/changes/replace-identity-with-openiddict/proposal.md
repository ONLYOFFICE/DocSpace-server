# Proposal

## Why

The OAuth 2.0 applications of a portal are served by `common/ASC.Identity`: two Java services on Spring
Authorization Server (`authorization`, `registration`, gRPC between them) and a third build, `minified`, that
runs both in one process. It is the only Java in the server: its own build, images, migrations (Flyway), lock
table, cache and audit writer, none of which the rest of DocSpace shares. Few portals use the feature, so the
cost of keeping a second platform is not matched by its use.

This change replaces it with one .NET service on OpenIddict (Apache-2.0) on the standard DocSpace host. The
contract the web client, the portal API and third-party applications see stays as it is.

## What Changes

- **A new .NET service `ASC.Identity`** serves every route the Java services serve today: `/oauth2/*`,
  `/.well-known/*` and `/api/2.0/oauth2/clients|scopes` (also reached as `/api/2.0/clients|scopes`).
  The Java sources, their Dockerfiles and compose files are removed in the release after the one that
  switches over.
- **Storage** moves from the `identity_*` tables to the OpenIddict tables (applications, authorizations,
  scopes, tokens), with the application entity extended by the DocSpace fields. Migrations are the usual EF
  ones, for MySQL and PostgreSQL. In SaaS the clients stay in the Java service's DynamoDB table, in the same
  item format, read and written by the new service; authorizations, tokens, consents and signing keys are in
  the region's database.
- **A one-time migrator** carries the clients of a standalone installation with their secrets and scopes, and
  the consents of every installation, over. In SaaS the clients are not moved. Tokens and signing keys are not
  carried over.
- **Regions.** An authorization code and a refresh token keep the `region:` prefix and the access token its
  `region` claim. A token request that reaches the wrong region is passed on to the home region as a whole
  HTTP request; the regions no longer read each other's authorizations and signing keys over RabbitMQ, and
  every region reads a client from the DynamoDB table they share.
- **Audit and login history** are written through the server's own message service with the action codes
  that exist today, not by direct inserts.
- **Hosting.** One project in the AppHost in place of two containers; one upstream in nginx in place of two.
- **Backup** declares the new tables in place of the eight `identity_*` ones.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `oauth2-applications` — found by the routes `/oauth2/authorize`, `/oauth2/token`,
  `/api/2.0/oauth2/clients`, `/api/2.0/oauth2/scopes` and the operationIds `authorizeOAuth`, `submitConsent`,
  `exchangeToken`, `createClient`, `getClients`, `getConsents`, `revokeUserClient`, `deleteUserClients`,
  `deleteTenantClients`, `getScopes`. Requirements are added for behaviour the spec does not state today and
  the rewrite has to keep: refreshing a token, the developer token grant, the contents of an access token, a
  token request that arrives on a host other than the portal's or in another region, and reading the user of a
  token (`getUserInfo`, `postUserInfo`). Eight requirements are modified; see "Breaks current behaviour".

## Breaks current behaviour

Modified requirements of `oauth2-applications`, none removed:

- **Authorization request** and **Submitting a consent**: a refused request or form answers 302, to the
  client's registered redirect URI with `error`, or to the login page, instead of 400, as OpenIddict answers it.
  A consent request is answered once, except that a decision the service could not store (`server_error`) can be
  sent again while the request lives, if the service could put it back, and the code always comes in the query, as in the Java service (product owner's decision of
  2026-12-16). Affected: the portal's consent page and the apps.
- **Client field validation on create**: an address longer than 255 characters, and a redirect or logout address
  with a fragment or an `iss` parameter, which OpenIddict does not store, answer 400 with a field error;
  `description` is checked at 65 535 bytes in UTF-8, the size of its column
  (`ClientValidatorTests.cs::Description_IsUpTo65535BytesInUtf8`). Affected: the portal's client form, the SDKs and
  the OpenAPI document; Java clients with such an address are moved without it (migration).
- **Regenerating a client secret**: with the DynamoDB store, another node may accept the old secret while its
  cached copy of the client lives, up to 30 seconds (`DynamoClients.cs::CacheDuration`, CODE-ONLY); with the
  database, every node refuses it from its next request on, OpenIddict's entity cache living in one request
  (`ApplicationCacheCharacterizationTests.cs`). Affected: apps that keep the old secret.
- **Deleting a client**: the consents given to it are removed before the call answers
  (`ClientsApiTests.RemovedClients.cs::Delete_RemovesTheConsentsGivenToTheClient_BeforeItAnswers`). Affected: the
  users who consented to the client.
- **Listing a user's consents**: a failing database or DynamoDB table answers 500, not 503
  (`ProblemFilterTests.cs::DatabaseException_Is500_WithTheDatabaseText`). Affected: the portal's consent list and the
  SDKs.
- **Deleting all of a caller's clients**: it also revokes every consent the caller gave
  (`ClientsApiTests.cs::DeleteUserClients_AlsoDeletesTheConsentsTheCallerGave_AndNoOtherMembers`).
- **Deleting all clients of a tenant**: it also revokes every consent the tenant's users gave, also to other
  tenants' clients, as the Java service did on its tenant-clients-removed event (product owner's decision of
  2026-12-15;
  `ClientsApiTests.cs::DeleteTenantClients_AlsoDeletesWhatThePortalsUsersGrantedOtherPortals_AndNothingOfOtherPortals`).

What existing callers see differently:

- **Behaviour the design decides apart from a requirement.** A standalone installation now has the limits of 30
  clients per portal and 10 per member, which the Java service enforced in SaaS only (design decision 12). A
  member the developer-tools setting restricts is refused a developer token as a guest is (decision 19). A body
  that is missing or not JSON answers 400, where the Java service answered 500 (decision 14). A code used again
  revokes the tokens issued for it, not those of another code of the same consent (decision 19).

- **Third-party applications, once, at the switch-over.** Access tokens and refresh tokens issued by the Java
  service stop working: a refresh answers 400, an API call with an old access token is refused. The
  application sends the user through `authorizeOAuth` again. Consents are carried over, so those users are not
  shown the consent page. A moved consent shows the moment of the move as its `modified_on`, and the consents
  listing orders it by that moment. A moved consent starts its 30 days at the move; one unchanged for 30 days with no
  valid token is then removed by the next cleanup, as the Java service's own hourly cleanup would have done.
- **Web client (`../client`).** None. It calls the same routes with the same fields, reads `client_secret`
  back from `getClient`, sends `page` (which the service ignores today and keeps ignoring) and `limit`, and
  matches the same error texts and codes.
- **Published SDKs and the OpenAPI document.** The operations keep their ids, routes and schemas; the document gains
  `getUserInfo` and `postUserInfo`, which the published one lacks. The document is emitted by the Java service today and has to be emitted by the new one; a
  difference found when it is regenerated is a defect of this change.
- **Webhooks, socket events.** None: the service raises neither, as the Java service did not. An open client list
  of apps or consents is not refreshed by a change made elsewhere (product owner's decision of 2026-12-15).
- **Backup and restore.** A backup made before the switch-over holds `identity_*` rows; restoring it after
  the switch-over does not restore the portal's applications. A backup made after it holds the new tables.
- **Portal migration between regions.** Not examined; listed under Open Questions in the design.
- **Stored data.** Clients, secrets, scopes and consents are migrated. `identity_authorizations` and
  `identity_certs` are left in place, unread, until the release that removes the Java service. In SaaS the
  DynamoDB client table stays and is written in the Java format, so a rollback finds the clients created after
  the switch-over.
- **Rate limits.** The Java service limits requests per HTTP method (GET 200, POST 100, PUT, PATCH and DELETE
  30 a minute by default). The new service uses the limits the DocSpace host applies to every API; the
  per-method numbers are not kept.
- **Signing keys.** The Java service makes a new key every 4 hours. The new service keeps one key set per
  region and rotates it by hand. A relying party that reads the key set at `/oauth2/jwks` is unaffected.

Deviations:

- **OA3** (`getConsents` for a Guest answers 200 with an empty page): kept.
- **OA4** (`deleteUserClients` by a DocSpace admin answers 500, suspected cause a Java migration of the
  client child tables): expected to be fixed, since those tables are gone; proven only when
  `08_OAuth2` runs green against the new service.

## Impact

- **Code**: new `ASC.Identity` service and its migrations; `common/ASC.AppHost` (resource graph, nginx
  environment); `common/ASC.Data.Backup.Core` (module declaration); the test harness resource names;
  `Directory.Packages.props` (OpenIddict; `AWSSDK.DynamoDBv2`, Apache-2.0); DynamoDB local in the AppHost. `ScopesAuthorizationHandler` and
  `IdentityClient` are not changed: the new service answers what they ask for. `JwtBearerAuthHandler` keeps the
  authority's discovery document and keys (`OidcConfigurationCache`), and `DynamicCorsPolicyProvider` gives the OAuth
  endpoints the open policy the Java service had (design, Goals).
- **Configuration** (`../buildtools/config`): nginx upstreams; the service's own settings.
- **Operations**: the migrator needs the Java service's encryption secret of each environment; without it
  client secrets cannot be carried over. RabbitMQ RPC queues of the Java service are retired with it. Its
  DynamoDB table stays and becomes the new service's; in SaaS the service needs the Java encryption secret at
  run time, not only for the migration, since it reads and writes secrets in the Java format.
- **Tests**: `08_OAuth2` (159 tests) and `05_Security/OAuth2` (6 tests) run against the new service, their
  fixtures changed to start it (the identity resources of `AspireHostFixture`); the authorization flow, which no .NET test drives today, gets a suite.
- **Evidence so far**: `common/Tests/ASC.Identity.Tests/Characterization` — 27 characterization tests of
  OpenIddict 7.10.1 without stores, green on net11.0 on 2026-12-11.
