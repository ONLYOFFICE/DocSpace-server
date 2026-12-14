# Proposal

## Why

A Knowledge room holds files only, so knowledge that lives on public web pages (a help portal, a pricing page)
has to be copied into documents before an AI chat can use it. The mockups add a second kind of entry to a
Knowledge room, a public website, listed above the files and opened by the model in a chat.

## What Changes

- A Knowledge room gets websites: an absolute `http`/`https` address, who added it and when. No title, no
  stored page content, no indexing. Websites live on the top level of the room (the room is flat) and are
  deleted with it.
- New operations, valid for a Knowledge room only: `getKnowledgeWebsites` (`GET files/rooms/{id}/websites`,
  paged and sorted), `addKnowledgeWebsite` (`POST files/rooms/{id}/websites`) and `deleteKnowledgeWebsite`
  (`DELETE files/rooms/{id}/websites/{websiteId}`). Rights follow the files of the room: who may add a file
  may add a website, who may read the room reads its websites.
- `getFolderByFolderId` of a Knowledge room lists the websites before the files in one paged list: a new
  `websites` field next to `files` and `folders`, with `total` and `count` counting websites too. Each part
  keeps its own sort. A type filter (`filterType`) leaves the websites out; `filterValue` matches their
  address. No other folder, room or section changes.
- A new socket event tells the readers of the room that a website was added or deleted.
- AI chat: a round that searches Knowledge rooms also gets their websites, when the round can open web pages
  (its tool set has the web crawling tool). Up to a fixed number of websites across the connected rooms are
  put into the prompt; above it the prompt names the counts and the model gets a tool that lists the websites
  of a room page by page, with a search by address. The AI chat service tells the server whether the round
  has the crawling tool.
- Adding and deleting a website are recorded in the audit trail; the table is part of the portal backup.

## Capabilities

### New Capabilities

None. Knowledge rooms, their listing and the knowledge a chat round gets are governed by `ai-agents`.

### Modified Capabilities

- `ai-agents`: new requirements for the websites of a Knowledge room (the three new operations above), for
  the listing of a Knowledge room through `getFolderByFolderId` (found by "The AI rooms section", "Prerequisites
  and settings of the AI rooms" and "Rights on a Knowledge room's files" of "Vectorization of knowledge"),
  and for the websites a chat round gets (found by "Searching knowledge in a chat", `aiContextGetKnowledgeFolders`,
  and "Web-search passthrough", `aiWebSearchPassthroughContents`). No existing requirement is modified: they
  are all ADDED.

## Breaks current behaviour

None for existing data and callers; the effects below appear only once a room holds websites.

- `getFolderByFolderId` of a Knowledge room: the response gains `websites`. While the room holds no website it
  is an empty list, and `files`, `folders`, `total`, `count` and paging are what they are today. Once it holds
  websites, they take the first positions of the paged list, `total` and `count` include them, and the files
  move to later pages. A caller that pages by `startIndex` plus the number of `files` and `folders` it received
  will ask for overlapping pages. Affected: the web client (../client), which has to read `websites` and page
  by `count`; the published SDKs and the OpenAPI document, which gain the field and three operations after
  regeneration. Listings of every other folder, room and section are unchanged (no `websites` field).
- Webhooks: no trigger is added or changed; a website is not a file or a folder.
- Socket events: one new event; no existing event changes its name, room or payload. `s:modify-folder` is not
  reused, because the web client treats every entry of a type other than file as a folder and website ids
  would collide with folder ids.
- Backup and restore: a new table is backed up and restored with the room. A backup made before the change
  restores rooms without websites.
- Portal migration (data import): imports carry no websites; nothing changes for them.
- AI chat: a round with Knowledge rooms that hold no website, or without the crawling tool, gets the same
  prompt and tools as today.

No row of `openspec/deviations.md` is touched.

## Impact

- Files: a new EF entity and table (MySQL and PostgreSQL migrations, SaaS and Standalone) with a cascading
  foreign key to the room; a DAO with precompiled queries; `EntryManager.GetEntriesAsync` (the Knowledge room
  branch only); `FolderContentDto` (`websites`); three actions in `AiHubController`; `FileSecurity` reused for
  the rights; `SocketManager` plus the Node route and hub function in `common/ASC.Socket.IO`; audit actions;
  backup declarations.
- AI: a new `IAiToolFactory` next to the knowledge search, independent of vectorization; a new field of the
  tool context.
- AI chat service (`common/ASC.AI.Chat`, TypeScript): sends whether the round's tool set has
  `docspace_web_crawling`.
- SDKs and OpenAPI documents: regenerated for the new field and operations.
