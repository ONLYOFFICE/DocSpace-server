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
- **THEN** the call answers 200 with `access_token` and `expires_in` of at most 3600, and no `refresh_token`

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
- **THEN** the call answers 502 and the code is not spent
