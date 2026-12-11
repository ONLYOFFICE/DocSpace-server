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

Nothing listed under "Breaks current behaviour" exists, so there is no stored data to keep consistent.

## Goals / Non-Goals

**Goals:**

- One job that makes the room and fills it, with every refusal the caller can cause answered before queueing.
- The same file rules as `copyBatchItems` into a Knowledge room; no second definition of "a file a Knowledge room
  accepts".
- A failed job takes back the room it made, unless someone else added a file or a folder to it. Where it keeps the
  room (see "What an interruption leaves"), the status keeps naming the room.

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
- [The record of a job is dropped by the queue when it is not published for a while] → this queue keeps a record for
  an hour after its last publish (`CreateKnowledgeBaseOperation.TimeUntilUnregisterInSeconds`), not the default
  minute: a job publishes nothing while it waits in the queue, and the status is read from the record after the job
  ends. When its turn comes, a job whose record is gone ends with an `error` if no later start of the account exists
  (`KnowledgeBaseJobStart.Dropped`), and does nothing if one does (`Replaced`).
- [A worker that stops in the middle of a job leaves a record that says "running"] → a record of an accepted job
  without a sign of life for `KnowledgeBaseWorker.SilenceWindow` no longer holds the account: the status answers it
  as stopped (`isCompleted` true, an `error`), and the next start replaces it. A sign of life is a publish of the
  record, or of another running job of the same worker process, so a job waiting behind it is not taken for a
  stopped one. The job publishes after each file, and at least every `KnowledgeBaseWorker.HeartbeatInterval` while
  it reads the source room or takes its work back.
- [A worker is known by its process id only] → two hosts with the same id (process 1 in each container) count as one,
  so a stopped host's job keeps the account while the other host runs a job. Accepted: the account is freed once
  that host's jobs end.
- [A replaced job that still runs writes its record back] → before each publish of its progress, and before it creates
  the room, the job checks that its record is still there; when it is gone, the job stops and takes its work back.
  When the record cannot be read, the job goes on. The status shows the job of the latest start (`RequestedOn`)
  whichever record was published last.
- [The job is the second writer of the `aiagent` count besides `createRoom`] → it creates the room through
  `CreateRoomAsync`, under the same lock.

## What an interruption leaves

The job cannot undo everything it does (webhooks sent, files queued for vectorization), so each step is listed with
what is on record when it fails and when the worker process stops right after it. No step calls an external service
with an answer that can stay unknown, and no other instance takes a job over: the event of the start is
acknowledged when the worker accepts the job.

| Step | The step throws | The process stops after it |
|---|---|---|
| The API publishes the record | the start answers an error, nothing is on record | as the next row |
| The API publishes the event | the record is removed and the start answers the error, so a retry starts a job | the record is not accepted; after `KnowledgeBaseWorker.AcceptWindow` it no longer holds the account |
| The worker accepts the job | the record stays not accepted, as above | the record says "running" until the queue drops it; after `KnowledgeBaseWorker.SilenceWindow` without a publish it no longer holds the account |
| The job reads the source room | the job ends with an `error`; no room was made | as above |
| The job creates the room | no room: the job ends with an `error`. Room saved, a later step of the create failed: the job reads the room by its id and goes on; if it cannot read it, the job ends with an `error`, takes back what it can, and `roomId` names the room | the room stays, empty; the record as above |
| The job copies a file | nothing saved: the file is skipped and counted. File saved, a later step of the copy failed: the job finds the file in the room and counts it as a copy; if the room cannot be read then, the file is counted as skipped and stays in the room | the room stays with the files copied so far; the record as above |
| The job announces a copy | logged; the other announcements of the copy are still made | as above |
| The job publishes its progress | logged; the job goes on. Its record is gone (a later start replaced it): the job stops and takes its work back | as above |
| The job takes its work back | it deletes the copies it recorded and the files its failed copies saved (a file with the copy comment, the source's size and a creation time within the copy call), each announced as a deleted file is (socket event, audit record, `file.deleted` webhook), not a file or folder someone else added; a room whose files cannot be listed, a file that is not deleted, a file or folder someone else added and a room that is not deleted keep the room, and `roomId` keeps naming it next to the `error` | the room stays; the record as above |

A room left by a stopped worker is not found again by anything: the caller sees it in the AI section and deletes it.

## Migration Plan

No schema change. The operations and the right are additive; rolling back removes them, and rooms already made stay
ordinary Knowledge rooms.

## Open Questions

None.
