# Spec Delta

## ADDED Requirements

### Requirement: Refreshing an access token

`exchangeToken` with `grant_type` `refresh_token`, a `refresh_token` and the client's credentials SHALL answer
200 with a new `access_token` and a new `refresh_token` that differs from the one presented. The new access
token SHALL carry the user, portal and client of the authorization the refresh token came from.

#### Scenario: Valid refresh

- **WHEN** a client presents a refresh token it obtained from a code exchange, with its credentials
- **THEN** the call answers 200 with `access_token`, `token_type` Bearer, `expires_in` and a different `refresh_token`

#### Scenario: Unknown refresh token

- **WHEN** the refresh token is malformed, unknown or expired
- **THEN** the call answers 400 with `error` `invalid_grant`

### Requirement: Developer token

`exchangeToken` with `grant_type` `personal_access_token`, the client's `client_id` and `client_secret`, a
space-separated `scope` and the caller's signature SHALL answer 200 with an `access_token` for the caller on
the caller's portal, `token_type` Bearer and `expires_in`, and no `refresh_token`.

#### Scenario: Owner of a client asks for a developer token

- **WHEN** a signed member sends the grant with the credentials of a client and scopes that client is registered for
- **THEN** the call answers 200 with `access_token` and `expires_in` of the access token's lifetime (`identity:lifetime:accessToken`, 3600 by default), and no `refresh_token`

#### Scenario: Wrong secret

- **WHEN** the `client_secret` does not match the client
- **THEN** the call answers 401 with `error` `invalid_client`

### Requirement: Contents of an access token

An access token SHALL be a signed JWT, not encrypted, whose key is published at `GET /oauth2/jwks`. It SHALL
carry `iss` (the address of the user's portal followed by `/oauth2`), `aud` (the address of that portal), `sub`
(the user's id), `tid` (the portal's id, a number), `cid` (the client id) and `scope` as an array of the
granted scope names.

#### Scenario: Token from a code exchange

- **WHEN** a client exchanges a code a user of a portal authorized for `files:read` and `rooms:write`
- **THEN** the access token's `iss` is that portal's address followed by `/oauth2`, its `aud` that portal's address, and its `scope` the array `files:read`, `rooms:write`

#### Scenario: Token after a refresh

- **WHEN** the client refreshes that token
- **THEN** the new access token carries the same `iss`, `aud`, `sub`, `tid` and `cid`

### Requirement: Token request on a host other than the portal's

`exchangeToken` SHALL accept an authorization code and a refresh token on any host the installation serves the
service on, not only the portal host the code was issued on, and the access token it returns SHALL name the
user's portal in `iss` and `aud` whatever host the request arrived on.

#### Scenario: Code issued on the portal host, exchanged on the shared host

- **WHEN** a user authorizes a client on the portal's host and the client exchanges the code on the installation's shared host
- **THEN** the call answers 200 and the access token's `iss` is the portal's address followed by `/oauth2`

#### Scenario: Refresh on the shared host

- **WHEN** the client refreshes that token on the shared host
- **THEN** the call answers 200 and the new access token's `iss` is unchanged

### Requirement: Token request that reaches another region

In an installation with several regions an authorization code and a refresh token SHALL start with the name of
the region that issued them and a colon, and the access token SHALL carry that name as `region`. A token
request received by another region SHALL be answered as the issuing region answers it, while that region can
be reached.

#### Scenario: Code exchanged in another region

- **WHEN** a code issued in one region is exchanged, with the client's credentials, in another region that can reach the first
- **THEN** the call answers 200, the access token is signed with the issuing region's key and carries its name as `region`, and the `refresh_token` starts with that name

#### Scenario: Wrong secret in another region

- **WHEN** the same request carries a `client_secret` that does not match
- **THEN** the call answers 401

#### Scenario: Issuing region cannot be reached

- **WHEN** the issuing region does not answer
- **THEN** the call answers 502; the issuing region may have spent the code all the same

### Requirement: Reading the user of a token

`getUserInfo` (`GET /oauth2/userinfo`) and `postUserInfo` (`POST /oauth2/userinfo`) SHALL answer 200, to a
request with a valid access token granted `openid`, with the token's claims but the ones the server keeps for
itself (`oi_*`). A token without `openid` SHALL get 403 `insufficient_scope`; no token, or one that is expired,
revoked or not issued by the service, 401.

#### Scenario: Token of the flow

- **WHEN** a client sends an access token granted `openid` that it obtained from a code exchange
- **THEN** both operations answer 200 with every claim of that token but the `oi_*` ones

#### Scenario: Token without `openid`

- **WHEN** the access token was not granted `openid`
- **THEN** the call answers 403 with `insufficient_scope` in `WWW-Authenticate`

#### Scenario: Token that is not valid

- **WHEN** the request has no token, or the token is malformed or revoked
- **THEN** the call answers 401

## MODIFIED Requirements

### Requirement: Authorization request

`authorizeOAuth` (`GET /oauth2/authorize`) SHALL start the code flow for `response_type` code, a registered
`client_id`, one of its `redirect_uri` values and a `scope`. It SHALL answer 302 to the login page without a valid
signature, to the consent page without a consent to the scopes but `openid`, else to the redirect URI with a code in
the query. A refused request SHALL answer 302 to a registered redirect URI with `error` (200 under
`X-Disable-Redirect`), else to the login page.

#### Scenario: Consent already given

- **WHEN** a signed user with a consent for the requested scopes sends a valid request
- **THEN** the call answers 302 to the client's redirect URI with an authorization code and the original `state`, if one was sent

#### Scenario: Only `openid` asked

- **WHEN** a signed user without a consent asks for `openid` alone, with or without a `response_mode`
- **THEN** the call answers 302 to the client's redirect URI with the code and `state` in the query

#### Scenario: Signed-out user

- **WHEN** a request carries no valid signature
- **THEN** the call answers 302 to the portal login page, carrying the client id so the flow can resume
- **AND** a `client_id` that is not a well-formed client id is left out of the redirect, which still reaches the login page instead of failing

#### Scenario: Refused request

- **WHEN** a signed user asks for an unknown scope, or for a scope the client does not have
- **THEN** the call answers 302 to the client's redirect URI with `state` and `error` `invalid_scope`, or
  `invalid_request` for a scope the client does not have

#### Scenario: Client that cannot follow redirects

- **WHEN** the request carries the `X-Disable-Redirect` header and would be redirected to the client
- **THEN** the call answers 200 with an empty body and the target URL in the `X-Redirect-URI` response header
- **AND** a redirect to the login page is still a 302

### Requirement: Submitting a consent

`submitConsent` (`POST /oauth2/authorize`, form `client_id`, `state`, `scope`) SHALL store the consent per user and
client for the agreed scopes and answer 302 to the client's redirect URI with a code in the query. Later requests
for those scopes SHALL skip the consent page. A `state` SHALL be answered once, again only after `server_error`.
A refused form SHALL store nothing and answer 302, to the client with an `error`, or to the login
page, with the `client_id`, for a `state` it cannot trust.

#### Scenario: User agrees

- **WHEN** a signed user submits the consent form for the client of the authorization request
- **THEN** the call answers 302 to the client's redirect URI with an authorization code

#### Scenario: Invalid form

- **WHEN** the form agrees to no scope
- **THEN** the call answers 302 to the client's redirect URI with `error` `access_denied`

#### Scenario: State of another user

- **WHEN** the `state` was issued to another user or client, or is not a state
- **THEN** the call answers 302 to the login page and stores nothing

#### Scenario: State answered before

- **WHEN** a second decision is sent for a `state` that was answered, or several are sent for one `state` at once
- **THEN** only the first is answered with a code or an `error`, and each other one with 302 to the login page

### Requirement: Client field validation on create

`createClient` SHALL answer 400 with an `errors` array of `field`, `code` and `message` entries when a field is
invalid: `name` outside 3 to 256 characters, `scopes` empty, `logo` missing, a `description` or an address that is
too long, or a value of an address field that is not a URL. A redirect or logout address with a fragment or an `iss`
parameter is invalid too. Every named scope has to exist in the scope catalogue. `redirect_uris` and `allowed_origins`
hold 1 to 12 entries.

#### Scenario: Name out of bounds

- **WHEN** `name` has 2 or 257 characters
- **THEN** the call answers 400 with an `errors` entry for `name` saying the length has to be between 3 and 256 characters

#### Scenario: Empty scopes

- **WHEN** `scopes` is empty
- **THEN** the call answers 400 with an `errors` entry for `scopes`

#### Scenario: Missing logo

- **WHEN** the body has no `logo`
- **THEN** the call answers 400 with an `errors` entry for `logo`

#### Scenario: Value that is not a URL

- **WHEN** `redirect_uris`, `allowed_origins`, `website_url`, `terms_url`, `policy_url` or `logout_redirect_uri` holds a value that is not a URL
- **THEN** the call answers 400 with an `errors` entry for that field

#### Scenario: Address too long

- **WHEN** one of those fields holds an address of 256 characters
- **THEN** the call answers 400 with an `errors` entry for that field

#### Scenario: Address at the limit

- **WHEN** one of those fields holds an address of 255 characters
- **THEN** the call has no `errors` entry for that field

#### Scenario: Redirect address with a fragment

- **WHEN** `redirect_uris` holds an address with a fragment
- **THEN** the call answers 400 with an `errors` entry for `redirect_uris`

#### Scenario: Logout address with an issuer parameter

- **WHEN** `logout_redirect_uri` holds an address with an `iss` query parameter
- **THEN** the call answers 400 with an `errors` entry for `logout_redirect_uri`

#### Scenario: Description too long

- **WHEN** `description` has 65 536 bytes in UTF-8
- **THEN** the call answers 400 with an `errors` entry for `description`

#### Scenario: Description at the limit

- **WHEN** `description` has 65 535 bytes in UTF-8
- **THEN** the call has no `errors` entry for `description`

#### Scenario: Unknown scope

- **WHEN** `scopes` names a scope that is not in the catalogue
- **THEN** the call answers 400

### Requirement: Regenerating a client secret

`regenerateSecret` (`PATCH /api/2.0/oauth2/clients/{clientId}/regenerate`) SHALL issue a new secret for a client the
caller may manage and return it as `client_secret`, with nothing else, while tokens already issued keep working. With
the clients in the database the previous secret SHALL stop working at once. With the clients in DynamoDB it SHALL
stop working at once on the node that changed it; another node MAY accept it until its copy of the client expires,
30 seconds after that node read it.

#### Scenario: Member regenerates their secret

- **WHEN** the DocSpace Owner, a DocSpace admin, a Room admin or a User regenerates the secret of a client they created
- **THEN** the call answers 200 with a non-empty `client_secret` that differs from the one issued at creation

### Requirement: Deleting a client

`deleteClient` (`DELETE /api/2.0/oauth2/clients/{clientId}`) SHALL permanently delete a client the caller may manage
and answer 200 with an empty body. The authorizations and consents issued for it SHALL be removed with it, before the
call returns. One written while the deletion ran SHALL be removed once `identity:removedClientGrace` has passed, unless
the node restarts before.

#### Scenario: Member deletes their client

- **WHEN** the DocSpace Owner, a DocSpace admin, a Room admin or a User deletes a client they created
- **THEN** the call answers 200

#### Scenario: The consents go with the client

- **WHEN** a client a user has consented to is deleted
- **THEN** that consent is gone when the call has answered

### Requirement: Deleting all of a caller's clients

`deleteUserClients` (`DELETE /api/2.0/oauth2/clients`) SHALL delete every client the caller created and only those,
also for an administrator, and answer 200 with an empty body, also when there is nothing to delete. It SHALL also
revoke every consent the caller gave. Other members keep their consents, except those to the deleted clients.

#### Scenario: Member wipes their clients

- **WHEN** the DocSpace Owner, a DocSpace admin, a Room admin or a User calls `deleteUserClients`
- **THEN** the call answers 200

#### Scenario: The clients are gone

- **WHEN** a member with clients calls `deleteUserClients` and then `getClients`
- **THEN** the list is empty

#### Scenario: Nothing to delete

- **WHEN** a member with no clients calls `deleteUserClients`
- **THEN** the call answers 200

#### Scenario: Other members' clients stay

- **WHEN** a User calls `deleteUserClients` while the DocSpace Owner has a client
- **THEN** the Owner can still read that client

#### Scenario: The caller's consents go

- **WHEN** a member who gave a consent to another member's client calls `deleteUserClients`
- **THEN** that consent is gone, and another member's consent to the same client stays

### Requirement: Deleting all clients of a tenant

`deleteTenantClients` (`DELETE /api/2.0/oauth2/clients/tenant`) SHALL let the DocSpace Owner and a DocSpace admin
delete every client of the tenant, whoever created it, and answer 200 with an empty body, also when there is
nothing to delete. A Room admin or a User SHALL be refused with 403. It SHALL also revoke every consent the
tenant's users gave, also to clients of other tenants; consents of other tenants' users to clients of other tenants stay.

#### Scenario: Administrator wipes the tenant

- **WHEN** the DocSpace Owner or a DocSpace admin calls `deleteTenantClients`
- **THEN** the call answers 200

#### Scenario: The clients are gone

- **WHEN** the DocSpace Owner has clients, calls `deleteTenantClients` and then `getClients`
- **THEN** the list is empty

#### Scenario: Empty tenant

- **WHEN** no client exists and an administrator calls `deleteTenantClients`
- **THEN** the call answers 200

#### Scenario: Lesser role

- **WHEN** a Room admin or a User with their own signature calls `deleteTenantClients`
- **THEN** the call answers 403

#### Scenario: The users' consents go

- **WHEN** a user of the tenant gave a consent to a client of another tenant and an administrator calls `deleteTenantClients`
- **THEN** that consent is gone, and a consent of another tenant's user to the same client stays

### Requirement: Listing a user's consents

`getConsents` (`GET /api/2.0/oauth2/clients/consents`) SHALL return one page of the caller's own consents,
for every role including a Guest, with no parameter that widens it to another user, each with the scopes granted, the moment of
the last change and the client's consent-facing details. `limit` is required, 1 to 50, and `last_modified_on` asks
for the next page. A consent unchanged for 30 days whose tokens all expired SHALL be purged and no longer listed.

#### Scenario: No consents yet

- **WHEN** a Guest with their own signature calls `getConsents` with `limit` 50
- **THEN** the call answers 200 with an empty `data` (bug 81729 asks for 403 instead)

#### Scenario: Member without consents

- **WHEN** a member who has authorized no client calls `getConsents` with `limit` 50
- **THEN** the call answers 200 with an empty `data` and `limit` 50

#### Scenario: Limit missing or out of range

- **WHEN** `limit` is missing or outside 1 to 50
- **THEN** the call answers 400

#### Scenario: Authorization service unreachable

- **WHEN** the authorization service's database or the DynamoDB table of the clients answers with an error
- **THEN** the call answers 500 with a problem document
