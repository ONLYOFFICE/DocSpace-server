# Design

## Context

See proposal.md for the motivation. The parts of today's server the design builds on:

- **Listing.** `EntryManager.GetEntriesAsync`, branch of an internal folder (not the VDR-with-index one), pages
  two parts in a row: folders with `offset = from, take = count`, then files with
  `take = count - folders.Count` and `offset = folders.Count > 0 ? 0 : from - foldersTotal`; `total` is the sum
  of both counts. `FileDao.GetFilesAsync` reads nothing for `count == 0`. A Knowledge room takes the same branch
  (its files are read with the parent type `KnowledgeRoom`).
- **Knowledge rooms** (`ai-agents`, "The AI rooms section", "Prerequisites and settings of the AI rooms"):
  rooms of the AI rooms section, created only while vectorization is on, deleted outright, never archived. A
  file in one allows only Read, Download, Delete, Vectorization, Copy and AskAi ("Vectorization of knowledge",
  scenario "Rights on a Knowledge room's files"); creating in the room is refused while vectorization is off.
- **Per-type routes of the section** live in `AiHubController` over `AiHubService` (`sources`, `skills`,
  `projects`, `model`): any id that is not a room of the right type answers 404 ("Listing the projects that use
  a room"), a caller who may not read the room 403, AI off 403, `count` 1-100 (100 by default) and
  `startIndex` 0 or more, other values 400.
- **Chat knowledge** ("Searching knowledge in a chat"): the AI chat service (Node) sends a tool context
  (`FolderId`, `KnowledgeRoomIds`, ...) to the server, whose `IAiToolFactory` implementations return a
  `ToolBundle` (a prompt part and tools). `KnowledgeSearchToolFactory` resolves the connected rooms, keeps the
  readable ones and is offered only while vectorization is on.
- **Room groups** (`files_roomgroup`) are the precedent for a table owned by a room: `internal_room_id`
  with a cascading foreign key to `files_folder`, and a separate string column for third-party rooms.

## Goals / Non-Goals

**Goals:**

- Websites of a Knowledge room: add, list, delete, with the rights of the room's files.
- The listing of a Knowledge room shows them above the files without making any other listing slower or
  different.
- The knowledge search of a chat round finds the indexed pages of its Knowledge rooms' websites together with
  their files (§5, revised 2026-12-21).
- Adding and deleting a website appear in the room history and in its report, with the address.
- The page of each website is indexed into the vector store, one task per website, with its state on the website
  and on the room (§8).
- A website whose indexing failed, or whose task stopped with its process, is indexed again on request, and each
  website tells the caller whether it may be (§10, decided 2026-12-21; until then it had to be deleted and added
  again).

**Non-Goals:**

- A description or a preview of a website, and a title somebody types in (a product decision). The page's own
  title was a non-goal too until 2026-12-22 (§11).
- Ranking files and pages in the server: OpenSearch orders the one list (§5).
- Hits split by source, or a filter by source: no caller needs one (decided 2026-12-21).
- Websites in an agent's Knowledge folder, in any room type other than Knowledge, or in a third-party room.
- A filter value that lists websites only (`FilterType`); added later if the product asks for it, refused
  outside a Knowledge room.

## Decisions

### 1. Storage: own table, deleted with the room

`files_knowledge_website`: `id` (auto), `tenant_id` (FK to the tenant, `ON DELETE CASCADE`), `room_id` (no foreign
key, revised 2026-12-20), `url` (up to 2 048 characters), `url_hash`, `title` (up to 400 characters, null until a
page with a title is indexed, §11), `sort_title` (stored generated column, the name `AZ` sorts by, §11), `create_by`, `create_on`,
`vectorization_status` (`VectorizationStatus`, not null, §8), `deleted_on` (null until the website is deleted, §9),
`active_url_hash` (stored generated column, `url_hash` while `deleted_on` is null, else null; revised 2026-12-21);
unique `(tenant_id, room_id, active_url_hash)`, index `(tenant_id, room_id, create_on)`, index `idx_knowledge_website_sort_title` (§11), index `deleted_on` (`idx_knowledge_website_deleted`: PostgreSQL names indexes per schema).

- **Why a table, not a kind of file.** A file row brings storage, versions, vectorization status, quota and
  every file code path; a website has none of that.
- **Why no cascade on the room (revised 2026-12-20).** The first version had `ON DELETE CASCADE` on `room_id`. Rows the
  database deletes on its own are seen by no code, so the chunks of their pages (§8) could neither be deleted nor marked
  for a later sweep. `FolderDao.DeleteFolderAsync` marks the websites of every room of the deleted subtree as deleted
  (§9) in its transaction, next to `DeleteAiProjectRoomsByRoomAsync`, on the context the transaction is opened on (the
  other cleanups of that method run on a second context, outside the transaction: an existing defect, not fixed here);
  their chunks go in the background after the commit (§9). A restrict key would not do either: the soft deletion of §9
  keeps marked rows, which would then stop the room's deletion. The tenant key keeps its cascade: removing a tenant row
  removes its websites; their chunks stay (§8). To check during implementation: the backup still restores the table
  after `files_folder` without the foreign key (the declared relation of §6 orders it).
- **Third party later.** A third-party Knowledge room would get a nullable string column and a nullable
  foreign key, as `files_roomgroup` has; nothing is added now.
- **Unique address.** The address is stored as sent, trimmed; a second add of the same string answers 409.
  No normalization (case of the host, a trailing slash): two spellings are two websites. The key holds among the
  websites that are not deleted (revised 2026-12-21): a deleted row stays until the sweep of §9, and the same
  address can be added again meanwhile. MySQL does not compare nulls in a unique index, so `active_url_hash`, null
  for a deleted row, leaves that row out of the key; the PostgreSQL section has the same key as a filtered index
  (`deleted_on is null`) instead of the generated column. Not a check in the application under a lock: the insert
  and its duplicate-key catch stay the one place that decides, for every writer, without a lock service to fail.
- **The creator of a removed user (added 2026-12-25).** `create_by` is moved like the author of a file. `startRemove` gives
  the websites of the user to the owner of each room, in one update joined to `files_folder`, after the rooms of the user
  have got their new owner; `startReassign` gives them to the recipient (`KnowledgeWebsiteUserDataTests`). A row marked
  deleted keeps its creator (for `startRemove`
  `KnowledgeWebsiteUserDataTests.cs::RemoveUserData_WebsiteMarkedDeleted_IsLeftToTheSweep`, for `startReassign`
  CODE-ONLY), and so does one whose room no longer exists (CODE-ONLY).
- **Why a hash in the key.** `url` cannot be in a unique index: 2 048 characters exceed the key limit of
  MySQL (3 072 bytes) and of a PostgreSQL btree entry (about 2 704 bytes), and the MySQL collation would
  compare without case. `url_hash` is the SHA-256 of the stored address (its UTF-8 bytes) in lowercase hex,
  `char(64)`, computed by the server on insert; it serves only the unique key. The text filter
  reads `url` and `title` within the rows of one room, without an index of its own.

### 2. Listing: a third part in front of the paged list, Knowledge rooms only

In the internal-folder branch, when the room is a Knowledge room, the page is built from three parts with the
existing arithmetic extended by one step:

```
websites  offset = from                                  take = count
folders   offset = websites.Count > 0 ? 0 : from - websitesTotal   take = count - websites.Count
files     offset = (websites.Count + folders.Count) > 0 ? 0 : from - websitesTotal - foldersTotal
          take   = count - websites.Count - folders.Count
total = websitesTotal + foldersTotal + filesTotal
```

- The websites are counted only when the page does not show where they end: a page that starts past them
  (`websites.Count == 0`, `from > 0`) or is filled by them (`websites.Count == count`). A page that holds fewer
  than it asked for, or none from `from = 0`, gives `websitesTotal = from + websites.Count` without a query. A
  `count` of 0 reads no website and counts them; a negative `count` (an internal caller without paging) reads all
  of them from `from` on. A Knowledge room has no folders; the folder query stays and returns nothing.
- Every other folder, room and section keeps its code path; the new part is behind the room type check.
- **Filters.** `filterType` other than `None` and `ByUser` leaves the websites part empty and uncounted. `filterValue`
  (with or without `withSubFolders`, the room is flat) matches a substring of the address or of the title (§11), case-insensitive,
  in SQL. `subjectId`/`excludeSubject` filters websites by creator like files: a group (`ByUser` with a group id, the
  only way the listing reads a subject as a group) keeps the websites of its members and ignores `excludeSubject`,
  as the file query does. `extension` and the metadata filter
  leave websites out (they select files by type or by their values). `searchInContent` does not touch websites: it
  only widens the text search of files to their content, and `getFolderByFolderId` always passes it as true, so
  leaving websites out on it would leave them out of every listing (decided 2026-12-14). `applyFilterOption`
  does not change the websites part either.
- **Sort.** The websites part is sorted by its own column for the sort the listing resolves for its files (the
  `sortBy` sent, else the account's stored order; `CustomOrder` without a stored order read as `AZ`): `AZ` by
  title (§11), `Author` by creator, `DateAndTime` and `DateAndTimeCreation` by creation time; every other value by
  creation time. Ties by id. The order of the files does not change. So without `sortBy` the websites of the
  listing can come in another order than those of `getKnowledgeWebsites`, which puts the newest first.
- **DTO.** `FolderContentDto.Websites` (list of `KnowledgeWebsiteDto`: `id`, `url`, `title` (§11), `createdBy` as an
  employee, `created`, `vectorizationStatus` (§8), `security` (§10)), set for a Knowledge room (empty when none),
  absent (null) elsewhere. `Count` and `Total` and their descriptions now include websites. The room itself carries
  `websitesCount`, the number of its websites whatever the filter or the page (`KnowledgeRoomWebsitesCountTests`), read
  with the room's state (§8).
- **Alternative rejected: the client pages two lists.** No server change in the listing, but every client
  merges two paged sources, keeps two totals and two offsets, and the selection and counters get it wrong.

### 3. API: `files/rooms/{id}/websites` in `AiHubController`

`getKnowledgeWebsites` (GET, `count`, `startIndex`, `sortBy`, `sortOrder`, `filterValue`),
`addKnowledgeWebsite` (POST, body `{ url }`, answers the new website), `deleteKnowledgeWebsite`
(DELETE `{id}/websites/{websiteId}`) and `retryKnowledgeWebsitesVectorization` (POST
`{id}/websites/vectorization`, body `{ websiteIds }`, §10). Same section conventions as `getRoomProjects`: 404 for an id that is not a
Knowledge room, 403 without the right, 403 while AI is off, `count` 1-100 (100 by default), `startIndex` 0 or
more.

- **Route.** `files/rooms/{id}/links` is taken by the external links of a room; `files/rooms/{id}/knowledgeBase`
  already means "make a knowledge base out of room `{id}`", so a `knowledgeBase/websites` segment would read as
  the websites of the source room. The section precedent is a plain noun under the room.
- **Rights**, decided on the stored room, through `FileSecurity`: read the room to list; add with the room's
  `CreateWebsite` right (§12: the Create right of files, refused while vectorization is off, and web search on);
  delete: whoever may delete any file of the room (Room manager, owner, DocSpace admin
  with a share), or the creator of the website while they hold the Create right, as the creator of a file does.
- **Validation.** Absolute URI, scheme `http` or `https`, a host, no user name, no whitespace or control
  character inside, at most 2 048 characters after trimming; otherwise 400. The address is stored as sent, so
  what is refused here never reaches a reader, a client link or the chat. Then the host is checked through DNS; no request to the
  address is made.
- **DNS check.** After the room, the right and the form are checked and before the insert, the host goes through
  `IUrlValidator.ValidateAsync` with `RequireHttps` off: the check of user-supplied addresses that webhooks and
  People use, with its blacklist (`webhooks:blacklist`) and its 3 s DNS timeout. A host that does not exist and a
  blocked address (an IP literal or any resolved address) answer 400 with one text, so the route does not tell an
  internal name from a missing one. Any other DNS failure, the timeout included, is an unknown answer: it
  answers 400 with the same text, and nothing is stored. The check follows
  the right, so a caller without it cannot use the route to resolve names. A duplicate is found by the insert, so
  adding a stored address again resolves it again.
  - `UrlValidator` reports every DNS failure as `Transient` today. It gains a check for a host that does not
    exist (`SocketError.HostNotFound`, `SocketError.NoData`, an empty answer), decided by a pure function over
    the resolver's exception. `Transient` stays true for it, so webhooks keep retrying such a host and People
    keep refusing it. The validator logs such a host as a warning and other DNS failures as errors, as today;
    the service adds no log of its own.
  - Why an unknown answer is not stored (decided 2026-12-22, it was stored before): a resolver may need longer than
    3 s to say that a name does not exist, so such names were stored. Measured on a Windows machine with one of its
    DNS servers not answering: about 11 s for each of six missing names, under 0.1 s for two existing ones.
  - Why one text for all of them (decided 2026-12-23, an unknown answer had a text that asked to try again later): a
    missing name often ends in the timeout (the measurement above), so that text told the user to repeat an add that
    cannot succeed. The one text asks to check the address and that the site is publicly accessible; the log still
    tells the cases apart.
  - The validator resolves the host in its ASCII form (`Uri.IdnHost`, decided 2026-12-20). It passed `Uri.Host`,
    which keeps an internationalized name in Unicode: Windows resolves such a name, Linux answers that it does not
    exist (checked by hand with `пример.рф`), so every such website would have been refused. Webhooks and People
    resolve such hosts on Linux from then on as well.
  - Why DNS only, not a request (decided 2026-12-20): a `HEAD` through `pinnedHttpClient` would be as safe as
    the webhook probe, but many sites refuse requests from servers (403, 405). A non-2xx answer then could not
    refuse the add, so the probe would add little to DNS, while costing up to 10 s per call and making the tests
    depend on the Internet. The page is read later by the portal's web-search provider, outside the server.
  - Why `http` stays allowed (decided 2026-12-20): the server makes no request to the address, and pages served
    over `http` only still exist.
- **The room deleted meanwhile.** The DNS check gives a deletion of the room time to end, so the add reads the room again
  after the insert; when it is gone, the row is marked deleted (§9) and the answer is 404, with no audit record, event
  or indexing. When the room cannot be read, the row is marked deleted too and the call fails with that failure. A mark
  that fails is logged and does not replace the first failure (`KnowledgeWebsiteAddReleaseTests`). A window stays
  (Risks).
- **The room's last change (added 2026-12-25).** An add moves the date and the author of the last change of the room and
  of the folders above it, as saving a file in the room does, in the transaction of the insert. An add answered 409 and
  a delete leave them (`KnowledgeWebsiteRoomModifiedTests`; the folders above the room are CODE-ONLY).
- **Audit.** New `MessageAction` values for add and delete, written after the change. The event's description is
  the room title, the website id and the address; the audit text uses the first two, so the portal audit trail
  shows the id, not the address (decided 2026-12-17).
- **Room history.** Both actions are tracked actions of the room history (decided 2026-12-17, the first draft
  left the history out): the event references the room, so `getFolderHistory` lists it and `update-history`
  reaches the room's open history. The entry's `data` is `{ id, url }`, read from the event, so a deleted
  website keeps its address there. One user's adds (or deletes) in one room within one minute of the clock fold
  into one entry with `related`, as uploads do.
- **History report.** `createReportFolderHistory` writes the action text of these two actions with the address
  ("Website {url} added to knowledge base {title}") instead of the audit text: whoever exports the history of the
  room reads the room and sees its addresses anyway. The portal audit trail and its report keep the id.
- **No webhook.** The webhook triggers describe files, folders and rooms; none is added.

### 4. Socket: a new event, not `s:modify-folder`

`SocketManager.CreateKnowledgeWebsiteAsync` / `DeleteKnowledgeWebsiteAsync` send `create-knowledge-website` and
`delete-knowledge-website` for the readers of the room (`WhoCanRead`), after the commit, awaited, best effort. The
hub entries of these methods in `common/ASC.Socket.Server/DocSpaceEvents.cs` emit `s:modify-knowledge-website`
`{ cmd: "create" | "delete", id, roomId }` to `{tenant}-DIR-{roomId}-{userId}` of each reader, and nothing without
readers; `SocketEventsTableTests` has a case for each. The payload is the ids of the website and the room for both,
so a client reads the website through `getKnowledgeWebsites`. The entries were first a route and an emit of the Node
service `common/ASC.Socket.IO`; they moved to the hub on 2026-12-20, when the base removed that service.

- **Why not `s:modify-folder` with a new `type`.** The web client chooses the list by
  `opt.type === "file" ? files : folders`; a website would be taken for a folder, and with ids from its own
  sequence an old client would remove or replace the folder that has the same id.
- **Why not `update-folder` of the room alone.** It refreshes the room's own card, not the list. It is sent as well, to
  the readers of the AI rooms section, after an add, a delete and each change of the state of an indexing, because the
  card shows the room's `vectorizationStatus`.
- The room's deletion already notifies its readers; websites deleted with their room send no event.
- **`update` when the state of the indexing changes (§8).** It is sent when the indexing ends, is queued again (§10)
  or could not be queued. `SocketManager.UpdateKnowledgeWebsiteAsync` sends `update-knowledge-website`, which its hub
  entry emits as `s:modify-knowledge-website` `{ cmd: "update", id, roomId, vectorizationStatus, title }`, to the same
  rooms. Unlike create and delete, the state and the title (§11) go in the payload: only they change, and the API has
  no read of one website, so a client would re-read a page of `getKnowledgeWebsites` for every website that ends, for
  every open client of the room. Both are the same for every reader. No event when the website was deleted meanwhile.

### 5. AI: the knowledge search reads the websites' pages (revised 2026-12-21)

From 2026-12-15 to 2026-12-21 a round got the websites through a tool of their own, `onlyoffice_knowledge_websites`,
which listed the addresses of a room page by page and was offered only when the AI chat service said that the
round could open pages (`WebCrawlingAvailable` of the tool context); the model then opened them with
`web_crawling`. Once the pages were indexed (§8), the knowledge search reads them instead, and one tool answers for
files and websites. The feature has not been released, so that tool, the flag, the DAO count of websites per room it
used (when nothing else reads it) and the two requirements of the tool ("No websites without the web crawling tool", "The websites tool") are
removed without a transition.

- **One query.** `KnowledgeSearchEngine` sends its hybrid query (BM25 over `Title` and `TextEmbedding`, kNN over
  `Embedding`, filter `TenantId` and `RoomId` in the round's rooms) to `files_embeddings` and
  `knowledge_website_embeddings` in one request, through the `vector-hybrid-rrf` pipeline. Each sub-query gives
  one list across both indexes, and RRF merges the two lists by rank; the kNN distances of the two indexes compare,
  because both hold vectors of the same model and dimension under the same mapping (§8). So the server ranks
  nothing: `Top` stays 5 over the merged list and `K` 100, as for files alone.
- **The prototype.** That OpenSearch runs this hybrid query and pipeline over two indexes whose documents have
  different fields is the library behaviour the design rests on; the characterization test of tasks.md 20.1 settles
  it first. If it does not hold, the fallback is two queries and two lists in the result, without a common order.
- **A missing index.** `knowledge_website_embeddings` exists only once a website has been indexed, and
  `files_embeddings` once a file has: the request sets `ignore_unavailable`, so a missing index gives no hits
  instead of an error.
- **The hit.** One search record holds the fields of both documents, `FileId` and `Url` nullable. The result is
  `{ title, text, url, fileId? }`: `url` is the website's address, or the file's editor link
  (`FilesLinkUtility.GetFileWebEditorUrl`) when there is none; `fileId` only for a file, a page's hit has no such field; no score
  and no source field. The index name of a hit (`_index`) is not read: the link is the only thing that differs, and the record
  decides it by the field a page's document always has.
- **The prompt.** The tool's description and rules speak of documents and websites; one citation rule,
  `[Title](url)`, for both.
- **When.** Under the conditions of the search: vectorization on, not for the form-analysis sub-agent. Whether the
  round can open pages does not matter. An agent's Knowledge folder holds no website, so the search of an agent
  does not change. With vectorization off the round gets nothing of the websites, as of the files.
- **No check of the hits against the database**, as for files. A deleted website is found until its chunks are removed
  in the background (§9), and chunks a failed indexing could not delete are found until the website is indexed again
  or deleted (§8). A website being indexed again is found with only the chunks its task has written so far, since the
  task deletes the earlier ones first (§8). A file has the same windows.

### 6. Backup

The table is declared for backup and restore per `.claude/rules/backup-tables.md`, with `room_id` mapped to the
restored folder ids and `create_by` to the users. A deleted website (§9) is not restored
(`FilesModuleSpecifics.TryPrepareRow` skips a row whose `deleted_on` is set): its room may be gone, and its chunks are
not in the backup either. Not a condition of the backup's select: `GetDeleteCommandConditionText` reuses that
condition, so the delete of a portal's rows would then leave the marked ones. A restored website is `Failed`, whatever
the archive holds: the text of its page is only in the search index, so `Completed` would promise hits that do not
exist, and `Failed` lets a user index it again. `TryPrepareRow` sets it in the restore of a portal
(`FilesModuleSpecificsTests.cs::TryPrepareRow_FilesKnowledgeWebsite_BecomesFailed`), and
`RestorePortalTask.cs::FailKnowledgeWebsitesAsync` in the restore of a full dump (CODE-ONLY). The backup and the
restore skip generated columns (`BackupPortalTask`, `RestoreDbModuleTask`: `SHOW COLUMNS`, `GENERATED`), so
`active_url_hash` and `sort_title` are computed again on restore.

### 7. Reading a page: an internal route of the AI chat service and a client in ASC.AI.Core

The page text for the vectorization (§8) comes from the portal's web-search provider, which the AI chat service
owns (provider, key, billing metadata). The server does not call the provider itself; it calls the AI chat
service, which exposes one route for it outside the API prefix:

- `POST {ai:chat:url}/internal/web-search/crawl`, body `{ "url": string, "source"?: { "id": string, "type"?,
  "title"? } }`, one page per request (one link is one vectorization task). `source` is the entry the
  request is billed to, passed only to the ONLYOFFICE gateway.
- Answers: 200 `{ "data": [...] }` (the provider's results: `url`, `title`, `text`, ...); 400 a body that is not
  that shape; 401 no credentials; 403 a Guest, AI off, a cookie of another portal, or a key without the scope
  the provider call needs (`POST internal/ai/modelCalls`); 409 `{ "error": "Web search is not configured." }`;
  502 `{ "error": string | number, "message"? }` when the provider failed or answered no list of results.
- The route is not under `/api/2.0`, which is all the portal's nginx passes to the service
  (`buildtools/config/nginx/onlyoffice.conf`), so only a caller inside the installation reaches it.

`WebCrawlClient` (`products/ASC.AI/Core/WebSearch`) is the server's side:

- **Address.** `ai:chat:url`, an absolute `http`/`https` address read once per process
  (`AiChatServiceAddress`, through `ConfigurationValueExtensions.ReadHttpUri`). Empty or invalid: the call
  answers `Unavailable` without a request and the host starts as usual (an invalid value is warned). Set by
  `buildtools/config/appsettings.json` (`http://127.0.0.1:9837`, the address the nginx map uses) and by the
  AppHost for ASC.AI and ASC.AI.Worker, from the address the AI chat resource gets.
- **Who calls.** The current portal and user: an auth cookie made for them by `CookieStorage.EncryptCookieAsync`
  (login event 0) goes in `Authorization`, as `MailMergeTask` does; the AI chat service forwards it to the AI
  service, which checks it like a browser's. No current portal or no signed-in user: `Forbidden`, no request.
  No new trust between the services.
- **Which portal.** `Origin`, `X-Forwarded-Host` and `X-Forwarded-Proto` from the portal's own address
  (`BaseCommonLinkUtility.ServerRootPath`), as a browser behind the router sends them.
- **Answers.** A typed `WebCrawlResult`: `Ok` (pages of `Url`, `Title`, `Text`, each null when left out; a null
  element dropped), `Invalid` (400), `Forbidden` (401, 403), `NotConfigured` (409), `ProviderFailed` (502 with a
  text or numeric `error`), and `Unavailable` for everything unknown: no address, no connection, no answer within
  the standard client's timeout, another status, an unreadable body or one above 16 MiB. An unknown answer is
  never a refusal. The call throws only on its own cancellation, and when the portal's cookie settings or
  address cannot be read before the request.
- **The provider's time.** The AI chat service asks the provider through the library `@onlyoffice/ai-chat`, which
  aborts a request after 15 s and tries a request that threw once more, 250 ms later, whether its own abort or another
  failure ended it; an error status of the provider is not tried again (`webSearchEngine.crawl.test.ts`). The library's 15 s do not cover the reading of an answer it already
  has, so the route gives the library a request of its own, `searchProviderFetch`, which returns the answer only when
  it is read whole. It ends with the library's abort, with the caller of the route and after the upstream timeout of the
  service, and refuses an answer above 10 MiB (`searchProvider.test.ts`). The route hands the library such an answer
  as an error status, not as a failure thrown, so the provider is asked once for it, and answers 502
  (`routes.internalCrawl.test.ts`). The search of the plugins (the passthrough) uses the same function.
- **HTTP.** The standard `customHttpClientNoCookie` (one handler serves every portal) with its timeout; no new
  client or setting.

### 8. Vectorization of a website

Each added website is indexed by one distributed task, built on the file vectorization (`VectorizationTask`). The
knowledge search reads the chunks (§5).

- **Where the code lives.** `ASC.AI.Core` references `ASC.Files.Core`, not the other way. In `ASC.Files.Core`: the
  integration event `KnowledgeWebsiteVectorizationIntegrationEvent` (`WebsiteId`, `RoomId`; tenant and creator from the
  base event), published by `KnowledgeWebsiteManager`; the event `KnowledgeWebsiteVectorsDeletionIntegrationEvent`
  (`WebsiteId`, §9); the chunk class `WebsiteChunk`; `KnowledgeWebsiteVectors`; the queries of the status. In
  `ASC.AI.Core`: `KnowledgeWebsiteVectorizationTask : DistributedTaskProgress`, which needs `WebCrawlClient` (§7). In
  `ASC.AI.Worker`: the handler and the queue, 10 tasks at once (fewer than the 20 of files: each task calls the
  web-search provider) with a lease of 10 minutes
  (`KnowledgeWebsiteVectorizationQueueTests.cs::Lease_OfTheIndexingOfWebsites_IsTenMinutes`), and the handler, the
  channel and the service of the deletion (§9), in `AddAiWorkerServices`, which the Monolith uses too.
- **State.** `vectorization_status` of the website's row: `InProgress` on insert, `Completed` or `Failed` set by the
  task. The publish runs after the commit in its own catch; when it fails, the row is set `Failed` and the update
  event is sent, both best effort: a row whose `Failed` could not be written stays `InProgress`. `Completed` and
  `Failed` are written only over `InProgress` (`KnowledgeWebsiteOutcomeTests`), and no event is sent when no row
  moved. So if the event of a failed publish was delivered after all, the outcome written first stays: a task that
  finds the website `Failed` when it starts ends without reading the page, and one that finds it so at its end deletes
  its chunks
  (`KnowledgeWebsiteVectorizationTaskEndTests.cs::Completed_TheWebsiteBecameFailedMeanwhile_StaysFailedWithoutChunksOrAnEvent`).
  `retryKnowledgeWebsitesVectorization` moves a `Failed` row, or an `InProgress` one whose heartbeat nobody holds, to
  `InProgress` and publishes the event again (§10).
- **A run that changes nothing.** A run that does not get the heartbeat or cannot read the website leaves the status
  as it is, and one that finds the website not `InProgress` leaves the status and the chunks
  (`KnowledgeWebsiteVectorizationTaskNotStartedTests`). So does one whose first publication of its own state fails
  (CODE-ONLY). In the first case, and when the worker stops during a run, the
  website stays `InProgress` until a user indexes it again (§10): nothing on the server does it.
- **Heartbeat.** The task holds the heartbeat `knowledge_website_vectorization_{id}` (3 min timeout, 1 min pulse,
  as files), not `vectorization_{id}`, whose ids are file ids. It keeps two runs of one website from writing at
  once when the bus delivers an event twice; a run that finds it held ends without touching the row, as
  `VectorizationTask` does. The task writes `Completed` before it releases it and `Failed` after (§10).
- **The run.** Set the tenant and sign in the account the event names; AI off or no embedding provider is `Failed`. Then
  check that the index exists, create it if not, and delete the website's earlier chunks, before the page is read:
  reading it may be charged, so an OpenSearch that is not configured or does not answer ends the run first
  (`KnowledgeWebsiteVectorizationTaskIndexTests`). Read the page with `WebCrawlClient.CrawlAsync(url, source: { roomId,
  "KnowledgeBase", room title })`, the source the gateway's billing reads; the embeddings of a Knowledge room carry the
  same one (`EmbeddingSourceTests.cs::Embedding_IsBilledToTheKindOfItsRoom`). Every answer other than `Ok` is `Failed`.
  The texts of the pages are joined with an empty line; an empty result, or one longer than `ai:vectorization`
  `MaxContentLengthBytes`, is `Failed` (`KnowledgeWebsitePageTests`). Then split the text with
  `TextChunkingHelper.Split` and the chunker settings of files, and embed and upsert the chunks in batches of
  `ChunksBatchSize` with the embedding generator of the room (`EmbeddingGeneratorFactory.CreateAsync(room)`). A bulk
  write that OpenSearch answers with 200 but some refused items is a failure
  (`VectorStoreCollectionUpsertTests.cs::UpsertAsync_OkAnswerWithARefusedItem_Throws`), for files too. A failure deletes
  the chunks of the website, except when another run holds it, when another run has already indexed it and when it is
  not known who holds it (§10 "The heartbeat of the previous run"). When that delete fails, it is logged, the website is
  `Failed` all the same and the chunks can be found until the next indexing of the website deletes them or the website
  is deleted (§9). No retry inside the task.
- **Index.** `knowledge_website_embeddings`, documents `WebsiteChunk { Id (Guid v7), TenantId, RoomId, WebsiteId,
  Url, Title, TextEmbedding, Embedding }`, `Title` the title the row gets (§11) or the address; dimension and model from
  `VectorizationGlobalSettings`, as for files. Not `files_embeddings`: a new field there leaves the documents of
  every file without it, and the knowledge search maps every hit to a file editor link. The search sends one query
  to both indexes, so no scores of two queries have to be compared (§5).
- **Deleting the chunks.** `KnowledgeWebsiteVectors` (singleton, `ASC.Files.Core/Vectorization`) is the one place of
  the index's name, its collection, `DeleteByWebsiteAsync(tenantId, websiteId)` and the heartbeat key. A delete marks the
  row, and the chunks are removed in the background (§9).
- **Deleted while indexed.** A delete can come between two upserts of the task, after which a later upsert would
  outlive it. After each batch and in its `finally` the task reads whether the row still exists (a marked row reads
  as gone, §9); when it does not, it deletes its chunks, sends no event and ends. It leaves the marked row to the
  sweep. The background delete does nothing while the task holds the heartbeat, so the row stays, and a later pass of the
  sweep deletes whatever chunks are left before the row (§9).
- **The room's state.** "Indexing state of a Knowledge room" counts the websites: a second precompiled query
  (`files_knowledge_website`, `tenant_id` and `room_id in (...)`, grouped by room and status) on the prefix `(tenant_id,
  room_id)` that both indexes of the table share, once per page of rooms, merged in C# with the files' rows in
  `AiProjectRoomDao.GetVectorizationStatusesAsync` before `AggregateVectorizationStatuses`; the files' query does not
  change. The rows of the websites carry their number, whose sum is the room's `websitesCount`. No UNION and no new
  index: the MySQL plan reads only the rows of the page's rooms (checked 2026-12-20 on MySQL 9.7.1, see tasks.md 15.2).
  The task sends `update-folder` of the room after its outcome, as `VectorizationTask` does.
- **Tests.** The integration stacks have no web-search provider, so the tests store a configuration of a provider the
  AI chat service does not support (§12): the add is allowed and the crawl fails. They add a website and see it reach
  `Failed`, with the update event and the room's state; this proves the publish, the subscription, the handler, the
  queue, the status write and the events. `KnowledgeWebsiteChunksDeleteTests` writes chunks into the stand's index
  itself and deletes a website and a room through the API. Unit tests cover how a run starts and ends
  (`KnowledgeWebsiteVectorizationTaskNotStartedTests`, `KnowledgeWebsiteVectorizationTaskEndTests`,
  `KnowledgeWebsiteOutcomeTests`, `KnowledgeWebsiteVectorsTests`), what an answer of the provider becomes
  (`KnowledgeWebsitePageTests`), and the order of the index, the reading and the publications
  (`KnowledgeWebsiteVectorizationTaskIndexTests`). CODE-ONLY: the services `IndexAsync` puts together (the sign-in, the
  settings, the room, the embedding generator, the call of the provider) and a run that embeds a page and stores its
  chunks.
- **Interruptions** (added 2026-12-25, `.claude/rules/failure-paths.md` §10). "Retry" is a call of
  `retryKnowledgeWebsitesVectorization` (§10). An answer that never comes counts as a throw, unless the cell says more.
  After a stop the lock of the run ends with its timeout, 3 minutes; a retry is possible from then on.

| Step | It throws | The process stops after it | The heartbeat went to another run |
|---|---|---|---|
| Publish the start | not started: `InProgress`, retry | `InProgress`, retry | not held yet |
| Take the heartbeat, read the website | not started: `InProgress`, retry; held by another run: ends. A lock taken without an answer ends with its timeout, 3 minutes | `InProgress`, retry once the lock has ended | - |
| Check the index, delete the earlier chunks | `Failed`, the page is not read | `InProgress` without the earlier chunks, retry | goes on, the end decides |
| Read the page | `Failed`; the reading may have been charged | `InProgress`; a retry reads and pays again | goes on, the end decides |
| Publish, embed, store each batch | `Failed`, the chunks are deleted | `InProgress`, the stored chunks are found until a retry deletes them | goes on: its chunks may stand next to the other run's (Risks) |
| Ask whether the heartbeat is still held | not known: as `Failed` below | `InProgress`, retry | not held: as `Failed` below, which leaves the website to the run that holds it |
| Write `Completed`, release | not written: a warning, the chunks stay, `InProgress`, retry (a write whose answer was lost may have reached the row: `Completed`); not released: the lock ends with its timeout | `Completed` | lost between the question and the write: a `Completed` of the other run stays; its `InProgress` is overwritten (Risks) |
| `Failed`: release, take again | the chunks stay, `Failed` is written | `InProgress`, retry | the other run holds it: neither the chunks nor the status is touched |
| `Failed`: delete the chunks | a warning, the chunks stay, `Failed` is written | `InProgress`, retry | just taken again; the chunks of a `Completed` website stay |
| `Failed`: release, write the status | not released: `Failed` is written, and a retry before the lock ends leaves the website `InProgress` until another one; not written: a warning, `InProgress`, retry | `InProgress` after the release, `Failed` after the write; retry | a run that starts between the two finds the website `Failed` at its end and deletes its chunks |

  Pinned by `KnowledgeWebsiteVectorizationTaskNotStartedTests` (the heartbeat, the read of the website),
  `KnowledgeWebsiteVectorizationTaskIndexTests` (the index) and `KnowledgeWebsiteVectorizationTaskEndTests` (the end);
  the cells of a stopped process and the failed writes are CODE-ONLY.

### 9. Deleting a website: a mark, then a sweep (added 2026-12-21)

A delete that removed the row at once left the chunks for good when the vector store did not answer: nothing knew
of the website any more. A deleted website is now marked, as a file's vectorization row is
(`files_file_vectorization.deleted_on`), and its row is removed only after its chunks.

- **The mark.** `deleteKnowledgeWebsite` sets `deleted_on` of the row where it is still null; whether a row changed
  decides the 404, the audit record and the socket event, as the delete did. `FolderDao.DeleteFolderAsync` marks the
  websites of the rooms of the deleted subtree in its transaction, in one update, where it deleted them.
- **Every reader skips a marked row.** Each query of `KnowledgeWebsiteQueries` that reads or updates websites for the
  API, the listing, the counts, the room's state, the reassignment of a user's websites and the task (the read of one
  website, the write of the status) has `deleted_on is null`; only the queries of the removal and of the sweep see
  marked rows. A marked website is therefore gone for every caller at once, and the task's checks of §8 see it as
  deleted.
- **In the background, after the commit (revised 2026-12-23).** Both deletes publish
  `KnowledgeWebsiteVectorsDeletionIntegrationEvent` for each marked website, in a catch of their own; a failed publish
  is logged and leaves the row to the sweep. In the AI worker `KnowledgeWebsiteVectorsDeletionProcessingService` takes
  the website's heartbeat (§8), does nothing when it is held, deletes the chunks and then the row, as
  `VectorsDeletionProcessingService` does for a file. A failure leaves the row to the sweep. With no OpenSearch
  configured the row is removed; one that is configured but cannot be reached is a failure
  (`KnowledgeWebsiteVectorsDeletionTests`). Until 2026-12-23 the API deleted the chunks itself before it answered: it
  took an OpenSearch it could not reach for one without an index, and it did not wait for a running task, so chunks
  could outlive their row. A delete by query that OpenSearch answers with 200 but stopped early (`timed_out`, or
  `failures` not empty) is a failure too: `VectorStoreCollection.DeleteAsync` throws on it, because the client takes
  such an answer as valid even with `ThrowExceptions()`
  (`VectorStoreCollectionDeleteTests.cs::DeleteByQuery_OkAnswerWithAFailure_ClientWithThrowExceptionsDoesNotThrowAndCallsItValid`).
- **The sweep.** `OrphanVectorsCleanerService` (ASC.AI.Worker, active-passive, period
  `ai:orphanVectorsCleaner:period`, 10 minutes by default, read with `ReadInterval` from 5 seconds to 1 day, as
  `ai:orphanAttachmentsCleaner:period`) takes, after the files' rows, the websites marked before the period started,
  oldest mark first, in batches of 100 (`OrphanVectorsCleanerService.cs::BatchSize`, CODE-ONLY) until a batch is not
  full. It sets the mark of a batch to now, which moves it behind the others: a website that fails again does not block
  the batches behind it. For each it publishes the event above again and deletes nothing
  itself. Only marks older than the period: a mark younger than that belongs to a delete whose own event may still be
  handled (`OrphanVectorsSweepTests.cs::Sweep_WebsitesMarkedAMinuteEitherSideOfThePeriod_SendsOnlyTheOlderOne`).
- **The log.** While OpenSearch does not answer, the service writes one warning for the first website and none for the
  others within a minute (`WarningThrottle`,
  `KnowledgeWebsiteVectorsDeletionTests.cs::Delete_OpenSearchCannotBeReached_SeveralWebsitesAreOneWarning`). A
  heartbeat that was not released has a warning of its own. The sweep logs how many websites it sent again, also when
  a pass fails halfway. The delete of the file vectors logs the same way.
- **Why not a separate table of deleted websites.** It would keep the reads and the unique key as they are, but it
  is a second table for one row's state; decided 2026-12-21 to keep the state on the row.

### 10. Indexing a website again (added 2026-12-21)

`retryKnowledgeWebsitesVectorization` (POST `files/rooms/{id}/websites/vectorization`, body `{ websiteIds }`) queues
the indexing of the listed websites whose indexing failed or stopped. Until then a provider outage cost a delete and
an add, which gave the website a new id and wrote both into the room history.

- **Many websites in one call.** The action first took one website (`{id}/websites/{websiteId}/vectorization`) and
  answered 409 for one it could not index again; replaced on 2026-12-21 by a call over a list, which a client can
  send for every website whose flag is on, as `VectorizationTaskPublisher` takes a list of files: a listed website
  that may not be indexed again is skipped, not refused. 1 to 100 ids (`ApiContext.MaxCount`, one page of
  `getKnowledgeWebsites`), a repeated id counted once. No form without ids that takes every such website of the
  room (decided 2026-12-21).

- **Which website.** One that is `Failed`, or `InProgress` while nobody holds its heartbeat (§8 "Heartbeat"): its
  task stopped with its process, or has not started yet. The same rule as for a file
  (`FileSecurity.IsVectorizationPendingAsync`), and like it, it cannot tell a task that waits in the queue from one
  that is gone (Risks). The rule is one function, `VectorizationHelper.CanIndexKnowledgeWebsiteAgain` (the status
  and whether the heartbeat is alive), and `VectorizationHelper.GetKnowledgeWebsitesToIndexAgainAsync` applies it to
  a list with one read of the heartbeats (`IHeartBeatMonitor.GetAliveAsync`, one Redis batch); the action and the
  flag below both ask it.
- **Rights and answers.** As adding: the room's `CreateWebsite` right, refused while vectorization or web search is
  off (403, §12). One read
  takes the listed websites; 404, with nothing queued, for an id that is no Knowledge room and when the room does not
  hold one of them, a marked one included (§9). Any other website is skipped: a `Completed` one holds its chunks, an
  `InProgress` one is being indexed. Reading the page of a `Completed` website again is not part of this change.
- **The move.** The websites to index again are moved in one transaction, in two writes whatever their number
  (`KnowledgeWebsiteRetryOnceTests`): the first locks their rows, in the order of their ids, by writing the status
  back unchanged; they are then read, and the second sets `InProgress` on those still in the state the call read
  (`Failed`, or `InProgress`) and not marked. Of two calls at once on a `Failed` website the second waits for the
  first and reads `InProgress`, so only one queues a task and the other skips it (the lock itself is CODE-ONLY: the
  unit tests run the two calls one after the other). Two calls at once on a stopped `InProgress` website both
  queue one; the second task finds the heartbeat of the first and ends, or, when the first has already ended, finds
  the website no longer `InProgress` and ends too. The websites that were not moved are answered as that read found
  them, and one deleted meanwhile drops out of the answer. Then, as after an add: the update event with `InProgress` of each moved
  website and one `update-folder` of the room, each best effort, before the publishes, so that a task that ends
  quickly is not followed by an older `InProgress`; then the publish of
  `KnowledgeWebsiteVectorizationIntegrationEvent` of each, in its own catch, whose failure sets that row `Failed`
  again if it is still `InProgress` (§8 "State"). The events of the rows set `Failed` follow the last publish, with
  one `update-folder` of the room. The readers of the room are computed once for the moved websites and once for those
  that could not be queued (CODE-ONLY). A write that throws fails the call and moves no website (CODE-ONLY). The answer is the listed websites in the state the call left
  them in, by id. The event carries the caller, so the task signs in the account that asked for it, not the creator of
  the website.
- **No audit, no history.** Indexing a file again writes neither (`VectorizationTaskPublisher`), and the website's id
  and address do not change.
- **The heartbeat of the previous run.** A failed run wrote `Failed` while it still held the heartbeat, until its
  `finally`. A retry in that moment started a task that found the heartbeat held and ended without touching the row,
  which then stayed `InProgress`. The task therefore writes `Failed` after the release
  (`KnowledgeWebsiteVectorizationTaskEndTests.cs::Failed_LosesTheChunksAndIsWrittenAfterTheHeartBeatIsReleased`).
  A run may also have lost the heartbeat on the way, and the chunks of the website are then another run's. So a failed
  run releases its heartbeat, takes it again, deletes the chunks, releases it and writes `Failed` (revised 2026-12-25).
  Three cases keep the chunks (decided by the branch owner):
  - another run holds the heartbeat: the status is that run's to write too
    (`Failed_AnotherRunHoldsTheHeartBeat_LeavesTheWebsiteToIt`);
  - the website is `Completed`: another run has indexed it, and it stays so
    (`Failed_AnotherRunIndexedTheWebsiteMeanwhile_KeepsItsChunksAndStatus`);
  - the release or the second take fails, so nobody knows who holds it: `Failed` is written, and the lock of a failed
    release ends with its timeout (`Failed_WhoHoldsTheHeartBeatIsNotKnown_IsWrittenAndKeepsTheChunks`).

  `Completed` is written before the release: the run that takes the heartbeat next has to
  find the website indexed (`KnowledgeWebsiteVectorizationTaskEndTests.cs::Completed_IsWrittenWhileTheHeartBeatIsHeld`).
  A second delivery of one event that comes between the last
  release and the write of `Failed` indexes the page once more, and the outcome written first is kept. A website deleted
  during the run may meanwhile be taken by the background delete (§9): the write does not reach a marked row.
- **The flag.** `KnowledgeWebsiteDto.security` holds `Vectorization`, as `security` of a file does: true when the
  caller has the room's `CreateWebsite` right (§12) and the website may be indexed
  again. `KnowledgeWebsiteDtoMapper` decides it, once per call for the right and with one read of the heartbeats per
  list, for `getKnowledgeWebsites`, the listing of the room, and the answers of `addKnowledgeWebsite` and
  `retryKnowledgeWebsitesVectorization`. A heartbeat that runs out (at most its 3-minute timeout,
  `KnowledgeWebsiteVectorizationTask.Timeout`, after a worker stops) turns the flag on without an event: a client
  learns it on its next read, as for a file.

### 11. The title of a website (added 2026-12-22)

The list showed bare addresses. The indexing already reads the page's title for the chunks (§8), so a website shows it.

- **Stored with the outcome.** `AiProjectRoomDao.CompleteKnowledgeWebsiteVectorizationAsync` writes `Completed` and the
  title in one update, so no reader sees an indexed website without its title. The title is the first non-blank one of
  the pages the provider answered, trimmed and cut to 400 characters (`KnowledgeWebsite.NormalizeTitle`); a page
  without a title stores null. The choice is `KnowledgeWebsitePage.From`
  (`KnowledgeWebsitePageTests.cs::From_SeveralTitles_TakesTheFirstThatIsNotBlankNormalized`,
  `From_NoTitle_NamesTheChunksByTheAddress`). The task gives the same title to the row and to the chunks (CODE-ONLY),
  so a hit of the search has the title the list shows. A failed indexing leaves the stored title: a website indexed
  before keeps its name.
- **The address stands in on the server.** `DbFilesKnowledgeWebsiteMapper` gives the address when the column is
  null, so the API and the socket event always carry a title and no client has a rule of its own. The column stays
  null, so a stored address is never taken for a page's title.
- **`AZ` sorts by the name the list shows** (it sorted by address until 2026-12-22): the title, else the address
  without its scheme, as the web client shows it. With the scheme, every website without a title would stand under "h".
  The name is the stored generated column `sort_title`, cut to 400 characters, so two addresses equal up to there are
  ordered by id. The database computes it again when the title is written, and `title` stays null without a page title.
  Its index lets a page of the list be read in order instead of sorting the room: on MySQL `(tenant_id, room_id,
  deleted_on, sort_title)`; on PostgreSQL `(tenant_id, room_id, sort_title, id)` with the filter `deleted_on IS NULL`,
  as PostgreSQL 18.4 sorted the whole room with `deleted_on` in the key (both tried on 2026-12-22 on a room of 10 000
  websites). A page far down the list and the total still read the rows before it.
- **The filter reads both.** `filterValue` keeps a website whose `url` or `title` holds the text (it read `url` alone
  until 2026-12-22): the list shows the title, and the address of an indexed website is still known to who added it.
  Not `sort_title`: it holds no address once there is a title.
- **History, its report and the audit trail keep the address** (§3): they name what was added, and the title is not
  known at that moment.
- **Websites indexed before the column** have no title until they are indexed again, which
  `retryKnowledgeWebsitesVectorization` does not do for a `Completed` one: they are deleted and added again. The
  table was never released.

### 12. Web search off (added 2026-12-22)

A website is read through the portal's web search. Until now a website could be added while web search was off: it
always ended `Failed`, and nothing told the client why.

- **Two rights on one room.** A Knowledge room takes two kinds of entries. Both need vectorization, a website also
  needs web search. So `security` of the room keeps `Create` for files and gains `CreateWebsite` for websites.
  `FileSecurity.FilterEntryAsync` answers false for any folder that is not a Knowledge room and while web search is
  off, and otherwise goes on as `Create`, which holds the roles and vectorization; `CreateKnowledgeBase` is built the
  same way. `Create` true with `CreateWebsite` false on a Knowledge room means that web search is off.
  - Not in `Create`: files need no web search.
  - Not a `webSearchEnabled` next to `vectorizationEnabled` of the AI settings: the Files client decides what it offers
    on `security`, and the caller's role would have to be joined to that flag on the client.
- **Who asks it.** `addKnowledgeWebsite`, `retryKnowledgeWebsitesVectorization` (403 for the whole call, as while
  vectorization is off) and the `Vectorization` flag of a website, once per list. Deleting keeps the Create right:
  the creator deletes a website while web search is off.
- **Where the rule lives.** `WebSearchReader` (`ASC.AI.Integration`, next to `ProfileReader`): with the AI gateway the
  `AISearch` service of the wallet, otherwise the stored configuration. It was in `WebSearchStorageService` of the AI
  service, which Files cannot reference; that service now asks the reader. The AI chat service is not asked: with the
  gateway web search is built in and has no stored configuration. `IsEnabledAsync` does not decrypt the key, so a
  stored key that no longer decrypts counts as on, and the indexing ends `Failed`.
- **Cost.** Two settings reads at most, from the cache of `SettingsManager`, and only for Knowledge rooms: other
  folders of a listing are answered before them.
- **Switched off later.** Indexed websites stay and are found; one still waiting for its indexing ends `Failed`.
- **The event.** `change-ai-config` was sent for `AITools` only. It is now sent for `AISearch` too and after a
  web-search configuration is stored or cleared, so that a client can read `security` again. The vectorization
  settings send it too: `Create` and `CreateWebsite` of a Knowledge room depend on them. With the AI gateway they
  cannot be changed, and vectorization follows `AITools`. `AiConfigNotifier` (`ASC.Core.Common`) sends it for the
  wallet service and for both settings of the AI service, and a failure to send is logged and does not fail the change
  (`AiConfigNotifierTests.cs::NotifyChangedAsync_TheSendFails_LogsAWarningAndDoesNotThrow`; its call for the wallet
  service is CODE-ONLY). The web client of the Files module does not subscribe to it yet.

### 13. The source of the charges (added 2026-12-23)

On a hosted portal the charges of a Knowledge room had three source types: `Room` for the reading of a page, `Folder`
for a chat opened from the room and `Agent` for the embeddings. They are `KnowledgeBase` now, with the room's id and
title, and the wallet history has a title for it in every culture
(`WalletServiceDescriptionTests.cs::EveryOperationText_IsTranslatedInEveryCulture`). A question asked in a chat
outside a Knowledge room keeps the source it had. That the gateway passes the source of an embedding request on to the
recorded charge is not proven: the test stands run no gateway.

### 14. Duplicating a room (added 2026-12-23)

A duplicate of a Knowledge room had the files of the original and none of its websites, and nothing said so.

- **One place.** `duplicateBatchItems` runs `FileMoveCopyOperation`, which calls `KnowledgeWebsiteManager.CopyAsync` after the files of the room. That class stores
  and queues the websites for the add, the retry and the duplicate; `AiHubService` keeps the rights and the address
  checks of the API, so that a background operation does not depend on a service of the API. No other way makes a
  Knowledge room out of one with websites: the section has no templates, and a knowledge base is not made out of a
  Knowledge room. `copyBatchItems` refuses the section as a destination with 403, a room included: it also checks the
  empty list of third-party items, which has no room in it (seen on the test stack 2026-12-23, left as it is).
- **The page is read again** (decided 2026-12-23), as a copied file is indexed again: the reading and the embeddings are
  charged once more, and a page that no longer opens is `Failed` in the copy. Rejected: copying the chunks of the
  original, free and possible without web search, but it needs a read of the vector store that does not exist, a guard
  against a delete of the original meanwhile, and the reading anyway for a website that is not `Completed`. Rejected:
  storing every copy `Failed` for the user to retry, since the copy looks broken until then.
- **Which websites.** Every one that is not deleted, a `Failed` one too: its failure may have passed, and a file is
  treated the same (decided 2026-12-23). In the order they were added, with the title of the original, so the list does
  not fall back to addresses; a null title stays null (§11). No DNS check: it was made at the add, and the server
  requests no address (Risks).
- **Rights.** The operation has read both rooms and checked the right to copy, and the caller owns the copy, so nothing
  of that is read again (decided 2026-12-23). Only web search is asked, once per room, as the operation does not know it
  (§12). While it is off the websites are stored `Failed` and not queued (decided 2026-12-23): the addresses are kept,
  and `retryKnowledgeWebsitesVectorization` indexes them once web search is on.
- **All at once** (decided 2026-12-23). A website is one row, so the copies are stored in one transaction, all or none, in
  the order the originals were added (`AiProjectRoomDao.cs::CopyKnowledgeWebsitesAsync`). The transaction also moves the
  date and the author of the copy's last change, as an add does (§3, CODE-ONLY here). Then each gets its audit record,
  with the headers of the request, and its indexing is queued. No created-website event and no `update-folder`: nobody has
  the copy open yet, and the operation sends `create-folder` of the room when it ends. No webhook besides
  `knowledgeBase.copied`.

| Step | It throws | The process stops after it |
|---|---|---|
| Read web search, store the websites | the operation ends with the error; the copy has its files and no website | they stay `InProgress` and can be retried (§10) |
| Audit record | logged, the next step runs | as above |
| Publish | the website is `Failed` (§8), the operation has no `error` | the published ones are indexed, the others can be retried |

  CODE-ONLY: the cells of this table. A cancellation is looked at once, before the websites: they are copied whole or not
  at all.
- **No cap** (decided 2026-12-23), as for an add: a room with many websites queues one task for each, and the ones that
  wait can be retried (Risks, "A task that waits in the queue").

## Risks / Trade-offs

- [The listing of a Knowledge room gets one more query per page] → Only that branch; the query is on an index
  over `(tenant_id, room_id, ...)`, and the count query runs only for pages past the websites.
- [Clients that page by `files.length + folders.length`] → The web client is changed with the feature; the
  OpenAPI texts of `count` and `total` say that websites are included; existing rooms hold no websites until a
  client that can add them exists.
- [The DNS answer is a snapshot] → A stored host may later resolve elsewhere, an internal address included. The
  server never requests a stored address; a later server-side fetch has to validate it again and pin the
  connection to the checked address (`pinnedHttpClient`, `PinnedIpKey`), as webhook delivery does.
- [A closed network] → An installation whose DNS answers "no such name" for every outside host refuses every
  website. Accepted (decided 2026-12-20): such an installation cannot read the pages either.
- [Which resolver errors mean "no such host"] → That NXDOMAIN and a name without addresses come as
  `HostNotFound` and `NoData` is the platform's behaviour; no test pins it, as that needs a DNS server (decided
  2026-12-20: no network dependency in tests). Checked by hand on Windows and in a Linux container; listed under
  Known limitations of the PR.
- [The blacklist is shared and named for webhooks] → `webhooks:blacklist` governs websites too. Its matcher
  compares the first 32 bits of an IPv6 address and leaves multicast, `198.18.0.0/15` and NAT64 open: a defect
  of the shared check, not fixed here.
- [Adding is slower] → Up to 3 s more when DNS does not answer.
- [DNS is down or slow] → No website given by a host name can be added until DNS answers within 3 s. Accepted
  (decided 2026-12-22).
- [No cap on websites per room] → The search answers 5 hits whatever the rooms hold; a cap can be added if a room
  grows unreasonably.
- [Pages crowd the files out of the 5 hits] → OpenSearch orders by relevance; `Top` can be raised if the files of a
  room with many websites stop being found.
- [A deleted website is found for a while] → Until its chunks are removed (§5, "No check of the hits"), as a deleted
  file.
- [A website stays `InProgress` when its worker stops] → Nobody indexes it again until a user does; its flag tells them
  so (§10).
- [An indexing silent for more than 10 minutes is cancelled] → The queue cancels a running task that has published
  nothing for the time of its registration, 10 minutes here as for the files
  (`KnowledgeWebsiteVectorizationQueueTests.cs::Lease_OfTheIndexingOfWebsites_IsTenMinutes`). This task publishes when
  it is queued, when it starts, after the page is read and after each batch of chunks, so neither the wait in the queue
  nor the reading of the page takes from the time of the step after it (`KnowledgeWebsiteVectorizationTaskIndexTests`).
  One step longer than 10 minutes, a batch at a slow gateway for example, still ends a website `Failed`. The
  cancellation itself belongs to the task queues and is not solved here (decided by the branch author).
- [A run that lost its heartbeat and goes on] → It learns so when it fails (§10) or at its end: before it writes
  `Completed` it asks whether it still holds the heartbeat (`IHeartBeat.IsHeldAsync`), and a run that does not, or
  cannot learn it, ends as a failed one, which leaves the chunks and the status to the run that holds the heartbeat
  (`KnowledgeWebsiteVectorizationTaskEndTests`, `HeartBeatOwnershipTests`). Until then it may store chunks next to
  those of the run that took the website over, so the search finds a text twice. Left open: a heartbeat lost between
  that question and the write. The run then writes `Completed` over the `InProgress` of the run that took the website
  over; if that run fails afterwards it leaves the `Completed` website as it is, with the chunks it has not deleted,
  which may be a part of the page.
- [A room deleted at the moment of an add] → A deletion that marks the room's websites before the row is stored, and
  commits after the add has read the room again, leaves a website without a room. Not closed (§3). A duplicate deleted
  before its websites are stored leaves them so too; their indexing ends `Failed` before the page is read
  (`KnowledgeWebsiteVectorizationTask`, CODE-ONLY).
- [Two spellings of one address are two websites] → Accepted for now (no normalization).
- [The AI chat service to AI service hop may not be a trusted proxy] → `forwardedHeadersOptions` trusts
  `127.0.0.1` only (`buildtools/config/appsettings.json`, `knownNetworks` empty). Where the AI chat service
  reaches the AI service from another address (separate hosts, containers), `X-Forwarded-Host` is ignored and the
  AI service finds the portal by `Origin` (SaaS: the host of the request first, then `Origin`; Standalone: the
  default portal when neither names one). The indexing task (§8) is the client's caller: where the hop is not
  trusted, the portal is found by `Origin`, which the client sets from the portal's own address. A deployment that
  separates the two services adds the AI chat service's address to the known proxies.
- [Orphaned chunks] → A failed removal of the chunks of a deleted website or room is repeated by the sweep (§9); one
  after a failed indexing is not repeated until the website is indexed again or deleted (§8). The chunks of a removed
  tenant stay: the tenant key cascades, so the marked rows go with the tenant row. The search filters by tenant, so
  they are never found.
- [Marked rows] → Every read of the table has to skip them (§9); a new query that forgets the condition shows
  deleted websites.
- [A retry calls the provider again] → Each website `retryKnowledgeWebsitesVectorization` queues has its page read
  through the portal's web-search provider, which may bill it; only for a website that is `Failed`, or `InProgress`
  while nobody holds its heartbeat, and only a caller who may add websites can start one, and the number of retries is
  not limited (§10).
- [A task that waits in the queue] → Until the worker takes the task, nobody holds the website's heartbeat, so the
  website may be indexed again and its flag says so, as a file's does: an add of many websites at once (the queue
  runs 10 tasks per worker) offers the retry for the waiting ones, and a retry of one queues a second task, which ends
  without reading the page unless it starts between the release and the write of a failed run (§10).
- [Empty page] → A page that comes back without text is `Failed`, while a file without text is `Completed`
  ("Vectorization of knowledge"): for a page it almost always means the provider could not extract it.
- [The stored audit event holds the address] → The audit text shows the id only, but the stored event row
  and an event forwarded to a syslog collector carry the address. Accepted: the room history needs it after the
  website is deleted, and every reader of that history may read the room (decided 2026-12-17).

## Migration Plan

- One EF migration in `migrations/mysql/SaaS`, creating the table, the unique key, the indexes and the foreign
  key to the tenant (regenerated on 2026-12-20 for the status column and without the room key, on 2026-12-21
  for `deleted_on` and `active_url_hash`, and on 2026-12-22 for `title` and `sort_title`, then as
  `20261222161247_MigrationContext_Upgrade117` on top of the `Upgrade116` of `release/v4.1.0`: it was never on `release/v4.1.0`; a local database that applied an earlier
  version drops the table and its row of `__EFMigrationsHistory` by hand): `ASC.Migration.Creator` writes only the `*.SaaS` projects, and `ASC.Migration.Runner` applies the SaaS
  migrations to a Standalone database before the Standalone ones, which hold data only. The PostgreSQL
  projects have not been generated since 2025-02 (`20250212114605_MigrationContextMigrate`); the model gets
  its PostgreSQL section like every other entity. No data migration. Rollback: drop the table; nothing else
  refers to it.
