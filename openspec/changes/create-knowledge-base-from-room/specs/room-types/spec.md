# Spec Delta

## ADDED Requirements

### Requirement: Right to make a knowledge base from a room

The `security` of a room SHALL carry `CreateKnowledgeBase`. It SHALL be true only when the room is a Custom,
Collaboration, Public, Form filling or Virtual Data Room on the portal's own storage that is not archived, not a
template and not private, the caller may read it and is not its form filler of a Virtual Data Room, the caller may
create rooms under the AI rooms root, and vectorization is set up. Otherwise it SHALL be false.

#### Scenario: A room admin on a Custom room

- **WHEN** a Room admin who is a member of a Custom room reads the room while vectorization is set up
- **THEN** its `security.CreateKnowledgeBase` is true

#### Scenario: A user or a guest

- **WHEN** a User invited to that room as Content creator, the highest role a User may hold, or a Guest, reads the room
- **THEN** its `security.CreateKnowledgeBase` is false

#### Scenario: A form filler of a Virtual Data Room

- **WHEN** a Room admin invited to a Virtual Data Room as Form filler reads the room, while the listing of the room shows it only the forms of its step
- **THEN** its `security.CreateKnowledgeBase` is false, so it reads neither the summary nor the files of the whole room through a job

#### Scenario: Rooms that are never a source

- **WHEN** the Owner reads a private room, a room on a third-party storage, an archived room, a room template, or an Instructions room, a Knowledge room or an AI project
- **THEN** `security.CreateKnowledgeBase` is false for each

#### Scenario: Vectorization is not set up

- **WHEN** the Owner reads a Custom room on a portal where vectorization is not set up
- **THEN** its `security.CreateKnowledgeBase` is false

### Requirement: Summary of a room as a knowledge-base source

`getKnowledgeBaseSourceSummary` SHALL return, for a room whose `security.CreateKnowledgeBase` is true for the
caller, `eligibleCount` and `eligibleSize` of the files a Knowledge room would take, `skipped` counts by reason,
`protected`, `complete`, and up to 1000 counted `files`, lowest ids first. It SHALL count the files the caller may
read at every depth, outside the form filling system folders, and change nothing; it SHALL stop after 2000 files
or 20 seconds of reading, with `complete` false.

#### Scenario: A mixed room

- **WHEN** the Owner asks for the summary of a room holding three `.docx` files in nested folders, two `.png` files and one `.pdf` over the size limit of a Knowledge room
- **THEN** it reports `eligibleCount` 3, `eligibleSize` as the sum of the three, `skipped.unsupportedFormat` 2, `skipped.tooLarge` 1 and `skipped.noAccess` 0

#### Scenario: The files are named

- **WHEN** the Owner asks for the summary of a room holding a `.docx` in a nested folder, a `.png` and a `.pdf` over the size limit of a Knowledge room
- **THEN** `files` lists the three, with `reason` `None`, `UnsupportedFormat` and `TooLarge`

#### Scenario: One reason per file

- **WHEN** a file is both of an unsupported format and over the size limit
- **THEN** it is counted once, under `unsupportedFormat`; a readable file the caller may not copy is counted under `noAccess` whatever its format and size

#### Scenario: Files the caller cannot read

- **WHEN** a Room admin invited to a Form filling room as Form filler asks for its summary while one form is started and another is not
- **THEN** `files` and the counts hold the started form only

#### Scenario: An empty room

- **WHEN** the summary of a room with no files is asked for
- **THEN** every count and `eligibleSize` are 0

#### Scenario: Form filling room

- **WHEN** the summary of a Form filling room with a form in its root and filled-in forms in its system folders is asked for
- **THEN** only the form in the root is counted

#### Scenario: A large room

- **WHEN** the summary of a room holding more than 2000 files is asked for
- **THEN** `complete` is false and the counts cover the 2000 files with the lowest ids; a room of fewer files gets `complete` true

#### Scenario: No right or no room

- **WHEN** a caller whose `security.CreateKnowledgeBase` is false for the room asks for its summary, or the id names no room
- **THEN** the system answers 403 for the first and 404 for the second; anonymous gets 401

### Requirement: Protected source rooms

The summary SHALL report `protected` true when the room has a watermark, has the download restriction turned on, or
is a Virtual Data Room, and false otherwise. `createKnowledgeBaseFromRoom` SHALL refuse a protected room (400)
unless the request carries `confirmProtected` true, and SHALL ignore `confirmProtected` for a room that is not
protected.

#### Scenario: A Virtual Data Room without confirmation

- **WHEN** `createKnowledgeBaseFromRoom` is called for a Virtual Data Room without `confirmProtected`, or with it false
- **THEN** the system answers 400 and creates no room

#### Scenario: Confirmed

- **WHEN** it is called for a Custom room with the download restriction on and `confirmProtected` true
- **THEN** the job starts

#### Scenario: Not protected

- **WHEN** it is called for a Custom room without protection and without `confirmProtected`
- **THEN** the job starts

### Requirement: Starting a knowledge base from a room

`createKnowledgeBaseFromRoom` SHALL start a job for a room whose `security.CreateKnowledgeBase` is true for the
caller and return its status. Before queueing it SHALL answer as `createRoom` does for a Knowledge room the caller
may not create, without vectorization or at the plan's AI room limit, and 400 for a bad `title`. It SHALL NOT read
the files of the room. While the caller's job is in progress, it SHALL return that job, whatever room it names.

#### Scenario: Started

- **WHEN** the Owner calls it for a Custom room with eligible files and the title "Contracts"
- **THEN** the answer is a status with `isCompleted` false or true and no `error`

#### Scenario: Title boundaries

- **WHEN** it is called without `title`, with an empty or whitespace title, or with a title of 171 characters
- **THEN** the system answers 400 and creates no room, while a title of 170 characters is accepted

#### Scenario: Nothing eligible

- **WHEN** it is called for a room that holds only `.png` files, or no files
- **THEN** the job starts and ends with an `error` and `roomId` -1, and no Knowledge room is created

#### Scenario: No right or no room

- **WHEN** it is called by a User, for a private room, for a Knowledge room, or with an id that names no room
- **THEN** the system answers 403 for the first three and 404 for the last; anonymous gets 401

#### Scenario: A second start

- **WHEN** the caller starts a second job while their first one is queued or running
- **THEN** no second room is created and the status of that job is returned, whichever room the second start names

### Requirement: What the job creates

The job SHALL create a Knowledge room under the AI rooms root, titled by the request, owned by the caller and with
no other member, link, logo, tag, quota or setting taken from the source, and SHALL copy into its root the current
version of every eligible file at any depth of the source. A copy whose name is taken SHALL get a free name. The
source room SHALL NOT be changed. Each copied file is queued for vectorization as any file saved into a Knowledge
room is.

#### Scenario: Nested folders are flattened

- **WHEN** the job runs for a room with `a.docx` in its root and `a.docx` and `b.md` in a nested folder
- **THEN** the new room holds three files and no folder, two of them named after `a.docx` with different titles, and each has a vectorization status

#### Scenario: Nothing carried over

- **WHEN** the source is a Public room with three members, an external link, a tag and a logo
- **THEN** the new room lists only the caller in its members and has no link, tag or logo, and the source keeps all of them

#### Scenario: Counted as an AI room

- **WHEN** the job ends
- **THEN** the new room is listed in the AI rooms section as a Knowledge room (`roomType` KnowledgeRoom) and counts toward the `aiagent` limit of the plan

### Requirement: Files the job skips

The job SHALL skip, without failing, a file a Knowledge room does not accept (format, size), a file the caller
may not copy or download, and a file whose copy fails, and report the numbers in `copiedCount` and `skippedCount`.
It decides when it runs, whatever the summary said. When no file was copied, or the job fails as a whole, it SHALL
report an `error` and delete its copies and room: `roomId` is -1 then, or names a room it could not delete or that
holds a folder or a file it did not copy.

#### Scenario: Some files skipped

- **WHEN** the job runs for a room with three `.docx` files and two `.png` files
- **THEN** the status ends with `copiedCount` 3, `skippedCount` 2 and no `error`, and the new room holds three files

#### Scenario: No file could be copied

- **WHEN** the copy of the only eligible file fails
- **THEN** the status ends with an `error` and `roomId` -1, and no Knowledge room of that title is left

#### Scenario: A file someone else added

- **WHEN** the job fails after the creator of the new room uploaded a file into it
- **THEN** the job deletes only its own copies, announcing each as a deleted file, keeps the room with that file, and `roomId` names the room

#### Scenario: The create fails after the room was saved

- **WHEN** the creation of the Knowledge room fails after the room was saved, in a step other than its announcements
- **THEN** the status ends with an `error` and `roomId` -1, and the saved room stays

### Requirement: Status of the job

`getKnowledgeBaseCreatingStatus` SHALL return the caller's own job: `roomId`, `progress` from 0 to 100, `error`,
`isCompleted`, `copiedCount` and `skippedCount`. It SHALL be read-only and SHALL return an answer without
`response` when the caller has no job record. It SHALL show the job of the caller's latest start, kept about a minute after the job ends
or until the next start. A job whose worker stopped SHALL hold the account no longer than 3 minutes.

#### Scenario: Polling to the end

- **WHEN** the caller polls after a successful start
- **THEN** a poll ends with `isCompleted` true, `progress` 100, no `error` and the `roomId` of the new Knowledge room

#### Scenario: A job whose worker stopped

- **WHEN** the worker of the caller's job stops before the job ends
- **THEN** within 3 minutes the answer has no `response`, the next start is accepted, and the stopped job's room stays

#### Scenario: Another account

- **WHEN** a second Room admin polls while the first one's job is running
- **THEN** the answer has no `response`

#### Scenario: Anonymous

- **WHEN** the status is asked for without authentication
- **THEN** the system answers 401
