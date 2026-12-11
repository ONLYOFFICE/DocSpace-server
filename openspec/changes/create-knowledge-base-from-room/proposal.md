# Proposal

## Why

A Knowledge room can only be filled file by file: uploaded, or copied in with `copyBatchItems`, which refuses folders
for such a target. A team whose documents already sit in a room has no single call that makes a Knowledge room out of
them. This change adds that call, so the web client can offer "create a knowledge base from this room".

## What Changes

- A read-only operation `getKnowledgeBaseSourceSummary` that tells, for a room, how many files a Knowledge room would
  take and how many it would leave out, by reason, and whether the room protects its content.
- An operation `createKnowledgeBaseFromRoom` that starts a background job: it creates a **new** Knowledge room under
  the AI rooms root and copies into its root every file of the source room that a Knowledge room accepts and the
  caller may copy. The source room is not changed.
- An operation `getKnowledgeBaseCreatingStatus` that returns the progress and the result of the caller's own job.
- A new right `CreateKnowledgeBase` in the `security` of a room, which tells a client whether to offer the action.
- Deliberate limits of this version: a whole room only; folders are flattened; a one-time copy; no members, links,
  logo, tags, quota or settings carried over; no limit on the number or size of the files of one job.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `room-types`: new requirements for the three operations above and for the new right. Found by the routes they sit
  next to: `createRoom` (`POST api/2.0/files/rooms`), `createRoomFromTemplate`
  (`POST api/2.0/files/rooms/fromtemplate`) and `getRoomCreatingStatus`, all governed by `room-types`, and by the
  requirement "Rooms of the AI rooms section" there, which the new Knowledge room obeys unchanged.

## Breaks current behaviour

Two requirements change, and other paths the job uses change what they do when a step after the save fails:

- `ai-agents` "Vectorization of knowledge": a blank document or an empty text file is no longer `Failed`; it ends
  `Completed` with no chunk stored. Only a file the extractor cannot parse ends `Failed`.
- `metadata` "Metadata of a copy": a file copy whose metadata cannot be copied is still made, without that metadata,
  instead of failing the copy after the file was saved. A copy whose thumbnails cannot be copied is marked for its
  thumbnails to be made from its content (`Waiting`), instead of failing the copy.
- `createRoom` and the other room creations: once the room is saved, a failed audit record, webhook or socket event
  of the creation no longer fails the call; the room is returned. No requirement covers that failure.
- The file storage: an event of an indexed or vectorized file that the event bus does not take no longer fails the
  save, move, rename or delete that stored the change; the change stands. No requirement covers that failure.
- The queues of background operations: an operation cancelled while it waits in the queue of its process now runs
  with its token cancelled and ends as cancelled. Before, the cancel did not reach it and it ran in full. No
  requirement covers that case.

Checked for each kind of caller:

- The web client (`../client`): every room gets one more boolean in `security`; a client that does not know it
  ignores it. The client change of the same name reads it.
- The published SDKs and the OpenAPI document: three operations and one `security` field are added; nothing is
  renamed or removed. The API document of the Files service and the webhook contract are regenerated in the
  tasks; the SDKs follow at the release generation.
- Webhooks: the job raises the webhook a created Knowledge room already raises, the file webhook a copy already
  raises, and, when it takes its work back after a failure, the webhook a deleted Knowledge room or a deleted file
  already raises. No new trigger.
- Socket events: the events of a created room and of created files, and of a deleted room or deleted files when a
  failed job takes its work back, as today.
- The audit trail: the records of a created Knowledge room and of a copied file, and of a deleted Knowledge room or
  deleted files when a failed job takes its work back, as today.
- Backup and restore, the portal migration and stored data: no new table or column; the new room and its files are
  ordinary rows.

The change touches no row of `openspec/deviations.md`.

## Impact

- `products/ASC.Files`: the rooms controller, request and response models, a background operation with its queue,
  the room security rules, the OpenAPI remarks.
- `common/Tools/ASC.Api.Documentation` and `common/ASC.Webhooks.Core/Contract`: the regenerated API document of
  the Files service and the webhook contract. The SDKs in `sdk/` follow at the release generation.
- Tests: integration tests of the three operations and of the right.
- The paired client change `create-knowledge-base-from-room` in `../client` is built against this contract.
