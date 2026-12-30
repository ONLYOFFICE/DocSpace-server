# Tasks

Each numbered group is one slice for one session: it starts from a tree where the groups it depends on are done,
and it ends with its own tests green, the batch check of `.claude/rules/fixing-findings.md` §6 run and a commit.
Read proposal.md, design.md and specs/ai-agents/spec.md first; the requirement names below are those of the spec.
Groups 4, 6 and 7 can run in parallel once their dependencies are done; 7 depends on nothing. Group 10 was added on 2026-12-17, after groups 1-8 were done. Group 12 was added on 2026-12-20, groups 13-15 (the indexing of a website, design.md §8) on the same day. Group 16 (deleting a website: a mark, then a sweep, design.md §9) was added on 2026-12-21. Group 17 (indexing a failed website again, design.md §10) was added on 2026-12-21. Group 20 (the knowledge search reads the websites' pages, design.md §5) was added on 2026-12-21; it removes the code of groups 7 and 8. Group 23 (fixes after the groups above) was added on 2026-12-23; where it replaces something a finished task describes, it says so. Group 26 (fixes of the review of `6ac2cfb60f`) was added last; it also says what it replaces.

## 1. Storage

Depends on: nothing.

- [x] 1.1 Add the EF entity of a Knowledge room website (id, tenant, room, url up to 2 048, url hash, creator, creation time) with the unique key `(tenant, room, url hash)` (design.md §1, "Why a hash in the key"), the index `(tenant, room, created)` and the cascading foreign key to the room, for MySQL and PostgreSQL; verify a `--no-dependencies --no-incremental` build of the project that holds it shows no new warning
- [x] 1.2 Generate the migration with the `db-migrations` skill (one MySQL SaaS migration, design.md "Migration Plan"); verify `ASC.Migration.Runner` applies it on a clean database and that deleting a room row by hand removes its website rows. Done 2026-12-15 on MySQL 9.7.1: the runner applied every migration up to `20261214133630_MigrationContext_Upgrade116` on an empty database; deleting one of two room rows removed its two website rows and kept the other room's one, and deleting the tenant row removed the rest. That migration was replaced since: by `20261220163650_MigrationContext_Upgrade116` (13.1), then again by 16.1
- [x] 1.3 Declare the table for backup and restore per `.claude/rules/backup-tables.md` (room mapped to the restored folder, creator to the restored user, after `files_folder`); verify the declaration tests of the backup suites pass

## 2. Adding a website

Depends on: 1.

- [x] 2.1 Add to the DAO (precompiled queries, `.claude/rules/ef-compiled-queries.md`) the insert, with the duplicate key turned into a conflict, also when two requests race
- [x] 2.2 Add `AiHubService.AddKnowledgeWebsiteAsync`: 404 for an id that is no Knowledge room, the room's Create right through `FileSecurity` on the stored room, address validation (absolute, `http`/`https`, a host, no user name, no whitespace or control character, at most 2 048 after trimming), 409 on the conflict; then the audit record (new `MessageAction`) and the socket event, each best effort after the commit
- [x] 2.3 Add the socket event of a created website: the `SocketManager` method (readers of the room, awaited, own try/catch), the hub entry `create-knowledge-website` in `common/ASC.Socket.Server/DocSpaceEvents.cs` emitting `s:modify-knowledge-website` with `cmd: "create"`, with its case in `SocketEventsTableTests` (done first as a route and an emit of the Node service `common/ASC.Socket.IO`, moved to the hub on 2026-12-20 when the base removed that service)
- [x] 2.4 Add the `addKnowledgeWebsite` action (`POST files/rooms/{id}/websites`) in `AiHubController`, its request and response DTOs in `ApiModels` with a Mapperly mapper, documented per `openapi-endpoint-docs.md` and `openapi-dto-docs.md`; verify `--no-dependencies --no-incremental` builds of ASC.Files.Core and ASC.Files.Server show no new warning
- [x] 2.5 Integration tests of "Adding a website to a Knowledge room" in `products/ASC.Files/Tests/Tests/03_Rooms/AiHub/KnowledgeWebsites/` following `.claude/rules/tests.md`: every scenario, the 2 048 and 2 049 boundaries proven red with `prove-red.sh --mutate`, the role matrix, the 404 ids, vectorization off, two concurrent adds of one address leaving one row; plus the add scenarios of "Clients are told when a website is added or deleted" and "Adding and deleting websites are audited" (event received, no event and no audit on 409 and 403)

## 3. Listing the websites

Depends on: 2.

- [x] 3.1 Add to the DAO the page with total of one room: filter by address substring (case-insensitive) and by creator, sort by address, creator or creation time, ties by id
- [x] 3.2 Add `AiHubService.GetKnowledgeWebsitesAsync` (404 for an id that is no Knowledge room, read right on the room) and the `getKnowledgeWebsites` action (`GET files/rooms/{id}/websites`, `count` 1-100 with 100 by default, `startIndex` 0 or more, `sortBy`, `sortOrder`, `filterValue`), with each distinct creator of the page read once; verify the builds of 2.4 show no new warning
- [x] 3.3 Integration tests of "Listing the websites of a Knowledge room" and "Order of the websites of a Knowledge room": every scenario, `count` 0, -1, 101, empty and 100, `startIndex` -1 and past the end, the sort that does not apply

## 4. Deleting a website

Depends on: 2.

- [x] 4.1 Add to the DAO the delete of one website by room and id, answering whether a row went
- [x] 4.2 Add `AiHubService.DeleteKnowledgeWebsiteAsync` (404 for an id that is no Knowledge room or a website the room does not hold; allowed to whoever may delete any file of the room and to the creator of the website while they hold the Create right), the audit record and the socket event with `cmd: "delete"` (C# method and hub entry `delete-knowledge-website` with its case in `SocketEventsTableTests`; first a Node route and emit, moved like 2.3) only when a row went, and the `deleteKnowledgeWebsite` action (`DELETE files/rooms/{id}/websites/{websiteId}`); verify the builds of 2.4 show no new warning
- [x] 4.3 Integration tests of "Deleting a website of a Knowledge room" and the delete scenarios of "Clients are told when a website is added or deleted" and "Adding and deleting websites are audited": creator, Room manager, the owner deleting a website they added while vectorization is off, another Content creator, a website of another room, a second delete, the event and the audit row only for the delete that removed something

## 5. Listing of a Knowledge room

Depends on: 3.

- [x] 5.1 Extend the internal-folder branch of `EntryManager.GetEntriesAsync` for a Knowledge room with the websites part in front of folders and files (offsets, takes and total as in design.md §2, the websites counted only when the page does not show where they end), the filters (`filterType` other than None and ByUser, `extension` and the metadata filter leave websites out; `searchInContent` does not touch them, design.md §2; `filterValue` by address; `userIdOrGroupId`/`excludeSubject` by creator, a group by its members) and the sort mapping of 3.1; no other branch changes
- [x] 5.2 Add `websites` to `FolderContentDto` (set for a Knowledge room, null elsewhere) through `FolderContentDtoHelper`, each distinct creator read once; update the descriptions of `count` and `total`; verify a `--no-incremental` build of ASC.Files.Server shows no API005/API006 warning
- [ ] 5.3 Integration tests of "Websites in the listing of a Knowledge room" and "Filters of a Knowledge room listing and its websites" and of the filters by extension and by creator: a page inside the websites, across them and past them, a room without websites, other rooms and My documents with no `websites`, each filter; verify that `RoomsFolderPaginationTests` and the `03_Rooms/Listing` tests still pass unchanged. No longer blocked: `KnowledgeRoomListingFilterTests.cs::Listing_Extension_NoWebsitesAndTheFilesOfThatExtension` read the listing before the full-text index held the uploaded files; it polls now (`8856a61dfd`, the class 9 of 9). `searchFolder` with the same filters: `KnowledgeRoomSearchFolderTests` (26.9). Open: the run of `RoomsFolderPaginationTests` and of the `03_Rooms/Listing` tests (23.11)

## 6. Websites go with their room

Depends on: 2.

- [x] 6.1 Integration test of the "Room deleted" scenario of "Websites go with their Knowledge room" in `products/ASC.Files/Tests/Tests/03_Rooms/AiHub/KnowledgeWebsites/`; prove it red by removing the cascade from a local migration
- [x] 6.2 Test of the "Backup and restore" scenario the way the backup suites test a table: `FilesModuleSpecificsTests.TryPrepareRow_FilesKnowledgeWebsite_RemapsTenantRoomAndCreator` in `common/Tests/ASC.Data.Backup.Core.Tests` (the row follows the restored room and creator, red with the room relation set to `RelationImportance.Low`) and `BackupCoverageTests` (the table is declared). `common/Tests/ASC.Data.Backup.Tests` runs no real restore (`RestoreGuard`: a restore replaces the data of the portal, with `dump` the whole database of the run), so no end-to-end restore test is written

## 7. Crawling flag in the AI chat service

Depends on: nothing. Superseded by group 20, which removes the flag.

- [x] 7.1 In `common/ASC.AI.Chat`, send `webCrawlingAvailable` in the tool context, true only when `web_crawling` is in the round's tool set after the tool preferences and the context are applied; unit tests per `.claude/rules/ts-ai-tests.md`: provider missing, the tool switched off for the portal or the user, the editor context, the tool present

## 8. Websites in a chat

Depends on: 3 (the DAO page); 7 for the end-to-end check (without it the flag is missing and reads as false). Superseded by group 20, which removes the websites tool.

- [x] 8.1 Add to the DAO the number of websites per room for a list of rooms, in one query
- [x] 8.2 Read `WebCrawlingAvailable` in the server's tool context (missing reads as false) and add `KnowledgeWebsitesToolFactory`: the rooms of the knowledge search without the vectorization condition, Knowledge rooms only; when they hold websites, the prompt part names each room that holds websites with its id and count and lists no address, and the bundle has `onlyoffice_knowledge_websites` (`limit` 20 by default, clamped to 1-50, `offset` below 0 as 0, refusal of a room outside the round); no DAO read of the addresses of several rooms is left (design.md §5, revised 2026-12-15: the list of addresses up to 30 websites is dropped); verify a `--no-dependencies --no-incremental` build of ASC.AI shows no new warning
- [x] 8.3 Tests of "Websites of the Knowledge rooms in a chat", "No websites without the web crawling tool" and "The websites tool" in `products/ASC.AI/ASC.AI.Tests/Tests/KnowledgeWebsitesTests/`: one website and rooms with 16 and 15 websites give the block with ids and counts, no address and the tool (the threshold of one website proven red with `prove-red.sh --mutate`), rooms without websites, an unreadable room (not named, its id refused by the tool), vectorization off, the flag false and missing, `limit` 0, 100 and omitted, `offset` -5, a room outside the round

## 9. Contract and specs

Depends on: 2, 3, 4, 5, 8.

- [ ] 9.1 Regenerate the OpenAPI documents and the SDKs with the `generate-sdk` skill; verify the three operations and the `websites` field appear in `sdk/docspace-api-spec/docspace-backend.yaml`. Done 2026-12-15 for `CSharp` only: the regenerated `docspace-backend.yaml` held `addKnowledgeWebsite`, `getKnowledgeWebsites`, `deleteKnowledgeWebsite` and `websites`, and the DLL of the rebuilt `.nuget/packages/DocSpace.API.SDK.4.1.0.nupkg` has the three methods. The branch keeps only that package: the SDK submodules are not committed from here, and the regenerated OpenAPI documents were reverted (their diff also carried changes of other branches). Left: the SDK submodules and the published OpenAPI documents
- [x] 9.2 Re-check the touched spec with `openspec validate --specs --no-interactive` and run `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec ai-agents`; until the published document holds the new operations, check against this list instead: `addKnowledgeWebsite` (tests of 2.5), `getKnowledgeWebsites` (3.3), `deleteKnowledgeWebsite` (4.3), each called by a named test (raw HTTP until the SDK has the method). Done 2026-12-15: `openspec validate --specs` passed 30 of 30; the published document of the pinned `sdk/docspace-api-spec` does not hold the new operations yet, so the script counts them nowhere, and the list was checked instead: `KnowledgeWebsiteAddTests.cs::Add_ByTheOwner_AnswersTheWebsite`, `KnowledgeWebsiteListTests.cs::List_NoSort_NewestFirstWithTotal` and `KnowledgeWebsiteDeleteTests.cs::Delete_Twice_SecondReturns404` call them, through the raw helpers of `KnowledgeWebsitesTestBase.cs`

## 10. Room history

Depends on: 2, 4.

- [x] 10.1 Integration tests of "Websites in the history of a Knowledge room" and "Websites in the history report of a Knowledge room" in `products/ASC.Files/Tests/Tests/03_Rooms/AiHub/KnowledgeWebsites/` (`KnowledgeWebsiteHistoryTests`), written first and proven red with `prove-red.sh`: add and delete with initiator, `data.id` and `data.url`; a 403 and a 409 with no entry, asserted after a later entry was seen; two adds in one minute folded into one entry (the test re-runs the pair when the clock crossed a minute between them); the CSV report rows of an add and a delete naming the address. Done 2026-12-17: `KnowledgeWebsiteHistoryTests.cs` and `KnowledgeWebsiteHistoryReportTests.cs`, red 4 of 4 without the change; the fold, the address in `data` and the report text each red under a mutation of its own (the add action out of the folded set, `description[0]` for the address, the add action out of the report texts)
- [x] 10.2 Put the address into the description of both audit events after the room title and the website id; the audit texts and the audit tests of 2.5 and 4.3 stay unchanged
- [x] 10.3 Track `KnowledgeWebsiteAdded` and `KnowledgeWebsiteDeleted` in the room history: the tracked set, an interpreter with a history `data` DTO of `id` and `url` (documented per `openapi-dto-docs.md`, a derived type of the history data), both actions in the actions folded by minute; verify `--no-dependencies --no-incremental` builds of ASC.Files.Core and ASC.Files.Server show no new warning
- [x] 10.4 Write the action text of the two actions with the address in the folder history report only (a resource text per action, applied where the report path builds its events); the portal audit trail keeps its text

## 11. Reading a page through the AI chat service

Nothing calls the client yet (design §7). Depends on: 7.

- [x] 11.1 AI chat service: `POST /internal/web-search/crawl` outside the API prefix, body `{ url, source? }`, the
  answers of design §7 (400, 401, 403 with the scope check of a provider call, 409, 502 also for an answer with no
  list of results); `search` and `crawl` of the library's web-search routes not served under `/api/2.0/ai`;
  unit tests of each answer
- [x] 11.2 AI chat service: the route described in `common/ASC.AI.Chat/README.md`
- [x] 11.3 `ConfigurationValueExtensions.ReadHttpUri` (an absolute `http`/`https` address or none, with a
  warning for anything else) and its rows in `ConfigurationValueExtensionsTests`
- [x] 11.4 `WebCrawlClient` and `AiChatServiceAddress` in `products/ASC.AI/Core/WebSearch`: `ai:chat:url`, the
  current user's cookie in `Authorization`, `Origin` and `X-Forwarded-Host`/`-Proto` from the portal's address,
  the typed result of design §7, `customHttpClientNoCookie`, a 16 MiB answer limit
- [x] 11.5 Unit tests in `common/Tests/ASC.Core.Common.Tests/WebCrawlClientTests.cs` on a stub handler: the
  request (route, cookie decrypted to the tenant and the user, portal headers, body with and without `source`),
  each status of the contract, unreadable 200 and 502 bodies, a dropped connection, a timeout, the caller's
  cancellation, the answer limit and one byte above, no address, no portal or no signed-in user; red under a
  mutation of each decision
- [x] 11.6 `ai:chat:url` for ASC.AI and ASC.AI.Worker in the AppHost (Docker and not), from the address of the AI
  chat resource; `http://127.0.0.1:9837` in `buildtools/config/appsettings.json`

## 12. DNS check of an added address

Depends on: 2. Added on 2026-12-20, after groups 1-10 were done.

- [x] 12.1 `UrlValidator` (`common/ASC.Core.Common/Security`): a flag of `UrlValidationResult` for a host that does
  not exist, decided by a pure function over the resolver's exception (`SocketError.HostNotFound`,
  `SocketError.NoData`) and set for an empty answer; `Transient` kept true for it; such a host logged as a
  warning, other DNS failures unchanged; the host resolved as `Uri.IdnHost` (decided 2026-12-20: Linux does not
  resolve a Unicode name). Unit tests in `UrlValidatorTests` on constructed exceptions (both
  codes, `TryAgain`, a cancellation, another exception), red under a mutation of each branch; the webhook and
  People callers checked for their use of `Transient` and `IsValid`, unchanged
- [x] 12.2 `AiHubService.AddKnowledgeWebsiteAsync`: `IUrlValidator.ValidateAsync` with `RequireHttps` off after the
  right and the form are checked and before the insert; a host that does not exist and a blocked address answer
  400 with one text, any other DNS failure stores the address (changed by 12.5), no log of its own; the remarks and the 400
  response text of `addKnowledgeWebsite` per `openapi-endpoint-docs.md`; verify `--no-dependencies
  --no-incremental` builds of ASC.Core.Common and ASC.Files.Core show no new warning
- [x] 12.3 Tests that add a website through the API (`ASC.Files.Tests` `KnowledgeWebsites/`, `ASC.AI.Tests`
  `KnowledgeWebsitesTests/`): every address becomes an IP literal of `203.0.113.0/24` with a path, so no test
  resolves a name, and the scenario values of the spec follow; new tests of "The host of an added website is
  checked through DNS": `http://127.0.0.1/`, `http://10.0.0.1/`, `http://[::1]/` answer 400 and add nothing,
  red without 12.2 (`prove-red.sh`); not `127.0.0.2`, which the Monolith's test blacklist lets through
- [ ] 12.4 At archive, the `verification.md` rows of the new requirement: the blocked literals by their tests; a
  host that does not exist, the same 400 on a DNS failure as CODE-ONLY
  (`AiHubService.cs::AddKnowledgeWebsiteAsync`); the platform's mapping of NXDOMAIN and NoData checked by hand
  on Windows and in a Linux container and written under Known limitations of the PR. Checked by hand on
  2026-12-20 with .NET 11.0.1: on Windows 11 `nothing.invalid` came as `HostNotFound` and `a.example.com` (a name
  without A or AAAA records) as `NoData`; in `mcr.microsoft.com/dotnet/sdk:11.0` (Ubuntu 26.04) both came as
  `HostNotFound`. The rows wait for the archive
- [x] 12.5 Added on 2026-12-22: a DNS failure or timeout answers 400 with
  `ErrorMessage_KnowledgeWebsiteHostNotChecked` and stores nothing (`AiHubService.AddKnowledgeWebsiteAsync`); the
  remarks and the 400 response text of `addKnowledgeWebsite`. `UrlValidator` is unchanged. No automated test: it
  needs a DNS server that does not answer
- [x] 12.6 Added on 2026-12-23: every refusal of the host answers 400 with one text,
  `ErrorMessage_KnowledgeWebsiteHostRefused`, in place of the two texts of 12.2 and 12.5, translated in each culture
  file of `FilesCommonResource`; the flag of 12.1 leaves `UrlValidationResult`, as only the choice between the two texts read it, while
  `UrlValidator.IsHostNotFound` still picks the log level. `KnowledgeWebsiteAddHostTests` asserts the text for the
  blocked literals

## 13. Indexing state and deletion with the room

Depends on: 1, 4. Added on 2026-12-20.

- [x] 13.1 Add `vectorization_status` (`VectorizationStatus`, not null) to `DbFilesKnowledgeWebsite` for MySQL and
  PostgreSQL and drop the foreign key on `room_id` (the tenant key stays, design.md §1); delete
  `20261214133630_MigrationContext_Upgrade116` and generate it again with the `db-migrations` skill; verify
  `ASC.Migration.Runner` applies it on a clean database, a `--no-dependencies --no-incremental` build shows no new
  warning, and `FilesModuleSpecificsTests` and `BackupCoverageTests` (6.2) still pass without the foreign key. Done 2026-12-20:
  `20261220163650_MigrationContext_Upgrade116`; the runner applied every migration up to it on an empty MySQL
  database, whose `files_knowledge_website` has `vectorization_status int NOT NULL` and only the tenant key; the two
  test classes passed (23 of 23)
- [x] 13.2 Add the context query that deletes the websites of a list of rooms and call it in
  `FolderDao.DeleteFolderAsync` for the deleted subtree, on the context its transaction is opened on (design.md §1);
  verify the "Room deleted" test of 6.1 passes and is red without the call (`prove-red.sh`). Done 2026-12-20: the test passed, and its SQL log
  shows the delete of the room's websites; the red run was not made (decided by the branch author, 2026-12-20: the
  change completes a feature, it fixes no defect)
- [x] 13.3 Add `WebsiteChunk` and `KnowledgeWebsiteVectors` in `ASC.Files.Core/Vectorization` (index name,
  collection, `DeleteByWebsiteAsync`, `DeleteByRoomsAsync`, heartbeat key; design.md §8); call the deletes after the
  commit of `AiHubService.DeleteKnowledgeWebsiteAsync` and of `FolderDao.DeleteFolderAsync`, each best effort in
  its own catch with a log; the remarks of `deleteKnowledgeWebsite` per `openapi-endpoint-docs.md`

## 14. The indexing task

Depends on: 11, 13.

- [x] 14.1 Add `KnowledgeWebsiteVectorizationIntegrationEvent` in `ASC.Files.Core` and publish it in
  `AiHubService.AddKnowledgeWebsiteAsync` after the commit, in its own catch; on a failed publish set the row
  `Failed`, best effort; the row is inserted `InProgress`; the remarks of `addKnowledgeWebsite`
- [x] 14.2 Add `KnowledgeWebsiteVectorizationTask` in `ASC.AI.Core` (design.md §8 "The run", the heartbeat, the
  check that the row still exists after each batch and in `finally`), its handler and
  `RegisterQueue<KnowledgeWebsiteVectorizationTask>(10)` and the subscription in `ASC.AI.Worker`; verify the
  Monolith subscribes too and `--no-dependencies --no-incremental` builds of the touched projects show no new warning
- [x] 14.3 Add `vectorizationStatus` to `KnowledgeWebsiteDto` (`getKnowledgeWebsites`, the answer of
  `addKnowledgeWebsite`, `websites` of the room listing), documented per `openapi-dto-docs.md`
- [x] 14.4 Integration tests of "Vectorization of a website": the answer of an add carries `InProgress`; with no
  web-search provider `getKnowledgeWebsites` and `getFolderByFolderId` list the website `Failed` once the task ends

## 15. The state for the clients

Depends on: 14.

- [x] 15.1 Add `SocketManager.UpdateKnowledgeWebsiteAsync` (readers of the room, awaited, own try/catch) and the hub
  entry `update-knowledge-website` in `common/ASC.Socket.Server/DocSpaceEvents.cs` emitting
  `s:modify-knowledge-website` with `cmd: "update"`, `id`, `roomId`, `vectorizationStatus`, with its case in
  `SocketEventsTableTests`; send it from the task's outcome and
  from the failed publish of 14.1, not for a website deleted meanwhile. Done 2026-12-20: both send it, and then
  `update-folder` of the room, only when the write of the outcome answers that the row still exists;
  `SocketEventsTableTests` passed (87 of 87)
- [x] 15.2 Count the websites in the room's indexing state: the precompiled query by room and status, merged with
  the files' rows before `AggregateVectorizationStatuses` (design.md §8 "The room's state"); `update-folder` of the
  room after the task's outcome; check the MySQL plan of the query (`EXPLAIN`) on the prefix of the
  `(tenant_id, room_id, create_on)` index. Done 2026-12-20: `KnowledgeWebsitesVectorizationStatusesAsync`, merged in
  `AiProjectRoomDao.GetVectorizationStatusesAsync`; `update-folder` is sent with the update event of 15.1. On MySQL
  9.7.1 with 200 000 rows (1 000 per tenant, 20 per room) the plan is an index lookup for one room and an index range
  scan for 50 rooms, estimated at 20 and 1 000 rows, both on the prefix `(tenant_id, room_id)` of
  `uq_knowledge_website_url`, which the optimizer took over `idx_knowledge_website_created`; no index is added
- [x] 15.3 Integration tests of "Clients are told when the indexing of a website ends" (a Viewer receives `update`
  with `Failed` and nothing else) and of the website scenarios of "Indexing state of a Knowledge room" (a room with
  only a failed website is `Failed` in `getRoomsFolder` and `getRoomInfo`; `update-folder` once the indexing ends),
  each proven red without its change. Written 2026-12-20: `KnowledgeWebsiteIndexingEventsTests` and
  `KnowledgeWebsiteVectorizationTests.cs::VectorizationStatus_OnlyAFailedWebsite_IsFailedInTheSectionAndInTheRoom`; the
  red runs are not made (decided by the branch author, 2026-12-20: the change completes a feature, it fixes no defect);
  with `KnowledgeWebsiteVectorizationTests` and `KnowledgeWebsiteDeleteTests` (whose `InsertWebsiteAsync` now writes
  `vectorization_status`) they passed, 18 of 18
- [ ] 15.4 At archive, the `verification.md` rows of "Vectorization of a website", "Chunks of a deleted website" and
  "Clients are told when the indexing of a website ends": the `Failed` cases by their tests; how a run ends, a delete
  during it included, by `KnowledgeWebsiteVectorizationTaskEndTests` and `KnowledgeWebsiteOutcomeTests`; the delete of
  the chunks by `KnowledgeWebsiteVectorsTests`, `KnowledgeWebsiteVectorsDeletionTests` and
  `KnowledgeWebsiteChunksDeleteTests`; what an answer of the provider becomes by `KnowledgeWebsitePageTests`; the order
  of the index, the reading and the publications by `KnowledgeWebsiteVectorizationTaskIndexTests`; as CODE-ONLY the
  services `KnowledgeWebsiteVectorizationTask.cs::IndexAsync` puts together and a run that stores the chunks of a page

## 16. Deleting a website: a mark, then a sweep

Depends on: 13, 14, 15. Added on 2026-12-21.

- [x] 16.1 Add `deleted_on` (nullable, index `idx_knowledge_website_deleted`) and the stored generated column `active_url_hash`
  (`url_hash` while `deleted_on` is null) to `DbFilesKnowledgeWebsite`, the unique key moved onto
  `(tenant_id, room_id, active_url_hash)`; the PostgreSQL section keeps `url_hash` in the key with the filter
  `deleted_on is null` (design.md §1); delete `20261220163650_MigrationContext_Upgrade116` and generate it again
  with the `db-migrations` skill; verify a `--no-dependencies --no-incremental` build shows no new warning. Done
  2026-12-21: `20261221074230_MigrationContext_Upgrade116`; a build of `ASC.Web.slnx` and of `ASC.Files.Tests` and
  `ASC.AI.Tests` showed no error and no code warning. Not done: the runner on a clean database
- [x] 16.2 Add `deleted_on is null` to every query of `KnowledgeWebsiteQueries` that reads or updates websites for
  the API, the listing, the counts, the room's state, the chat tool and the task; turn the delete of one website and
  the delete by rooms into updates that set the mark where it is null; add the removal of the marked rows of one
  website and of a list of rooms, the read of a batch of marks older than a date (oldest first), the update of the
  marks of a batch and the removal of one marked row (design.md §9)
- [x] 16.3 `AiHubService.DeleteKnowledgeWebsiteAsync` and `FolderDao.DeleteFolderAsync`: after the chunks were
  deleted, remove the marked rows, in the same catch; the remarks of `deleteKnowledgeWebsite` per
  `openapi-endpoint-docs.md` where they speak of the chunks
- [x] 16.4 Extend `OrphanVectorsCleanerService` with the sweep of marked websites (design.md §9: batch of 100, marks
  moved to now, the website's heartbeat, chunks then row, a failure logged per website); read
  `ai:orphanVectorsCleaner:period` with `ReadInterval` (10 minutes, 5 seconds to 1 day) and set it to `0.00:00:05`
  for the integration tests in `ProjectConfigurator`, next to `ai:orphanAttachmentsCleaner:period`. The default and
  the bounds are CODE-ONLY
- [x] 16.5 Leave marked websites out of a restore (`FilesModuleSpecifics.TryPrepareRow`, design.md §6); verify
  `FilesModuleSpecificsTests` and `BackupCoverageTests` still pass. Done 2026-12-21: 23 of 23 passed
- [x] 16.6 Integration tests in `products/ASC.Files/Tests/Tests/03_Rooms/AiHub/KnowledgeWebsites/`: a deleted website
  leaves no row; a row marked by SQL is absent from `getKnowledgeWebsites` (list and total), the listing of the room,
  the counts and the room's state; the same address added again after a delete answers 200; a deleted room leaves
  no row; a row marked by SQL with a mark older than the period is removed by the sweep. The chunks themselves
  stay CODE-ONLY (design.md §8 "Tests"). Done 2026-12-21, all passed, not proven red (decided by the branch author):
  `KnowledgeWebsiteMarkedDeletedTests`, and
  in `ASC.AI.Tests` `KnowledgeWebsitesPromptTests.cs::List_WebsiteMarkedDeleted_IsNotCounted` and
  `KnowledgeWebsitesToolTests.cs::Call_WebsiteMarkedDeleted_IsNotListedNorCounted`; a delete leaving no row is the
  existing `KnowledgeWebsiteDeleteTests` and `KnowledgeWebsiteRoomDeleteTests`. The run of the `KnowledgeWebsites`
  namespaces also failed `KnowledgeRoomListingFilterTests.cs::Listing_Extension_NoWebsitesAndTheFilesOfThatExtension`
  (it fails the same way without group 16) and `KnowledgeWebsitesPromptTests.cs::List_VectorizationOff_NamesTheRoomAndOffersTheToolAlthoughTheKnowledgeSearchIsNotOffered`
  (its insert has no `vectorization_status`, a column 13.1 made required)
- [ ] 16.7 At archive, the `verification.md` rows of "Chunks of a deleted website" and "Same address after a
  delete" by their tests of 16.6; the chunks by `KnowledgeWebsiteChunksDeleteTests` (the delete through the API) and
  `KnowledgeWebsiteVectorsDeletionTests` (the service); what the sweep sends again by
  `OrphanVectorsSweepTests.cs::Sweep_WebsitesMarkedAMinuteEitherSideOfThePeriod_SendsOnlyTheOlderOne`
- [x] 16.8 `VectorStoreCollection.DeleteAsync` throws `VectorStoreException` when OpenSearch answers a delete by query
  with 200 but `timed_out` or with `failures` (design.md §9), so neither the removal after a delete nor the sweep
  removes a row whose chunks stayed; the file vectors' deletes go through it too. Done 2026-12-21:
  `common/Tests/ASC.Core.Common.Tests/VectorStoreCollectionDeleteTests.cs` (the client's own behaviour and the three
  answers on `InMemoryConnection`), 4 of 4 passed, not proven red (decided by the branch author)

## 17. Indexing a failed website again

Depends on: 14, 15, 16. Added on 2026-12-21.

- [x] 17.1 Add the update that sets `InProgress` on a website that is `Failed` and not marked, answering whether a row
  changed (design.md §10 "The move")
- [x] 17.2 `KnowledgeWebsiteVectorizationTask`: delete the chunks of a failed run, release the heartbeat, then write
  the outcome; a failed release logged (design.md §10 "The heartbeat of the previous run"). Replaced for a failed run by
  26.4: release, take again, delete, release, write `Failed`
- [x] 17.3 `AiHubService.RetryKnowledgeWebsiteVectorizationAsync` (the Create right, 404, 409, the update event and
  `update-folder` before the publish, the publish and its failure shared with the add) and the
  `retryKnowledgeWebsiteVectorization` action (`POST files/rooms/{id}/websites/{websiteId}/vectorization`), its
  request DTO, remarks and responses per `openapi-endpoint-docs.md`; the remarks of `addKnowledgeWebsite` name it;
  verify `--no-dependencies --no-incremental` builds of ASC.Files.Core, ASC.AI.Core and ASC.Files.Server show no new
  warning
- [x] 17.4 Integration tests of "Indexing a failed website again" in
  `products/ASC.Files/Tests/Tests/03_Rooms/AiHub/KnowledgeWebsites/`: every scenario, the failed website written by
  SQL. Done 2026-12-21: `KnowledgeWebsiteRetryTests` and
  `KnowledgeWebsiteIndexingEventsTests.cs::Retry_FailedWebsite_ReachesAViewerWithInProgress` (renamed `Retry_FailedWebsites_ReachAViewerWithInProgress` in 19.2); with
  `KnowledgeWebsiteVectorizationTests`, `KnowledgeWebsiteAddTests` and `KnowledgeWebsiteAddEventsTests` they passed,
  42 of 42; not proven red (decided by the branch author, 2026-12-21)
- [ ] 17.5 At archive, the `verification.md` rows of "Indexing a failed website again" by their tests of 17.4; the
  order of the heartbeat release and the outcome write by
  `KnowledgeWebsiteVectorizationTaskEndTests.cs::Completed_IsWrittenWhileTheHeartBeatIsHeld` and
  `Failed_LosesTheChunksAndIsWrittenAfterTheHeartBeatIsReleased`; a run that lost the heartbeat by the three
  `Failed_AnotherRun…` and `Failed_WhoHoldsTheHeartBeatIsNotKnown…` tests of 26.4

## 18. Indexing a stopped website again, and the flag

Depends on: 17. Added on 2026-12-21: a website whose task stopped with its process stayed `InProgress` for good.

- [x] 18.1 `IHeartBeatMonitor.GetAliveAsync(keys)` in the Redis (one batch) and the in-memory monitor;
  `VectorizationHelper.CanIndexKnowledgeWebsiteAgain` and `GetKnowledgeWebsitesToIndexAgainAsync` (design.md §10
  "Which website")
- [x] 18.2 The update takes the state the call read; `RetryKnowledgeWebsiteVectorizationAsync` asks the helper
  (design.md §10 "The move"); remarks and the 409 text of `retryKnowledgeWebsiteVectorization`
- [x] 18.3 `KnowledgeWebsiteDto.security` filled by `KnowledgeWebsiteDtoMapper` for every caller of it (design.md §10
  "The flag"); `--no-dependencies --no-incremental` builds show no new warning
- [x] 18.4 A unit test of `CanIndexKnowledgeWebsiteAgain` (each status, heartbeat alive and not) in
  `ASC.Core.Common.Tests`; integration tests of the scenarios "Website whose indexing stopped", "Website being
  indexed or indexed" (the `Completed` case; a held heartbeat is the unit test's) and "The flag". Done 2026-12-21:
  `KnowledgeWebsiteIndexAgainTests` (6 of 6); `KnowledgeWebsiteRetryTests` and `KnowledgeWebsiteIndexingEventsTests`,
  13 of 13; of all the `KnowledgeWebsite*` classes 131 of 132 passed, the failed one is
  `KnowledgeRoomListingFilterTests.cs::Listing_Extension_NoWebsitesAndTheFilesOfThatExtension`, which no file of this
  group reaches (not investigated); not proven red (decided by the branch author, 2026-12-21)

## 19. Indexing many websites in one call

Depends on: 18. Added on 2026-12-21: the single-website action is replaced by one over a list, for the client.

- [x] 19.1 `AiProjectRoomDao.GetKnowledgeWebsitesByIdsAsync` through a precompiled query;
  `AiHubService.RetryKnowledgeWebsitesVectorizationAsync` (design.md §10 "Many websites in one call", "Rights and
  answers", "The move"); the `retryKnowledgeWebsitesVectorization` action (`POST files/rooms/{id}/websites/vectorization`)
  in place of `retryKnowledgeWebsiteVectorization`, its request DTO, remarks and responses per
  `openapi-endpoint-docs.md`; the remarks of `addKnowledgeWebsite` name it; the 409 resource text removed;
  the builds of ASC.Files.Server and ASC.Files.Tests show no new warning. Done 2026-12-21: builds with their
  dependencies, the only warnings NU1903 of `Microsoft.Bcl.Cryptography`, which the branch does not touch
- [x] 19.2 `KnowledgeWebsiteRetryTests` and `KnowledgeWebsiteIndexingEventsTests.cs::Retry_FailedWebsites_ReachAViewerWithInProgress`
  on the new action: every scenario of "Indexing a failed website again", the mixed list and "The list" included.
  Done 2026-12-21: the two classes, 17 of 17 passed; the bound by 100 ids (404) and 101 ids (400); the queueing of
  the websites moved before an update that throws was CODE-ONLY (`KnowledgeWebsiteManager.cs::RetryVectorizationAsync`)
  and ended with 27.2: a write that throws moves none;
  not proven red (decided by the branch author, 2026-12-21)

## 20. The knowledge search reads the websites' pages

Depends on: 19. Added on 2026-12-21: the websites tool and the crawling flag are replaced by the search (design.md §5).

- [x] 20.1 Characterization test first (the prototype): on the stand's OpenSearch, two indexes with the mapping of
  `Chunk` and `WebsiteChunk`, synthetic vectors, the hybrid query with `vector-hybrid-rrf` over both in one request:
  hits of both indexes in one list; the document nearer the query vector ranks first, each way round; the
  `TenantId`/`RoomId` filter leaves other rooms out; with one index missing and `ignore_unavailable`, the other's hits
  and no error. Red: stop and go back to the user for the two-list fallback. Green on OpenSearch 3.5.0 of the
  `integration-test` stack, 2026-12-21, 5 of 5: `KnowledgeHybridSearchOverTwoIndexesTests.cs` in
  `products/ASC.AI/ASC.AI.Tests/Tests/KnowledgeSearchTests/` (`HybridSearch_PageNearerToTheQueryThanTheFile_ReturnsThePageThenTheFileInOneList`,
  `HybridSearch_FileNearerToTheQueryThanThePage_ReturnsTheFileThenThePageInOneList`,
  `HybridSearch_DocumentsOfAnotherRoomOrTenant_AreLeftOut`, `HybridSearch_WebsitesIndexMissing_ReturnsTheFilesHitsWithoutAnError`,
  `HybridSearch_FilesIndexMissing_ReturnsThePagesHitsWithoutAnError`). The indexes are created by `VectorStoreCollection`
  with the product's mapping, the query is sent by `VectorSearchView<KnowledgeChunk>` (20.2) with the parameters of
  `KnowledgeSearchEngine`; the lexical part matches no document, so the order is the kNN part's
- [x] 20.2 `VectorSearchView` (`VectorStore.GetSearchView`): a search-only view over several index names, one
  request with `ignore_unavailable`; the hybrid search moves there from `VectorStoreCollection`, which keeps the writes
  of one index; the read record `KnowledgeChunk` of both documents (nullable `FileId`, `Url`); `KnowledgeSearchEngine` queries
  both indexes; `KnowledgeSearchResult` `{ Title, Text, Url, FileId? }`, `Url ?? GetFileWebEditorUrl(FileId)`. Done
  2026-12-21 in `ffae4ec716`: `VectorSearchView.cs` (`HybridSearchAsync` moved from `VectorStoreCollection`, an empty
  list of names refused), `VectorStore.GetSearchView`, `KnowledgeChunk.cs`, `KnowledgeSearchEngine.SearchAsync`;
  `FileId` left out of the JSON when null (`JsonIgnore` `WhenWritingNull`); `SearchAsync` (kNN only) of
  `VectorStoreCollection` removed, it had no caller
- [x] 20.3 Description and prompt of `onlyoffice_knowledge_search`: documents and websites, one citation rule `[Title](url)`.
  Done 2026-12-21: `KnowledgeSearchToolFactory.cs` `Description` and `Prompt`, with a citation example of a document
  and of a website. No test reads the texts: CODE-ONLY
- [x] 20.4 A unit test of the hit mapping: a file's hit gets the editor link and its id, a page's hit its address and no id.
  Done 2026-12-21: `KnowledgeSearchToolAnswerTests.cs` (`ToolAnswer_FileHit_HasTheEditorLinkAndTheFileId`,
  `ToolAnswer_PageHit_HasTheAddressAndNoFileIdField`), the answer built through `AIFunctionFactory` as the tool builds
  it, 2 of 2. Not proven red
- [x] 20.5 Remove `KnowledgeWebsitesToolFactory`, `WebCrawlingAvailable` (`ToolContext`, `ResolvedToolContext`), the
  DAO count of websites per room if nothing else reads it, `KnowledgeWebsitesToolTests`, `KnowledgeWebsitesPromptTests`;
  in `common/ASC.AI.Chat` `webCrawlingAvailable` of `httpToolsAdapter.ts` and its tests (`httpToolsAdapter.test.ts`,
  `formAnalysisSubAgent.test.ts`); `--no-dependencies --no-incremental` builds of the touched projects show no new
  warning; the TS tests pass. Done 2026-12-21: removed `KnowledgeWebsitesToolFactory` with `KnowledgeWebsitesPage`,
  `WebCrawlingAvailable` of both contexts and of `ToolService.ResolveContext`,
  `AiProjectRoomDao.GetKnowledgeWebsitesCountsAsync` with its compiled query and `KnowledgeWebsitesCount` (the tool was
  its only reader), `KnowledgeWebsitesToolTests`, `KnowledgeWebsitesPromptTests`, `KnowledgeWebsitesTestBase` and the
  `BaseTest` members only they used, and the global usings left unused; in `common/ASC.AI.Chat` the flag, its two
  reads and the adapter's `webTools` argument, with the `new HttpToolsAdapter(false, false)` of
  `editorToolsController.ts` and the test of it. Builds of ASC.Files.Core, ASC.AI and ASC.AI.Tests: no warning but
  NU190x. vitest: the three changed files 208 of 208 passed; the whole suite 14 failed, the same 14 by name at
  1e6205a49a. ASC.AI.Tests: 50 failed, the same 50 by name at 1e6205a49a (51 there, the 51st in a removed test).
  Not proven red: a removal
- [x] 20.6 `openspec validate add-knowledge-base-websites --strict` and `openspec validate --specs`. Done 2026-12-21:
  the change valid, the specs 30 of 30

## 21. The title of a website

Depends on: 14, 15, 16. Added on 2026-12-22.

- [x] 21.1 Add the nullable `title` (`varchar(400)`, both provider sections) to `DbFilesKnowledgeWebsite`; delete
  `20261221074230_MigrationContext_Upgrade116` and generate it again with the `db-migrations` skill (design.md §11); it
  is `20261222161247_MigrationContext_Upgrade117` now, on top of the `Upgrade116` of `release/v4.1.0`
- [x] 21.2 `CompleteKnowledgeWebsiteVectorizationAsync` writes `Completed` and the page's title in one update;
  `ToKnowledgeWebsite` gives the address when there is no title; `KnowledgeWebsiteDto.Title`
- [x] 21.3 `title` in the payload of `update-knowledge-website`, in the notifier and the hub entry
- [x] 21.4 Tests: `KnowledgeWebsiteTitleTests` (the stored form of a title),
  `KnowledgeWebsiteVectorizationTests.cs::Title_StoredPageTitle_IsListed_AndTheAddressWithoutOne`, the title in the
  answer of the add, after a failed indexing and in the `update` event (`KnowledgeWebsiteIndexingEventsTests`,
  `SocketEventsTableTests`). Done 2026-12-22: `ASC.Files.Tests` `KnowledgeWebsites` 137 of 137 on a database the new
  migration created, `ASC.Core.Common.Tests` 3590 passed and 17 skipped, `ASC.Data.Backup.Core.Tests` 109 of 109. Not
  proven red. The write of a title by a completed indexing is CODE-ONLY
  (`KnowledgeWebsiteVectorizationTask.cs::EndAsync`): the portal of a test cannot index a page
- [x] 21.5 `AZ` sorts by the title, else by the address without its scheme: the generated column `sort_title` with its
  index in both provider sections, the migration generated again, now `20261222161247_MigrationContext_Upgrade117`
  (design.md §11); test
  `KnowledgeWebsiteListTests.cs::List_SortedByName_TitleElseAddressWithoutScheme` (passed 2026-12-22 on MySQL, not proven
  red; the PostgreSQL index was tried by hand only)
- [x] 21.6 `filterValue` matches the address or the title, in the list and in the listing of the room; tests
  `KnowledgeWebsiteListTests.cs::List_FilteredByTitle_MatchesTitleOrAddress`,
  `KnowledgeRoomListingFilterTests.cs::Listing_FilterValue_MatchesTheTitle` (passed 2026-12-22, not proven red)

## 22. Web search off

Depends on: 17, 18, 19. Added on 2026-12-22 (design.md §12).

- [x] 22.1 `WebSearchReader` in `ASC.AI.Integration` (`ReadAsync`, `IsEnabledAsync`), asked by `WebSearchStorageService`
  and by `AiAccessibility.IsWebSearchEnabledAsync`
- [x] 22.2 `FilesSecurityActions.CreateWebsite` in the `security` of folders and `FileSecurity.CanCreateWebsiteAsync`,
  asked by the add, the retry and the flag of a website; the delete keeps `CanCreateAsync`
- [x] 22.3 `change-ai-config` when `AISearch` is switched and when a web-search configuration is stored or cleared
- [x] 22.4 The remarks and response texts of `addKnowledgeWebsite` and `retryKnowledgeWebsitesVectorization`, the summary
  of `KnowledgeWebsiteDto.Security`
- [x] 22.5 Integration tests: web search stored for the existing website tests, the scenarios of "A room tells whether a
  website may be added", "Clients are told when web search or vectorization is switched" (web search) and the new
  scenarios of the add, the delete, the retry and the flag
- [x] 22.6 `change-ai-config` when the vectorization settings are changed, through `AiConfigNotifier`, which
  `WebSearchStorageService` uses too; test
  `SettingsVectorizationEventsTests.cs::ResetVectorization_TellsTheClientsOfThePortal`

## 23. Fixes after the groups above

Depends on: 1-22. Added on 2026-12-23. "Not proven" names what no test shows.

- [x] 23.1 The chunks of a deleted website go in the background (`5f1e2178c4`, design.md §9): the API and the delete of a
  room publish `KnowledgeWebsiteVectorsDeletionIntegrationEvent`, `KnowledgeWebsiteVectorsDeletionProcessingService`
  deletes the chunks and then the row, the sweep publishes the event again; an OpenSearch that cannot be reached is a
  failure. Replaces the deletes of 13.3, 16.3 and 16.4, `DeleteByRoomsAsync` and the removal of marked rows by rooms
  of 16.2. Tests: `KnowledgeWebsiteVectorsDeletionTests`, `KnowledgeWebsiteVectorsTests`, `OrphanVectorsSweepTests`,
  `KnowledgeWebsiteChunksDeleteTests`
- [x] 23.2 `Completed` and `Failed` are written only over `InProgress`, a run for a website that is not `InProgress` ends at
  once, `Completed` is written before the heartbeat is released (`5f1e2178c4`, design.md §8, §10). Replaces the order of
  17.2 for `Completed`. Tests: `KnowledgeWebsiteOutcomeTests`, `KnowledgeWebsiteVectorizationTaskNotStartedTests`,
  `KnowledgeWebsiteVectorizationTaskEndTests`. Not proven: the answer of the API after a failed publish
- [x] 23.3 A bulk write with refused items throws, for files too (`fba56e134e`, design.md §8). Tests:
  `VectorStoreCollectionUpsertTests`
- [x] 23.4 The chunks of a website get the title of its row (`8008f0f0b7`, design.md §11). The choice of the title:
  `KnowledgeWebsitePageTests` (26.7). Not proven: that the row and the chunks get it
  (`KnowledgeWebsiteVectorizationTask.cs::IndexPageAsync`)
- [x] 23.5 A restored website is `Failed` (`6db84ada48`, design.md §6). Test:
  `FilesModuleSpecificsTests.cs::TryPrepareRow_FilesKnowledgeWebsite_BecomesFailed`. Not proven: the step of a full dump
  (`RestorePortalTask.cs::FailKnowledgeWebsitesAsync`)
- [x] 23.6 `update-folder` of the room after an add and a delete; the readers of a retry computed once for the moved
  websites and once for those not queued (`5adc55a45b`, design.md §4, §10). Tests:
  `KnowledgeWebsiteIndexingEventsTests.cs::Add_Website_SendsUpdateFolderOfTheRoomToTheSection`,
  `Delete_FailedWebsite_SendsUpdateFolderOfTheRoomToTheSection`, written, their run is 23.11. Not proven: the number of
  computations
- [x] 23.7 `AiConfigNotifier` in `ASC.Core.Common`, asked by `PaymentHelper` too (`409928e960`, design.md §12); replaces its
  place in 22.6. Test: `AiConfigNotifierTests`. Not proven: the call in `PaymentHelper`
- [x] 23.8 A website added while its room is deleted: the room is read again after the insert (`3d1128de4a`, design.md §3).
  Tests: `KnowledgeWebsiteAddReleaseTests` (26.6). A window stays (design.md, Risks)
- [x] 23.9 The logs of the background delete and of the sweep, for websites and files (`ffa828de12`, `c999bb5231`, design.md
  §9 "The log"). Tests: `KnowledgeWebsiteVectorsDeletionTests`, `OrphanVectorsSweepTests`,
  `VectorsDeletionProcessingServiceTests`
- [x] 23.10 The charges of a Knowledge room have the source type `KnowledgeBase` (`304e30b655`, `926307987e`, design.md §13).
  Tests: `EmbeddingSourceTests`, `WalletServiceDescriptionTests`, `docspaceFilesApi.upstream.test.ts`. Not proven: the
  request to the gateway and the recorded charge
- [ ] 23.11 Run the integration suites on the final code: the `KnowledgeWebsites` namespace, `RoomsFolderPaginationTests` and
  the `03_Rooms/Listing` tests of `ASC.Files.Tests`, and the suites of the other products the branch changed. The
  `KnowledgeWebsites` namespace passed with the code of group 26, 194 of 194; the rest is not run
- [ ] 23.12 At archive, the `verification.md` rows of "Chunks of a failed indexing" and the scenarios group 23 added, by the tests above; what "Not proven" names as CODE-ONLY

## 24. The number of websites of a room

Depends on: 15. Added on 2026-12-23.

- [x] 24.1 `websitesCount` of a Knowledge room: `COUNT(*)` in `KnowledgeWebsitesVectorizationStatusesAsync`, summed per room in
  `AggregateVectorizationStatuses`, no query of its own. `EXPLAIN ANALYZE` with and without the count on MySQL 9.7 and
  PostgreSQL 18, 200 000 rows: the same index and the same rows read for one room, for 50 rooms and for a room of 20 000 websites
- [x] 24.2 `KnowledgeRoomWebsitesCountTests` 7 of 7, `AiHubRoomsInfoProviderTests` 25 of 25. Not proven red
- [ ] 24.3 At archive, the `verification.md` rows of "Number of websites of a Knowledge room"

## 25. The websites of a duplicated room

Depends on: 22-24. Added on 2026-12-23 (design.md §14).

- [x] 25.1 `KnowledgeWebsiteManager`: the store and the queueing of a website moved out of `AiHubService`, used by the add, the
  retry and `CopyAsync`, which `FileMoveCopyOperation` calls; `AiProjectRoomDao.CopyKnowledgeWebsitesAsync` stores the
  copies in one transaction
- [x] 25.2 The remarks of `duplicateBatchItems`, the texts of `KnowledgeWebsiteDto`
- [x] 25.3 `KnowledgeWebsiteDuplicateTests`, 4 tests. Done 2026-12-23: green with the classes of the add, the retry, the history
  and the indexing events and with `RoomDuplicateTests`, 59 of 59. Three were seen red without the call in
  `FileMoveCopyOperation`; the fourth is 25.5
- [ ] 25.4 At archive, the `verification.md` rows of "Websites of a duplicated Knowledge room"; CODE-ONLY: websites that
  cannot be stored, a cancellation, a room deleted during the copy
- [ ] 25.5 See `KnowledgeWebsiteDuplicateTests.cs::Duplicate_ManyWebsites_KeepsTheirOrder` red without the order of
  `AiProjectRoomDao.cs::CopyKnowledgeWebsitesAsync`. Not done: left to the `prove-red.sh` run of 26.12

## 26. Fixes of the review of `6ac2cfb60f`

Depends on: 1-25. R and Q are the numbers of the review. "Red" means that the tests were run without the fixes of the
group and failed; the others were green without them too, or were written for code that did not change. Results with
the fixes: the 10 classes of the group in `ASC.Core.Common.Tests` 64 of 64 (16 red without), the `KnowledgeWebsites`
namespace of `ASC.Files.Tests` 194 of 194 (6 red without), the 7 vitest files of 26.1 and 26.2 462 of 462.

- [x] 26.1 R4: the text of a failed web-search request, which may quote the key, stays out of the logs of the AI chat service's
  routes, and a key no HTTP header can carry is refused with 400 (`2904b37ce6`). Red: the tests of `headerSafeKeyError`,
  of `failureForLog` and of the key in `webSearchController.test.ts`, `webSearchPassthrough.test.ts` and
  `routes.internalCrawl.test.ts`
- [x] 26.2 R3, R6: `searchProviderFetch` bounds the reading of the provider's answer and ends with the caller (`3689db73e1`,
  design.md §7). Tests: `searchProvider.test.ts` (without the fix it does not import), and
  `webSearchEngine.crawl.test.ts` for the library's timeout and second try (green without the fix)
- [x] 26.3 R2, R17: the indexing publishes when it starts and after the page is read (`30c93432c2`, design.md Risks). Red:
  `KnowledgeWebsiteVectorizationTaskIndexTests.cs::RunJob_WaitedInTheQueueForAlmostTheLease_IndexesWithAFullOne`,
  `IndexPage_ReadingThePageTookAlmostTheLease_EmbedsWithAFullOne`. Green without it: `KnowledgeWebsiteVectorizationQueueTests`
- [x] 26.4 R10: a failed run leaves the website to another run (`7b277d2b7e`, design.md §10); replaces the order of 17.2 for
  `Failed`. Red: `KnowledgeWebsiteVectorizationTaskEndTests.cs::Failed_AnotherRunHoldsTheHeartBeat_LeavesTheWebsiteToIt`,
  `Failed_AnotherRunIndexedTheWebsiteMeanwhile_KeepsItsChunksAndStatus`,
  `Failed_WhoHoldsTheHeartBeatIsNotKnown_IsWrittenAndKeepsTheChunks`. A run without its heartbeat that goes on is not
  stopped (design.md Risks)
- [x] 26.5 R11: the index is checked and the earlier chunks are deleted before the page is read (`9040202cb0`, design.md §8).
  Red: the four `IndexPage_OpenSearch…` tests of `KnowledgeWebsiteVectorizationTaskIndexTests`
- [x] 26.6 R13: a website whose room cannot be read after the insert is marked deleted (`fdefbbbec0`, design.md §3). Red:
  three of the four `KnowledgeWebsiteAddReleaseTests`; `Add_TheRoomIsGone_ReleasesTheWebsiteAndFindsNoRoom` was green
- [x] 26.7 R5: the decisions of `IndexAsync` are functions (`22d8d70a98`): `KnowledgeWebsitePage.From`, `DemandAiEnabled`,
  `GetSource`. Tests: `KnowledgeWebsitePageTests`, written with the refactoring, no red run
- [x] 26.8 R12: the vectorization of a file releases its heartbeat when a step of its end fails (`27ea838a05`). Red:
  the two `RunJob_…` tests of `VectorizationTaskEndTests` for the delete of the chunks and for the publication
- [x] 26.9 R16: tests of code that did not change: `KnowledgeWebsiteRetryOnceTests`,
  `KnowledgeWebsiteRetryTests.cs::Retry_SameIdTwice_ListsAndQueuesTheWebsiteOnce`, `KnowledgeWebsiteVectorsTests`,
  `KnowledgeSearchEngineTests`, `KnowledgeRoomSearchFolderTests`. No red run
- [x] 26.10 R9, R18, R7: `null` in `websiteIds` answers 400 (`6f8fbc3f26`; red: `KnowledgeWebsiteNullBodyTests` for
  `{"websiteIds": null}`); the text of `filterValue` (`198f74216e`); the fields of the AI rooms read once per list in the
  room groups, the room quota calls and the subfolders (`5ae0738a3a`; `KnowledgeRoomsInListsTests` and
  `AiHubRoomsInfoProviderQueriesTests`, green without it)
- [x] 26.11 Q3, Q4: the websites of a removed or reassigned user get a new creator (`c29e133147`, `5823be359d`, design.md §1;
  red: the four `KnowledgeWebsiteUserDataTests`), and an add moves the last change of the room (`f792bcf198`, design.md §3;
  red: `KnowledgeWebsiteRoomModifiedTests.cs::Add_ByAContentCreator_MovesTheLastChangeOfTheRoomToThem`)
- [ ] 26.12 The common run: `prove-red.sh --each --mutate` over the values a caller depends on (the lease of 10 minutes, the
  15 s and 250 ms of the library, the 10 MiB, the limit of the page's text) and over the tests above that were never
  red, and the suites of 23.11. Not done: the branch owner allowed no test run in the step that wrote these texts
- [ ] 26.13 At archive, the `verification.md` rows of "Adding a website changes the Knowledge room", "Websites of a user
  whose data is removed or reassigned", "The search index is asked before the page is read" and "A failed indexing
  leaves the website to another one", by the tests above

## 27. Fixes of the re-check of `cca0597ae4`

R7, R10, R24, R25 and R26 of the re-check of 2026-12-25; its other findings were left as they are (decided by the
branch owner, 2026-12-25).

- [x] 27.1 R7: the lists of folders outside a folder's content read what a room needs once: `FolderDtoHelper.GetListAsync`
  and `ApiControllerBase.cs::GetFileEntryWrappersAsync` (`changeFileOwner`, the check of a move or copy, the path of a
  folder, the new items, the folders of a file operation) take the counts of linked projects, the AI summaries, the
  Knowledge room data and the caller's access records from one `FolderDtoHelper.ReadListDataAsync`. Pinned:
  `FolderListDataTests` (which entries need the caller's records). Not proven: no test counts the queries of these
  lists
- [x] 27.2 R7: `RetryVectorizationAsync` moves the listed websites in one transaction of two writes
  (`AiProjectRoomDao.cs::RequeueKnowledgeWebsitesAsync`, design.md §10 "The move"); `KnowledgeWebsiteRetryOnceTests`,
  RED as expected with the change taken out. The row lock is CODE-ONLY
- [x] 27.3 R10: a run asks `IHeartBeat.IsHeldAsync` before it writes `Completed` and ends as a failed one when it does
  not hold the heartbeat or cannot learn it (`KnowledgeWebsiteVectorizationTask.cs::HoldsAsync`, design.md §8 and
  Risks, which names the window left); `KnowledgeWebsiteVectorizationTaskEndTests`, RED as expected with the change
  taken out (with 27.2: 7 of 18 failed without the two changes, 18 of 18 passed with them); the in-memory heartbeat
  by `HeartBeatOwnershipTests`. Not proven: `RedisHeartBeat.IsHeldAsync` against a Redis
- [x] 27.4 R24: an answer of the provider above 10 MiB costs one request and answers 502
  (`routes.internalCrawl.test.ts`, red before: 2 requests); what the library tries again is pinned by
  `webSearchEngine.crawl.test.ts` (design.md §7)
- [x] 27.5 R25: the line breaks at the end of a key are cut in one pass (`narrow.ts` `withoutTrailingLineBreaks`;
  `narrow.test.ts`, and `webSearchController.test.ts` with 49 000 line breaks before a letter, red before)
- [x] 27.6 R26: a refused key answers 400 `{ success: false, error: { field: "key", message, code: "invalid" } }` on
  `testConnection`, `configure` and `setActiveConfig` (`webSearchController.test.ts`, red before; the 400 of the two
  routes added to `aichat_2.0.json`). `yarn check` green, 2026-12-25
- [ ] 27.7 The suites of ASC.Files, ASC.AI and ASC.Web.Api over this group. Not run

## Workflow follow-up

- Tell the web client team `security.CreateWebsite` of a Knowledge room (`Create` true with it false: web search is off)
  and that `s:change-ai-config` is also sent when web search or vectorization is switched, after which it reads
  `security` again.

- Tell the web client team `title` of a website, always filled, in the API and in the `update` command of
  `s:modify-knowledge-website`: the client shows it instead of a name it makes from `url`.
- Tell the web client team which event to subscribe to (`s:modify-knowledge-website`, room `{tenant}-DIR-{roomId}`) and that `count` and `total` of a Knowledge room include websites.
- Tell the web client team the two new history actions (`KnowledgeWebsiteAdded`, `KnowledgeWebsiteDeleted` in `action.id` and `action.key`) and their `data` (`id`, `url`); the history refresh comes through `update-history` as for other actions.
- Offer the `review-branch` hand-over check when the branch is finished.
- Archive the change after the review requirements are satisfied.
- Tell the web client team `security.Vectorization` of a website and the route of
  `retryKnowledgeWebsitesVectorization`, which it offers.
- Tell the web client team the source type `KnowledgeBase` of the charges, and that a restored website is `Failed`.
- Before the release: check that the ONLYOFFICE gateway keeps the `source_*` keys of an embedding request; if it drops
  them, those charges have no source.
- Tell the web client team the `update` command of `s:modify-knowledge-website` (`vectorizationStatus` in the
  payload), `vectorizationStatus` of a website, and that a Knowledge room's `vectorizationStatus` counts its websites.
- Later change: the chunks of a removed tenant (design.md §9, Risks).
- Tell the web client team `retryKnowledgeWebsitesVectorization` (`POST files/rooms/{id}/websites/vectorization`,
  body `{ websiteIds }`, 1 to 100 ids), which replaces the single-website route: it skips a listed website that may
  not be indexed again and answers every listed website in its state after the call.
- Separate fix: the cleanups of `FolderDao.DeleteFolderAsync` and `FileDao.SetVectorizationStatusAsync` run on a
  context other than the one their transaction is opened on.
