# Proposal

## Why

A Knowledge room holds files only, so knowledge that lives on public web pages (a help portal, a pricing page)
has to be copied into documents before an AI chat can use it. The mockups add a second kind of entry to a
Knowledge room, a public website, listed above the files, whose page an AI chat finds by the knowledge search.

## What Changes

- A Knowledge room gets websites: an absolute `http`/`https` address, who added it and when, and a title: the title of
  the page once it is indexed, the address until then.
  Websites live on the top level of the room (the room is flat) and are deleted with it.
- The page of each added website is indexed into the vector store by one background task per website, read
  through the portal's web-search provider; the website carries its `vectorizationStatus`, a socket event reports
  when the indexing ends, and the Knowledge room's own `vectorizationStatus` counts its websites. Deleting a
  website or its room deletes the indexed chunks in the background. The knowledge search reads them (below).
- Adding a website resolves its host through DNS, without a request to the address: a host that does not exist
  or an internal address answers 400; a DNS failure or timeout answers 400 with a text of its own.
- New operations, valid for a Knowledge room only: `getKnowledgeWebsites` (`GET files/rooms/{id}/websites`,
  paged and sorted), `addKnowledgeWebsite` (`POST files/rooms/{id}/websites`) and `deleteKnowledgeWebsite`
  (`DELETE files/rooms/{id}/websites/{websiteId}`), and `retryKnowledgeWebsitesVectorization`
  (`POST files/rooms/{id}/websites/vectorization`), which queues the indexing of the listed websites whose
  indexing failed or stopped and skips the others. Rights follow the files of the room: who may add a file may add a
  website and index it again while web search is on for the portal, who may read the room reads its websites.
- The `security` of a room gains `CreateWebsite`: the room's `Create` and web search on, for a Knowledge room. Adding
  and indexing again answer 403 without it. Switching web search or vectorization sends the AI configuration
  event to the clients.
- `getFolderByFolderId` of a Knowledge room lists the websites before the files in one paged list: a new
  `websites` field next to `files` and `folders`, with `total` and `count` counting websites too. Each part
  keeps its own sort. A type filter (`filterType` other than ByUser) leaves the websites out; `filterValue` matches their
  address and title. No other folder, room or section changes.
- A new socket event tells the readers of the room that a website was added or deleted, or that the state of its
  indexing changed.
- AI chat: the knowledge search (`onlyoffice_knowledge_search`) of a round finds the indexed pages of its
  Knowledge rooms' websites in the same query as their files; OpenSearch orders one list of both, and a page's
  hit links to the website's address. No other tool. The AI chat service gets one internal route, which reads a page
  for the indexing.
- On a hosted portal the AI charges of a Knowledge room have a source type of their own, `KnowledgeBase`: a chat opened
  from the room, the embeddings of its files and websites, and the reading of a website's page.
- A duplicate of a Knowledge room gets the websites of the original, each read and indexed again; while web search is
  off they are `Failed` in the copy.
- Adding and deleting a website are recorded in the audit trail (by the website id) and in the room history
  and its report (with the address); the table is part of the portal backup.

## Capabilities

### New Capabilities

None. Knowledge rooms, their listing and the knowledge a chat round gets are governed by `ai-agents`.

### Modified Capabilities

- `ai-agents`: new requirements for the websites of a Knowledge room (the four new operations above), for
  the listing of a Knowledge room through `getFolderByFolderId` (found by "The AI rooms section", "Prerequisites
  and settings of the AI rooms" and "Rights on a Knowledge room's files" of "Vectorization of knowledge"),
  and for the pages of websites the knowledge search of a chat round finds, and for the indexing of a website's
  page. Two existing requirements are MODIFIED: "Indexing state of a Knowledge room" counts the room's websites,
  and the query of "Searching knowledge in a chat" reads the pages of the rooms' websites.
- `history-and-audit`: "Actions that produce a history entry" is MODIFIED, its complete tracked set gains
  `KnowledgeWebsiteAdded` and `KnowledgeWebsiteDeleted`; how those entries and their report rows read is an ADDED
  requirement of `ai-agents`.

"Source of the charges of a Knowledge room" (`getCustomerOperations`) is already in `openspec/specs/ai-agents`; this
delta does not repeat it.

## Breaks current behaviour

Two effects reach portals without any website: the source of the AI charges and the indexing of a file the search index
refuses a part of. The others need a room that holds websites, or add a field or an event.

- Charges on a hosted portal (`getCustomerOperations`, the wallet history): a chat opened from a Knowledge room had the
  `sourceType` `Folder` and the embeddings of the room `Agent`; both are `KnowledgeBase` now, with the room's id and
  title. Charges recorded before the change keep their type. A client that groups or filters by `sourceType` meets a
  new value.
- `vectorizationStatus` of a file: when the search index refuses a part of the file's chunks, the file ends `Failed`; it
  ended `Completed` without them.
- `getFolderByFolderId` of a Knowledge room: the response gains `websites`. While the room holds no website it
  is an empty list, and `files`, `folders`, `total`, `count` and paging are what they are today. Once it holds
  websites, they take the first positions of the paged list, `total` and `count` include them, and the files
  move to later pages. A caller that pages by `startIndex` plus the number of `files` and `folders` it received
  will ask for overlapping pages. Affected: the web client (../client), which has to read `websites` and page
  by `count`; the published SDKs and the OpenAPI document, which gain the field and four operations after
  regeneration. Listings of every other folder, room and section are unchanged (no `websites` field).
- Webhooks: no trigger is added or changed; a website is not a file or a folder.
- `security` of every folder and room gains the key `CreateWebsite`, false for all but Knowledge rooms.
- Socket events: one new event, with the commands `create`, `delete` and `update` (the state of a website's
  indexing changed); no existing event changes its name, room or payload. `update-folder` of a Knowledge room is also
  sent when a website is added or deleted and when the state of its indexing changes. `s:change-ai-config` is also sent
  when the `AISearch` service is switched, when a web-search configuration is stored or cleared and when the
  vectorization settings are changed; a failure to send it no longer fails `changeTenantWalletServiceState`.
  `s:modify-folder` is not
  reused, because the web client treats every entry of a type other than file as a folder and website ids
  would collide with folder ids.
- `duplicateBatchItems` of a Knowledge room with websites: the copy holds them too, and on a hosted
  portal their reading and embeddings are charged again, as those of the copied files are.
- Backup and restore: a new table is backed up and restored with the room; a restored website is `Failed`, since the
  text of its page is not in the backup, and may be indexed again. A backup made before the change restores rooms
  without websites.
- Portal migration (data import): imports carry no websites; nothing changes for them.
- AI chat: a hit of the knowledge search carries `url` (for a file, the editor link it carried as `relativeUrl`)
  and `fileId` only for a file; the tool's description and citation rule name websites. A round whose rooms hold
  no website finds what it finds today.
- `vectorizationStatus` of a Knowledge room (`getRoomsFolder`, `getRoomInfo`): a room that holds websites carries
  it even with no file queued, and a website whose indexing failed makes the room `Failed` until it is deleted or indexed again; a website whose
  indexing failed or stopped may be indexed again, which its `security` tells the caller.
  The web client shows that state as it does for files.
- Room history (`getFolderHistory`, `createReportFolderHistory`) of a Knowledge room: two new action keys,
  `KnowledgeWebsiteAdded` and `KnowledgeWebsiteDeleted`, with `data` `{ id, url }`. A client that does not know
  them yet has to skip or show them generically; the web client adds their wording.
- Webhooks and People (photo from a URL): what is accepted, refused or retried does not change; a host that does
  not exist is logged as a warning instead of an error.

No row of `openspec/deviations.md` is touched.

## Impact

- Core: `UrlValidator` (ASC.Core.Common) tells a host that does not exist from a DNS failure.
- Files: a new EF entity and table (one MySQL SaaS migration, design.md "Migration Plan") without a foreign
  key to the room, its rows deleted by `FolderDao.DeleteFolderAsync` with the room's subtree, and a
  `vectorization_status` column; a DAO with precompiled queries; `EntryManager.GetEntriesAsync` (the Knowledge room
  branch only); `FolderContentDto` (`websites`); four actions in `AiHubController`; `FileSecurity` reused for
  the rights; `SocketManager` plus the hub entries in `common/ASC.Socket.Server/DocSpaceEvents.cs`; audit actions;
  backup declarations; the room history: two tracked actions, their `data` and the text of their report rows.
- Vectorization: a distributed task per website in ASC.AI.Core, its handler and queue in ASC.AI.Worker (and the
  Monolith), a new OpenSearch index `knowledge_website_embeddings`, the room's indexing state over its websites; an
  integration event and a background service in ASC.AI.Worker that delete the chunks of a deleted website, and the
  sweep in `OrphanVectorsCleanerService` that sends the event again. A bulk write with refused items throws, for files
  too.
- Billing: the source type `KnowledgeBase` with its title in the wallet history.
- AI: `KnowledgeSearchEngine` sends one hybrid query to both indexes (`VectorSearchView`, a search-only view over
  several index names with `ignore_unavailable`); its hit gains `url` and loses `relativeUrl`; the knowledge search's description and prompt
  name websites.
- Web search: the rule whether it is on moves from `WebSearchStorageService` (ASC.AI) to `WebSearchReader`
  (ASC.AI.Integration), which `AiAccessibility` asks for `FileSecurity`.
- SDKs and OpenAPI documents: regenerated for the new field, the new `security` key and the operations.
