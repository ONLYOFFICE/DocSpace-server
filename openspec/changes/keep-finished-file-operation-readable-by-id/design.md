# Design

## Context

See proposal.md for the motivation. `FileOperationsManagerHolder.GetOperationResults` removes the record
(`DequeueTask`) of every operation it finds ended. A record nobody reads is removed by the queue's cleaner, which runs
in the process that registers the queue: every 10 seconds it drops the records whose last change is older than the
queue's lifetime (60 s by default, 120 s for downloads, 660 s for builder runs, `core:queue:<type>` can override it).
The process that answers the API may not register the queue, and there the lifetime reads as 0.

## Goals / Non-Goals

**Goals:** a result survives a lost answer; the listing without `id` behaves as today; the same behaviour with Redis
and without it, in the split services and in the Monolith.

**Non-Goals:** keeping results for longer than the queue already keeps an unread one; the other queues of the server;
a result lost from the list without `id` (its caller can read it by the id the start returned).

## Decisions

1. **The read stops removing the record; the cleaner alone drops it.** An ended operation that was read gets the life
   of one that was not. No new clock is needed: the read cannot know the queue's lifetime in the API process.
   Alternative: a minute counted from the first read. It needs the time stored and compared on each path and gains
   little, since a polling client reads the end seconds after it happened.
2. **"Already reported" is a mark next to the record**, as the cancel request already is (`IsCancelRequested`), not a
   field of the record. The worker writes its own copy of the record, and publishes the final state again when the job
   ends, so a field set by a reader could be overwritten and the operation listed twice. The mark is kept as long as
   the cache keeps a record (1 day) and is removed together with the record, by `DequeueTask` and by the cleaner
   (`RemoveExpiredTask`); a mark that ended earlier would bring the operation back into the list.
3. **Any read of the queue sets the mark, only a read without `id` obeys it.** The read marks every finished
   operation it meets, also one its caller then leaves out of the answer (a start or a read by kind keeps its own
   kind), as the removal did before. It is decided on what the answer calls finished, not on the final status alone:
   the job sets its own end first and the queue writes the final status after it. The marks of a list are read
   together before the loop and written once, for those not marked yet. The mark is a shared value of the cache
   (`CacheExtention.SetSharedAsync`), read by a process that did not write it.
4. **`deleteAfter:true` keeps today's path**: an ended operation that is not to be reported is removed by the read. A
   terminate of an ended operation also still removes the record.
5. **An ended job is reported finished, with an error unless it completed.** A download that is cancelled or throws
   leaves its own finished flag down, and may have no error. The removal by the first read hid that: the client got an
   empty answer next. With the record kept, a client that polls until `finished` would go on until the clean-up, so
   the answer takes the end from the status of the task. Found by the integration test of a cancelled download.
6. **No lock.** Two reads at the same moment can both list an operation, as they can today between the read and the
   removal. In the other order, marking first, a failure between the two would hide a result nobody received.
7. **The mark is removed after the record and after the cancel notification**, in `DequeueTask` and in the cleaner: a
   record without its mark would be listed again, and the cancel does not depend on a mark only this list reads.

Records written before the update need no conversion: without a mark they count as not reported.

## Risks / Trade-offs

- [More records alive: an ended operation stays for the queue's keeping time and up to one more pass of the cleaner
  instead of until its first read. The list without `id` reads the records of all portals, each start rewrites the
  key list, and a list read asks the shared level of the cache for the mark of each finished operation of the caller]
  -> a poll by `id` reads one record and writes its mark once. The cost is to be measured by a load run with and
  without the change; if the listing grows noticeably, a shorter lifetime is decided with the numbers.
- [A client that waits for an empty answer by `id` waits longer] -> named in the proposal and in the remarks.
- [Two lost polls in a row can outlast the keeping time] -> accepted; one lost answer is the case seen.
- [The process that cleans the queue is down: records stay as long as the cache keeps them] -> as today for unread ones.
- [A finished operation marked by a read that does not answer it is never listed] -> as today, where that read removed
  it; it stays readable by its `id`. Marking only what the answer carries is a separate decision.

## Migration Plan

No data or configuration changes. Rolling back returns the removal on read; marks left in the cache expire with the
duration the cache keeps a record for.
