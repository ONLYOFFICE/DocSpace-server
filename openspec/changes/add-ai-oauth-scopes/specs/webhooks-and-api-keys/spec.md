## MODIFIED Requirements

### Requirement: Permission catalogue of API keys

`GET /api/2.0/keys/permissions` (`getAllPermissions`) SHALL return the fixed, alphabetically sorted list of
scope values a key may be granted: `*`, `*:read`, `*:write`, `accounts:read`, `accounts:write`,
`accounts.self:read`, `accounts.self:write`, `ai:read`, `ai:write`, `files:read`, `files:write`, `rooms:read`,
`rooms:write` — the same for every caller — with `count` 13. Guests are refused with 403.

#### Scenario: Catalogue for every type

- **WHEN** the DocSpace Owner, a DocSpace admin, a Room admin or a User reads the catalogue
- **THEN** the call answers 200 with exactly those thirteen values in that order

### Requirement: Scope enforcement for API-key requests

The server SHALL derive the scopes an endpoint demands from its route and method, and refuse an API-key request
with 403 unless the key holds at least one of them. The check applies to anonymous-allowed endpoints too.
Scopes never widen the account's own rights: an endpoint the creating account may not call stays refused for
the key.

#### Scenario: Route map

- **WHEN** an API-key request reaches an endpoint
- **THEN** a GET under `api/2.0/files/rooms...` accepts `rooms:read`, `rooms:write`, `*:read` or `*:write` and a write there `rooms:write` or `*:write`; any other `api/2.0/files...` GET accepts `files:read`, `files:write`, `*:read` or `*:write` and a write `files:write` or `*:write`
- **AND** a GET under `api/2.0/people/@self...` accepts `accounts.self:read`, `accounts.self:write`, `*:read` or `*:write` and a write `accounts.self:write` or `*:write`; any other `api/2.0/people...` GET accepts `accounts:read`, `accounts:write`, `*:read` or `*:write` and a write `accounts:write` or `*:write`; a GET under `api/2.0/group...` accepts `accounts:read`, `*:read` or `*:write` and a write `accounts:write` or `*:write`
- **AND** a GET on a route the AI service serves under `api/2.0/ai/...` or on its storage routes accepts `ai:read`, `ai:write`, `*:read` or `*:write`, and a POST, PUT, PATCH or DELETE there `ai:write` or `*:write`
- **AND** `api/2.0/keys/@self` accepts any key, and every other route accepts `*:read` or `*:write` on GET and `*:write` on a write

#### Scenario: Read-only key cannot create another key

- **WHEN** a key limited to `files:read` calls `POST /api/2.0/keys`
- **THEN** the call answers 403

#### Scenario: Account rights still apply

- **WHEN** a User's key holding `accounts:read` and `accounts:write` lists the people
- **THEN** the call answers 403, because a User has no Accounts section

#### Scenario: Scoped key reads itself

- **WHEN** a key holding only `files:read` and `accounts:read` calls `GET /api/2.0/keys/@self`
- **THEN** the call answers 200

#### Scenario: AI scope opens no other area

- **WHEN** a key holding only `ai:read` and `ai:write` calls a GET under `api/2.0/files...` or `GET /api/2.0/people/@self`
- **THEN** the call answers 403
