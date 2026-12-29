# Design

## Context

See `proposal.md` for the motivation. The product decisions were taken by the feature owner on 2026-12-09; the paired
client change `create-knowledge-base-from-room` in `../client` holds them. Read at commit `0a16087981`.

Existing behaviour the design relies on:

- `room-types`, "Rooms of the AI rooms section": a Knowledge room is created under the AI rooms root, takes a title,
  colour, cover, tags, logo and a quota and no other setting, and counts toward the `aiagent` limit. The job creates
  its room through that same path (`FileStorageService.CreateRoomAsync`), so the limit, the vectorization check
  (`CheckKnowledgeRoomCreationAsync`) and the webhook of a created Knowledge room are not reimplemented. The audit
  record of the created room is the exception: that path takes the headers of the current request for it and a job
  has none, so the job writes the record itself with the headers of the request that started it.
- `room-types`, "Creating a room from a template": the pattern of a queued job with a per-caller status
  (`VirtualRoomsController.CreateRoomFromTemplate`, `RoomTemplatesWorker`, `CreateRoomFromTemplateOperation`,
  `RoomFromTemplateStatusDto`). The controller checks the caller before queueing, because a refusal found only by
  the job reaches the caller too late.
- `file-operations`: a Knowledge room holds no folders, and a file copied into it is validated and queued for
  vectorization when it is saved (`FileDao.CopyFileAsync` saves through `SaveFileAsync`, which runs
  `ValidateKnowledgeRoomFile`); a copy gets a free title (`GetAvailableTitleAsync`). The checks a copy of a live file
  needs are in `CopyPermissionsCheck`: `CanCopyAsync`, `CanDownloadAsync`, the private-room rule, and the format and
  size limits of a Knowledge target.
- `ai-agents`, "The AI rooms section": the AI rooms root grants `Create` to everyone but users and guests.

The changes the proposal lists under "Breaks current behaviour" store nothing new, so there is no stored data to keep consistent.

## Goals / Non-Goals

**Goals:**

- One job that makes the room and fills it, with every refusal the caller can cause answered before queueing.
- The same file rules as `copyBatchItems` into a Knowledge room; no second definition of "a file a Knowledge room
  accepts".
- A failed job takes back the room it made, unless the room holds a folder or a file the job did not copy. Where it
  keeps the room (see "What an interruption leaves"), the status keeps naming the room.

**Non-Goals:**

- Changing `copyBatchItems`, `duplicateBatchItems` or the template operations.
- A cap on the files of one job, a cost estimate, or a pre-check of AI credits.
- Synchronisation with the source room.

## Decisions

### A new job, not the template job and not a batch copy

`CreateRoomFromTemplateOperation` refuses an AI room type and copies a template as a whole with no rights check per
file. `copyBatchItems` refuses folders for a Knowledge target and cannot create the room. The new job takes the shape
of the template job (queue, per-caller record, room deleted on failure) and the checks of the batch copy.

Because `FileDao.CopyFileAsync` checks no rights, the job MUST ask for every file what `CopyPermissionsCheck` asks,
through one shared method that the summary uses as well, so the summary and the job cannot drift apart. A file that
fails a check is skipped and counted; only a failure of the room creation or of the job itself fails the job.

### The job runs as the caller

As the template job does, it authenticates as the account that started it. It checks the right on the source room
and the access to every file once, when it starts reading the room, so the rights of that account when the job runs
decide, not those at start time. Access is not asked again per copy; format and size are, when the copy is saved.

### Flattening

The job reads the files at every depth of the source, page by page in the order of their ids, one query per page for
the whole tree (`IFileDao.GetTreeFilesPageAsync`), and copies each eligible file into the root of the new room. It
leaves out the files under a form filling system folder (`DocSpaceHelper.FormsFillingSystemFolders`), in a Form
filling room or a Virtual Data Room, so filled-in forms are not copied.

### An empty result is a failure

The start does not read the files of the room. The job finds that no file is eligible before it creates the room and
ends with an error. If it copies nothing, it deletes the room and reports an error rather than leaving an empty
Knowledge room the caller did not ask for.

### Protection is confirmed on the server

`protected` is derived from the room's own settings and type. The start refuses a protected room without
`confirmProtected`, so the consent does not depend on the client showing a dialog. Copying itself stays allowed: the
security rules already let a role above a reader copy out of such a room.

### The right is computed with the room

`CreateKnowledgeBase` joins the room's `security` like `Duplicate` and `CreateRoomFrom`, so clients do not recompute
eligibility. It does not look at the files: a room with nothing eligible still carries the right, and the summary
answers that.

### Routes

`GET api/2.0/files/rooms/{id}/knowledgebase/summary`, `POST api/2.0/files/rooms/{id}/knowledgebase`,
`GET api/2.0/files/rooms/knowledgebase/status`, next to the template routes of the rooms controller.

## Risks / Trade-offs

- [A large room queues many vectorization tasks at once] → accepted by the owner; the summary gives the client the
  numbers to warn with. A cap can be added later as a 400 of the start.
- [Vectorization fails when credits run out; the room then reports a failed state] → existing behaviour of any
  Knowledge room; out of scope.
- [Content of a protected room reaches a wider audience] → explicit `confirmProtected`; the new room has the caller
  as its only member.
- [Reading a very large room in a request] → the summary looks at no more than
  `KnowledgeBaseSourceReader.MaxSummaryFiles` (2000) files and counts for no longer than `SummaryDeadline` (20 s);
  past either, or when the request is cancelled, it stops, and it answers `complete` false after the first two. It
  reads `PageSize` (500) files per query, each page whole before the access checks of its files, and loads the shares
  of a file once for its three checks. The start reads no file. The job reads the whole room the same way, without a
  cap, and stops when its operation is cancelled. This replaces the exact summary of task 5.2 after review finding
  R1 (2026-12-11). No measurement on a large room was taken.
- [The record of a job is dropped by the queue when it is not published for a while] → the record lives
  `CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds` (11 minutes) after its last publish, the window of
  `FormFillingReportTask`, passed to `RegisterQueue` (review finding of 2026-12-11). While a job waits for a thread,
  the worker that holds it publishes its record every third of that window, and once more when a thread takes the job
  (`DistributedTaskQueue.cs::RefreshWaitingTasks, PublishTakenTask`), so a long wait does not end it. A running
  job publishes after a file it read, copied or deleted, at most every `ProgressInterval` (10 s); there is no timer of
  its own. A single copy or deletion of one file longer than 11 minutes leaves the record unpublished, and the cleaner
  drops it and cancels the job. Accepted.
- [A worker that stops in the middle of a job] → the queue's cleaner, in a process that runs the queue, removes the
  record of a stopped worker's job 11 minutes after its last publish; until then the status lists it as running. The
  stopped job takes nothing back, and its room stays.
- [How many jobs run at once] → `CreateKnowledgeBaseOperation.MaxThreadsCount` (5) per worker process, set in the code
  (decided by the branch owner on 2026-12-11); `core:queue:CreateKnowledgeBaseOperation:maxThreadsCount` overrides it.
- [Several jobs of one account] → an account may run several jobs at once (decided by the branch owner on
  2026-12-11, as the file operations do). Each start publishes a record under a new id, and the status lists the
  caller's records or the one named by `id` (`KnowledgeBaseWorker.IsOwn`). The worker enqueues a record only
  under the lock of its id, and only one no worker has taken (`IsToEnqueue`), so a repeated event starts nothing.
- [The job is the second writer of the `aiagent` count besides `createRoom`] → it creates the room through
  `CreateRoomAsync`, which checks the limit again under the portal's lock. Starts that pass the check together
  cannot exceed the limit: a job past it ends with an `error` and creates nothing.

## What an interruption leaves

The job cannot undo everything it does (webhooks sent, files queued for vectorization), so each step is listed with
what is on record when it fails and when the worker process stops right after it. No step calls an external service
with an answer that can stay unknown, and no other instance takes a job over: the event of the start is
acknowledged when the worker accepts the job.

| Step | The step throws | The process stops after it |
|---|---|---|
| The API publishes the record | the start answers an error; nothing is on record, or a record listed until the queue's cleaner removes it 11 minutes later | as the next row |
| The API publishes the event | the record is removed and the start answers the error | no worker takes the record; it is listed until it is 11 minutes old |
| The worker takes the job | the record stays untaken, as above | the queue's cleaner drops the record of a waiting job once it is 11 minutes old, as in every queue |
| The job reads the source room | the job ends with an `error`; no room was made | the record is gone 11 minutes after its last publish; nothing is taken back |
| The job creates the room | no room: the job ends with an `error`. Room saved, an audit record, the webhook or the socket event failed: logged, the job goes on. Room saved, a later step of the create failed: the job ends with an `error`, and the room stays without `roomId` naming it | the room stays, empty; the record as above |
| The job copies the files | the copy of files skips a file it cannot copy, and the job counts it as skipped; a saved copy whose metadata or thumbnails failed is kept (logged; thumbnails left `Waiting`); a saved copy whose audit record, webhook or socket event failed is deleted by the copy of files and counted as skipped, and a `FileCopied` webhook already sent for it stays sent | the room stays with the files copied so far; the record as above |
| The job publishes its progress | logged; the job goes on | as above |
| The job takes its work back | through the delete of files: the room alone when it holds only the job's copies (`CreateKnowledgeBaseOperation.PlanRollback`), only the copies it can name when it holds a folder or a file the job did not copy; each deletion is announced as that delete announces it; a room still there afterwards stays, and `roomId` names it next to the `error` | the room stays; the record as above |

A room left by a stopped worker is not found again by anything: the caller sees it in the AI section and deletes it.

## Migration Plan

No schema change. The operations and the right are additive; rolling back removes them, and rooms already made stay
ordinary Knowledge rooms.

## Open Questions

None.
