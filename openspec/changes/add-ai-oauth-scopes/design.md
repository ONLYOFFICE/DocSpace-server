# Design

## Context

Read in the code at `db8acd3731`. The route prefixes, the PATCH row and the order of the catalogue were then
confirmed by the tests of the change (tasks, group 2).

- The scopes of an endpoint come from one table of regular expressions matched against
  `"<METHOD> <route template>"`; the first match wins, a route with no match demands `*:read` / `*:write` on GET
  and `*:write` otherwise (`AuthorizationExtension.cs::GetAuthorizePolicy`). An API key and an OAuth token pass the
  same check: both arrive as `scope` claims.
- The public `/api/2.0/ai/*` surface is the AI chat service. It checks no scope: it forwards the caller's
  `Authorization` header to the storage routes of the DocSpace AI service (`internal/ai/...`), where the table is
  applied. One controller of the DocSpace AI service is public under `api/{version}/ai/` (the gateway proxy).
- The write rows of the table list `POST|PUT|DELETE|UPDATE`; a PATCH matches none of them. The AI service has one
  PATCH storage route (`PATCH internal/ai/threads/{id}/touch` in `ThreadStorageController.cs`).
- The API-key permission catalogue is built from the values of the same table
  (`ApiKeysController.cs`, the catalogue and the validation of `permissions`).
- The OAuth scope catalogue is the `identity_scopes` table, seeded twice: by the EF model
  (`IdentityScope.cs`) and by the Flyway migrations of the Java identity service, which also hard-codes the list
  behind `scopes_supported`.

Existing behaviour the design relies on:

- `webhooks-and-api-keys` / "Scope enforcement for API-key requests": first match wins, GET accepts read or write,
  scopes never widen the account's rights.
- `webhooks-and-api-keys` / "API-key authentication": a key's permissions become `scope` claims.
- `ai-agents` / "Portal AI switch" and the role rules of each AI requirement: they keep deciding what an account may
  do; the scope is checked before them and replaces none.

## Goals / Non-Goals

**Goals:**

- A key or token holding `ai:read` / `ai:write` passes the scope check of every AI route, public and storage.
- Both scopes can be granted: in the API-key catalogue, in the OAuth scope catalogue, in the identity metadata.
- No route outside the AI product changes what it demands.

**Non-Goals:**

- Deciding by scope which files, rooms or forms an AI operation may work on. The AI operations run under the
  account's own access rights, as for a session; a split by `files:*` / `rooms:*` inside them is a separate task
  (product owner, 2026-12-04).
- Adding PATCH to the rows of the other areas, anchoring their expressions, or mapping
  `settings/webplugins`.
- Covering the validation of an OAuth token (signature, issuer, audience) by a test: the test stack switches it off
  (`core:oidc:disableValidateToken`).

## Decisions

1. **Four rows, two prefixes.** `internal/ai` and `api/[^/]+/ai`, each with a GET row (`ai:read`, `ai:write`) and a
   write row (`ai:write`). The storage prefix is what the chat service calls; the public prefix covers the gateway
   proxy and any controller later published there. Alternative — make the chat service check scopes itself:
   rejected, it would be a second place deciding access, and the storage routes would stay open only to `*:write`.
2. **The rows end with `(/|$)`.** The existing expressions are unanchored and would match a neighbouring segment
   that starts with the same letters. The new rows are bounded; the old ones are left as they are.
3. **PATCH only in the AI write rows.** Without it the one PATCH storage route would keep demanding `*:write`.
   Adding PATCH to the rows of the other areas changes what they accept and is not part of this change.
4. **Read or write is decided per storage route.** A public operation passes with `ai:read` exactly when every
   storage call it makes is a GET; an operation that calls a provider makes a write of its own first (decision 7). The requirement in `ai-agents` names the rule and pins two operations by test;
   it does not list every operation. An operation that makes no storage call at all — the `aiContext*` reads, which
   call only the Files API (`app.aiGate.test.ts`, `NOT_GATED_FIRST`) — never reaches the AI rows: it is decided by
   the `files` and `rooms` scopes, with or without an `ai` scope (pinned for `aiContextGetKnowledgeFolders`).
5. **Seed in both places.** The EF seed (`IdentityScope.cs`, both providers) and a Flyway migration of the identity
   service both get the two rows. Found at apply: each of the two paths creates `identity_scopes` itself
   (`V1_1__init.sql`; the EF migrations), so they are two ways a database gets the table, not two inserts into one
   database; the Flyway statement is still written as `INSERT IGNORE`. One EF migration is generated, for MySQL
   SaaS (`MigrationContext_Upgrade115`), the way the tree is maintained: the Standalone edition applies the SaaS
   migrations, and the PostgreSQL tree gets none here; its SaaS migration `MigrationContext_Upgrade3` of 2026-12-23 seeds the rows.
6. **Tests on API keys against the AI suite, and one class on an OAuth token.** `products/ASC.AI/ASC.AI.Tests`
   already calls the public surface and the storage level; the scenarios add a key with the scopes under test.
   Added at apply, beyond the first plan: `AiScopeOAuthTokenTests` registers an application at the identity service,
   gets an access token by the `personal_access_token` grant and calls the public routes through the router. For
   that the AI suite waits for the two identity services in the classes that need its lazy resources, and the
   identity client setup moved from the Web.Api suite into the shared `PortalClientsBase`.
7. **A call to a provider is a write, asked before the call.** Added at the self-check of the change. A request
   to a model or search provider spends the key the portal keeps, so it takes `ai:write`, as a chat message does.
   The scope is checked only by the AI service, on the calls made to it, and the chat service may not check
   credentials itself (`ts-ai-style.md`, Security); whether an operation ends in a provider call is known to the
   chat service alone, so the storage calls of an operation cannot decide it. The chat service therefore makes a
   call of its own before a provider is called, `POST internal/ai/modelCalls` (`SettingsController.AuthorizeModelCall`):
   the action checks and changes nothing, the route map reads it as a write. It carries no `[AiFeature]` and no
   check of the user's type (pinned for a Guest's session), so who may use the AI is still decided by the calls
   made after it. The action sits in `SettingsController`, which has no `[AiFeature]` on the class; the other
   internal controllers of the AI service, `AgentsMigrationController` aside, have it there, and the action would
   carry it with them. Its own `IgnoreApi` keeps it out of the published documents.
   - Where: next to every `markForwardHeadersToProvider()`, the line that precedes a provider call. A guard test
     (`modelCallAccess.guard.test.ts`) fails for a file that marks without asking; its exceptions are the editor
     tools (both routes read the tool catalogue with a POST first), the tools that run inside a chat round, and
     `aiThreadsOpenOrCreate` for a thread that exists, which generates no title and stays a read
     (`threadsEngine.openOrCreate.test.ts` runs the library's engine: with a thread id it reads the messages and
     sends the provider nothing).
   - The engine also calls a provider without a mark; the same guard finds those calls. Added at the review of
     2026-12-11:
     - `aiProfilesTestConnection` probes the provider with the stored key and asks, before the profile is read.
     - `aiProfilesListModels` uses the stored key too and does not ask: listing the models of a profile is a read,
       open to `ai:read`.
     - `aiProfilesListProviderModels`, creating or changing a profile, testing or storing a web-search configuration
       send the key of the request, not one the portal keeps, and do not ask.
   - The streamed chat rounds ask as well, so that their refusal does not rest on the order of the writes inside
     the chat library.
   - Suggested questions are generated in a background job: the check runs before the job starts, so the caller
     gets the 403 as the answer and not a "pending" that nothing follows.
   - Cost: one more request from the chat service to the AI service per operation that calls a provider.
   - Alternative not taken: refusing in the AI service the read of a profile with its key. The chat service reads
     profiles that way in operations that call no provider, and a provider without a key would still be called.

Consistency for existing data: no stored key, client or consent holds the new values, so nothing has to be
converted. A portal restored from an older backup or migrated from another region gets the two rows from the
migration, not from the backup; whether `identity_scopes` is part of a backup at all is checked in the tasks
(`backup-tables.md`).

## Risks / Trade-offs

- [The route template of the storage controllers is not `internal/ai/...` as read from the attribute] → settled at
  apply: the storage and chat tests fail when the storage rows are switched off, the gateway tests when the public
  rows are.
- [A public "read" operation makes a storage write (touching a thread, saving a preference) and is refused with
  `ai:read`] → accepted: the requirement states the rule, the tests pin `aiThreadsList`; other operations are
  reported as found, not promised.
- [`aiEditorToolsList` is a read for the caller and is refused with `ai:read`] → found by a run: the tool catalogue
  is read from the AI service with a POST. Left as it is; named in the PR description.
- [The token's audience is validated against the request's root path, and the chat service calls the AI service
  directly] → not verified: the local and the test stack do not validate the token
  (`core:oidc:disableValidateToken` in `buildtools/config/appsettings.json`). The chat service sends the caller's
  headers on to the AI service except the hop-by-hop ones, `Host` among them (`requestContext.ts`), so the
  forwarded host and scheme set by the router go with the call; whether the audience check then passes is task 6.4.
- [A service that gets an OAuth token and an `Origin` header reads the token's application at the identity service
  as the token's user (`DynamicCorsPolicyProvider`), and a User is shown only the applications they created] →
  seen at apply: with an application the owner registered, a User's token was answered 500 on the AI route, with
  the User's own application 200. It is the same on every service and is not part of this change; the token test
  uses the user's own application, and the case is named in the PR description.
- [The registration service caches the scope table at start] → restart after the migration; said in the PR
  description.
- [An application granted only `ai:*` finds part of the chat refused] → the operations that read rooms, files or
  the profile through the public API demand the scope of that area; listed in the proposal's Impact for the hosts
  of the SDK frames.
- [The server ships before the client] → the new scopes work; the client shows the group without a title until its
  change lands, and its API-key dialog must not be used to edit a key holding `ai:*`.

## Migration Plan

1. Server: route map, EF seed and its MySQL migration, identity service; deploy runs the migration runner, then
   restarts the identity services.
2. Client: group, texts, API-key dialog.
3. Rollback: the route rows can be removed alone; the two scope rows may stay — without the rows of the map they
   grant nothing.

## Open Questions

- `GET /api/2.0/ai/gateway/...` stays reachable with `ai:read` (settled at the review of 2026-12-11): it follows the
  GET row, and the requirement of a provider call names it as a read. The proxy forwards a GET as a GET; what the
  gateway answers to a GET on a path other than its model list is the gateway's and is not pinned here.
- The consent texts of the two scopes (English source) — to be agreed with the client change.
