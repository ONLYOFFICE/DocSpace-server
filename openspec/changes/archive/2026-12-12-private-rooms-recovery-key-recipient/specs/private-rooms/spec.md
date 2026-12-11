## ADDED Requirements

### Requirement: The portal owner creates the recovery key

On a self-hosted installation `POST privacyroom/recoveryKey` SHALL create the portal's recovery key from `publicKey`
and answer 201 with `id`, `publicKey` and `state` `active`; the server issues the `id`. Only the portal owner may call
it: anybody else gets 403, anonymous 401. A portal holds one recovery key: a call on a portal that has one MUST answer
409 and change nothing. The request carries the public half only.

#### Scenario: Owner creates the key

- **WHEN** the portal owner sends a valid `publicKey` on a portal without a recovery key
- **THEN** the answer is 201 with a non-empty `id`, the sent `publicKey` and `state` `active`

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not the portal owner, a user or a guest sends a valid `publicKey`
- **THEN** the answer is 403 and `getFilesSettings` reports no `recoveryKey`

#### Scenario: Second key

- **WHEN** the portal owner sends another valid `publicKey` on a portal that has a recovery key
- **THEN** the answer is 409 and `getFilesSettings` reports the first `id` and `publicKey`

#### Scenario: Anonymous

- **WHEN** the route is called without signing in
- **THEN** the answer is 401

### Requirement: The public key of the recovery key has a fixed size

`publicKey` of `POST privacyroom/recoveryKey` SHALL be canonical base64 of exactly 32 bytes. A missing, empty,
malformed or differently sized value MUST be refused with 400, creating nothing.

#### Scenario: Public key of another length

- **WHEN** `publicKey` decodes to 31 or to 33 bytes
- **THEN** the answer is 400 and `getFilesSettings` reports no `recoveryKey`

#### Scenario: Public key that is not base64

- **WHEN** `publicKey` is not valid base64
- **THEN** the answer is 400

#### Scenario: Value padded with white space

- **WHEN** `publicKey` is base64 of 32 bytes with spaces before or after it
- **THEN** the answer is 400

#### Scenario: Empty or missing value

- **WHEN** `publicKey` is empty, or the body has no `publicKey`
- **THEN** the answer is 400

### Requirement: The recovery key is reported with the file settings

Once the recovery key exists, `getFilesSettings` SHALL report it as `recoveryKey` with `id`, `publicKey` and `state` to
every signed-in caller, a guest included. The field MUST be absent while the portal has no recovery key, and for a
caller who is not signed in and reads the settings as the visitor of a link. Nothing else of the answer changes.

#### Scenario: Portal without a key

- **WHEN** a member reads `getFilesSettings` on a portal whose owner never created a recovery key
- **THEN** the answer has no `recoveryKey` field

#### Scenario: Key created

- **WHEN** the portal owner creates the key and then a user and a guest read `getFilesSettings`
- **THEN** both answers hold `recoveryKey` with the `id` and `publicKey` of the creation answer and `state` `active`

#### Scenario: Visitor of a link

- **WHEN** a visitor who is not signed in reads `getFilesSettings` with the key of an external link on a portal that has a
  recovery key
- **THEN** the answer has no `recoveryKey` field

### Requirement: Another instance learns of a new recovery key within its cache time

An instance of the files service other than the one that created the recovery key MAY, while it answers from a settings
record it cached before the creation, report no `recoveryKey` and return the key's `id` in `skippedUserIds` of
`setEncryptionInfo`, as on a portal without a key. The instance that created it SHALL report it at once.

#### Scenario: The creating instance

- **WHEN** the portal owner creates the recovery key and then reads `getFilesSettings`
- **THEN** the answer holds `recoveryKey` with the `id` of the creation answer

### Requirement: Creating the recovery key is announced

After the recovery key is stored, the portal's clients SHALL get the socket event `s:change-recovery-key` with the key's
`id` and `state`, and without `publicKey`: a client reads the key from `getFilesSettings`. While the socket service does
not answer, the creation still answers 201 and no event arrives. A refused creation sends no event. Every client that
listens to the portal's events gets it, a visitor of a link included; the event carries no public key.

#### Scenario: Key created

- **WHEN** the portal owner creates the recovery key while a member's client listens to the portal's events
- **THEN** the client gets `s:change-recovery-key` with the `id` of the creation answer and `state` `active`

#### Scenario: Refused creation

- **WHEN** a DocSpace admin who is not the portal owner calls `POST privacyroom/recoveryKey`
- **THEN** no `s:change-recovery-key` event arrives

### Requirement: The recovery key exists only on a self-hosted installation

On an installation that is not self-hosted, `POST privacyroom/recoveryKey`, `PUT files/access` and
`POST files/access/own` MUST answer 403 to every signed-in caller, the portal owner included, and `getFilesSettings`
SHALL NOT report `recoveryKey`. `setEncryptionInfo` there has no recovery recipient: every id is handled as "Issuing file
keys" states.

#### Scenario: Creating a key on SaaS

- **WHEN** the portal owner of a SaaS portal sends a valid `publicKey` to `POST privacyroom/recoveryKey`
- **THEN** the answer is 403 and `getFilesSettings` has no `recoveryKey` field

#### Scenario: Batch routes on SaaS

- **WHEN** the portal owner of a SaaS portal calls `PUT files/access` or `POST files/access/own`
- **THEN** each answer is 403

### Requirement: The recovery key is a recipient of file keys

`setEncryptionInfo` SHALL accept an entry whose `userId` is the `id` of the portal's recovery key in `state` `active`,
from a caller it admits for the file. The wrap is stored once per file: when the file already has one, it MUST stay as
it is, the `id` is returned in `alreadyWrittenUserIds`, and the other entries of the request are still stored. Without a
recovery key such an id is returned in `skippedUserIds`.

#### Scenario: First wrap

- **WHEN** a Content creator of a private room sends a valid wrap for the recovery key for a file that has none
- **THEN** the answer is 200 with the `id` neither in `skippedUserIds` nor in `alreadyWrittenUserIds`

#### Scenario: Wrap already stored

- **WHEN** another member then sends a different valid wrap for the recovery key together with a wrap for a member
- **THEN** `alreadyWrittenUserIds` holds the recovery key's `id`, `skippedUserIds` is empty, and the member reads the new
  file key with `getEncryptionInfo`

#### Scenario: Two writes at once

- **WHEN** two requests send a wrap for the recovery key for the same file at the same time
- **THEN** both answers are 200, one wrap is stored, and a third write reports the `id` in `alreadyWrittenUserIds`

#### Scenario: Portal without a recovery key

- **WHEN** a member sends an entry whose `userId` belongs to nobody on a portal without a recovery key
- **THEN** the id is returned in `skippedUserIds` and `alreadyWrittenUserIds` is empty

#### Scenario: Caller who may not add content

- **WHEN** a Read member sends a valid wrap for the recovery key, or any member sends one for a file of an archived
  private room
- **THEN** the answer is 403, and a later write by a Content creator of an active room does not report the `id` in
  `alreadyWrittenUserIds`

### Requirement: A wrap for the recovery key has a fixed format

`privateKeyEnc` of an entry for the recovery key SHALL be canonical base64 of exactly 102 bytes whose fifth byte, the
format version, is 3, and whose bytes 38 to 53 (counted from 0), the maker's id, are the caller's id in the byte order
of the UUID's text form. Any other value MUST be refused with 400, storing nothing for any recipient of the request. The
server checks nothing else of the wrap and never holds the key that opens it. Entries for users and links are not
checked this way.

#### Scenario: Version 3 of 102 bytes

- **WHEN** the wrap decodes to 102 bytes and its fifth byte is 3
- **THEN** it is stored

#### Scenario: Another version

- **WHEN** the wrap for the recovery key decodes to 102 bytes with the fifth byte 2, sent together with a wrap for a member
- **THEN** the answer is 400 and the member has no file key for the file

#### Scenario: Another length

- **WHEN** the wrap for the recovery key decodes to 101 or to 103 bytes with the fifth byte 3
- **THEN** the answer is 400

#### Scenario: Maker's id of somebody else

- **WHEN** a member sends a wrap of version 3 and 102 bytes for the recovery key whose bytes 38 to 53 hold another
  member's id
- **THEN** the answer is 400 and nothing is stored for the file

#### Scenario: Not base64, or empty

- **WHEN** `privateKeyEnc` of the entry for the recovery key is not valid base64, or is empty
- **THEN** the answer is 400

#### Scenario: Entry for a member

- **WHEN** a wrap of another version or length is sent for a member who can read the file
- **THEN** it is stored as before this change

### Requirement: The wrap for the recovery key does not follow its writer

The wrap stored for the recovery key SHALL stay with the file when the member who wrote it leaves the room, is removed
from it, is disabled or is deleted, and when access to the room is cleared. It belongs to the file, not to a member.

#### Scenario: Writer removed from the room

- **WHEN** a member writes the wrap for the recovery key, is removed from the room, and another member sends a wrap for the
  recovery key for the same file
- **THEN** the answer reports the recovery key's `id` in `alreadyWrittenUserIds`

#### Scenario: Writer deleted

- **WHEN** the member who wrote the wrap is disabled and deleted, and another member sends a wrap for the recovery key for
  the same file
- **THEN** the answer reports the recovery key's `id` in `alreadyWrittenUserIds`

### Requirement: The recovery key is not listed as a member or a link

`getUserKeysForRoom`, `getEncryptionAccess` and `getRoomMissingFileKeys` SHALL NOT return an entry for the recovery key,
whether or not a wrap is stored for it and whether or not `userIds` names its `id`. `getEncryptionInfo` returns the
caller's own file keys only, so never the wrap of the recovery key.

#### Scenario: Room with a recovery key

- **WHEN** a room manager reads the three lists for a private room of a portal that has a recovery key, before and after a
  wrap for it is stored for a file
- **THEN** no entry carries the recovery key's `id`

#### Scenario: Id listed explicitly

- **WHEN** a room manager calls `getRoomMissingFileKeys` with the recovery key's `id` in `userIds` for a room whose files
  have no wrap for it
- **THEN** the answer has no entry for that `id`

### Requirement: A wrap for the recovery key is not a file key event

Storing a wrap for the recovery key SHALL NOT record `FileKeysSet`, neither in the audit trail nor in the file's history.
When the same request stores keys of users or links, the event is recorded for them as before and MUST NOT name the
recovery key among its recipients.

#### Scenario: Only the recovery key

- **WHEN** a member sends one entry, for the recovery key, and it is stored
- **THEN** `getFileHistory` has no `FileKeysSet` entry for that write

#### Scenario: Together with a member

- **WHEN** a member sends a wrap for the recovery key and a wrap for a member, and both are stored
- **THEN** one `FileKeysSet` event is recorded and its recipients are the member alone

### Requirement: The recovery key leaves a record in the audit trail

Creating the recovery key SHALL record the audit event `RecoveryKeyCreated` with the caller and the `id` of the key. A
call of `setEncryptionInfo` or of `PUT files/access` that stored at least one wrap for the recovery key SHALL record one
audit event `RecoveryKeyWrapsStored` with the caller, the `id` of the key and the number of files, one event for the
whole call. Neither event is an entry of a file's history. A refused creation and a call that stored no such wrap MUST
record neither.

#### Scenario: Key created

- **WHEN** the portal owner creates the recovery key and reads `getLastAuditEvents`
- **THEN** one `RecoveryKeyCreated` event names the owner and the `id` of the key

#### Scenario: Creation refused

- **WHEN** `POST privacyroom/recoveryKey` answers 403 or 409
- **THEN** no `RecoveryKeyCreated` event is recorded

#### Scenario: One wrap stored

- **WHEN** a member stores a wrap for the recovery key with `setEncryptionInfo`
- **THEN** one `RecoveryKeyWrapsStored` event names the member, the `id` of the key and 1 file
- **AND** `getFileHistory` of the file has no entry for it

#### Scenario: Batch of three files

- **WHEN** a member stores wraps for the recovery key for 3 files with one call of `PUT files/access`
- **THEN** one `RecoveryKeyWrapsStored` event is recorded, with 3 files

#### Scenario: Nothing stored

- **WHEN** every wrap for the recovery key of a call is answered in `alreadyWrittenUserIds`
- **THEN** no `RecoveryKeyWrapsStored` event is recorded

#### Scenario: Together with a member

- **WHEN** one call stores a wrap for the recovery key and a wrap for a member
- **THEN** `FileKeysSet` is recorded for the member and `RecoveryKeyWrapsStored` for the recovery key

### Requirement: File keys of several files are written in one call

`PUT files/access` SHALL take a list of `{ fileId, keys }` and handle each item as `setEncryptionInfo` handles that file,
with the same checks and the same rules for the recovery key. It answers 200 with one item per file in the order sent:
`fileId`, `skippedUserIds`, `alreadyWrittenUserIds`. An item the single call would refuse MUST carry `error` with the
`statusCode` and `message` of that refusal, store nothing for its file and leave the other items as they are.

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

### Requirement: The batch write is limited to 200 files

`PUT files/access` SHALL accept from 0 to 200 items, each with a numeric `fileId` named once. More than 200 items, a
`fileId` named twice, a `fileId` that is not a number, or an empty body MUST answer 400 for the whole call, storing
nothing. An empty list answers 200 with an empty list.

#### Scenario: At and over the limit

- **WHEN** the list holds 200 items, and then 201
- **THEN** the first answer is 200 with 200 items, and the second is 400 with no key stored

#### Scenario: Empty list

- **WHEN** the list is empty
- **THEN** the answer is 200 with an empty list

#### Scenario: File named twice

- **WHEN** two items name the same `fileId`
- **THEN** the answer is 400 and no key is stored for that file

#### Scenario: Id that is not a number, or an empty body

- **WHEN** an item's `fileId` is a string that is not a number, or the body is empty
- **THEN** the answer is 400

### Requirement: A caller reads their own file keys of several files

`POST files/access/own` SHALL take `fileIds` and answer 200 with one item per file: `fileId` and `fileKeys`, the caller's
own file keys of that file in the shape of `fileKeys` of `getEncryptionInfo`. Nobody else's key is returned, the recovery
key's included, and `userKeys` is not repeated. A file `getEncryptionInfo` would refuse MUST carry `error` with the
`statusCode` and `message` of that refusal instead of `fileKeys`, and does not fail the other items.

#### Scenario: Own keys of two files

- **WHEN** a member who holds a file key for each of two files lists both
- **THEN** each item's `fileKeys` names the file, the caller and the public key, and holds no key of another member

#### Scenario: File without a key for the caller

- **WHEN** a member lists a file they can read and hold no file key for
- **THEN** its item has an empty `fileKeys` and no `error`

#### Scenario: File of another room

- **WHEN** a member lists a file of their room and a file of a private room they are not a member of
- **THEN** the second item carries `error` with `statusCode` 403 and no `fileKeys`, and the first holds the caller's key

#### Scenario: Anonymous

- **WHEN** the route is called without signing in
- **THEN** the answer is 401

### Requirement: The batch read is limited to 200 files

`fileIds` of `POST files/access/own` SHALL hold at most 200 numeric ids; an id named twice counts once. More than 200
ids, an id that is not a number, or a body without `fileIds` MUST answer 400. An empty list answers 200 with an empty
list.

#### Scenario: At and over the limit

- **WHEN** `fileIds` holds 200 different ids, and then 201
- **THEN** the first answer is 200 with 200 items, and the second is 400

#### Scenario: Empty list

- **WHEN** `fileIds` is empty
- **THEN** the answer is 200 with an empty list

#### Scenario: Id named twice

- **WHEN** `fileIds` names the same file twice
- **THEN** the answer holds one item for it

#### Scenario: Id that is not a number, or no list

- **WHEN** an entry of `fileIds` is a string that is not a number, or the body has no `fileIds`
- **THEN** the answer is 400

## MODIFIED Requirements

### Requirement: Issuing file keys

`setEncryptionInfo` SHALL store the key of each named recipient who can read the file, a working link that covers the file
being one, and return the others in `skippedUserIds`, whatever their order in the request, instead of refusing the whole
call. The answer also carries `alreadyWrittenUserIds`, a list that only a wrap for the recovery key can fill. A write that
stores something for a user or a link is recorded in the file's history; one that stores nothing for them records nothing.

#### Scenario: Recipient who lost access

- **WHEN** the request names a member and somebody who cannot read the file
- **THEN** the member's key is stored and the other person is returned in `skippedUserIds`

#### Scenario: Wrap for a link

- **WHEN** a member issues a key for a working link of the file, of a folder above it or of the room
- **THEN** the wrap is stored

#### Scenario: Link that does not cover the file

- **WHEN** a member issues a key for a link of another item, or for a revoked link
- **THEN** nothing is stored for it and its id is returned in `skippedUserIds`

#### Scenario: Every recipient gone

- **WHEN** nobody named can read the file
- **THEN** nothing is stored and `getFileHistory` has no entry for it

#### Scenario: Caller who may not add content

- **WHEN** a Read member, a removed member, a member of another private room, or anybody for a file of an archived private room
  calls `setEncryptionInfo`
- **THEN** the answer is 403 and no key is stored; a member raised to Content creator may issue keys, and lowered to Read again
  may not

#### Scenario: Users and links only

- **WHEN** a member issues keys for members and a working link on a portal without a recovery key
- **THEN** the answer holds `skippedUserIds` as before and an empty `alreadyWrittenUserIds`

### Requirement: A link of a private item takes an id of its own

A new link of a private item SHALL take a `linkId` that no user, no group, no other link and not the recovery key holds;
any other id MUST be refused with 400, storing nothing and changing nothing of its holder. A revocation SHALL touch the key
material of an id only when that id is a link of the item it names.

#### Scenario: New link with the id of a user

- **WHEN** the room owner sets a new link on a file of a private room with `linkId` set to a member's id
- **THEN** the answer is 400, no link is stored and the member keeps every key of the room's files

#### Scenario: New link with the id of another item's link

- **WHEN** the room owner sets a new link on a file with `linkId` set to the id of a link of another file
- **THEN** the answer is 400 and the other link keeps its key material

#### Scenario: Revoking an id that is not a link of the item

- **WHEN** the room owner revokes, on a folder or a file of a private room, the id of a member or of another item's link
- **THEN** the member keeps every key of the room's files and the other link keeps its key material

#### Scenario: New link with the id of the recovery key

- **WHEN** the room owner sets a new link on a file of a private room with `linkId` set to the `id` of the recovery key
- **THEN** the answer is 400, no link is stored, and a later wrap for the recovery key for a file that has one is still
  reported in `alreadyWrittenUserIds`

#### Scenario: Revoking the id of the recovery key

- **WHEN** the room owner revokes, on a file of a private room, the `id` of the recovery key
- **THEN** a later wrap for the recovery key for a file that has one is still reported in `alreadyWrittenUserIds`
