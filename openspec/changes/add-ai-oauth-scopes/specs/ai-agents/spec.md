## ADDED Requirements

### Requirement: Scopes of the AI routes

The AI storage SHALL refuse with 403 a call made for a request under `/api/2.0/ai/` with an OAuth token or a scoped
API key unless it holds `ai:write` or `*:write`, or, for a read call, `ai:read` or `*:read`. An operation that calls
only the Files API (the `aiContext*` reads) is decided by that area's scopes. The scope adds nothing to the account's
rights and opens no route outside `/api/2.0/ai/`: reading rooms, files or the caller's profile through the public
API still needs that area's scope.

#### Scenario: Read scope lists the threads

- **WHEN** a key holding only `ai:read` calls `aiThreadsList`
- **THEN** the call answers 200

#### Scenario: Read scope cannot create a thread

- **WHEN** a key holding only `ai:read` calls `aiThreadsCreate`
- **THEN** the call answers 403

#### Scenario: Write scope creates and lists

- **WHEN** a key holding only `ai:write` calls `aiThreadsCreate` and then `aiThreadsList`
- **THEN** both calls answer 200 and the list holds the created thread

#### Scenario: Another area's scope is refused

- **WHEN** a key holding only `files:read` calls `aiThreadsList`
- **THEN** the call answers 403

#### Scenario: An OAuth token is checked like a key

- **WHEN** an OAuth access token holding only `ai:read` calls `aiThreadsList`, and one holding only `files:read`
  does the same
- **THEN** the first call answers 200 and the second 403

#### Scenario: An operation that only reads the Files API

- **WHEN** a key holding only `files:read` and `rooms:read` calls `aiContextGetKnowledgeFolders`, and one holding
  only `ai:read` and `ai:write` does the same
- **THEN** the first call answers 200 and the second 403
