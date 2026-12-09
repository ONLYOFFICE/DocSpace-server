## MODIFIED Requirements

### Requirement: Scope catalogue

`getScopes` (`GET /api/2.0/oauth2/scopes`) SHALL return, to any caller with a valid signature, the scopes a client
may request, each with `name`, `group` and `type`, in alphabetical order with `openid` last. The catalogue does not
depend on which clients exist.

#### Scenario: Member reads the catalogue

- **WHEN** the DocSpace Owner, a DocSpace admin, a Room admin or a User calls `getScopes`
- **THEN** the list contains `openid` (group and type `openid`) and `files:read`, `files:write`, `rooms:read`, `rooms:write`, `accounts:read`, `accounts:write`, `ai:read`, `ai:write`, with the part before the colon as group and the part after it as type
