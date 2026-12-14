## ADDED Requirements

### Requirement: The portal owner replaces a recovery key that has no wraps

On a self-hosted installation `PUT privacyroom/recoveryKey` SHALL replace the portal's recovery key with one made from
`publicKey` and answer 200 with a new `id`, the sent `publicKey` and `state` `active`. Only the portal owner may call
it: anybody else gets 403, anonymous 401. While any file holds a wrap for the current key the call MUST answer 409 and
change nothing. A portal without a key answers 404; the current `publicKey` answers 200, unchanged.

#### Scenario: Key without wraps

- **WHEN** the portal owner sends another valid `publicKey` on a portal whose recovery key has no wrap
- **THEN** the answer is 200 with an `id` that differs from the former one, the sent `publicKey` and `state` `active`
- **AND** `getFilesSettings` reports the new `id` and `publicKey`

#### Scenario: Key that has a wrap

- **WHEN** a member stored a wrap for the recovery key and the portal owner then sends another valid `publicKey`
- **THEN** the answer is 409 and `getFilesSettings` reports the former `id` and `publicKey`

#### Scenario: Portal without a key

- **WHEN** the portal owner sends a valid `publicKey` on a portal without a recovery key
- **THEN** the answer is 404 and `getFilesSettings` reports no `recoveryKey`

#### Scenario: The same public key

- **WHEN** the portal owner sends the `publicKey` the current key has
- **THEN** the answer is 200 with the current `id`, `publicKey` and `state`, whether or not the key has wraps
- **AND** no announcement is sent and no audit record is written

#### Scenario: Public key of another shape

- **WHEN** `publicKey` decodes to 31 or to 33 bytes, is not canonical base64, is empty or is missing
- **THEN** the answer is 400 and the key stays as it is

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not the portal owner, a user or a guest sends a valid `publicKey`
- **THEN** the answer is 403 and the key stays as it is

#### Scenario: Anonymous

- **WHEN** the route is called without signing in
- **THEN** the answer is 401

### Requirement: No wrap stays under the id of a replaced key

Once `PUT privacyroom/recoveryKey` has answered 200, the former `id` is no recovery key: `setEncryptionInfo` and
`PUT files/access` SHALL return it in `skippedUserIds`. A wrap for the key and a replacement SHALL NOT overlap: a wrap
stored first makes the replacement answer 409, and a write that comes while the key is being replaced waits for it and
answers the former `id` in `skippedUserIds`. No file SHALL hold a wrap under the former `id`.

#### Scenario: Write after the replacement

- **WHEN** a member sends a wrap of the valid format under the former `id` after the replacement answered
- **THEN** the answer is 200 with the former `id` in `skippedUserIds` and an empty `alreadyWrittenUserIds`

#### Scenario: Write during the replacement

- **WHEN** a write of a wrap for the key, through `setEncryptionInfo` or `PUT files/access`, comes after the replacement
  found no wrap and before it saved the new key
- **THEN** the replacement answers 200, the write's answer names the former `id` in `skippedUserIds`, and the store holds
  no wrap under it

### Requirement: Replacing the recovery key is announced and recorded

After the key is replaced, the portal's clients SHALL get `s:change-recovery-key` with the new `id` and `state`, and
without `publicKey`, and the audit event `RecoveryKeyReplaced` SHALL be recorded with the caller, the former `id` and
the new `id`. While the socket service does not answer, the call still answers 200 and no event arrives. A refused
replacement sends no event and records nothing.

#### Scenario: Key replaced

- **WHEN** the portal owner replaces the key while a member's client listens to the portal's events
- **THEN** the client gets `s:change-recovery-key` with the new `id` and `state` `active`
- **AND** `getLastAuditEvents` holds one `RecoveryKeyReplaced` event that names the owner and both ids

#### Scenario: Refused replacement

- **WHEN** `PUT privacyroom/recoveryKey` answers 400, 403, 404 or 409
- **THEN** no `s:change-recovery-key` event arrives and no `RecoveryKeyReplaced` event is recorded

### Requirement: The public key of the recovery key gives a usable exchange

`POST privacyroom/recoveryKey` and `PUT privacyroom/recoveryKey` MUST refuse with 400 a `publicKey` of 32 bytes for
which the X25519 exchange gives the all-zero value whatever the private key, creating and replacing nothing. Any other
`publicKey` of the fixed size is accepted.

#### Scenario: All-zero public key

- **WHEN** the portal owner creates a key with a `publicKey` of 32 zero bytes
- **THEN** the answer is 400 and `getFilesSettings` reports no `recoveryKey`

#### Scenario: Public key of the value one

- **WHEN** the portal owner creates a key with a `publicKey` whose first byte is 1 and whose other 31 bytes are 0
- **THEN** the answer is 400

#### Scenario: Replacement

- **WHEN** the portal owner replaces a key that has no wrap with a `publicKey` of 32 zero bytes
- **THEN** the answer is 400 and `getFilesSettings` reports the former `id` and `publicKey`

#### Scenario: Public key of a generated pair

- **WHEN** the portal owner creates a key with the public half of a generated X25519 key pair
- **THEN** the answer is 201

### Requirement: An entry for the recovery key names the key in publicKeyId

`publicKeyId` of an entry of `setEncryptionInfo` whose `userId` is the `id` of the recovery key SHALL be that `id`.
Any other value, a missing one included, MUST be refused with 400, storing nothing for any recipient of the request;
in `PUT files/access` the file's item carries `error` with `statusCode` 400. Entries for users and links are not
checked this way.

#### Scenario: The key's id

- **WHEN** a member sends a valid wrap for the recovery key with `publicKeyId` equal to the key's `id`
- **THEN** it is stored

#### Scenario: Another id

- **WHEN** a member sends a valid wrap for the recovery key with `publicKeyId` set to another id or the empty id,
  together with a wrap for a member
- **THEN** the answer is 400 and the member has no file key for the file

#### Scenario: No publicKeyId

- **WHEN** the entry for the recovery key has no `publicKeyId`
- **THEN** the answer is 400

#### Scenario: In a batch

- **WHEN** an item of `PUT files/access` holds a wrap for the recovery key with another `publicKeyId`, and another item
  a valid one
- **THEN** the first item carries `error` with `statusCode` 400 and the wrap of the second is stored

### Requirement: An item of the batch write holds at most 500 keys

`keys` of one item of `PUT files/access` SHALL hold from 0 to 500 entries. An item with more MUST carry `error` with
`statusCode` 400 and store nothing for its file; the other items are handled as they are. An item with no entry is
answered without `error` and stores nothing. `setEncryptionInfo` keeps its own handling of `keys`.

#### Scenario: At and over the limit

- **WHEN** one item holds 500 entries and another item of the same call 501
- **THEN** the first item is answered without `error`, and the second carries `error` with `statusCode` 400 and no key
  of it is stored

#### Scenario: Item without entries

- **WHEN** an item holds an empty `keys`, or no `keys`
- **THEN** the item is answered with empty lists and without `error`

### Requirement: A batch item that fails outside its checks carries error 500

When the store fails while `PUT files/access` handles an item, that item SHALL carry `error` with `statusCode` 500 and
a message without detail, and the call MUST go on with the other items and answer 200. An item's `error` 403 means that
the caller may not issue keys for that file, never that the store failed.

#### Scenario: Store fails for one file

- **WHEN** the store fails while the keys of the second of three files are written
- **THEN** the answer is 200, the second item carries `error` with `statusCode` 500, and the keys of the first and the
  third file are stored

#### Scenario: Refused file

- **WHEN** an item names a file of a room where the caller is a Read member
- **THEN** its item carries `error` with `statusCode` 403

### Requirement: Deleting the key material of a link keeps the wraps of the recovery key

Revoking a link of a private item SHALL NOT delete a wrap stored for the recovery key, whatever id the revocation
names.

#### Scenario: Link of a covered file revoked

- **WHEN** a file holds a wrap for the recovery key and a wrap for a link, and a room manager revokes the link
- **THEN** a later wrap for the recovery key for that file is reported in `alreadyWrittenUserIds`

#### Scenario: Share record under the id of the recovery key

- **WHEN** a share record of a link exists under the `id` of the recovery key and a room manager revokes it
- **THEN** a later wrap for the recovery key for a file that has one is reported in `alreadyWrittenUserIds`

### Requirement: Files of a room without a wrap for the recovery key

`GET privacyroom/{roomId}/recoveryKey/missing` SHALL answer 200 with `fileIds` and `hasMore`: the ids of the encrypted
files of the room, in all its folders, that hold a file key of the caller and no wrap for the recovery key in `state`
`active`. A file the caller holds no key for, a file stored without encryption and a covered file are left out. On a
portal without such a key the answer is an empty `fileIds` with `hasMore` false.

#### Scenario: Until the wrap is written

- **WHEN** a Content creator holds keys of two files of the room, one of them in a subfolder, and neither has a wrap
- **THEN** `fileIds` names both, and after a wrap is stored for one of them it names the other alone

#### Scenario: File the caller holds no key for

- **WHEN** the room has a file without a wrap for which the caller holds no file key
- **THEN** `fileIds` does not name it

#### Scenario: Portal without a key

- **WHEN** a Content creator calls it on a portal without a recovery key
- **THEN** the answer is 200 with an empty `fileIds` and `hasMore` false

### Requirement: Who may ask for the files without a wrap

`GET privacyroom/{roomId}/recoveryKey/missing` MUST admit the callers `setEncryptionInfo` admits for a file of the
room: those who may add content. A Read member, a caller who is not a member, a DocSpace admin outside the room and any
caller on an archived room get 403; a room that is not private or a folder inside a room gets 400; an unknown room 404;
anonymous 401.

#### Scenario: Read member

- **WHEN** a Read member of the room calls it
- **THEN** the answer is 403

#### Scenario: Administrator outside the room

- **WHEN** a DocSpace admin who is not a member of the room calls it
- **THEN** the answer is 403

#### Scenario: Archived room

- **WHEN** the owner calls it on an archived private room
- **THEN** the answer is 403

#### Scenario: Room that is not private, unknown room, anonymous

- **WHEN** it is called for a room that is not private, for an id no room has, and without signing in
- **THEN** the answers are 400, 404 and 401

### Requirement: The report of files without a wrap is read in pages

`fileIds` SHALL be in ascending order and hold the ids greater than `afterFileId` (default 0), `count` at most (default
1000); `hasMore` is true when a greater id is left. `count` MUST be from 1 to 1000 and `afterFileId` 0 or more: `count`
0, a negative value, `count` over 1000 or a value that is not a number answers 400.

#### Scenario: Two pages

- **WHEN** the room has three files to report and it is called with `count` 2, and then with `afterFileId` set to the
  last id received
- **THEN** the first answer holds the two smallest ids with `hasMore` true, the second the third id with `hasMore` false

#### Scenario: Covered files between the pages

- **WHEN** the files of the first page get their wraps before the second page is asked with `afterFileId`
- **THEN** the second page still holds the third id

#### Scenario: At and over the limit

- **WHEN** `count` is 1000, and then 1001
- **THEN** the first answer is 200 and the second is 400

#### Scenario: Zero and negative values

- **WHEN** `count` is 0 or -1, or `afterFileId` is -1
- **THEN** each answer is 400

#### Scenario: No parameters

- **WHEN** it is called without `afterFileId` and `count`
- **THEN** the answer starts at the smallest id and holds at most 1000 ids

### Requirement: Coverage of the portal by the recovery key

`GET privacyroom/recoveryKey/coverage` SHALL answer the portal owner 200 with `totalFiles`, the encrypted files of all
private rooms, archived ones included, `uncoveredFiles`, those of them without a wrap for the recovery key, and `rooms`:
one entry per room that has such files with `roomId`, `title`, `totalFiles`, `uncoveredFiles`, `archived`, `ownerId`
and `ownerRemoved`. Anybody else gets 403, anonymous 401, a portal without a key 404.

#### Scenario: Two rooms, one covered

- **WHEN** one private room has 2 encrypted files with wraps and another 3 of which 1 has a wrap
- **THEN** `totalFiles` is 5, `uncoveredFiles` is 2, and `rooms` holds the second room alone with its `title`, 3 and 2

#### Scenario: Room the owner is not a member of

- **WHEN** a private room the portal owner is not a member of has an uncovered file
- **THEN** its entry carries the `roomId` and the `title` of that room

#### Scenario: Archived room

- **WHEN** a private room with an uncovered file is archived
- **THEN** its entry has `archived` true and its files stay in both totals

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not the portal owner, or a member of every room, calls it
- **THEN** the answer is 403

#### Scenario: Portal without a key

- **WHEN** the portal owner calls it on a portal without a recovery key
- **THEN** the answer is 404

### Requirement: The rooms of the coverage summary are read in pages

`rooms` SHALL be in ascending order of `roomId` and hold `count` entries at most (default 100) after skipping
`startIndex` (default 0); the two totals cover every room whatever the page. `count` MUST be from 1 to 100 and
`startIndex` 0 or more: `count` 0, a negative value, `count` over 100 or a value that is not a number answers 400.

#### Scenario: Second page

- **WHEN** three rooms have uncovered files and it is called with `startIndex` 2 and `count` 2
- **THEN** `rooms` holds the room with the greatest `roomId` alone, and both totals equal those of the first page

#### Scenario: At and over the limit

- **WHEN** `count` is 100, and then 101
- **THEN** the first answer is 200 and the second is 400

#### Scenario: Zero and negative values

- **WHEN** `count` is 0 or -1, or `startIndex` is -1
- **THEN** each answer is 400

### Requirement: A user keeps a pin record for the recovery key

`PUT privacyroom/recoveryKey/pin` SHALL store `value` for the calling user and answer 200 with it, replacing an earlier
one; `GET privacyroom/recoveryKey/pin` SHALL answer 200 with the caller's `value`, or with an object without `value`
when none is stored. A caller reaches only their own record. Any signed-in user may call both, a guest included;
anonymous gets 401. The routes need neither a recovery key nor the `e2e-rooms` app.

#### Scenario: Stored and read

- **WHEN** a user stores a `value`, reads it, stores another and reads again
- **THEN** each `PUT` answers its `value`, the first `GET` the first value and the second `GET` the second

#### Scenario: Nothing stored

- **WHEN** a user who never stored a `value` reads it
- **THEN** the answer is 200 with an object that has no `value`

#### Scenario: Another user

- **WHEN** one user stores a `value` and another user reads theirs
- **THEN** the second answer has no `value`

#### Scenario: Anonymous

- **WHEN** either route is called without signing in
- **THEN** the answer is 401

### Requirement: The pin record is an opaque value of a bounded size

`value` of `PUT privacyroom/recoveryKey/pin` SHALL be canonical base64 of 1 to 1024 bytes. A missing, empty or
malformed value, or one that decodes to more than 1024 bytes, MUST be refused with 400, leaving the stored record as it
is. The server checks nothing else of the value and returns it as sent.

#### Scenario: At and over the limit

- **WHEN** `value` decodes to 1024 bytes, and then to 1025
- **THEN** the first answer is 200, the second is 400, and `GET` returns the first value

#### Scenario: One byte

- **WHEN** `value` decodes to 1 byte
- **THEN** the answer is 200

#### Scenario: Empty, missing or not base64

- **WHEN** `value` is empty, the body has no `value`, `value` is not valid base64, or it has spaces around it
- **THEN** each answer is 400

### Requirement: Storing a pin record is announced to the user's connections

After `PUT privacyroom/recoveryKey/pin` answers 200, every connection of the calling user SHALL get
`s:change-recovery-key-pin` without the value, and no other user SHALL get it. While the socket service does not
answer, the call still answers 200 and no event arrives. A refused call sends no event.

#### Scenario: Pin stored

- **WHEN** a user stores a `value` while a client of that user and a client of another user listen
- **THEN** the user's client gets `s:change-recovery-key-pin` without a payload, and the other user's client gets nothing

#### Scenario: Refused value

- **WHEN** a user sends a `value` that is not base64
- **THEN** the answer is 400 and no `s:change-recovery-key-pin` arrives

### Requirement: The pin record is deleted with its user

Deleting a user's personal data SHALL delete their pin record; when the store refuses the deletion, the deletion of the
personal data fails as it does when the user's file keys cannot be deleted.

#### Scenario: User deleted

- **WHEN** a user who stored a pin record is deleted
- **THEN** the store holds no pin record of that user

### Requirement: The routes of the recovery key answer 403 where it does not exist

On an installation that is not self-hosted, `PUT privacyroom/recoveryKey`, `GET privacyroom/recoveryKey/coverage`,
`GET privacyroom/{roomId}/recoveryKey/missing` and `GET` and `PUT privacyroom/recoveryKey/pin` MUST answer 403 to every
signed-in caller, the portal owner included; a query value out of range is refused with 400 first. A recovery key
record already in the portal's settings changes nothing there: the routes still answer 403 and `getFilesSettings`
reports no `recoveryKey`.

#### Scenario: Query value out of range on SaaS

- **WHEN** the portal owner of a SaaS portal calls `GET privacyroom/recoveryKey/coverage` or
  `GET privacyroom/{roomId}/recoveryKey/missing` with `count` 0
- **THEN** each answer is 400

#### Scenario: New routes on SaaS

- **WHEN** the portal owner of a SaaS portal calls each of the five routes
- **THEN** each answer is 403

#### Scenario: Stored record on SaaS

- **WHEN** the settings of a SaaS portal already hold a recovery key record and the portal owner reads
  `getFilesSettings` and calls `POST privacyroom/recoveryKey`, `PUT files/access`, `POST files/access/own` and the five
  routes
- **THEN** `getFilesSettings` has no `recoveryKey` field and every route answers 403

## MODIFIED Requirements

### Requirement: File keys of several files are written in one call

`PUT files/access` SHALL take a list of `{ fileId, keys }` and check and handle each item as `setEncryptionInfo` handles
that file, besides the limit of 500 keys of an item and the `error` 500 of a store failure. It answers 200 with one item
per file in the order sent. An item the single call would refuse MUST carry `error` with the `statusCode` and `message`
of that refusal, store nothing for its file and leave the other items as they are.

#### Scenario: Files of two rooms

- **WHEN** a member of two private rooms sends keys for a file of each
- **THEN** the answer is 200 with two items without `error`, and each recipient reads their file key

#### Scenario: One file refused

- **WHEN** the list names a file the caller may issue keys for and a file of a room where the caller is a Read member
- **THEN** the second item carries `error` with `statusCode` 403, and the keys of the first file are stored

#### Scenario: File of an archived room

- **WHEN** the list names a file of an archived private room
- **THEN** its item carries `error` with `statusCode` 403 and nothing is stored for it

#### Scenario: Recovery key in a batch

- **WHEN** an item holds a wrap for the recovery key for a file that already has one, and another item a wrap of version 2
  for the recovery key
- **THEN** the first item reports the `id` in `alreadyWrittenUserIds`, and the second carries `error` with `statusCode` 400

#### Scenario: Anonymous

- **WHEN** the route is called without signing in
- **THEN** the answer is 401

### Requirement: Revoking a link deletes its key material

Revoking a link of a private item SHALL delete its `linkPrivateKeyEnc`, `linkProofHash`, the wraps made for it and the
wraps of its secret, and end the sessions opened with it. A wrap stored under the `id` of the recovery key stays.

#### Scenario: Link revoked

- **WHEN** a room manager revokes a link and a visitor of it asks for a file key
- **THEN** the store holds no material of the link and the visitor is answered as for an invalid link

### Requirement: Membership decides who sees a private room

A private room MUST NOT be listed to an Owner or DocSpace admin who is not a member, unlike an ordinary room. Once invited, they see it in the
section and not in Rooms. One exception: `GET privacyroom/recoveryKey/coverage` names to the portal owner, by `roomId`
and `title`, the private rooms that have files without a wrap for the recovery key. It opens nothing of such a room.

#### Scenario: Administrator outside, then invited

- **WHEN** a non-member DocSpace admin lists the PrivateRooms area, is invited, and lists it again
- **THEN** the room is absent the first time and present the second

#### Scenario: Owner outside reads the coverage summary

- **WHEN** the portal owner, who is not a member of a private room with an uncovered file, reads the coverage summary
- **THEN** the summary names the room with its `title`
- **AND** the PrivateRooms area still does not list the room to the owner, and `getUserKeysForRoom` and
  `GET privacyroom/{roomId}/recoveryKey/missing` answer 403 for it

#### Scenario: DocSpace admin outside asks for the coverage summary

- **WHEN** a DocSpace admin who is not the portal owner calls `GET privacyroom/recoveryKey/coverage`
- **THEN** the answer is 403 and names no room

### Requirement: Another instance learns of a new recovery key within its cache time

An instance of the files service other than the one that created or replaced the recovery key MAY, while it answers
from a settings record it cached before, report the former state of `recoveryKey` in `getFilesSettings`. The instance
that made the change SHALL report it at once. `setEncryptionInfo`, `PUT files/access` and the `linkId` check of a new
link MUST apply the stored key on every instance at once.

#### Scenario: The creating instance

- **WHEN** the portal owner creates the recovery key and then reads `getFilesSettings`
- **THEN** the answer holds `recoveryKey` with the `id` of the creation answer

#### Scenario: Key stored behind a cached answer

- **WHEN** a recovery key record is put into the store while the instance still answers `getFilesSettings` without
  `recoveryKey`
- **THEN** a valid wrap sent under the `id` of that record, through `setEncryptionInfo` or `PUT files/access`, is
  stored and not returned in `skippedUserIds`
- **AND** a new link whose `linkId` is that `id` is refused with 400

### Requirement: The recovery key leaves a record in the audit trail

Creating the recovery key SHALL record the audit event `RecoveryKeyCreated` with the caller and the `id` of the key. A
call of `setEncryptionInfo` or of `PUT files/access` that stored at least one wrap for the recovery key SHALL record one
`RecoveryKeyWrapsStored` event for the whole call, with the caller, the `id` of the key, the number of files and their
ids. Neither event is an entry of a file's history. A refused creation and a call that stored no such wrap MUST record
neither.

#### Scenario: Key created

- **WHEN** the portal owner creates the recovery key and reads `getLastAuditEvents`
- **THEN** one `RecoveryKeyCreated` event names the owner and the `id` of the key

#### Scenario: Creation refused

- **WHEN** `POST privacyroom/recoveryKey` answers 403 or 409
- **THEN** no `RecoveryKeyCreated` event is recorded

#### Scenario: One wrap stored

- **WHEN** a member stores a wrap for the recovery key with `setEncryptionInfo`
- **THEN** one `RecoveryKeyWrapsStored` event names the member, the `id` of the key, 1 file and the id of that file
- **AND** `getFileHistory` of the file has no entry for it

#### Scenario: Batch of three files

- **WHEN** a member stores wraps for the recovery key for 3 files with one call of `PUT files/access`
- **THEN** one `RecoveryKeyWrapsStored` event is recorded, with 3 files and their three ids

#### Scenario: Batch with a file already covered

- **WHEN** one call of `PUT files/access` stores a wrap for one file and answers another in `alreadyWrittenUserIds`
- **THEN** the event names 1 file and the id of the first file alone

#### Scenario: Nothing stored

- **WHEN** every wrap for the recovery key of a call is answered in `alreadyWrittenUserIds`
- **THEN** no `RecoveryKeyWrapsStored` event is recorded

#### Scenario: Together with a member

- **WHEN** one call stores a wrap for the recovery key and a wrap for a member
- **THEN** `FileKeysSet` is recorded for the member and `RecoveryKeyWrapsStored` for the recovery key
