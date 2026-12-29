# Spec Delta

## MODIFIED Requirements

### Requirement: Long-running operations

Deletion, move, copy, duplication, bulk download, mark-as-read and emptying the Trash SHALL run in the
background; the starting call returns the caller's operations of that kind, the new one last.
`getOperationStatuses` (`GET api/2.0/files/fileops`, optional `id`) and `getOperationStatusesByType` (`GET
api/2.0/files/fileops/{type}`) SHALL list only the caller's operations; without `id` a finished record is not listed
again after a read of its queue met it (two reads at once may both list it).

#### Scenario: Shape of an operation record

- **WHEN** an operation record is returned
- **THEN** it carries `id` (a GUID), `Operation` (one of Move, Copy, Delete, Download, MarkAsRead, Import, Convert, Duplicate), `status` (Created, Running, Completed or Canceled), `progress` 0–100, `finished`, `processed` (a decimal count in a string), `error` (empty on success — the only way to tell success from failure), `url` (bulk download only), `files` and `folders` (what the operation produced; empty for a deletion)

#### Scenario: Shape of a finished deletion

- **WHEN** a file in My documents is deleted with `immediately` true or false and the operation is polled until `finished`
- **THEN** the record has `Operation` Delete, `finished` true, `progress` 100, `processed` `"1"` and an empty `error`

#### Scenario: Life of a record

- **WHEN** a copy of one file is started and polled, and a copy of sixty files is read twice in a row while it runs
- **THEN** the start answer shows the record Created or Running at `progress` 0 and `processed` `"0"` with no error; it ends Completed at 100 with `processed` `"1"`, one file and no `url`
- **AND** while it runs the record is Running under the same id (a read before a worker took the copy shows it Created at `progress` 0), `progress` and `processed` never decrease, two reads in a row return the same record, and the finished sample is the last one

#### Scenario: Handed out once

- **WHEN** a finished copy is read once, and another copy is started while an earlier one finished unread
- **THEN** the next reads without `id` are empty; the start answer carries the earlier record finished and the new one last, after which the earlier one is not listed again
- **AND** with `deleteAfter:true` the finished record is never reported at all, although the file arrives

#### Scenario: Nothing to report

- **WHEN** `getOperationStatuses` is called on a fresh portal, or with id `00000000-0000-0000-0000-000000000000`
- **THEN** the answer is an empty list — an empty list means nothing left to list, and the list returned by the starting call may already be empty for a fast operation
- **AND** `getOperationStatusesByType` with Delete, Copy, Duplicate, Download or MarkAsRead and no running operation, or Delete with id `9999999`, answers an empty list; a kind outside the set on the route (99, 9, -1, `abc`) answers 400

#### Scenario: Kinds listed together

- **WHEN** a long copy, a move, a deletion, a duplication and a download are alive at once and the list is read
- **THEN** all five are reported in the order duplications, moves and copies, deletions, downloads; the read with the copy's `id` returns that one alone
- **AND** `getOperationStatusesByType` returns only records of its kind and leaves the records of the other queues listed (a move and a copy share one queue); a kind or id that does not match answers an empty list and keeps the record; a running move is never listed under Copy

#### Scenario: Private to the account

- **WHEN** a DocSpace admin reads the list, the list by id, the list by kind, or terminates the Owner's running copy by id or with an empty id
- **THEN** every answer is empty, and the Owner's copy completes in full without error

#### Scenario: Single operation and record removal

- **WHEN** a move is started with `returnSingleOperation:true`
- **THEN** the answer holds exactly one record with `Operation` Move — the operation just started
- **AND** a move started with `deleteAfter:true` leaves `getOperationStatuses` empty once the file is at the destination, the record being removed as soon as the operation finishes
- **AND** so `returnSingleOperation` narrows the answer and `deleteAfter` prunes the record

### Requirement: Cancelling an operation

`terminateTasks` (`PUT api/2.0/files/fileops/terminate/{id}`, v4.0 "stop an operation") SHALL cancel the
caller's operation with that id, an empty id cancelling every operation the caller is running, and answer with
the caller's remaining operations (200). A cancelled job stops where it stands and ends finished with
`status` Canceled and the cancellation in `error`. Terminating an ended operation removes its record. An id of
no operation of the caller cancels nothing and is not an error (200).

#### Scenario: Running operations of every kind

- **WHEN** a delete to Trash, a duplicate, a copy, a move, a mark-as-read or an empty-trash of fifty files is started and terminated by its id
- **THEN** the call answers 200 and the operation leaves the list of `getOperationStatuses` without `id` once its end was read

#### Scenario: Copy that has not begun

- **WHEN** a copy of five files waits because the server is busy with other copies, and it is terminated by its id
- **THEN** its record is finished with Canceled and a non-empty `error` while those copies still run
- **AND** no file arrives at the destination, also after they have ended, and the source is whole

#### Scenario: Copy, move and duplication stopped half way

- **WHEN** a copy, a move of a folder's content, or a duplication of sixty files is terminated at 15 % and the record is read
- **THEN** the record is finished at 100 with Canceled and a non-empty `error`; the copy left part of the files at the destination and the source whole; every moved file is in the source or the destination exactly once; the original of the duplication is whole and the partial copy stops growing; nothing keeps running
- **AND** a second terminate of the same id answers an empty list; once the final status of the job is written it removes the record, so a read by its `id` is then empty too; no file changes
- **AND** cancelling does not undo what was already done

#### Scenario: Download stopped

- **WHEN** a bulk download of sixty files is terminated at 10 %
- **THEN** the record ends finished with a non-empty `error`, no sample ever carries a `url`, and nothing keeps running

#### Scenario: Operations too fast to cancel

- **WHEN** a delete of a hundred files or the archiving of a room is terminated right after the start
- **THEN** each file is in the Trash or still in place, never lost; the room is archived whole or not at all with its files intact
- **AND** terminating a copy that already finished undoes nothing: the copy stays at the destination

#### Scenario: Ids that cancel nothing

- **WHEN** the Owner terminates `00000000-0000-0000-0000-000000000000`, an already finished delete, a whitespace-only id, `abc`, `0`, `-1`, a 300-character id or a path-like id; a User terminates the Owner's operation; a Guest or an anonymous caller terminates an unknown id
- **THEN** every call answers 200 with an empty list and the Owner's running copy completes in full, Completed without error

#### Scenario: Only the named operation

- **WHEN** a copy and a duplication run side by side and the copy is terminated by its id, then both run and the empty id is sent
- **THEN** in the first case the copy is cancelled with an error while the duplication completes in full; in the second both are cancelled with an error and both sources are whole

## ADDED Requirements

### Requirement: Reading a finished operation again by its id

`getOperationStatuses` and `getOperationStatusesByType` called with the `id` of a finished operation SHALL return
its record to its owner on every read until the record is removed, whether or not an answer already carried it.
The clean-up of its queue removes the record at its first pass later than the queue's keeping time after the record's
last change: by default 60 seconds (120 for a download, 660 for a builder run), a pass every 10 seconds.

#### Scenario: The answer with the result was lost

- **WHEN** a copy finishes, a read by its `id` carries the result, and the same read is repeated right after it
- **THEN** the second answer carries the same record: the same `id`, `finished` true, `progress` 100, the same `error`, `processed` and `files`
- **AND** a read without `id` does not list it

#### Scenario: Listed first, then read by id

- **WHEN** a finished copy was carried by a read without `id` or by the answer to the next start, and is then read by its `id`
- **THEN** the answer carries the finished record

#### Scenario: By kind

- **WHEN** a finished copy that one answer already carried is read by its `id` with the kind Copy, then with the kind Delete
- **THEN** the first answer carries the record and the second is empty

#### Scenario: Record dropped

- **WHEN** the clean-up has passed later than the keeping time after the last change of a finished operation
- **THEN** a read by its `id` answers an empty list (200)
- **AND** the clean-up runs only in a process that runs the queue's worker; while none runs, the record stays

#### Scenario: Cancelled after its end

- **WHEN** a finished operation whose final status is written is terminated by its `id` and then read by it
- **THEN** the terminate and the read both answer an empty list

#### Scenario: Job that was cancelled or failed

- **WHEN** a job ends Canceled or failed without having set its own end or an error, as a download cancelled while it is packed
- **THEN** its record is `finished` true with a non-empty `error`

#### Scenario: Started with deleteAfter

- **WHEN** a copy started with `deleteAfter:true` has finished and is read by its `id`
- **THEN** the answer is an empty list, as before

#### Scenario: Another account

- **WHEN** a DocSpace admin reads the Owner's finished copy by its `id`
- **THEN** the answer is an empty list, and the Owner still reads the record
