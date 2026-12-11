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

### Requirement: Scope of a call to a model or search provider

An operation under `/api/2.0/ai/` that calls a model or search provider with a key the portal keeps SHALL, before
the call, answer 403 to an OAuth token or scoped API key without `ai:write` or `*:write`: the OpenAI-compatible and
web-search passthroughs, `aiSend`, `aiSendCustom`, `aiThreadsRegenerateTitle`, `aiThreadsOpenOrCreate` for a new
thread, `aiProfilesTestConnection`. Opening a thread that exists, `aiProfilesListModels` and a GET under
`/api/2.0/ai/gateway/` stay reads.

#### Scenario: Read scope on the OpenAI-compatible passthrough

- **WHEN** a key holding only `ai:read` calls `aiOpenaiChatCompletions` for a profile of a third-party provider, and
  one holding only `ai:write` does the same
- **THEN** the first call answers 403 and the provider receives no request; the second answers 200 and the provider
  receives one

#### Scenario: Read scope on the web-search passthrough

- **WHEN** a key holding only `ai:read` calls `aiWebSearchPassthroughSearch` or `aiWebSearchPassthroughContents` on a
  portal with a search provider of its own, and one holding only `ai:write` does the same
- **THEN** the first call answers 403 and the provider receives no request; the second answers 200 and the provider
  receives one

#### Scenario: Read scope on a chat operation that asks the model

- **WHEN** a key holding only `ai:read` calls `aiSend`, `aiSendCustom`, `aiThreadsRegenerateTitle`, or
  `aiThreadsOpenOrCreate` without a thread id, and one holding only `ai:write` does the same
- **THEN** each call of the first answers 403 and the model receives no request; each call of the second answers 200
  and the model receives one

#### Scenario: Global read scope on the passthroughs

- **WHEN** a key holding only `*:read` calls `aiOpenaiChatCompletions`, `aiWebSearchPassthroughSearch` or
  `aiWebSearchPassthroughContents`
- **THEN** each call answers 403 and the provider receives no request

#### Scenario: Read scope on the connection test of a profile

- **WHEN** a key holding only `ai:read` calls `aiProfilesTestConnection` for a profile of a third-party provider, and
  one holding only `ai:write` does the same
- **THEN** the first call answers 403 and the provider receives no request; the second answers 200 and the provider
  receives one

#### Scenario: Read scope lists the models of a profile

- **WHEN** a key holding only `ai:read` calls `aiProfilesListModels` for a profile of a third-party provider
- **THEN** the call answers 200 with the provider's models, and the provider receives one request
