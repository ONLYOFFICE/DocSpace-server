# CLAUDE.md - DocSpace Server

## Project Overview

ONLYOFFICE DocSpace server — a multi-tenant SaaS platform for document management, collaboration, and file sharing. Built on **ASP.NET Core 11.0** with a modular microservices architecture.

## Tech Stack

- **Runtime**: .NET 11.0 (C#)
- **Web Framework**: ASP.NET Core 11.0
- **Orchestration**: .NET Aspire
- **Databases**: MySQL, PostgreSQL
- **Caching**: Redis (StackExchange.Redis) + FusionCache
- **Messaging**: RabbitMQ, Apache Kafka
- **DI Container**: Autofac
- **Logging**: NLog + OpenTelemetry
- **API Docs**: Swashbuckle (Swagger) + Scalar UI
- **Testing**: xUnit v3, FluentAssertions, Aspire.Hosting.Testing
- **License**: AGPL 3.0

## Repository Structure

```
server/
├── common/              # Shared core libraries
│   ├── ASC.Common       # Utilities, caching, extensions
│   ├── ASC.Core.Common  # Domain models, auth, user management
│   ├── ASC.Api.Core     # API conventions, middleware, health checks
│   ├── ASC.Data.Storage  # File storage abstraction
│   ├── ASC.EventBus*    # Event bus (RabbitMQ, ActiveMQ, Redis)
│   ├── ASC.FederatedLogin # OAuth/SSO
│   ├── ASC.Data.Backup* # Backup/restore
│   ├── services/        # Background services (Notify, AuditTrail, etc.) + ASC.Monolith (all-in-one single-process host)
│   ├── Tools/           # Dev tools: ASC.Migration.Runner (applies DB migrations), ASC.Migration.Creator, ASC.Api.Documentation, etc.
│   └── Tests/           # ASC.Tests.Common (shared integration-test harness) + the suites named under Testing; the other projects here are legacy
├── products/            # Feature modules
│   ├── ASC.Files/       # File management (Server, Core, TextExtraction, Worker, Tests)
│   ├── ASC.People/      # User/team management (Server, Tests)
│   └── ASC.AI/          # AI features (Server, Core, Worker, Tests)
├── web/                 # Web layer
│   ├── ASC.Web.Api      # REST API controllers
│   ├── ASC.Web.Core     # Web infrastructure
│   ├── ASC.Web.Studio   # UI backend
│   └── ASC.Web.HealthChecks.UI
├── sdk/                 # Multi-language API SDKs (git submodules)
├── migrations/          # DB migrations (mysql/, postgre/ × SaaS/Standalone)
├── thirdparty/          # Third-party libs (Google.Authenticator, MS Graph, etc.)
└── aspire.config.json   # Aspire CLI settings (points at the AppHost in common/ASC.AppHost)
```

## Build & Run

**Solution files:**
- `ASC.Web.slnx` — main solution. Use this one. It holds the services and the libraries they are built from — not every project of the repo. A tool needed only to produce the documentation or by the tests stays out of it: `common/Tools/ASC.Webhooks.Contract` is run with `dotnet run --project` after the API documents are emitted and is built through `ASC.Tests.slnx`, whose `ASC.Core.Common.Tests` references it
- `ASC.Web.sln` — **deprecated**, kept for tooling that cannot read `.slnx` yet. It mirrors the `.slnx` (`Solution Items` and `migrations` folder, the same Debug/Release configurations) except for `common/ASC.Socket.Server` and `migrations/postgre/Standalone`, which only the `.slnx` lists, and it is no longer the source of truth: add new service and library projects to `ASC.Web.slnx`, and only mirror them into the `.sln` if you actually need it
- `ASC.Tests.slnx` — test solution (there is NO `ASC.Tests.sln`)
- `ASC.Migrations.sln` — database migrations
- `thirdparty.sln` — third-party libraries

**Common commands:**
```bash
dotnet build ASC.Web.slnx
dotnet test ASC.Tests.slnx
dotnet run --project common/ASC.AppHost --launch-profile development  # Run via Aspire orchestration
cd common/Tools/ASC.Migration.Runner && dotnet run                    # Apply DB migrations
```

The AppHost has 8 launch profiles: `development`, `test`, `preview`, `frontend-dev`, and the four test stacks `integration-test`, `integration-test-monolith` (the same graph with `ASC.Monolith` in place of the .NET services; the Monolith, which hosts the .NET identity service too, gets no Redis and no RabbitMQ; the two stay in the stack for the Java identity containers of `IDENTITY_JAVA=true`), `integration-test-billing` (SaaS, billing/accounting/docscloud stubbed by the billing suite) and `notify-test` — always pass `--launch-profile` explicitly.

**Aspire CLI:** works from the repo root — the committed `aspire.config.json` points to the AppHost (`appHostPath`, relative to the repo root), no `--apphost` flag needed. CLI 13.x dropped the older `.aspire/settings.json`; if the config is missing, recreate it with `aspire config set appHostPath "common/ASC.AppHost/ASC.AppHost.csproj"` (the CLI never writes the file on its own). The resource graph is defined in `common/ASC.AppHost/Program.cs` plus `common/ASC.AppHost/Configuration/` (`ProjectConfigurator.cs`, `ConnectionStringManager.cs`, `NginxConfiguration.cs`) — not in a single-file `apphost.cs`.

**Package management:** Centralized in `Directory.Packages.props` — all version pins AND the global `TargetFramework` (net11.0) live there. `Directory.Build.props` enables OpenAPI doc generation (for the `ASC.Api.Documentation` solution or with `GenerateApiDocs=true`; in that mode it also turns reference assemblies off, so a doc-only edit of a library DTO still rewrites the service's document), switches static web assets off (`StaticWebAssetsEnabled=false`: no project uses the static web assets pipeline: no `wwwroot`, no `UseStaticFiles`/`MapStaticAssets`) and the Hot Reload browser tools, strips native NuGet .pdb files and installs the pre-push git hook (`DocSpaceInstallGitHooks`, see Git Workflow). Most csprojs set no TFM of their own (`ASC.Analyzers` targets netstandard2.0).

**More detail:** `README.md` documents service ports (Web.Api 5000, Studio 5003, People 5004, Files 5007/5009, AI 5157/5154), Aspire dashboard / Scalar / DBGate / Mailpit URLs, prerequisites, and troubleshooting.

## Logs & Configs (Local Dev)

Both live **outside this repo**, as siblings of `server/` in the parent `docspace/` directory:

- **Configs**: `../buildtools/config/` — the effective runtime configuration for all services: `appsettings*.json`, `apisystem.json`, `redis.json`, `rabbitmq.json`, `elastic.json`, `autofac*.json`, `nlog.config`, `nginx/`, etc. Environment variables override values from these files; local `config/` files inside this repo are NOT the source of truth.
- **Logs**: `../Logs/` — one file per service: `web.api.log`, `files.log`, `files.worker.log`, `backup.log`, `notify.log`, `people.log`, `apisystem.log`, etc. Some are date-suffixed (e.g. `web.login.07-29.log`). Check these first when diagnosing a running service.

## Coding Conventions

C# naming, style, and API conventions live in `.claude/rules/csharp-style.md` (loaded automatically when working with `.cs` files). Logging conventions: `.claude/rules/logging.md`. Caching conventions (FusionCache only — never hand-rolled caches; two cache instances, keys/tags, invalidation): `.claude/rules/caching.md`. HTTP client conventions (IHttpClientFactory only, reuse the standard named clients from `AddStandardHttpClients`, which every service host calls): `.claude/rules/http-clients.md`. Database queries (precompiled through `[PreCompileQuery]` context methods, never inline LINQ in a DAO; the `ExecuteUpdate` exception): `.claude/rules/ef-compiled-queries.md`. Code navigation rules (CodeGraph + LSP, never Grep for a C# symbol): `.claude/rules/csharp-lsp.md`.
Cross-cutting checks a change must not forget: DTO conversion through Riok.Mapperly (`.claude/rules/dto-mapping.md`), backup/restore declarations for every schema change (`.claude/rules/backup-tables.md`), socket events for every change the API exposes, sent ahead of the frontend and landed in the C# notifier and the hub entry of `ASC.Socket.Server` together (`.claude/rules/socket-events.md`), the Files/Rooms/Forms/AI Agents sections and their subsections (`.claude/rules/files-sections.md`), the OpenSearch index and its SQL fallback (`.claude/rules/full-text-search.md`), every source and every output channel of a filter that decides what a caller may see, checked per caller and entry kind (`.claude/rules/visibility-filters.md`), what a caller may do decided on the stored record, in every case, for every holder (`.claude/rules/access-checks.md`), a new state of stored rows decided by every query and every output that reads them (`.claude/rules/row-states.md`), `[RaisesWebhook]` on every API action that causes a webhook — including one a new publish call in a service starts reaching (`.claude/rules/openapi-endpoint-docs.md` §2.1), zero new build and analyzer warnings (`.claude/rules/build-warnings.md`), what a failed step or a race leaves behind — order of audit and marks, marks released on failure, best-effort publishes in their own catch, an unknown answer never read as a refusal (`.claude/rules/failure-paths.md`), configuration values read through `ConfigurationValueExtensions` with both bounds, a safe default in the code and no way for an optional value to stop the host (`.claude/rules/configuration.md`). Commit messages and PRs carry no AI attribution: `.claude/rules/git-commits.md`. Fixing review findings — the whole class, the other paths of the changed code, a test that fails without the fix: `.claude/rules/fixing-findings.md`. Texts that state behaviour — remarks, comments, spec deltas, task lists, PR and commit messages — each claim and number with the code or test behind it, re-read after every fix round: `.claude/rules/claims.md`. A decision or text that rests on how a library behaves (FusionCache fail-safe and timeouts, Polly breaker counting, retry predicates) comes with a characterization test of that behaviour, and a reviewer's question about it is answered by that test: `.claude/rules/dependency-behaviour.md`.
Endpoint documentation for AI consumers — how `<summary>`/`<remarks>`, DTO property texts and `[SwaggerResponse]` have to read once the OpenAPI documents are used as agent tool definitions: `.claude/rules/openapi-endpoint-docs.md` for the operation (loaded with controllers) and `.claude/rules/openapi-dto-docs.md` for properties and enum members (loaded with DTOs, `ApiModels` and enums). The campaign that works through the backlog of those texts is the `openapi-desc-opt` skill.
Which types may cross the HTTP boundary — only `ApiModels` DTOs, never settings, EF entities, core or foreign classes; separate request/response classes; Mapperly/`*DtoHelper` mapping; moving an old endpoint without changing its JSON: `.claude/rules/api-models.md` (loaded with controllers and `ApiModels`).
## Specs (OpenSpec)

`openspec/specs/<capability>/spec.md` describe what the API does today; `openspec/deviations.md` lists known
defects (security defects are kept out of the repository until a release fixes them). When `openspec/` exists:

- **Before changing what an endpoint does** (a status code, a field, an access rule, a side effect), search
  `openspec/specs/*/spec.md` for its operationId or route and read the requirements that govern it. A change that
  contradicts one goes through the `openspec-propose` skill (its "Breaks current behaviour" section), not
  straight into code; tell the user which requirement it breaks before writing it. A change no requirement
  covers, and a pure refactoring, needs no proposal.
- **Fixing a listed defect**: the `fix-bug` skill updates the register and the spec (its step 6).
- **Keeping the specs current** after a merge, coverage, run marks: the `openspec-maintain` skill.

## Testing

Conventions for writing integration tests (per-test portal, roles, `ApiException` assertions, access-level matrices, class size vs parallelism): `.claude/rules/tests.md`.

- **Framework**: xUnit v3 with `UseMicrosoftTestingPlatformRunner`
- **Assertions**: FluentAssertions
- **Infrastructure**: integration tests do NOT use Testcontainers — they boot the real Aspire AppHost via `Aspire.Hosting.Testing` (`DistributedApplicationTestingBuilder.CreateAsync<Projects.ASC_AppHost>` with the `integration-test` launch profile, or `integration-test-monolith` when the test process has `DOCSPACE_TEST_MONOLITH=true`; the billing suite uses `integration-test-billing`, the letter suite `notify-test`), which provides MySQL/PostgreSQL/RabbitMQ/Redis/OpenSearch containers. The harness is shared: `common/Tests/ASC.Tests.Common` holds `AspireHostFixture<TClients>`, `PortalClientsBase`, `Initializer` and `RawApiClient`; each suite only derives a thin `AspireAppFixture`/`PortalClients` pair in its own `ApiFactories/` folder
- **PostgreSQL stack**: `DB_PROVIDER=postgresql` in the environment of `dotnet test` (or of the AppHost) puts the main database on PostgreSQL in every profile (`ConnectionStringManager.AddMainPostgres`, migrations from `migrations/postgre`). A DateTime is stored whatever its Kind, as on MySQL (`PostgreSqlModelCustomizer`), in a `timestamp(0)`/`timestamptz(0)` column that rounds it to the second as a MySQL `datetime` column does; the columns whose MySQL type keeps a fraction (`ai_integration_messages.timestamp`, the ASC.Identity tables except `identity_oauth_java_moves`, `identity_oauth_keys` and `identity_oauth_tokens`) keep their microseconds. A text column is `citext` (the same customizer), so lookups, LIKE, sorting and unique indexes ignore the letter case as MySQL's `_ci` collations do (the case only: an accent or a trailing space, which `utf8_general_ci` ignores, still tells two values apart); json and jsonb columns, `short_links.link` and `identity_oauth_tokens.reference_id` (a `_bin` collation on MySQL) keep telling it apart; `citext` has no length, so PostgreSQL stores a value longer than the MySQL column would accept. ASC.Identity runs on the main database of the stack, PostgreSQL too, in the profiles that start it (`integration-test`, `development`, `test`; `integration-test-billing` and `notify-test` start none, and on PostgreSQL their identity calls go to Web.Api, whose 404 a user deletion ignores and a manual portal removal fails on). The .NET service, the default, takes its connection string and provider as every other service does (`AddBaseConfig`), and the Monolith hosts it itself. The Java containers of `IDENTITY_JAVA=true` get theirs from `ConnectionStringManager.AddIdentityEnv`: the PostgreSQL URL with `stringtype=unspecified` (so a string parameter takes the type of its `citext` or `uuid` column), the driver follows the URL and Hibernate takes its dialect from the connection, and the few statements whose SQL differs (a `DELETE` of a limited number of rows, the times of the pending-message queue) are chosen by `DatabaseDialect` (`common/ASC.Identity/common/common-data`) from the database the connection reports. The editors use their bundled database. A test reaches the database through `AspireHostFixture.CreateDbContextAsync<TContext>()`, the services' own EF model on the provider the stack runs on, so it runs on both databases. A portal backup and its restore run on both databases: the SQL that differs is in `BackupSqlDialect` (`ASC.Data.Backup.Core/Tasks`), which also turns the text values of an archive into the types of the PostgreSQL columns, and `RestoreRoundTripTests` restores a portal on either. The full Standalone dump (`dump: true`) of a PostgreSQL installation holds rows only (`NeutralDump`: the tables in DataTable XML pages, a manifest with the applied migrations and the last ids the sequences gave out), restores on PostgreSQL only (the EF migrations of MySQL have ids of their own, so a dump cannot be checked against its schema) and is refused by a database whose applied migrations are not exactly those of the dump, so an older dump is restored on the server version it was taken on, which is then updated; MySQL still writes its dump of statements, which PostgreSQL refuses. `DumpRoundTripTests` restores a server dump on the database it was taken on (the dump of rows on PostgreSQL, the dump of statements on MySQL), only with `DOCSPACE_TEST_SERVER_WIDE_RESTORE=1` and alone, since it replaces every portal of the stack. Known to fail on PostgreSQL and not fixed yet: characters outside the BMP, which PostgreSQL stores where MySQL's `utf8` columns refuse them (decided: PostgreSQL's behaviour is the wanted one, MySQL is to be changed later, so the tests that expect the refusal fail on PostgreSQL until then); text with a NUL character (PostgreSQL refuses 0x00, the API answers 500; decided: left as it is). Measured on 2026-12-24, with the .NET Identity: every suite of the test solution that uses the main database on PostgreSQL (the code of efc37f64cf), and Files, People and the backup suite on MySQL too (fe2094ce40). Web.Api ran on MySQL after the merge of 4.1.0 (e3c56386cb): its 38 failures of 2502 on PostgreSQL are the same there, and 5 more fail on MySQL only (`ApiKeyUnicodeNameTests`, names outside the BMP). AI, Billing, ClearEvents and Notify were not compared with MySQL, and their failures on PostgreSQL are not all classified (AI 56 of 2787, Billing 18 of 573, of which 11 came from the Redis database number of the stand and passed on a rerun, ClearEvents 1 of 129, Notify 6 of 4464). In Files, People and the backup suite 67 failures are the same on both databases and 10 were on PostgreSQL only: 4 are the names outside the BMP (room groups and tags), 1 was the parallel grant of one file key (`PrivateRoomKeyRaceTests`, fixed since: `FileDao.SetFileKey` repeats the write on a duplicate key, because PostgreSQL does not lock the absent row its delete looked for), and 5 had no database error behind them. A second run of these suites on PostgreSQL the same day (c94ba6ad6e) passed three of the 5 (`DeleteBackupConcurrencyValuesTests`, `MarkAsReadTests.MarkAsRead_MultipleFiles_RemovesBothFromNewItems`, `UploadSessionChunkTests.UploadAsyncSession_ThreeChunks_AssembleToOriginalHash`); `RoomsApiTests.AddNewGuestToRoom_WhenAllowInvitingGuestsDisabled_ShouldDenied` failed again and then passed three runs alone; `ChangePasswordBlankTests` failed on its other case, and `RemoveStartTests.StartRemove_AsPeopleAdministratorForUser_StartsRunning` failed for the first time; both classes passed when run alone (e3c56386cb). In AI, the NUL character of a prompt fails (`PromptTextSizeTests`, "JSON special characters"). 7 Files tests failed on MySQL only: they expect characters outside the BMP to be stored. `DumpRoundTripTests` passed on PostgreSQL on 2026-12-24 and on MySQL on 2026-11-26. The cancel of `CancelBackupTests` can arrive after the backup of the test's empty portal has finished, on both databases (4 of 12 runs of the class on PostgreSQL and 1 of 11 on MySQL, 2026-11-26). The stores of the .NET Identity were tested on PostgreSQL 12 and MySQL 8.0 by `ASC.Identity.Tests`, without DynamoDB. The frozen-thumbnail query of Files.Worker no longer uses `EF.Functions.DateDiffMinute`, which Npgsql cannot translate (`PostgreSqlFrozenThumbnailQueryTests`)
- **Fake data**: Bogus
- **DB cleanup**: Respawn
- **Test locations**: `products/*/Tests/`, `web/ASC.Web.Api.Tests/` (Web.Api REST suite) and `common/Tests/` (`ASC.Core.Common.Tests`, `ASC.Notify.Tests` letter suite, `ASC.Data.Backup.Core.Tests` (no AppHost; `NeutralDumpSequenceTests` skips without `BACKUP_TESTS_POSTGRESQL`, a connection string), `ASC.ClearEvents.Tests` audit trail cleanup suite, `ASC.Data.Backup.Tests` backup suite, `ASC.Site.Core.Tests` unit tests of the Site.Core subscription decisions, no AppHost; `ASC.Identity.Tests` tests of the OAuth service `common/services/ASC.Identity`, its OpenIddict stores and the Java data it moves, no AppHost (the DynamoDB and database ones skip without `IDENTITY_TESTS_DYNAMODB` / `IDENTITY_TESTS_MYSQL` or `IDENTITY_TESTS_POSTGRESQL`, and fail instead with `IDENTITY_TESTS_REQUIRED=true`); `ASC.Analyzers.Tests` unit tests of the API documentation analyzer `common/ASC.Analyzers`, no AppHost). The remaining projects in `common/Tests/` are legacy (net7/net8), NOT part of `ASC.Tests.slnx`, and are not run by `dotnet test`

```bash
dotnet test ASC.Tests.slnx
```

**How often** (`.claude/rules/tests.md`, "When to run what"): the new test is written first and run once, red, before the fix; after the fix its feature folder runs once; a feature is proven once, when it is ready (`prove-red.sh --since <base>`), not on each commit or task group; before the hand-over each suite whose product code the branch changed runs once. The whole solution is for a release or a request, not for every branch, and a result holds until the code it ran changes.

## Git Workflow

- **Main branch**: `master`
- **Integration branch**: `develop`
- **Branch naming**: `feature/*`, `bugfix/*`
- **Pre-push hook**: `lefthook.yml` runs `npx -y @fission-ai/openspec@2.3.0 validate --all --strict` when the pushed commits change `openspec/`; a build of `ASC.Common` installs it through the `DocSpaceInstallGitHooks` target of `Directory.Build.props`, keeping a pre-push hook that is not lefthook's (skipped on CI, in `dotnet publish` and with `-p:DocSpaceSkipGitHooks=true`; README "Git Hooks", pinned by `.claude/scripts/test-git-hook-install.sh`, which no CI runs). The skills call the `openspec` on PATH, so keep the installed CLI at the version the hook names, and run `openspec update` after raising it, with the `core` profile the client uses (`openspec config profile core`; the profile is kept per machine, and another one adds or removes the workflow skills under `.claude/skills`)
- **Submodules**: 13 total — 11 in `sdk/` (the API SDKs, the Postman collections and the API spec), `common/resources/DocStore` (document templates) and `common/ASC.AI.Chat/skills/agent-skills` (the agent skills the AI chat's plugin agent works by); use `git submodule update --init` after clone
- **Check every fix batch; offer the hand-over check before review**: after every batch of fixes — a hand-over check's, a self-review's, a review round's — run the batch check of `.claude/rules/fixing-findings.md` §6 yourself, without asking: `scan.py --worktree --gate --base <commit before the batch>`, its hint lines answered, the texts it lists re-read, the checklists it prints walked over the batch diff, each claim the batch wrote pinned by a test or marked CODE-ONLY (a library's behaviour by its characterization test), the test of each behavioural fix seen red before the fix (`prove-red.sh --before`; taken away again only in the cases `.claude/rules/tests.md` lists) or its commit saying "not proven" and why. When a branch you wrote is finished, offer the user the `review-branch` hand-over check (its §0 "Hand-over"); on a yes, do what it says. The light one is the default and costs about one review: one pass on the state that goes to review, run by a fresh reviewer without the author's conversation (`review-branch` §0 "Review without memory"), the fixes in one batch, the batch check, `scan.py --gate`, and the Hand-over block for the PR description and the last commit's body; the full one (two independent passes) is for a branch of more than ~1 500 added product lines or one with a multi-step operation. The reviewer checks the block first and sends back a branch whose block fails those checks (`review-branch` §1; a branch without a block is reviewed, with "no hand-over check" in the report header), and runs the same skill, so whatever the check finds would otherwise cost a review round; it is the user's call. Bring the base in first when the scan reports that the base changed rules or review tooling that apply to the branch. A review round ends at its fixes: keep the reviewer's Markdown report and reviewed sha, fix all its findings in one batch, answer each ID in that report with the change and its evidence or the reason for another disposition, run the batch check, write a new block and hand the branch back; a review or re-check with no blocker and no rule violation (a re-check once its fresh reviewer has run) ends the review, and its remaining remarks are fixed with the batch check or listed, with no further round for them. When a batch adds a new kind of state or artifact (a cache, a lock, a fallback, a new class, an OpenSpec change), its batch check reads that code whole, and after a review round's batch also offer the light hand-over check again; after a batch that fixed a blocker, offer the `review-branch` §7 re-check with its fresh reviewer, or, after a review round, the hand-over check again when the code the batch affects cannot be bounded (a cross-cutting refactoring). A remark or question you do not fix goes under "Known limitations" in the PR description, with the decision, the reason and who decided. The details and where each sequence ends: `.claude/rules/fixing-findings.md` §6 and §9–§12, which load only with `.cs` files, so read them for a branch without them; texts and commit messages follow `.claude/rules/claims.md`. Offer it for every branch, also one that changes only scripts, skills or rules

## Architecture Notes

- **Modular microservices**: Products (Files, People, AI) are separate deployable units
- **Event-driven**: Event bus abstraction with RabbitMQ/ActiveMQ/Redis backends
- **Multi-database**: MySQL and PostgreSQL with separate migration paths (SaaS vs Standalone)
- **Auth**: JWT Bearer, OpenID Connect, SAML, federated login/SSO
- **Caching**: Redis distributed cache with FusionCache L2 and cache invalidation notifications
- **Health checks**: ASP.NET Core health checks for all infrastructure dependencies
- **Observability**: OpenTelemetry tracing and metrics throughout
