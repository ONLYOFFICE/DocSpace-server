# Proposal

## Why

A Knowledge room holds files only, so knowledge that lives on public web pages (a help portal, a pricing page)
has to be copied into documents before an AI chat can use it. The mockups add a second kind of entry to a
Knowledge room, a public website, listed above the files and opened by the model in a chat.

## What Changes

- A Knowledge room gets websites: an absolute `http`/`https` address, who added it and when. No title.
  Websites live on the top level of the room (the room is flat) and are deleted with it.
- The page of each added website is indexed into the vector store by one background task per website, read
  through the portal's web-search provider; the website carries its `vectorizationStatus`, a socket event reports
  when the indexing ends, and the Knowledge room's own `vectorizationStatus` counts its websites. Deleting a
  website or its room deletes the indexed chunks. The knowledge search does not read them yet.
- Adding a website resolves its host through DNS, without a request to the address: a host that does not exist
  or an internal address answers 400; a DNS failure does not stop the add.
- New operations, valid for a Knowledge room only: `getKnowledgeWebsites` (`GET files/rooms/{id}/websites`,
  paged and sorted), `addKnowledgeWebsite` (`POST files/rooms/{id}/websites`) and `deleteKnowledgeWebsite`
  (`DELETE files/rooms/{id}/websites/{websiteId}`), and `retryKnowledgeWebsitesVectorization`
  (`POST files/rooms/{id}/websites/vectorization`), which queues the indexing of the listed websites whose
  indexing failed or stopped and skips the others. Rights follow the files of the room: who may add a file may add a website and index it again,
  who may read the room reads its websites.
- `getFolderByFolderId` of a Knowledge room lists the websites before the files in one paged list: a new
  `websites` field next to `files` and `folders`, with `total` and `count` counting websites too. Each part
  keeps its own sort. A type filter (`filterType` other than ByUser) leaves the websites out; `filterValue` matches their
  address. No other folder, room or section changes.
- A new socket event tells the readers of the room that a website was added or deleted.
- AI chat: a round that searches Knowledge rooms also gets their websites, when the round can open web pages
  (its tool set has the web crawling tool). The prompt names each connected room that holds websites with its
  id and number of websites, and the model gets a tool that lists the addresses of a room page by page. The
  AI chat service tells the server whether the round has the crawling tool.
- Adding and deleting a website are recorded in the audit trail (by the website id) and in the room history
  and its report (with the address); the table is part of the portal backup.

## Capabilities

### New Capabilities

None. Knowledge rooms, their listing and the knowledge a chat round gets are governed by `ai-agents`.

### Modified Capabilities

- `ai-agents`: new requirements for the websites of a Knowledge room (the four new operations above), for
  the listing of a Knowledge room through `getFolderByFolderId` (found by "The AI rooms section", "Prerequisites
  and settings of the AI rooms" and "Rights on a Knowledge room's files" of "Vectorization of knowledge"),
  and for the websites a chat round gets (found by "Searching knowledge in a chat", `aiContextGetKnowledgeFolders`,
  and "Web-search passthrough", `aiWebSearchPassthroughContents`), and for the indexing of a website's page. One
  existing requirement is MODIFIED: "Indexing state of a Knowledge room" counts the room's websites.
- `history-and-audit`: "Actions that produce a history entry" is MODIFIED, its complete tracked set gains
  `KnowledgeWebsiteAdded` and `KnowledgeWebsiteDeleted`; how those entries and their report rows read is an ADDED
  requirement of `ai-agents`.

## Breaks current behaviour

None for existing data and callers; the effects below appear only once a room holds websites.

- `getFolderByFolderId` of a Knowledge room: the response gains `websites`. While the room holds no website it
  is an empty list, and `files`, `folders`, `total`, `count` and paging are what they are today. Once it holds
  websites, they take the first positions of the paged list, `total` and `count` include them, and the files
  move to later pages. A caller that pages by `startIndex` plus the number of `files` and `folders` it received
  will ask for overlapping pages. Affected: the web client (../client), which has to read `websites` and page
  by `count`; the published SDKs and the OpenAPI document, which gain the field and four operations after
  regeneration. Listings of every other folder, room and section are unchanged (no `websites` field).
- Webhooks: no trigger is added or changed; a website is not a file or a folder.
- Socket events: one new event, with the commands `create`, `delete` and `update` (the end of a website's
  indexing); no existing event changes its name, room or payload. `s:modify-folder` is not
  reused, because the web client treats every entry of a type other than file as a folder and website ids
  would collide with folder ids.
- Backup and restore: a new table is backed up and restored with the room. A backup made before the change
  restores rooms without websites.
- Portal migration (data import): imports carry no websites; nothing changes for them.
- AI chat: a round with Knowledge rooms that hold no website, or without the crawling tool, gets the same
  prompt and tools as today.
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
  Monolith), a new OpenSearch index `knowledge_website_embeddings`, the room's indexing state over its websites.
- AI: a new `IAiToolFactory` next to the knowledge search, independent of vectorization; a new field of the
  tool context.
- AI chat service (`common/ASC.AI.Chat`, TypeScript): sends whether the round's tool set has
  `web_crawling`.
- SDKs and OpenAPI documents: regenerated for the new field and operations.
