## 1. Ground facts

- [x] 1.1 Confirm the storage controllers are under `internal/ai/` and the gateway proxy under `api/{version}/ai/`, and that no other service has a route under `internal/ai`. Done by test instead of a printout: with the storage rows of the map switched off the storage and chat tests fail, with the public rows off the gateway tests fail (group 2); the 23 controllers with the `ai` endpoint name are all in `products/ASC.AI/Server/Api`
- [x] 1.2 Read how the nine existing rows of `identity_scopes` are seeded by both the EF model and the Flyway migrations without colliding, and whether the Standalone migrations seed the table
- [x] 1.3 Check `.claude/rules/backup-tables.md` for `identity_scopes`: the migration inserts two rows and creates, renames or drops no table or column, so no backup or restore declaration changes

## 2. Tests first (red)

- [x] 2.1 `products/ASC.AI/ASC.AI.Tests`: scenarios of "Scopes of the AI routes" on API keys — `ai:read` lists threads (200) and cannot create one (403), `ai:write` creates and lists (200), `files:read` is refused (403); prove them red before the route map changes
- [x] 2.2 `products/ASC.AI/ASC.AI.Tests`: the storage level — a key with `ai:write` passes the PATCH storage route, a key with `ai:read` gets 403 on it and on a POST, a key with `files:read` gets 403 on a GET
- [x] 2.3 `web/ASC.Web.Api.Tests`: scenario "AI scope opens no other area" — a key holding only `ai:read` and `ai:write` gets 403 on a GET under `api/2.0/files` and on `GET /api/2.0/people/@self`
- [x] 2.4 Update the tests that cite "Permission catalogue of API keys": `GetAllPermissionsTests.cs::GetAllPermissions_ByRole_ReturnsFullCatalog` (13 values in order) and the expected list of `CreateApiKeyTests.cs`
- [x] 2.5 Update the tests that cite "Scope catalogue": the catalogue test of `ScopeManagementTests.cs` and the scope lists of `CreateClientTests.cs`; cite each by `File.cs::Method`
- [x] 2.6 Re-read the tests that cite "Scope enforcement for API-key requests" (`ApiKeyAuthenticationTests.cs::FilesReadScope_CannotReadARouteOutsideTheMap`, `GlobalReadScope_ReadsButCannotWriteARouteOutsideTheMap`, `UnrestrictedKey_WritesARouteOutsideTheMap`, `AnonymousEndpointCalledWithAKey_IsCheckedAgainstTheScopes`): none may use an AI route as its "route outside the map"
- [x] 2.7 Added at the self-check: the scenario "An operation that only reads the Files API" — `AiScopePublicRouteTests.cs::FilesAndRoomsScopes_ReadTheKnowledgeFoldersWithoutAnAiScope, AiScopes_CannotReadTheKnowledgeFolders`. Not proven red: both pin behaviour the route map change does not alter (the `aiContext*` reads call no AI storage route)

## 3. Server

- [x] 3.1 Add the four AI rows to the route map of scopes (GET and write rows for the storage prefix and the public prefix, bounded, PATCH in the write rows)
- [x] 3.2 Add `ai:read` and `ai:write` (group `ai`) to the EF seed of `identity_scopes` for both providers and generate the MySQL SaaS migration with `ASC.Migration.Creator` (`db-migrations` skill); no PostgreSQL migration — that tree is not maintained (design, decision 5)
- [x] 3.3 Identity service: a Flyway migration with the two rows and the two values in the list behind `scopes_supported`. The test `init.sql` fixtures are left as they are: they hold a set of their own (`openid`, `profile`, `email`, `files`, `accounts` with type `resource`), not a copy of the seed
- [x] 3.4 Run the tests of group 2 green; build `ASC.Web.slnx` with no new warning

## 4. Specs and texts

- [x] 4.1 Update the `verification.md` rows of the three capabilities: the catalogue row ("11 values" → 13), the route-map row, the scope-catalogue row, and a new row for "Scopes of the AI routes"; cite tests and members by name
- [x] 4.2 Re-read the texts the change writes or reaches (the remarks of `getAllPermissions`, the DTO examples of `permissions`, comments next to the route map) against the code and the tests

## 5. Client (`client` repository, separate branch)

- [x] 5.1 Add the `ai` scope group and its name and description texts to the shared OAuth helpers
- [x] 5.2 API-key dialog: the `ai` group in the Restricted table, kept when a key holding `ai:*` is edited
- [x] 5.3 Three text keys in all 32 locales with their meta files; add the scopes to the mock data of the unit tests (`scope-list/mockData.ts`). The MSW handler of the Playwright suite (`__mocks__/handlers/oauth/scopes.ts`) is left as it is: it feeds screenshot tests whose baselines are made in the Docker runner
- [ ] 5.4 Check the OAuth application form, the consent page and the API-key dialog by hand

## 6. End-to-end and hand-over

- [x] 6.1 On an Aspire stack: register an OAuth client with `ai:write`, obtain a token, call a read and a write under `/api/2.0/ai/` through the router (200), and the same with a token without `ai:*` (403). Done as a test instead of by hand: `AiScopeOAuthTokenTests.cs::ReadScopeToken_ListsTheThreads, WriteScopeToken_CreatesAndListsAThread, FilesReadScopeToken_CannotListTheThreads`, on the test stack, with a User's token for the User's own application
- [ ] 6.4 On a stand that validates OAuth tokens (`core:oidc:disableValidateToken` off; the local and the test stack have it on): the same calls, to see that the token's audience is accepted on the chat service's call to the AI service. Not done: no such stand was available
- [x] 6.2 Run `openspec validate --specs --no-interactive`, and `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec <capability>` for `webhooks-and-api-keys`, `oauth2-applications` and `ai-agents`; the change adds no operationId
- [ ] 6.3 Batch check (`scan.py --worktree --gate`) and the PR description with "Known limitations": the scope of files inside AI operations, the areas an `ai`-only application is refused in, the restart of the identity services

## 7. Scope of a provider call (added at the self-check)

- [x] 7.1 Tests first: `AiScopeProviderCallTests.cs::ChatCompletions_CallTheProviderOnlyWithTheWriteScope, WebSearch_CallsTheProviderOnlyWithTheWriteScope, ChatOperation_AsksTheModelOnlyWithTheWriteScope, ModelCallsRoute_AnswersOnlyTheWriteScope` on API keys, each answer checked by what the provider stub received. Proven red: with the call of `assertModelCallAccess` switched off, the seven `ai:read` rows of the first three fail, and their `ai:write` rows and the three rows of the fourth pass. `ModelCallsRoute_RefusesACallWithoutCredentials` and `ModelCallsRoute_AnswersASessionOfAGuest` were added after that run and are not proven red
- [x] 7.2 AI service: `POST internal/ai/modelCalls` (`SettingsController.AuthorizeModelCall`), an action that checks and changes nothing; a controller of its own, `ModelCallController`, in 4849c3495d, then moved into the settings controller with the route and the answers unchanged
- [x] 7.3 Chat service: `assertModelCallAccess` (`app/storage/modelCallAccess.ts`) next to every mark of a provider call — the two passthroughs, the seven chat operations of `aiController`, `regenerate-title`, `open-or-create` for a new thread, the generation of metadata and of a skill, and suggested questions before their background job starts
- [x] 7.4 vitest: a refusal test per place (the provider or the engine is not asked), the guard `app/__tests__/modelCallAccess.guard.test.ts` over every file that marks a provider call, and the stand-in for the check in the test files that mock the storage
- [x] 7.5 Regression, run on 2026-12-09. The whole `products/ASC.AI/ASC.AI.Tests` suite: 2712 tests, 2600 passed, 69 skipped, 43 failed in 20 classes outside the scope tests; the same 43 failed in a rerun of those classes with the call of `assertModelCallAccess` switched off (the rerun was stopped after they had failed, before its summary), so they are not this change's. The chat service: typecheck, lint and the tests with coverage pass (7830 tests); `format:check` reports one file this change does not touch (`editorToolsController.test.ts`)

## 8. Review round of 2026-12-11

- [x] 8.1 `aiProfilesTestConnection` asks `assertModelCallAccess` before the profile is read; `aiProfilesListModels` stays a read. Tests: `AiScopeProfileProbeTests.cs::TestConnection_CallsTheProviderOnlyWithTheWriteScope, ListModels_AnswersTheReadScopeFromTheProvider`; vitest `profilesController.routes.test.ts` "answers 403 when the AI service refuses the model call, and neither reads the profile nor tests it"
- [x] 8.2 The guard `modelCallAccess.guard.test.ts` also finds the engine calls that dial a provider without a mark; each asks inside its handler or is listed with its reason
- [x] 8.3 The `*:read` rows of `AiScopeProviderCallTests.cs::ChatCompletions_CallTheProviderOnlyWithTheWriteScope, WebSearch_CallsTheProviderOnlyWithTheWriteScope`; the break for a `*:read` key named in the proposal
- [x] 8.4 A characterization test of the library's engine, `threadsEngine.openOrCreate.test.ts`: `openOrCreate` with a thread id reads the messages and sends the provider nothing
- [x] 8.5 The requirement "Scope of a call to a model or search provider", decision 7 of the design and `ts-ai-failure-paths.md` §3 narrowed to a key the portal keeps, with the reads and the calls that carry the key of the request named
