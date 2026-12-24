# Proposal

## Why

A request to `/api/2.0/ai/*` authenticated by an OAuth token is refused with 403 on every operation that calls the
DocSpace AI service (the `aiContext*` reads call only the Files API and are not). The scopes a route demands are
derived from its route, the AI routes are in no row of that map, and a route outside the map demands `*:read` or
`*:write`, which the OAuth scope catalogue does not offer. An OAuth application therefore cannot open a chat
whatever scopes it was granted; the embedded SDK frames that call the AI routes with the host application's token are
the first to hit it.

## What Changes

- Two scopes are added: `ai:read` and `ai:write`, group `ai`.
- The routes of the DocSpace AI service — the storage routes the public `/api/2.0/ai/*` surface calls and the routes
  the service publishes under `/api/2.0/ai/` itself — accept `ai:read` or `ai:write` on GET and `ai:write` on POST,
  PUT, PATCH and DELETE, next to the global `*:read` / `*:write` they accept today.
- An operation under `/api/2.0/ai/` that sends a request to a model or search provider with a key the portal keeps
  takes `ai:write`, whether or not it stores anything: the chat service asks the AI service for it before the provider
  is called. Listing the models of a stored profile and a GET through the gateway proxy stay reads.
- **BREAKING** `getAllPermissions` returns 13 values instead of 11: `ai:read` and `ai:write` are added, and both are
  accepted in `permissions` of `createApiKey` and `updateApiKey`.
- **BREAKING** `getScopes` returns two more entries, `ai:read` and `ai:write`, and an OAuth client may be registered
  with them.
- The identity service announces both scopes in its metadata (`scopes_supported`).
- The web client names the new group in the OAuth application form, on the consent page and in the API-key dialog
  (a change of the `client` repository, tracked in the tasks).

Out of this change, decided by the product owner on 2026-12-04:

- What the `ai` scopes cover next to `files:*` and `rooms:*`: the AI operations keep working on the caller's files
  under the caller's own access rights, as they do for a session today. Narrowing that by scope is a separate task.
- `GET /api/2.0/settings/webplugins` stays outside the route map.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `webhooks-and-api-keys`: "Permission catalogue of API keys" (`getAllPermissions`, `GET /api/2.0/keys/permissions`)
  lists 13 values; "Scope enforcement for API-key requests" gets the AI rows of the route map.
- `oauth2-applications`: "Scope catalogue" (`getScopes`, `GET /api/2.0/oauth2/scopes`) lists the two new scopes.
- `ai-agents`: a new requirement states which scopes the routes under `/api/2.0/ai/*` accept (found by the route
  prefix; the operations used in its scenarios are `aiThreadsList` and `aiThreadsCreate`).
  A second new requirement states that a call to a model or search provider takes the write scope (the operations of
  its scenarios: `aiOpenaiChatCompletions`, `aiWebSearchPassthroughSearch`, `aiWebSearchPassthroughContents`,
  `aiSend`, `aiSendCustom`, `aiThreadsRegenerateTitle`, `aiThreadsOpenOrCreate`, `aiProfilesTestConnection`,
  `aiProfilesListModels`).

## Breaks current behaviour

- **"Permission catalogue of API keys"** (`webhooks-and-api-keys`). `getAllPermissions` answers `count` 13 and the list
  holds `ai:read` and `ai:write` between the `accounts.self` and the `files` values. A caller that compared the list
  with a fixed set of 11 sees two unknown values.
  - Web client: the API-key dialog sorts permissions into four fixed groups and drops a value of an unknown group; a
    key holding `ai:*` would lose it when edited there. The client change in the tasks adds the group.
  - Published SDKs and the OpenAPI document: no schema changes (`permissions` is a list of strings); the examples in
    the DTO texts stay valid.
  - Webhooks, socket events: none.
  - Backup and restore, portal migration, stored data: an existing key keeps its permissions; no key holds the new
    values before the change.
- **"Scope enforcement for API-key requests"** (`webhooks-and-api-keys`). An AI route that refused every scoped key or
  token with 403 now answers a key or token holding `ai:read` (GET) or `ai:write`. Nothing changes for a session, or
  for any route outside the AI product: a route outside the map still demands `*:read` or `*:write`.
  - A key holding `*:read` without `*:write` loses the operations that call a provider after GET calls only. Before
    the change the AI routes were outside the map, so their GET calls accepted `*:read` and the provider was then
    called; now the chat service asks for the write scope first and the operation answers 403. Pinned for the
    OpenAI-compatible and the web-search passthroughs (`AiScopeProviderCallTests.cs`, the `*:read` rows). The same
    holds for any other operation of the requirement "Scope of a call to a model or search provider" that made no
    write to the AI service before its provider call; those are not listed one by one.
- **"Scope catalogue"** (`oauth2-applications`). `getScopes` returns two more entries with group `ai`.
  - Web client: the OAuth application form shows a row without a title for an unknown group, and the consent page an
    empty list item; the client change in the tasks adds the texts.
  - Stored data: two rows are added to the scope table; registered clients and given consents are not changed.
  - Published SDKs, OpenAPI document, webhooks, socket events, backup and restore, portal migration: none.

No row of `openspec/deviations.md` is touched.

## Impact

- `common/ASC.Api.Core` — the route map of scopes; through it the API-key permission catalogue of `ASC.People`.
- `common/Tools/ASC.Migrations.Core` and `migrations/` — the seed of the scope table for both providers and one
  migration, MySQL SaaS (the Standalone edition applies it too; the PostgreSQL tree got its rows later, see the design).
- `common/ASC.Identity` (Java) — a Flyway migration and the list behind `scopes_supported`. The
  registration service loads the scope table once at start, so it has to be restarted after the migration.
- `common/ASC.AI.Chat` and `products/ASC.AI/Server` — the scope check before a provider call: one more request
  from the chat service to the AI service in each operation that calls a provider, a chat round included.
- Tests: `web/ASC.Web.Api.Tests` (API keys, OAuth2), `products/ASC.AI/ASC.AI.Tests` (which now waits for the two
  identity services in the classes that need its lazy resources), `common/Tests/ASC.Tests.Common` (the setup of an
  identity client, moved there from the Web.Api suite).
- `client` repository: scope group, texts in 32 locales, API-key dialog, the mock data of the unit tests.
- Host applications of the SDK frames have to request the new scopes; the AI operations that also read rooms, files
  or the caller's profile through the public API keep demanding `rooms:*`, `files:*` and `accounts.self:read`.
