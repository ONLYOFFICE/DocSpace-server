# Design

## Context

See `proposal.md` for the motivation. The product decisions were taken by the feature owner on 2026-12-09; the paired
client change `create-knowledge-base-from-room` in `../client` holds them. Read at commit `0a16087981`.

Existing behaviour the design relies on:

- `room-types`, "Rooms of the AI rooms section": a Knowledge room is created under the AI rooms root, takes a title,
  colour, cover, tags, logo and a quota and no other setting, and counts toward the `aiagent` limit. The job creates
  its room through that same path (`FileStorageService.CreateRoomAsync`), so the limit, the vectorization check
  (`CheckKnowledgeRoomCreationAsync`), the audit record and the webhook of a created Knowledge room are not
  reimplemented.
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
- No half-made room left behind by a failed job.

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

As the template job does, it authenticates as the account that started it, so the rights of that account at copy
time decide, not those at start time. A caller who loses access midway gets the remaining files skipped.

### Flattening

The job walks the folder tree of the source and copies each eligible file into the root of the new room. It leaves
out the system folders of a Form filling room with the filter the batch copy already uses
(`DocSpaceHelper.IsFormsFillingSystemFolder`), so filled-in forms are not copied.

### An empty result is a failure

The start is refused when the summary finds no eligible file. If the room changes and the job copies nothing, the job
deletes the room and reports an error rather than leaving an empty Knowledge room the caller did not ask for.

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

- [A large room spends many AI credits and queues many vectorization tasks at once] → accepted by the owner; the
  summary gives the client the numbers to warn with. A cap can be added later as a 400 of the start.
- [Vectorization fails when credits run out; the room then reports a failed state] → existing behaviour of any
  Knowledge room; out of scope.
- [Content of a protected room reaches a wider audience] → explicit `confirmProtected`; the new room has the caller
  as its only member.
- [The tree walk of a very large room is slow for the summary] → counts come from queries, not from loading every
  file; measured in the tasks.
- [The job is the second writer of the `aiagent` count besides `createRoom`] → it creates the room through
  `CreateRoomAsync`, under the same lock.

## Migration Plan

No schema change. The operations and the right are additive; rolling back removes them, and rooms already made stay
ordinary Knowledge rooms.

## Open Questions

None.
