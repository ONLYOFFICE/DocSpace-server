# Spec Delta

## ADDED Requirements

### Requirement: Adding a website to a Knowledge room

`addKnowledgeWebsite` SHALL add an address to a Knowledge room and answer it with `id`, `url`, `title`, `createdBy`
and `created`. The address SHALL be an absolute `http` or `https` URL with a host and no user name, space or control
character, at most 2 048 characters after trimming, else 400; the same address twice in a room SHALL answer 409. It
SHALL need `security.CreateWebsite` of the room (403) and answer 404 for any id that is no Knowledge room.

#### Scenario: Website added

- **WHEN** the owner adds `https://203.0.113.1/help` to a Knowledge room
- **THEN** the answer holds a positive `id`, that `url`, the owner as `createdBy` and the time of the call as `created`

#### Scenario: Address with surrounding spaces

- **WHEN** the owner adds ` https://203.0.113.1/pricing ` to a Knowledge room
- **THEN** the stored `url` is `https://203.0.113.1/pricing`

#### Scenario: Longest address

- **WHEN** the owner adds an `https` address of 2 048 characters
- **THEN** the system answers 200 with that address

#### Scenario: Address above the maximum

- **WHEN** the owner adds an `https` address of 2 049 characters
- **THEN** the system answers 400 and nothing is added

#### Scenario: Address with a space, a control character or a user name

- **WHEN** the owner adds `https://example.com/a b`, an address with a line feed or a bell character inside, or
  `https://user:secret@example.com/`
- **THEN** the system answers 400 and nothing is added

#### Scenario: Address that is no web address

- **WHEN** the owner adds an empty address, a `url` that is missing or `null`, `example.com/pricing`, `/help`, `ftp://example.com/file` or `mailto:a@example.com`
- **THEN** each call answers 400 and nothing is added

#### Scenario: Same address twice

- **WHEN** the owner adds `https://203.0.113.1/pricing` to a Knowledge room that already holds it
- **THEN** the system answers 409 and the room still holds one such website

#### Scenario: Same address after a delete

- **WHEN** the owner deletes a website of a Knowledge room and adds its address to the room again
- **THEN** the add answers 200 with a new `id` and the room holds one such website

#### Scenario: Same address in two rooms

- **WHEN** the owner adds `https://203.0.113.1/pricing` to two Knowledge rooms
- **THEN** both calls answer 200

#### Scenario: Who may add

- **WHEN** a Content creator and a Room manager of a Knowledge room add a website, and a Viewer of it tries
- **THEN** the first two answer 200 and the Viewer 403

#### Scenario: Id that is no Knowledge room

- **WHEN** the owner calls `addKnowledgeWebsite` with the id of an Instructions room, of an AI project, of a Custom room, of a folder and with an id no room has
- **THEN** each call answers 404

#### Scenario: Room deleted during the call

- **WHEN** the deletion of a Knowledge room ends while `addKnowledgeWebsite` checks an address for it
- **THEN** the system answers 404 and the add is neither audited nor reported to the clients

#### Scenario: Room cannot be read after the website is stored

- **WHEN** `addKnowledgeWebsite` stores a website and the read of its room that follows fails
- **THEN** the call fails with that failure, and the website is marked deleted, neither audited nor reported to the
  clients nor queued for indexing

#### Scenario: Vectorization switched off after the room was made

- **WHEN** vectorization is switched off and the owner adds a website to an existing Knowledge room
- **THEN** the system answers 403, as adding a file there does

#### Scenario: Web search off

- **WHEN** the portal has no web search and the owner adds a website to a Knowledge room
- **THEN** the system answers 403 and nothing is added, while a file can still be added to the room

### Requirement: Adding a website changes the Knowledge room

A website that `addKnowledgeWebsite` stores SHALL make the caller and the time of the call the author and the date of
the last change of the Knowledge room. An add refused because the room holds the address, and
`deleteKnowledgeWebsite`, SHALL leave both as they are.

#### Scenario: Content creator adds a website

- **WHEN** a Content creator adds a website to a Knowledge room that the owner changed last, years ago
- **THEN** the last change of the room is the time of the call, by the Content creator

#### Scenario: Address the room holds

- **WHEN** a Content creator adds an address the room already holds
- **THEN** the system answers 409 and the date and the author of the last change of the room stay

#### Scenario: Website deleted

- **WHEN** the owner deletes a website of a Knowledge room that a Content creator changed last
- **THEN** the date and the author of the last change of the room stay

### Requirement: A room tells whether a website may be added

The `security` of a room SHALL carry `CreateWebsite`, true only for a Knowledge room whose `security.Create` is true
for the caller while web search is on for the portal. Web search is on while the AI search service of the wallet is
enabled on a portal with the AI gateway, and while a web-search configuration is stored on any other portal.

#### Scenario: Web search on

- **WHEN** a Content creator and a Viewer read a Knowledge room of a portal with web search
- **THEN** `security.CreateWebsite` is true for the Content creator and false for the Viewer

#### Scenario: Web search off, files still allowed

- **WHEN** the owner reads a Knowledge room of a portal without web search
- **THEN** its `security.Create` is true and its `security.CreateWebsite` is false

#### Scenario: Vectorization off

- **WHEN** vectorization is off on a portal with web search and the owner reads a Knowledge room
- **THEN** its `security.Create` and `security.CreateWebsite` are false

#### Scenario: Other rooms

- **WHEN** the owner of a portal with web search reads an Instructions room and a Custom room
- **THEN** `security.CreateWebsite` is false for each

### Requirement: Clients are told when web search or vectorization is switched

When `changeTenantWalletServiceState` switches `AISearch`, when a web-search configuration is stored or cleared, and
when `aiSettingsSetVectorization` stores or removes the embedding provider, the clients of the portal SHALL receive the
AI configuration event, after which they read `security` again. A failure to send it SHALL be logged and SHALL NOT
fail the call.

#### Scenario: Configuration stored and cleared

- **WHEN** a DocSpace admin of a self-hosted portal stores a web-search configuration, then clears it
- **THEN** a client of the portal receives the AI configuration event after each call

#### Scenario: AI search service switched

- **WHEN** the owner switches `AISearch` on, then off
- **THEN** a client of the portal receives the AI configuration event after each call

#### Scenario: Vectorization reset

- **WHEN** the owner of a self-hosted portal sets the vectorization `type` to `None`
- **THEN** a client of the portal receives the AI configuration event

### Requirement: The host of an added website is checked through DNS

`addKnowledgeWebsite` SHALL resolve the host of a well-formed address after the room and the right are checked
and before the address is stored, and SHALL NOT request the address itself. A host that does not exist, a
host that is or resolves to a blocked address (`webhooks:blacklist`) and a host for which DNS does not answer
within 3 s or fails otherwise SHALL answer 400 with one text for all of them.

#### Scenario: Loopback and private addresses

- **WHEN** `webhooks:blacklist` is not set (the loopback, private, shared, link-local and `0.0.0.0/8` ranges are
  blocked) and the owner adds `http://127.0.0.1/`, `http://10.0.0.1/` or `http://[::1]/` to a Knowledge room
- **THEN** each call answers 400 and nothing is added

#### Scenario: Host that does not exist

- **WHEN** the owner adds `https://nothing.invalid/` and DNS answers that no such name exists, or that the name has
  no addresses
- **THEN** the system answers 400 with the text of a blocked address and nothing is added

#### Scenario: DNS without an answer

- **WHEN** the owner adds an address whose host DNS does not resolve within 3 s
- **THEN** the system answers 400 with the text of a blocked address and nothing is added

### Requirement: Listing the websites of a Knowledge room

`getKnowledgeWebsites` SHALL answer one page of a Knowledge room's websites with the number that match as the
total; `filterValue` SHALL keep those whose address or page title holds it, case-insensitive. Read access to the room SHALL
be needed (403), 404 for any other id. `count` SHALL be 1 to 100, 100 when omitted, `startIndex` 0 or more,
else 400.

#### Scenario: Filtered by address

- **WHEN** the owner lists the websites of a Knowledge room to which `https://203.0.113.1/a`, `https://203.0.113.1/b` and `https://203.0.113.1/c` were added in that order with `filterValue` `/B`
- **THEN** the page holds `https://203.0.113.1/b` only and the total is 1

#### Scenario: Filtered by title

- **WHEN** a Knowledge room holds `https://203.0.113.1/a` with the title `Pricing - Example` and `https://203.0.113.1/b` without one, and the owner lists its websites with `filterValue` `pricing`
- **THEN** the page holds a only and the total is 1

#### Scenario: Room without websites

- **WHEN** the owner lists the websites of a Knowledge room that holds files only
- **THEN** the page is empty and the total is 0

#### Scenario: Reader of the room

- **WHEN** a Viewer of a Knowledge room lists its websites, and a User with no role in it tries
- **THEN** the Viewer gets the page and the User 403

#### Scenario: One page

- **WHEN** the owner lists the websites of a Knowledge room to which `https://203.0.113.1/a`, `https://203.0.113.1/b` and `https://203.0.113.1/c` were added in that order with `count` 1, `startIndex` 1 and no sort
- **THEN** the page holds `https://203.0.113.1/b` only and the total is 3

#### Scenario: Start index past the end

- **WHEN** the owner lists the websites of a Knowledge room that holds three with `startIndex` 3
- **THEN** the page is empty and the total is 3

#### Scenario: Count of zero

- **WHEN** the owner calls `getKnowledgeWebsites` with `count` 0
- **THEN** the system answers 400

#### Scenario: Negative count

- **WHEN** the owner calls `getKnowledgeWebsites` with `count` -1
- **THEN** the system answers 400

#### Scenario: Count above the maximum

- **WHEN** the owner calls `getKnowledgeWebsites` with `count` 101
- **THEN** the system answers 400

#### Scenario: Empty count

- **WHEN** the owner calls `getKnowledgeWebsites` with `count` sent without a value
- **THEN** the system answers 400

#### Scenario: Largest count

- **WHEN** the owner calls `getKnowledgeWebsites` with `count` 100 and `startIndex` 0 for a room with three websites
- **THEN** the system answers 200 with the three websites

#### Scenario: Negative start index

- **WHEN** the owner calls `getKnowledgeWebsites` with `startIndex` -1
- **THEN** the system answers 400

#### Scenario: Id that is no Knowledge room

- **WHEN** the owner calls `getKnowledgeWebsites` with the id of an Instructions room, of a Custom room and with an id no room has
- **THEN** each call answers 404

### Requirement: Order of the websites of a Knowledge room

The websites SHALL be ordered by `sortBy` and `sortOrder`: `AZ` by the title of the page, or by the address
without its scheme while there is none, `Author` by the creator's account id, any other file sort field or none by
creation time; with neither sent the newest come first; ties SHALL be ordered by id.
A `sortBy` that is not a file sort field SHALL answer 400.

#### Scenario: Newest first

- **WHEN** the owner adds `https://203.0.113.1/a`, `https://203.0.113.1/b` and `https://203.0.113.1/c` in that order and lists the websites with no sort
- **THEN** the page holds c, b and a in that order and the total is 3

#### Scenario: Sorted by name, no website indexed

- **WHEN** the owner lists the same websites with `sortBy` `AZ` and `sortOrder` ascending
- **THEN** the page holds a, b and c in that order

#### Scenario: Sorted by name, titles and addresses

- **WHEN** a Knowledge room holds websites with the titles `Help` and `Cats` and, without a title, `https://docs.example.com/` and `http://faq.example.com/`, and the owner lists them with `sortBy` `AZ` and `sortOrder` ascending
- **THEN** the page holds `Cats`, `https://docs.example.com/`, `http://faq.example.com/` and `Help` in that order

#### Scenario: Sort that does not apply

- **WHEN** the owner lists the same websites with `sortBy` `Size` and `sortOrder` descending
- **THEN** the page holds c, b and a in that order

#### Scenario: Sort field that does not exist

- **WHEN** the owner lists the websites with `sortBy` `typo` or `999`
- **THEN** each call answers 400

### Requirement: Deleting a website of a Knowledge room

`deleteKnowledgeWebsite` SHALL remove one website of a Knowledge room. Whoever may delete any file of the room,
and the creator of the website while they may create content in the room, SHALL be allowed; others SHALL get
403. A website id that the room does not
hold, and a room id that is no Knowledge room, SHALL answer 404.

#### Scenario: Creator deletes

- **WHEN** a Content creator deletes a website they added
- **THEN** the system answers 200 and `getKnowledgeWebsites` no longer lists it

#### Scenario: Creator made a Viewer

- **WHEN** a Content creator adds a website, becomes a Viewer of the room and deletes it
- **THEN** the system answers 403 and the website stays

#### Scenario: Owner deletes their own website while vectorization is off

- **WHEN** vectorization is off on the portal and the owner deletes a website they added
- **THEN** the system answers 200 and the website is gone

#### Scenario: Creator deletes while web search is off

- **WHEN** web search is off on the portal and a Content creator deletes a website they added
- **THEN** the system answers 200 and the website is gone

#### Scenario: Room manager deletes another's website

- **WHEN** a Room manager deletes a website a Content creator added
- **THEN** the system answers 200

#### Scenario: Content creator deletes another's website

- **WHEN** a Content creator deletes a website another Content creator added
- **THEN** the system answers 403 and the website stays

#### Scenario: Website of another room

- **WHEN** the owner deletes, through Knowledge room A, the id of a website of Knowledge room B
- **THEN** the system answers 404 and the website of room B stays

#### Scenario: Website already deleted

- **WHEN** the owner deletes the same website twice
- **THEN** the second call answers 404

### Requirement: Websites in the listing of a Knowledge room

`getFolderByFolderId` and `searchFolder` of a Knowledge room SHALL answer `websites` beside `files` and
`folders`, websites first: `startIndex` and `count` run over the websites, then the files, and `total` and
`count` SHALL include the websites. The websites SHALL take the sort the listing resolves for its files (`AZ`
by title, else by address, `Author` by creator, any other by creation time), the files theirs. Other folders and rooms SHALL
answer no `websites`.

#### Scenario: Websites before the files

- **WHEN** the owner lists a Knowledge room with two websites and three files with `count` 4 and `startIndex` 0
- **THEN** `websites` holds the two websites, `files` the first two files, `count` is 4 and `total` is 5

#### Scenario: Page past the websites

- **WHEN** the owner lists the same room with `count` 4 and `startIndex` 4
- **THEN** `websites` is empty and `files` holds the third file only, and `total` is 5

#### Scenario: Page that starts inside the websites

- **WHEN** the owner lists the same room with `count` 2 and `startIndex` 1
- **THEN** `websites` holds the second website and `files` the first file

#### Scenario: Room without websites

- **WHEN** the owner lists a Knowledge room that holds three files and no website
- **THEN** `websites` is empty and `files`, `count` and `total` are those of the files alone

#### Scenario: Other rooms

- **WHEN** the owner lists a Custom room, an Instructions room and My documents
- **THEN** none of the answers carries `websites`

### Requirement: Number of websites of a Knowledge room

A Knowledge room SHALL carry `websitesCount`, the number of its websites in any indexing state, in `getRoomsFolder`,
`getRoomInfo` and `current` of `getFolderByFolderId`; 0 when it holds none. The filters and the page of a listing SHALL
NOT change it, and a deleted website SHALL NOT count. Another room type SHALL NOT carry it.

#### Scenario: Websites in different states

- **WHEN** a Knowledge room holds one file and three websites, one being indexed, one indexed and one whose indexing failed
- **THEN** `websitesCount` is 3 in `getRoomsFolder` with `searchArea=AiHub`, in `getRoomInfo` and in `current` of `getFolderByFolderId`

#### Scenario: Filtered listing

- **WHEN** the owner lists a Knowledge room with two websites with a `filterValue` that one of them matches
- **THEN** `websitesCount` of `current` is 2

#### Scenario: Website deleted

- **WHEN** one of the two websites of a Knowledge room is deleted
- **THEN** `websitesCount` of the room is 1

### Requirement: Filters of a Knowledge room listing and its websites

In `getFolderByFolderId` and `searchFolder` of a Knowledge room, a `filterType` other than None and ByUser and a
metadata filter SHALL leave the websites out of the page and of `total`, and `filterValue` SHALL keep the websites
whose address or page title holds it, case-insensitive.

#### Scenario: Filter by type

- **WHEN** the owner lists, or searches with `searchFolder`, a Knowledge room with two websites and three documents with `filterType` Documents
- **THEN** `websites` is empty and `total` is 3

#### Scenario: Search text

- **WHEN** the owner lists, or searches with `searchFolder`, a Knowledge room holding `https://203.0.113.1/pricing` and a file `pricing.docx` with `filterValue` `pricing`
- **THEN** the page holds that website and that file and `total` is 2

### Requirement: Filters of a Knowledge room listing by extension and by creator

In `getFolderByFolderId` of a Knowledge room, `extension` SHALL leave the websites out of the page and of `total`, and
`userIdOrGroupId` with `excludeSubject` SHALL select them by their creator as it selects files by theirs, a group by
the creators among its members.

#### Scenario: Creator filter

- **WHEN** the owner lists a Knowledge room with `userIdOrGroupId` of a Content creator who added one of its two websites
- **THEN** `websites` holds that one website

#### Scenario: Group filter

- **WHEN** the owner lists a Knowledge room with `filterType` ByUser and `userIdOrGroupId` of a group whose two members
  added two of its four websites
- **THEN** `websites` holds those two websites and `total` is 2

### Requirement: Websites go with their Knowledge room

Deleting a Knowledge room SHALL delete its websites. A portal backup SHALL hold the websites of its Knowledge
rooms, and a restore SHALL bring them back in the restored rooms with their creators. The backup holds no text of
their pages, so a restored website SHALL be `Failed`, which allows indexing it again.

#### Scenario: Room deleted

- **WHEN** the owner deletes a Knowledge room that holds websites and creates a new Knowledge room
- **THEN** `getKnowledgeWebsites` of the deleted room's id answers 404 and the new room holds no website

#### Scenario: Backup and restore

- **WHEN** a portal with a Knowledge room that holds two websites is backed up and restored
- **THEN** `getKnowledgeWebsites` of the restored room lists the same two addresses with the same creators,
  each with `vectorizationStatus` `Failed`

### Requirement: Websites of a user whose data is removed or reassigned

`startRemove` SHALL make the owner of the room the creator (`createdBy`) of each website the removed user added, after
the rooms of that user have passed to their new owner. `startReassign` SHALL make the recipient the creator of each
website the source user added. The websites of other users SHALL keep their creators.

#### Scenario: Websites in the rooms of others

- **WHEN** a user added a website to a Knowledge room of the portal owner and one to a Knowledge room of a Room admin,
  another user added one to the portal owner's room, and the data of the first user is removed
- **THEN** the first two websites have the portal owner and the Room admin as `createdBy`, and the third keeps its creator

#### Scenario: Website in the user's own room

- **WHEN** a Room admin added a website to their own Knowledge room and the portal owner removes their data
- **THEN** the portal owner is `createdBy` of the website

#### Scenario: Data reassigned

- **WHEN** a Room admin added a website to a Knowledge room of the portal owner and one to their own, and their data is
  reassigned to another Room admin with the profile kept
- **THEN** the other Room admin is `createdBy` of both websites

### Requirement: Websites of a duplicated Knowledge room

Duplicating a Knowledge room with `duplicateBatchItems` SHALL add each website of the original to the copy, after its
files, with the account that duplicates as `createdBy`, and queue its indexing whatever the state of the original. While web search is off the copies SHALL be `Failed` and none is
queued. When the websites cannot be stored, the copy SHALL hold none of them and the operation ends with an `error`.

#### Scenario: Room with websites in different states

- **WHEN** a Room manager duplicates a Knowledge room with an indexed website titled `Pricing`, one whose indexing failed,
  one being indexed and a deleted one
- **THEN** the copy holds the first three in the order they were added, the first with `title` `Pricing`, each with the
  Room manager as `createdBy`, and each is indexed again
- **AND** the websites of the original keep their ids and states

#### Scenario: Web search off

- **WHEN** web search is off and the owner duplicates a Knowledge room that holds an indexed website
- **THEN** the copy holds the website with its `title` and `vectorizationStatus` `Failed`, and no indexing is queued

#### Scenario: Many websites

- **WHEN** the owner duplicates a Knowledge room with 60 websites
- **THEN** the copy lists the 60 websites in the order the originals were added

#### Scenario: History of the copy

- **WHEN** a Room manager duplicates a Knowledge room with two websites
- **THEN** the history of the copy holds `KnowledgeWebsiteAdded` of each by the Room manager, with the `id` the website has in the copy

### Requirement: Vectorization of a website

`addKnowledgeWebsite` SHALL queue the indexing of the page, read through the portal's web-search provider, and answer
`vectorizationStatus` `InProgress`, which `getKnowledgeWebsites` and the room's listing carry too. An indexing that
ends SHALL leave `Completed`, or `Failed`, also when it cannot be queued; one that stops, or whose outcome cannot be
stored, leaves `InProgress`. Only `retryKnowledgeWebsitesVectorization` SHALL index a website again.

#### Scenario: Website added

- **WHEN** the owner adds a website
- **THEN** the answer carries `vectorizationStatus` `InProgress`

#### Scenario: Page not read

- **WHEN** the owner adds a website whose page the web-search provider does not read, or web search is switched off
  before its indexing starts
- **THEN** `getKnowledgeWebsites` and `getFolderByFolderId` of the room list it with `vectorizationStatus` `Failed`
  once its indexing ends

#### Scenario: Page indexed

- **WHEN** the owner adds a website whose page the provider reads with text
- **THEN** its `vectorizationStatus` becomes `Completed` and the chunks of the page are stored

#### Scenario: Page without text

- **WHEN** the provider reads the page of an added website and the page holds no text
- **THEN** its `vectorizationStatus` becomes `Failed` and no chunk of it is stored

#### Scenario: Indexing stopped

- **WHEN** the process that indexes a website stops before the indexing ends
- **THEN** the website stays `InProgress` until a user indexes it again

#### Scenario: Indexing started a second time

- **WHEN** the indexing of a website that is already `Completed` is started a second time by a repeated message
- **THEN** its status and its chunks stay as they are and the page is not read again

### Requirement: The search index is asked before the page is read

An indexing SHALL delete the chunks that earlier ones left of the website before it reads the page, whatever the page
then holds. When the search index is not configured, cannot be reached or answers with an error at that moment, the
page SHALL NOT be read and the website becomes `Failed`.

#### Scenario: Website indexed again

- **WHEN** chunks of a failed indexing are left and the website is indexed again
- **THEN** they are deleted before the page is read

#### Scenario: Search index does not answer

- **WHEN** the search index cannot be reached, or answers with an error, when the indexing of a website starts
- **THEN** the web-search provider is not asked for the page and the website becomes `Failed`

### Requirement: Chunks of a failed indexing

When the indexing of a website ends `Failed`, the chunks it stored SHALL be deleted. When that delete fails, or it is
not known whether another indexing of the website runs, the chunks stay and the failure SHALL be logged: the knowledge
search MAY find them until the next indexing of the website, or the background delete of a deleted website, deletes them.

#### Scenario: Search index refuses a part of the page

- **WHEN** the search index refuses some chunks of a page and stores the others
- **THEN** the website becomes `Failed` and the stored chunks are deleted

#### Scenario: Not known whether another indexing runs

- **WHEN** an indexing fails and the store of the heartbeats does not answer
- **THEN** the website becomes `Failed` and its chunks stay

### Requirement: A failed indexing leaves the website to another one

An indexing that fails SHALL leave the chunks and the status of the website as they are when it finds that another
indexing holds the website's heartbeat, or that another one has already ended `Completed`.

#### Scenario: Another indexing runs

- **WHEN** an indexing fails while another indexing of the same website holds its heartbeat
- **THEN** the website stays `InProgress`, no chunk of it is deleted and no updated-website event is sent

#### Scenario: Another indexing has ended

- **WHEN** an indexing fails after another indexing of the same website ended `Completed`
- **THEN** the website stays `Completed` and keeps its chunks

### Requirement: Title of a website

`getKnowledgeWebsites`, `addKnowledgeWebsite`, `retryKnowledgeWebsitesVectorization` and the listing of the room SHALL
carry a `title` of each website: the title of its page as the last indexing that ended `Completed` read it, without
surrounding spaces and cut to 400 characters. While there is none, `title` SHALL be the website's `url`, or in a
duplicated room the `title` of the original.

#### Scenario: Page with a title

- **WHEN** the indexing of a website whose page has the title `Pricing - Example` ends `Completed`
- **THEN** `getKnowledgeWebsites` and the listing of the room carry `title` `Pricing - Example`

#### Scenario: Website not indexed yet

- **WHEN** the owner adds `https://203.0.113.1/help`
- **THEN** the answer carries `title` `https://203.0.113.1/help`

#### Scenario: Indexing failed

- **WHEN** the first indexing of `https://203.0.113.1/pricing` ends `Failed`
- **THEN** the listing of the room carries `title` `https://203.0.113.1/pricing`

#### Scenario: Hit of the knowledge search

- **WHEN** the knowledge search of a chat finds the page of an indexed website
- **THEN** the hit carries the `title` of the website

### Requirement: Chunks of a deleted website

Deleting a website or its Knowledge room SHALL delete the stored chunks of the website's page in the background, after
which the knowledge search no longer finds them. When that delete fails, is not started or meets a running indexing,
a background sweep SHALL start it again on a later pass. `getKnowledgeWebsites` and the listing of the room SHALL NOT
show a deleted website from the moment of its delete.

#### Scenario: Website deleted while indexed

- **WHEN** the owner deletes a website while its indexing runs
- **THEN** the indexing deletes the chunks it stored when it stops, or a later pass of the sweep has them deleted

#### Scenario: Room deleted with indexed websites

- **WHEN** the owner deletes a Knowledge room whose websites are indexed
- **THEN** no chunk of their pages stays once the background delete has run

#### Scenario: Vector store did not answer at the delete

- **WHEN** a website is deleted while the vector store does not answer
- **THEN** `getKnowledgeWebsites` and the listing of the room no longer show it, and its chunks are deleted after a
  pass of the sweep once the store answers again

### Requirement: Clients are told when the indexing of a website ends

When the indexing of a website ends, the clients of the accounts that may read the room SHALL receive the event
that reports an updated website of that room, with the ids of the website and the room, its
`vectorizationStatus` and its `title`, and the readers of the AI rooms section `update-folder` of the room, unless the website was
deleted meanwhile or the send fails, which is logged.

#### Scenario: Indexing failed

- **WHEN** the owner adds a website whose page the web-search provider does not read and a Viewer of the room listens
  to it
- **THEN** the Viewer's client receives the updated-website event with the command, the ids of the website and the
  room, `vectorizationStatus` `Failed` and the address as `title`, and nothing else

#### Scenario: Indexing of a website ends

- **WHEN** the owner watches the AI rooms section and adds a website to a Knowledge room
- **THEN** the owner receives `update-folder` for the room once the website's indexing ends

#### Scenario: Website deleted during indexing

- **WHEN** the owner deletes a website while its indexing runs
- **THEN** no updated-website event is sent for it

### Requirement: Indexing a failed website again

`retryKnowledgeWebsitesVectorization` SHALL queue the indexing of each listed website of a Knowledge room that is
`Failed`, or `InProgress` while no task holds it, and skip the others without an error. It SHALL need
`security.CreateWebsite` of the room (403), and answer 404, queuing nothing, for an id that is no Knowledge room or a
listed website the room does not hold. The answer SHALL list the websites in their state after the call; readers get the
updated-website event of each queued one.

#### Scenario: Failed website

- **WHEN** the owner indexes again a failed website whose page the web-search provider still does not read
- **THEN** the answer lists it with `vectorizationStatus` `InProgress`, and `getKnowledgeWebsites` lists the
  website `Failed` once the new indexing ends

#### Scenario: Website whose indexing stopped

- **WHEN** the owner indexes again a website that is `InProgress` while no task holds it
- **THEN** the answer lists it with `vectorizationStatus` `InProgress`

#### Scenario: Website being indexed or indexed

- **WHEN** the owner lists in one call a failed website and one that is `Completed`
- **THEN** the system answers 200 with the failed one `InProgress` and the `Completed` one `Completed`, which it
  keeps

#### Scenario: Two calls at once

- **WHEN** the owner sends two calls for one failed website at the same time
- **THEN** both answer 200 and list the website `InProgress`

#### Scenario: The list

- **WHEN** the owner sends an empty list, a list of 101 ids, `null` for the list, no list, or one id twice
- **THEN** the system answers 400 to the first four, and lists the website once for the last

#### Scenario: Who may index again

- **WHEN** a Content creator indexes again a failed website another account added, and a Viewer does the same
- **THEN** the Content creator gets 200 and the Viewer 403, which leaves the website `Failed`

#### Scenario: Web search off

- **WHEN** web search is off on the portal and the owner indexes again a failed website
- **THEN** the system answers 403 and the website stays `Failed`

#### Scenario: Website of another room or deleted

- **WHEN** the owner indexes again, through Knowledge room A, a failed website of A together with a website of
  Knowledge room B, or with a deleted website
- **THEN** the system answers 404 and the failed website of A stays `Failed`

#### Scenario: Readers are told

- **WHEN** the owner indexes again a failed website while a Viewer of the room listens to it
- **THEN** the Viewer's client receives the updated-website event with the ids of the website and the room and
  `vectorizationStatus` `InProgress`

### Requirement: A website tells whether it may be indexed again

Each website that `getKnowledgeWebsites`, the listing of its room, `addKnowledgeWebsite` and
`retryKnowledgeWebsitesVectorization` return SHALL carry `security` with `Vectorization` true exactly when
`retryKnowledgeWebsitesVectorization` would queue its indexing for the caller.

#### Scenario: The flag

- **WHEN** the owner and a Viewer read the websites of a room that holds a `Failed`, a `Completed` and an
  `InProgress` website no task holds
- **THEN** the owner reads `Vectorization` true on the `Failed` and the `InProgress` one and false on the
  `Completed` one, and the Viewer reads false on all three

#### Scenario: The flag while web search is off

- **WHEN** web search is off on the portal and the owner reads a `Failed` website
- **THEN** its `Vectorization` is false

### Requirement: Clients are told when a website is added or deleted

After `addKnowledgeWebsite` or `deleteKnowledgeWebsite` stores its change, the clients of the accounts that may
read the room SHALL receive the event that reports a created or a deleted website of that room, with the
ids of the website and the room only, and the readers of the AI rooms section `update-folder` of the room, unless the
send fails, which is logged. A call that changes nothing SHALL send neither.

#### Scenario: Website added

- **WHEN** a Content creator adds a website while a Viewer of the room listens to it
- **THEN** the Viewer's client receives the created-website event with the command and the ids of the website
  and the room and nothing else

#### Scenario: Website deleted

- **WHEN** a Room manager deletes a website while a Viewer of the room listens to it
- **THEN** the Viewer's client receives the deleted-website event with its id

#### Scenario: AI rooms section

- **WHEN** the owner watches the AI rooms section and adds a website to a Knowledge room, or deletes one
- **THEN** the owner receives `update-folder` for the room

#### Scenario: Refused call

- **WHEN** the owner adds an address the room already holds
- **THEN** the system answers 409 and no event is sent

### Requirement: Adding and deleting websites are audited

The portal audit trail SHALL record each website added and each one deleted after the change is stored, unless
the write fails, which is logged. The text of the event SHALL name the room and the website id, not the address.
A refused call SHALL record nothing.

#### Scenario: Add and delete recorded

- **WHEN** the owner adds a website and deletes it
- **THEN** the audit trail holds an added-website and a deleted-website event whose text names the room and the website id and not the address

#### Scenario: Refused call

- **WHEN** a Viewer tries to add a website
- **THEN** the system answers 403 and the audit trail records nothing for it

### Requirement: Websites in the history of a Knowledge room

Each website added to or deleted from a Knowledge room SHALL appear in the room's history (`getFolderHistory`)
as `KnowledgeWebsiteAdded` or `KnowledgeWebsiteDeleted`, with its initiator and `data` holding the website `id`
and `url`; a deleted website keeps its address there. The adds, or the deletes, of one user in one room within
one minute of the clock SHALL fold into one entry, the others in `related`. A refused call SHALL write nothing.

#### Scenario: Add and delete in the history

- **WHEN** the owner adds `https://203.0.113.1/pricing` and a Room manager deletes it
- **THEN** the room history holds `KnowledgeWebsiteDeleted` by the Room manager and `KnowledgeWebsiteAdded` by the owner, each with `data.id` the website id and `data.url` the address

#### Scenario: Two adds within one minute

- **WHEN** the owner adds two websites to the room within one minute of the clock
- **THEN** the room history holds one `KnowledgeWebsiteAdded` entry, and its `related` holds the other add

#### Scenario: Refused calls

- **WHEN** a Viewer tries to add a website, or the owner adds an address the room already holds
- **THEN** the system answers 403, or 409, and the room history holds no entry for that call

### Requirement: Websites in the history report of a Knowledge room

In the history report of a Knowledge room (`createReportFolderHistory`), the action text of an added or a
deleted website SHALL name the address and the room. The portal audit trail SHALL keep naming the website id.

#### Scenario: Report of a room with an added and a deleted website

- **WHEN** the owner adds `https://203.0.113.1/pricing`, deletes it and exports the room history as CSV
- **THEN** the report has a row of the add and a row of the delete, each naming `https://203.0.113.1/pricing` and the room title

### Requirement: Websites of the Knowledge rooms in a chat

The knowledge search of a round SHALL search the indexed pages of the websites of its Knowledge rooms together
with their files, in the same query, and SHALL answer one list in the order the search index gives, at most 5
hits of files and pages together. A hit SHALL hold the title, the text of the chunk and a link: the website's
address for a page; the file's editor link and the file id for a file. Whether the round can open web pages
SHALL NOT matter.

#### Scenario: Files and pages in one list

- **WHEN** a connected Knowledge room holds a file and a website whose indexed texts both match the query
- **THEN** one list holds hits of both, at most 5, and the page's hit links to the website's address with no file id

#### Scenario: Round without the crawling tool

- **WHEN** a round whose tool set has no web crawling tool searches a connected Knowledge room whose website's page matches
- **THEN** the page's hit is in the list

#### Scenario: Room the caller cannot read

- **WHEN** a user chats with a connected Knowledge room they may not read
- **THEN** no page of its websites is found

#### Scenario: No website ever indexed

- **WHEN** no website was ever indexed on the installation and a round searches its Knowledge rooms
- **THEN** the search answers the files' hits and no error

#### Scenario: Vectorization off

- **WHEN** vectorization is switched off
- **THEN** the knowledge search is not offered and nothing of the rooms' websites reaches the round

## MODIFIED Requirements

### Requirement: Indexing state of a Knowledge room

A Knowledge room SHALL carry `vectorizationStatus` in `getRoomsFolder` and `getRoomInfo`, taken over its files and
websites: `Failed` when the indexing of one failed, otherwise `InProgress` while one is indexed, otherwise
`Completed`; null with no queued file and no website. A file taken out of the index SHALL NOT count. Another room
type SHALL NOT carry it. `update-folder` SHALL be sent for the room when `aiVectorizationStartTask` queues its files
and when the indexing of one of them ends.

#### Scenario: One file failed

- **WHEN** a Knowledge room holds a file indexed, one being indexed and one whose indexing failed
- **THEN** the room carries `vectorizationStatus` `Failed` in `getRoomsFolder` with `searchArea=AiHub` and in `getRoomInfo`

#### Scenario: Room without a queued file

- **WHEN** no file of a Knowledge room is queued for indexing and the room holds no website
- **THEN** the room carries no `vectorizationStatus`

#### Scenario: Indexing of an uploaded file ends

- **WHEN** the owner watches the AI rooms section and uploads a file into a Knowledge room
- **THEN** the owner receives `update-folder` for the room once the file's indexing ends

#### Scenario: Website failed

- **WHEN** a Knowledge room holds no file and one website whose indexing failed
- **THEN** the room carries `vectorizationStatus` `Failed` in `getRoomsFolder` with `searchArea=AiHub` and in `getRoomInfo`

### Requirement: Searching knowledge in a chat

A round SHALL search the Knowledge rooms the composer connected (`actionArgs.knowledgeRooms`, at most 20)
or the linked Knowledge rooms of its project, limited to the rooms the caller can read, in one query across
their files and their websites' pages; inside an agent its Knowledge folder is searched when it holds files. The
search tool is offered only while vectorization is enabled and some room is searchable. `aiContextGetKnowledgeFolders` lists the
Knowledge rooms the caller can connect.

#### Scenario: Knowledge rooms to connect

- **WHEN** `aiContextGetKnowledgeFolders` is called by a caller with no Knowledge room, anonymously, or while AI is off
- **THEN** the answer is an empty list, 401 or 403 respectively

#### Scenario: Other room's knowledge

- **WHEN** a user with no access to Knowledge room A chats with room B connected
- **THEN** the content indexed for room A is not found
