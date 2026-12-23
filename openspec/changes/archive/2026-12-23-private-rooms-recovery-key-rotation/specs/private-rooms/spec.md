# Spec Delta

## RENAMED Requirements

- FROM: `### Requirement: A recovery key that has no wraps is replaced`
- TO: `### Requirement: The recovery key is replaced`
- FROM: `### Requirement: No wrap stays under the id of a replaced key`
- TO: `### Requirement: No wrap is stored under the id of a replaced key`

## MODIFIED Requirements

### Requirement: The recovery key is replaced

On a self-hosted installation `PUT privacyroom/recoveryKey` SHALL replace the portal's recovery key with one made from
`publicKey` and answer 200 with a new `id`, that `publicKey`, `state` `active` and `isRecoveryAdmin` true, whether or
not files have wraps. Anybody but the owner and a recovery administrator gets 403, anonymous 401; no key answers 404, a
disabled one 409. The active key's `publicKey` answers 200, changing nothing; another MUST answer 409 while a wrap of a
former key is stored.

#### Scenario: Key without wraps

- **WHEN** the portal owner sends another valid `publicKey` on a portal whose recovery key has no wrap
- **THEN** the answer is 200 with an `id` that differs from the former one, the sent `publicKey` and `state` `active`
- **AND** `getFilesSettings` reports the new `id` and `publicKey`

#### Scenario: Key that has a wrap

- **WHEN** members stored wraps for the recovery key of two files and the portal owner then sends another valid `publicKey`
- **THEN** the answer is 200 with a new `id`, both wraps are stored as before under the former `id`, and both files count as
  files without a wrap for the current key

#### Scenario: Change not finished

- **WHEN** a wrap of the former key is still stored and a recovery administrator sends another valid `publicKey`
- **THEN** the answer is 409, `getFilesSettings` reports the current `id` and `publicKey`, and every wrap stays

#### Scenario: Portal without a key

- **WHEN** the portal owner sends a valid `publicKey` on a portal without a recovery key
- **THEN** the answer is 404 and `getFilesSettings` reports no `recoveryKey`

#### Scenario: The same public key

- **WHEN** the portal owner sends the `publicKey` the current key has, while that key is active
- **THEN** the answer is 200 with the current `id`, `publicKey` and `state`, whether or not the key has wraps
- **AND** no announcement is sent and no audit record is written

#### Scenario: Public key of another shape

- **WHEN** `publicKey` decodes to 31 or to 33 bytes, is not canonical base64, is empty or is missing
- **THEN** the answer is 400 and the key stays as it is

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not a recovery administrator, a user or a guest sends a valid `publicKey`
- **THEN** the answer is 403 and the key stays as it is

#### Scenario: Anonymous

- **WHEN** the route is called without signing in
- **THEN** the answer is 401

#### Scenario: Wrap of a file the summary does not count

- **WHEN** the only wrap for the key belongs to a file that is no longer inside a private room
- **THEN** the answer is 200 with a new `id`, that wrap stays under the former `id`, and the next replacement answers 409
  until the portal owner deletes it

#### Scenario: Recovery administrator replaces the key

- **WHEN** a listed recovery administrator sends another valid `publicKey` and the hash of their own password on a
  portal whose recovery key has no wrap
- **THEN** the answer is 200 with an `id` that differs from the former one

### Requirement: No wrap is stored under the id of a replaced key

Once `PUT privacyroom/recoveryKey` has answered 200, the former `id` takes no wrap: `setEncryptionInfo` and
`PUT files/access` SHALL return it in `skippedUserIds`. A wrap for the key and a replacement SHALL NOT overlap: a wrap
stored first stays under the former `id`, and a write that comes while the key is being replaced waits for it and
answers the former `id` in `skippedUserIds`. No wrap is ever moved to the new `id`.

#### Scenario: Write after the replacement

- **WHEN** a member sends a wrap of the valid format under the former `id` after the replacement answered
- **THEN** the answer is 200 with the former `id` in `skippedUserIds` and an empty `alreadyWrittenUserIds`

#### Scenario: Write during the replacement

- **WHEN** a write of a wrap for the key, through `setEncryptionInfo` or `PUT files/access`, comes after the replacement
  began and before it saved the new key
- **THEN** the replacement answers 200, the write's answer names the former `id` in `skippedUserIds`, and the store holds
  no wrap of that write

#### Scenario: Write before the replacement

- **WHEN** a member's wrap for the key is stored and the portal owner then replaces the key
- **THEN** the wrap stays under the former `id`, and no wrap is stored under the new one

### Requirement: Replacing the recovery key is announced and recorded

After the key is replaced, the portal's clients SHALL get `s:change-recovery-key` with the new `id` and `state`, and
without `publicKey`, and the audit event `RecoveryKeyReplaced` SHALL be recorded with the caller, both ids and
`phraseMayBeKnown`. While the socket service does not answer, the call still answers 200 and no event arrives. A refused
replacement sends no event and records nothing.

#### Scenario: Key replaced

- **WHEN** the portal owner replaces the key while a member's client listens to the portal's events
- **THEN** the client gets `s:change-recovery-key` with the new `id` and `state` `active`
- **AND** `getLastAuditEvents` holds one `RecoveryKeyReplaced` event that names the owner, both ids and the
  mark of the former key

#### Scenario: Refused replacement

- **WHEN** `PUT privacyroom/recoveryKey` answers 400, 403, 404 or 409
- **THEN** no `s:change-recovery-key` event arrives and no `RecoveryKeyReplaced` event is recorded

### Requirement: Files that need recovery for a user

A file needs recovery for a user when it is an encrypted file of a private room the user reads and the user holds no
file key of it under the id of a key pair of their current set, or only an issued one: one that names a former recovery
key as its sender. A recovery route SHALL count, list and serve only such files; any other file whose key the user holds
for a current pair and a file stored without encryption are left out. A user without a key pair needs recovery for every
encrypted file.

#### Scenario: New key pair

- **WHEN** a member who holds keys of two files deletes their key pair and creates one under a new `id`
- **THEN** both files need recovery, and after a key with the new `publicKeyId` is stored for one, the other alone does

#### Scenario: File never issued

- **WHEN** a member holds no file key of an encrypted file of the room
- **THEN** the file needs recovery

#### Scenario: Key issued with a former recovery key

- **WHEN** the only file key a member holds of a file is under their current pair and names, as its sender, a recovery key
  that was replaced since
- **THEN** the file needs recovery, and after a key that names another sender is stored for it, it does not

#### Scenario: Key issued with the current recovery key

- **WHEN** the file key of the member names the current recovery key as its sender
- **THEN** the file does not need recovery

### Requirement: A recovery administrator disables the recovery key

`PUT privacyroom/recoveryKey/disable` SHALL take `id` of the key and `passwordHash`, set the key to `disabled` with a
deletion date, by default 7 days later, and answer 200 with the key as the settings report it. The portal owner and a listed
recovery administrator may call it; anybody else gets 403, anonymous 401. No key answers 404, a missing `id` 400, an
`id` of another key, a disabled key and a stored wrap of a former key 409. No stored wrap is deleted by the call.

#### Scenario: Disabled

- **WHEN** a listed recovery administrator sends the `id` of the active key with the hash of their own password
- **THEN** the answer is 200 with `state` `disabled` and `deletesOn` by default 7 days after `disabledOn`, and
  `s:change-recovery-key` is sent as for a replacement

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not listed, or a user, calls it
- **THEN** the answer is 403 and the key stays active

#### Scenario: Another key, no id, disabled twice

- **WHEN** `id` names another key, then is missing, and then the key is disabled and the call repeated
- **THEN** the answers are 409, 400, 200 and 409, and `deletesOn` is the one of the third call

#### Scenario: Portal without a key

- **WHEN** the portal owner calls it on a portal without a recovery key
- **THEN** the answer is 404

#### Scenario: Change of the key not finished

- **WHEN** the `id` of the active key is sent while a wrap of a former key is stored
- **THEN** the answer is 409 and the key stays active

### Requirement: The id of a former recovery key is not reused

The `id` of a recovery key that was replaced or deleted SHALL stay reserved for the portal: a link MUST NOT be created
under it, and revoking a link MUST NOT delete a file key stored under it. The time of a verification, the time the
phrase was confirmed, a new key and a change of the state keep the reserved ids. `recoveryKey` of `getFilesSettings` and
the answers that describe the key return them.

#### Scenario: Link under a former id

- **WHEN** a room manager creates a link whose id is that of a deleted recovery key
- **THEN** the link is refused as it is for the current key

#### Scenario: Kept over later changes

- **WHEN** a key is deleted, another is created, verified, disabled and enabled
- **THEN** a link under the id of the first key is still refused

### Requirement: Changing the recovery key or the list needs the caller's password

`POST`, `PUT` and `DELETE privacyroom/recoveryKey`, `PUT` of its `disable`, `enable` and `admins`, and `DELETE` of its
`former` SHALL take `passwordHash`, the caller's password hashed as for the sign-in. A missing or empty value answers 400, a
wrong one 403, also for a caller of a directory or a single sign-on without a password of the portal. As many wrong
attempts as the sign-in tolerates block the caller with 403, whatever address they come from. A refused call changes
and announces nothing.

#### Scenario: Right password

- **WHEN** the portal owner sends a valid `publicKey` and the hash of their password
- **THEN** the creation answers 201 and the replacement 200

#### Scenario: Wrong password

- **WHEN** the portal owner sends a valid `publicKey` and the hash of another password
- **THEN** the answer is 403, `getFilesSettings` reports the key as before, and the owner's session still works

#### Scenario: No password in the request

- **WHEN** the body has no `passwordHash`, or an empty one
- **THEN** the answer is 400 and nothing changes

#### Scenario: The current public key

- **WHEN** the portal owner sends the `publicKey` the current key has with a wrong password, and then with the right one
- **THEN** the first answer is 403 and the second is 200 with the current `id`

#### Scenario: Too many wrong passwords

- **WHEN** the portal owner sends as many wrong passwords as the sign-in tolerates, and then the right one
- **THEN** the last answer is 403 and the key is as before

#### Scenario: Order of refusals

- **WHEN** a DocSpace admin who is not a recovery administrator sends the owner's password, and the portal owner sends a `publicKey` of 31 bytes with a
  wrong password or a valid one with an empty `passwordHash`
- **THEN** the answers are 403 and 400, and the owner's two refused calls are not counted as wrong attempts

#### Scenario: Recovery administrator and their own password

- **WHEN** a listed recovery administrator sends a valid `publicKey` with the hash of the portal owner's password,
  and then with the hash of their own
- **THEN** the first answer is 403 and the second creates the key

#### Scenario: The list

- **WHEN** the portal owner sends a list to `PUT privacyroom/recoveryKey/admins` with the hash of another password,
  then without `passwordHash`, then with the hash of their password, each time in the body next to `userIds`
- **THEN** the answers are 403, 400 and 200, and the list changes with the third call alone

#### Scenario: Attempts of another caller

- **WHEN** a listed recovery administrator sends as many wrong passwords as the sign-in tolerates, and the portal
  owner then sends the right password of their own
- **THEN** the call of the owner is not refused for the attempts of the administrator

#### Scenario: Attempts from several addresses

- **WHEN** a caller sends as many wrong passwords as the sign-in tolerates, each from another address, and then the
  right one
- **THEN** the last answer is 403 with the type of blocked attempts

#### Scenario: The sign-in is not affected

- **WHEN** the attempts of a caller are blocked on these routes, and the caller signs in with the right password
- **THEN** the sign-in answers as it does without those attempts

### Requirement: Changed file keys of a private room are announced

When `PUT files/{fileId}/access`, `PUT files/access`, `PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access`,
`DELETE files/{fileId}/access/own`, or `PUT` or `DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` stores or deletes a
file key of a file of a private room, also before a later step fails, the server SHALL send `s:change-room-file-keys`
with the room id to the room, once per room and call. A failed send is logged; the call answers as without it.

#### Scenario: Own key deleted

- **WHEN** a member deletes their own file key of a file of the room while the client of another reader of the
  room listens
- **THEN** that client gets `s:change-room-file-keys` with the id of the room

#### Scenario: Wraps carried over

- **WHEN** a recovery administrator stores a wrap for the current key of a file of the room while the client of a
  reader of the room listens
- **THEN** that client gets `s:change-room-file-keys` with the id of the room

### Requirement: Stored and deleted wraps are announced

When `PUT files/{fileId}/access`, `PUT files/access` or `PUT privacyroom/recoveryKey/rooms/{roomId}/wraps` stores a wrap
of the recovery key, or `DELETE` of the last route deletes one, the server SHALL send `s:change-recovery-key-coverage`
without a payload to the portal owner and each recovery administrator. Other changes of the coverage send none.
A failed send is logged; the call answers as without it.

#### Scenario: Wrap stored

- **WHEN** a member writes the keys of a file of a private room with a wrap for the recovery key while the portal
  owner's client listens
- **THEN** the owner's client gets `s:change-recovery-key-coverage`

### Requirement: A stored change of the recovery key is recorded whatever follows

Once a call that creates, replaces, disables, enables or deletes the recovery key, deletes the wraps of a former one or stores the time of a check with
it, `setEncryptionInfo` or `PUT files/access` has stored its change, the call SHALL answer as stored, record its audit event and send its socket event, also
when the lock of the key cannot be released afterwards. A failure before the change is stored records and sends
nothing.

#### Scenario: Lock not released after the save

- **WHEN** the new key of a replacement is saved and the release of the lock fails
- **THEN** the call answers 200 with the new `id`, and `RecoveryKeyReplaced` is recorded once

#### Scenario: Failure before the save

- **WHEN** the save of the new key fails
- **THEN** no audit event is recorded and no socket event is sent

### Requirement: The wraps of a room are read in pages

`GET privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL answer 200 with `wraps` and `hasMore`: for each encrypted
file of the room, in all its folders, that holds a wrap for the current recovery key, `fileId`, the wrap in
`privateKeyEnc` and its maker in `makerId`; in ascending order of `fileId`, those greater than `afterFileId` (default 0),
`count` at most (default 200). `count` MUST be from 1 to 200 and `afterFileId` 0 or more, else 400. The `keyId` of the
former key serves its files.

#### Scenario: Files with and without a wrap

- **WHEN** a room has two files with a wrap, one in a subfolder, written by two members, and one without
- **THEN** `wraps` holds the two with the stored wraps and the ids of the two members

#### Scenario: Two pages

- **WHEN** three files hold a wrap and it is called with `count` 2, and then with `afterFileId` set to the last id
- **THEN** the first answer holds the two smallest ids with `hasMore` true, the second the third with `hasMore`
  false

#### Scenario: At and over the limit, zero and negative values

- **WHEN** `count` is 200, then 201, 0 or -1, or `afterFileId` is -1
- **THEN** the first answer is 200 and each other is 400

#### Scenario: The read is recorded

- **WHEN** a recovery administrator reads a page that holds two wraps, and then a page without any
- **THEN** `getLastAuditEvents` holds one `RecoveryKeyRoomWrapsRead` event with the room and the two file ids, and
  none for the second page

#### Scenario: The event cannot be saved

- **WHEN** the save of the event fails for a page that holds a wrap
- **THEN** the answer is 500 and carries no wrap

### Requirement: Header bytes of files that have a wrap

`POST privacyroom/recoveryKey/rooms/{roomId}/headers` SHALL take `fileIds` and answer 200 with a list, one item
per encrypted file of the room that holds a wrap for the current recovery key: `fileId` and `header`, the first
4096 bytes of the stored file in base64, or the whole file when it is shorter, for at most 50 files a call. Any
other id MUST be left out: a file without a wrap, a file of another room, a file stored without encryption. The
`keyId` of the former key serves its files.

#### Scenario: File with a wrap

- **WHEN** a recovery administrator who is not a member names a file of 10 000 bytes that holds a wrap
- **THEN** the answer holds its `fileId` and the first 4096 bytes of the stored file

#### Scenario: File on disk storage

- **WHEN** the installation keeps its files on disk and the stored file holds more than 4096 bytes
- **THEN** `header` holds 4096 bytes and no more

#### Scenario: Short file

- **WHEN** the stored file holds 100 bytes
- **THEN** `header` holds those 100 bytes

#### Scenario: Ids that are not served

- **WHEN** `fileIds` names a file without a wrap, a file of another private room that holds one, and a file stored
  without encryption
- **THEN** the answer is 200 with an empty list

### Requirement: A recovery administrator writes file keys for the user

`PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` SHALL take a list of `{ fileId, publicKeyId,
privateKeyEnc }` and store each as the user's key of the file, answering 200 with one item per file in the order sent.
An item MUST carry `error` and store nothing: 404 for no encrypted file of the room with a wrap, 409 when it needs no
recovery or its key names a former recovery key as sender, 400 for no current key id of the user or a key not of 1 to
4096 characters.

#### Scenario: Keys written

- **WHEN** a recovery administrator sends keys with the user's current `publicKeyId` for two files that need recovery
- **THEN** both items have no `error`, the user reads both keys with `getEncryptionInfo`, and neither file needs
  recovery any more

#### Scenario: Former key pair

- **WHEN** an item names a `publicKeyId` the user no longer holds
- **THEN** it carries `error` with `statusCode` 400 and the other items are stored

#### Scenario: File of another room, and a file that needs no recovery

- **WHEN** one item names a file of another room and another a file the user holds a current key for
- **THEN** the items carry `error` with `statusCode` 404 and 409, and the user's stored key is unchanged

#### Scenario: Size of the key

- **WHEN** `privateKeyEnc` of an item holds 4096 characters, and of another 4097
- **THEN** the first is stored and the second carries `error` with `statusCode` 400

#### Scenario: Repeated call

- **WHEN** the same list is sent again after it was stored
- **THEN** every item carries `error` with `statusCode` 409 and the stored keys are unchanged

#### Scenario: File without a wrap

- **WHEN** one item names a file that needs recovery and holds a wrap, and another a file that needs recovery and
  holds none
- **THEN** the first is stored, the second carries `error` with `statusCode` 404, and the `RecoveryKeyAccessRestored`
  event names the first file alone

#### Scenario: Key issued with a former recovery key

- **WHEN** after a replacement one item holds a key issued with the former recovery key and another a key issued with the
  current one, both for files that need recovery
- **THEN** the first carries `error` with `statusCode` 409, the user's key of that file is unchanged and the file still needs
  recovery, and the second is stored

### Requirement: A recovery administrator assigns an owner to a private room

`PUT privacyroom/recoveryKey/rooms/{roomId}/owner` SHALL make `userId` the owner and answer 200 with `roomId` and
`ownerId`, also when the current owner is disabled or removed; an active one stays as a room manager. `userId` MUST name
an active member of the room, else 400; a room admin or DocSpace admin with a personal key, else 403; who holds a key for
a current key pair of every file of the room with a wrap for the current or the former recovery key, else 409.

#### Scenario: Owner removed

- **WHEN** the account of the owner no longer exists, and a recovery administrator names a member who holds the
  keys of every file that has a wrap
- **THEN** the answer is 200, the room names the member as its owner, and `getFolderHistory` holds a
  `RoomChangeOwner` entry

#### Scenario: Acting owner

- **WHEN** the owner of the room is an active account and a recovery administrator names a member who holds the keys of every file that has a wrap
- **THEN** the answer is 200, the room names the member as its owner, and the former owner is a room manager who still reads the files

#### Scenario: Archived room

- **WHEN** the room is archived and its owner is disabled, and a recovery administrator names a member who holds
  the keys of every file that has a wrap
- **THEN** the answer is 200 and the room, still archived, names the member as its owner

#### Scenario: New owner without the keys

- **WHEN** the new owner was added to the room and holds no key of a file that has a wrap
- **THEN** the answer is 409, and after the keys are written with the recovery routes the same call answers 200

#### Scenario: File without a wrap

- **WHEN** the only file the new owner holds no key of has no wrap for the current recovery key or the former one
- **THEN** the answer is 200

#### Scenario: Not a member, or nobody

- **WHEN** `userId` names a DocSpace admin with a key pair who has no role in the room, a member whose account is
  disabled, and then nobody
- **THEN** each answer is 400 and the room keeps its owner

#### Scenario: Member who cannot own a room

- **WHEN** `userId` names a member who is a user, and then a member who is a room admin and deleted their key pair
- **THEN** the answers are 403, and 403 with the `error.type` of a missing encryption key

#### Scenario: The present owner is named

- **WHEN** `userId` names the present owner of the room
- **THEN** the answer is 200 and nothing is changed, recorded or sent

#### Scenario: Former owner disabled afterwards

- **WHEN** an administrator disables the former owner after the call, and the former owner owns no other private room
- **THEN** the account is disabled

#### Scenario: File that rests on the former key alone

- **WHEN** during a change of the key the new owner holds no key of a file that has a wrap for the former key alone
- **THEN** the answer is 409 and the room keeps its owner, and after a wrap for the current key and then the key of the new
  owner are written with the recovery routes the same call answers 200

## REMOVED Requirements

### Requirement: A replacement deletes the wraps left under the former key

**Reason**: a replacement deletes no wrap any more. The wraps of the former key stay until the portal owner deletes them.

**Migration**: none. No released client calls the route; the wraps are deleted with `DELETE privacyroom/recoveryKey/former`.

## ADDED Requirements

### Requirement: The settings name the date of the recovery key and the former keys

`recoveryKey` of `getFilesSettings` SHALL hold `createdOn`, when the key was created, and `formerKeys`, one item `{ id,
phraseMayBeKnown }` per recovery key the portal had before, oldest first. For a recovery administrator alone it holds
`deletionDelay`, the seconds between disabling and deletion, and, while a wrap of the former key is stored, `formerKey`
`{ id, publicKey, changedOn }`. `formerKeys` is absent while there is none, `createdOn` for a key stored without it.

#### Scenario: Member after a replacement

- **WHEN** the key was replaced while a file had a wrap and a user who is no recovery administrator reads the settings
- **THEN** `recoveryKey` holds `createdOn` and `formerKeys` with the former `id`, and neither `formerKey` nor
  `deletionDelay`

#### Scenario: Recovery administrator during a change

- **WHEN** a recovery administrator reads them while a wrap of the former key is stored
- **THEN** `formerKey` holds its `id`, its `publicKey` and the time of the replacement, and `deletionDelay` is 604800 by
  default

#### Scenario: Change finished

- **WHEN** the last wrap of the former key was deleted
- **THEN** no answer holds `formerKey`, and `formerKeys` holds the `id` as before

#### Scenario: Key replaced without wraps

- **WHEN** the key was replaced while no file had a wrap
- **THEN** `formerKey` is absent from the first answer on

#### Scenario: First key

- **WHEN** the portal never had another recovery key
- **THEN** `formerKeys` is absent

### Requirement: The mark of a known phrase is set by the replacement alone

`PUT privacyroom/recoveryKey` SHALL take `phraseMayBeKnown`, whether the recovery phrase of the key it replaces may be
known to others, false when it is left out, and store it with the former key. Every later answer of `getFilesSettings`
with a `recoveryKey` MUST report it unchanged. No route takes it back or sets it later, and a call that replaces nothing
stores nothing of it.

#### Scenario: Replaced with the mark

- **WHEN** the key is replaced with `phraseMayBeKnown` true, the wraps of the former key are deleted, and the key is
  replaced again without the field
- **THEN** `formerKeys` holds the first `id` with true and the second with false

#### Scenario: The same public key with another mark

- **WHEN** the call is repeated with the same `publicKey` and `phraseMayBeKnown` false after it stored true
- **THEN** the answer is 200 with the current key, and `formerKeys` still holds true

### Requirement: The wraps of a former key stay until the portal owner deletes them

`DELETE privacyroom/recoveryKey/former` SHALL take the last `id` of `formerKeys` and `passwordHash`, delete every wrap
stored under it, whatever room its file is in, and answer 204. Only the portal owner may call it: anybody else gets 403,
anonymous 401. A missing `id` answers 400, a portal without a key 404, another `id` 409; no wrap left 204, changing
nothing. No other route of the recovery key deletes a wrap of a former key, and the call MUST delete no other file key.

#### Scenario: Deleted

- **WHEN** the portal owner sends the `id` of the former key and their password while files have wraps for both keys
- **THEN** the answer is 204, no wrap of the former key is stored, those of the current key and the file keys of users stay,
  and the key can be disabled or replaced again

#### Scenario: Files that rest on the former key alone

- **WHEN** a file has a wrap for the former key and none for the current one, and the portal owner calls it
- **THEN** the answer is 204 and the file is a file without a wrap

#### Scenario: Repeated call

- **WHEN** the call is sent again after it answered 204
- **THEN** the answer is 204, and no event is recorded or sent

#### Scenario: Somebody else

- **WHEN** a listed recovery administrator calls it with their own password
- **THEN** the answer is 403 and every wrap stays

#### Scenario: Another id

- **WHEN** `id` is that of the current key, or of a key replaced before the last one
- **THEN** the answer is 409 and every wrap stays

#### Scenario: File keys issued with the former key

- **WHEN** a user holds a file key that names the former key as its sender and the wraps are deleted
- **THEN** the user still reads that file key

#### Scenario: Wraps outside the private rooms

- **WHEN** the only wrap of the former key belongs to a file that is no longer inside a private room
- **THEN** `formerKey` is reported until the portal owner calls it, and absent after

### Requirement: What rests on the former key is read by its id

`GET privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL take an optional query field `keyId`, and `POST` of its
`headers` an optional field `keyId` in the body. The `id` of the former key serves the files of the room that have a wrap
for it and none for the current key, with the limits, the order and the refusals of the call without the field. The `id`
of the current key serves what the call without it does. Any other `keyId`, and that of a former key without a wrap,
MUST answer 404.

#### Scenario: Wraps of the former key

- **WHEN** a room has three files with a wrap for the former key, one of them with one for the current key too, and it is
  called with `keyId` of the former key
- **THEN** `wraps` holds the other two, in ascending order, with their makers

#### Scenario: Header bytes

- **WHEN** `fileIds` names those three files
- **THEN** the answer holds the headers of the two

#### Scenario: Everything carried over

- **WHEN** every file of the room has both wraps
- **THEN** the answer is 200 with empty `wraps`

#### Scenario: No former key, and an unknown id

- **WHEN** no wrap of a former key is stored, or `keyId` is the id of no key of the portal
- **THEN** the answer is 404

#### Scenario: The current key

- **WHEN** `keyId` is the `id` of the current key
- **THEN** the answer equals that of the call without `keyId`

#### Scenario: Archived room

- **WHEN** the room is archived
- **THEN** its files are served as those of any other room

### Requirement: A recovery administrator stores wraps for the current key

`PUT privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL take `id` of the current key and `wraps`, a list of `{ fileId,
privateKeyEnc }`, and answer 200 with one item per file in the order sent. An item MUST carry `error` and store nothing:
404 for no encrypted file of the room with a wrap for the former key, 409 when it has one for the current key, 400 for a
value that is no wrap of the fixed format of the caller. Another `id` answers 409 for the whole call. The wraps of
the former key stay.

#### Scenario: Stored by an administrator who is not a member

- **WHEN** a listed recovery administrator outside the room sends wraps for two files that have one for the former key only
- **THEN** both items have no `error`, and each file has both wraps

#### Scenario: Refusals per file

- **WHEN** the list also names a file with a wrap for the current key, one with no wrap, one of another room, and one with a
  wrap made by another user
- **THEN** their items carry `error` with `statusCode` 409, 404, 404 and 400, and the others are stored

#### Scenario: Member and administrator at once

- **WHEN** a member's app and the administrator store a wrap for the current key of one file at the same moment
- **THEN** one wrap is stored, and the other write reports that the file already has one

#### Scenario: Another key

- **WHEN** `id` is not that of the current key
- **THEN** the answer is 409 and nothing is stored

#### Scenario: Archived room

- **WHEN** the room is archived
- **THEN** the wraps are stored

#### Scenario: Repeated call

- **WHEN** the same list is sent again
- **THEN** every item carries `error` with `statusCode` 409 and the stored wraps are unchanged

### Requirement: The list of wraps to store is limited to 200 files

`wraps` of `PUT privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL hold from 0 to 200 items, each with a numeric `fileId`
named once. More than 200 items, a `fileId` named twice or not a number, no `wraps`, or no `id` MUST answer 400 for the
whole call, storing nothing. An empty list answers 200 with an empty list. When the store fails for an item, it carries
`error` with `statusCode` 500 and the other items are handled.

#### Scenario: At and over the limit

- **WHEN** the list holds 200 items, and then 201
- **THEN** the answers are 200 and 400

#### Scenario: File named twice, no list, no id

- **WHEN** a `fileId` is named twice, then `wraps` is missing, then `id` is missing
- **THEN** each answer is 400 and nothing is stored

#### Scenario: Empty list

- **WHEN** `wraps` is empty
- **THEN** the answer is 200 with an empty list

### Requirement: The files that rest on the former key alone are counted

The coverage summary, each of its rooms and each room of `GET privacyroom/recoveryKey/rooms` SHALL report
`formerKeyFiles`: the encrypted files with a wrap for the former key and none for the current one, archived rooms
included. They are among `uncoveredFiles`. The number MUST be 0 while no wrap of a former key is stored; a wrap of a file
outside the private rooms is not counted.

#### Scenario: Right after a replacement

- **WHEN** the key is replaced while two of three files of a room have a wrap
- **THEN** `formerKeyFiles` is 2 and `uncoveredFiles` is 3, in the summary and in the room

#### Scenario: Prepared for both keys

- **WHEN** one of the two gets a wrap for the current key
- **THEN** `formerKeyFiles` is 1 and `uncoveredFiles` is 2

#### Scenario: Never replaced

- **WHEN** the portal never replaced its key
- **THEN** `formerKeyFiles` is 0 everywhere

### Requirement: An issued file key is replaced in one step

When `PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` stores a key for a file whose key of the user
names a former recovery key as its sender, the new key SHALL take its place in one step: the user holds one of the two at
every moment. The sender is decided again at the write: when the user has replaced the issued key with their own
meanwhile, the item MUST carry `error` with `statusCode` 409 and the user's key stays.

#### Scenario: Issued key replaced

- **WHEN** the user holds a key issued with the former recovery key and a recovery administrator sends one issued with the
  current key
- **THEN** the item has no `error`, and the user reads the new key

#### Scenario: Replaced by the user first

- **WHEN** the user's app stored an own key for the file after the administrator read the list of files
- **THEN** the item carries `error` with `statusCode` 409, and the user's own key is unchanged

### Requirement: The users who hold keys issued with a former key are listed

`GET privacyroom/recoveryKey/former/users` SHALL answer a recovery administrator 200 with `users` and `hasMore`: one item
`{ userId, files }` per active user who holds a file key that names a former recovery key as its sender, with the number
of such encrypted files in private rooms, archived ones included; in ascending order of `userId`, those after
`afterUserId`, `count` at most (default 100, from 1 to 100). It MUST name no file and no key. Refusals are those of the
coverage summary.

#### Scenario: User with issued keys

- **WHEN** a user holds keys of two files issued with a key that was replaced since, and an own key of a third
- **THEN** the item of the user has `files` 2

#### Scenario: Replaced by an own key

- **WHEN** the user's app stored own keys in the place of both
- **THEN** `users` does not hold the user

#### Scenario: Disabled user

- **WHEN** a holder of such a key is disabled
- **THEN** `users` does not hold the user

#### Scenario: Two pages, and values out of range

- **WHEN** two users hold such keys and it is called with `count` 1, then with `afterUserId` of the first, then with
  `count` 0 and 101
- **THEN** the first answer has `hasMore` true, the second holds the other user with `hasMore` false, and the last two are
  400

#### Scenario: Never replaced

- **WHEN** the portal never had another recovery key
- **THEN** `users` is empty with `hasMore` false

### Requirement: The change of a recovery key is recorded in the audit trail

A read of wraps or header bytes with `keyId` of the former key SHALL record its event with that `id` as well. `PUT privacyroom/recoveryKey/rooms/{roomId}/wraps` records one `RecoveryKeyRoomWrapsStored` event per
call with the room, the number of files and their ids; `DELETE privacyroom/recoveryKey/former` one
`RecoveryKeyFormerWrapsDeleted` event with the `id` of the former key and the number of wraps. A call that served, stored
or deleted nothing MUST record neither.

#### Scenario: Whole change

- **WHEN** an administrator reads the wraps of the former key of a room with two files and stores two wraps, and the portal
  owner then deletes the former ones
- **THEN** `getLastAuditEvents` holds one `RecoveryKeyRoomWrapsRead` with the former `id`, one `RecoveryKeyRoomWrapsStored`
  with both files and one `RecoveryKeyFormerWrapsDeleted` with the former `id` and 2

#### Scenario: Nothing stored

- **WHEN** every item of the call is refused
- **THEN** no `RecoveryKeyRoomWrapsStored` event is recorded

### Requirement: The end of a change of the key is announced

After `DELETE privacyroom/recoveryKey/former` deleted a wrap, the portal's clients SHALL get `s:change-recovery-key` with
the `id` and `state` of the current key, so that open pages read the settings again. A failed send is logged, and the call
answers as without it. A refused call and one that deleted nothing MUST send none.

#### Scenario: Former wraps deleted

- **WHEN** the portal owner deletes the wraps of the former key while a member's client listens
- **THEN** the client gets one `s:change-recovery-key` with the `id` of the current key

### Requirement: The routes of a change of the key answer 403 where it does not exist

On an installation that is not self-hosted, `PUT privacyroom/recoveryKey/rooms/{roomId}/wraps`,
`DELETE privacyroom/recoveryKey/former` and `GET privacyroom/recoveryKey/former/users` MUST answer 403 to every signed-in
caller, whatever the body.

#### Scenario: SaaS portal

- **WHEN** the owner of a SaaS portal calls each of the three with a valid and with an empty body
- **THEN** every answer is 403
