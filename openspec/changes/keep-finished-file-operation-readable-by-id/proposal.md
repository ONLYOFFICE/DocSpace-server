# Proposal

## Why

The server drops the record of a finished file operation on the first read that carries it. When that answer does not
reach the client (a request that ran into its timeout, a broken connection), the next poll by `id` gets an empty list,
and the client cannot tell a finished operation from an unknown one. A run through a proxy that held back the answers
with a result showed it: an operation lost its result after one failed poll. Load tests report the same symptom as
lost operations; that all of them come from this cause is not proven.

## What Changes

- A read by `id` returns the record of a finished operation on every read until the queue's clean-up drops it, by
  default about a minute after the operation ended (two minutes for a download, eleven for a builder run). Today only
  the first does.
- A list without `id` does not carry a finished operation again once a read of its queue has met it. As today, that
  read can be one whose answer leaves the operation out: a start of another kind of the same queue (a copy next to a
  finished move), a read by kind, a terminate. Such an operation is then read by its `id` only.
- An operation started with `deleteAfter:true` is never reported once finished, and a terminate of a finished
  operation drops its record at once, as today.
- A job that was cancelled or failed is reported `finished` with a non-empty `error`, also when it stopped before it set
  them itself. A download did not: its last answer said `finished` false, and the next one was empty.

No route, field or status code changes.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `file-operations`, found by `getOperationStatuses` (`GET api/2.0/files/fileops`), `getOperationStatusesByType`
  (`GET api/2.0/files/fileops/{operationType}`) and `terminateTasks` (`PUT api/2.0/files/fileops/terminate/{id}`):
  - "Long-running operations" (modified): a finished record leaves the list after a read of its queue instead of
    being dropped by that read;
  - "Cancelling an operation" (modified): the cancelled operation stays readable by its id, and a terminate of an
    ended operation removes its record;
  - "Reading a finished operation again by its id" (added).
- `room-types` (`deleteRoom`, `DELETE api/2.0/files/rooms/{id}`) and `ai-agents` (`deleteAgent`, `DELETE
  api/2.0/ai/agents/{id}`) return such a record and share the text of `deleteAfter`; no requirement of theirs changes.

## Breaks current behaviour

- **Long-running operations**: the scenario "Handed out once" says that the next reads, with and without `id`, are
  empty. Without `id` they stay empty. With `id` the caller gets the finished record again until it is dropped.
- **Cancelling an operation**: a cancelled download ends `finished` true with the cancellation in `error`, where its
  record could go away with `finished` false. A cancelled operation whose end was read is no longer gone for a read by its `id`.

Who is affected:

- **Web client**: none expected. Its shared poller (`getOperationProgress`) finds the record by `id` and stops at
  `finished`; an empty answer is the case it treats as an error, and that case becomes rarer.
- **SDKs and the OpenAPI document**: no schema change; the descriptions of the three operations and of the `id`
  parameter change, so the documents are regenerated with the next generation.
- **Other callers**: a client that polls by `id` until the list is empty, instead of until `finished`, now waits until
  the record is dropped. The integration tests had such a helper (`WaitUntilGone`, changed into
  `OperationsStatusesTestBase.cs::WaitUntilOffTheList`).
  The AI chat service polls its downloads by `id` until `finished` (`common/ASC.AI.Chat/app/meta/portalFiles.ts`,
  `OperationWatcher`); only its comments change.
- **Webhooks, socket events, backup and restore, the portal migration, stored data**: none. The records live in the
  cache only, and no event is sent on a read.

`openspec/deviations.md`: F6 (`fileops/move` is shadowed) stays as it is. F16 (a terminate of a copy that waits for a
worker thread was dropped) is fixed in the release; its scenario "Copy that has not begun" is kept as it is.

## Impact

- `products/ASC.Files/Core/Services/WCFService/FileOperations/FileOperationsManager.cs`: reading of results.
- `common/ASC.Common/Threading/DistributedTaskQueue.cs`: a mark next to the record that its end was reported.
- Texts of `OperationController.cs`, of `deleteRoom` in `VirtualRoomsController.cs`, and of `deleteAfter` and
  `finished` in the request and response models.
- The integration tests of `06_Operations` and the unit tests of the queue.
- The load suite in the separate `tests` repository: its texts say that a result is reported once.
