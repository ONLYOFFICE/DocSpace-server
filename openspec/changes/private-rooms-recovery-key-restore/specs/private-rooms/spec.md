## ADDED Requirements

### Requirement: A stored change of the recovery key is recorded whatever follows

Once `POST privacyroom/recoveryKey`, `PUT privacyroom/recoveryKey`, `setEncryptionInfo` or `PUT files/access` has
stored a key or a wrap for it, the call SHALL answer as stored, record its audit event and send its socket event, also
when the lock of the key cannot be released afterwards. A failure before the change is stored records and sends
nothing.

#### Scenario: Lock not released after the save

- **WHEN** the new key of a replacement is saved and the release of the lock fails
- **THEN** the call answers 200 with the new `id`, and `RecoveryKeyReplaced` is recorded once

#### Scenario: Failure before the save

- **WHEN** the save of the new key fails
- **THEN** no audit event is recorded and no socket event is sent

### Requirement: A recipient is named once in a file key write

`keys` of `setEncryptionInfo` SHALL name each `userId` at most once. A request that names a recipient twice, a user, a
link or the recovery key, MUST be refused with 400, storing nothing for any recipient; in `PUT files/access` the item
of that file carries `error` with `statusCode` 400 and the other items are handled as they are.

#### Scenario: Member named twice

- **WHEN** a member sends two entries with the `userId` of the same member and one for another member
- **THEN** the answer is 400 and neither member has a file key for the file

#### Scenario: In a batch

- **WHEN** one item of `PUT files/access` names a recipient twice and another item is valid
- **THEN** the first item carries `error` with `statusCode` 400 and the keys of the second file are stored

### Requirement: A replacement deletes the wraps left under the former key

When `PUT privacyroom/recoveryKey` answers 200 with a new `id`, every wrap still stored under the former `id` SHALL be
deleted with it. Such a wrap belongs to a file that `GET privacyroom/recoveryKey/coverage` does not count: one that is
no longer inside a private room. A refused replacement deletes nothing.

#### Scenario: Wrap of a file removed from its room

- **WHEN** the only wrap for the key belongs to a file whose folder was deleted from its private room, and the
  portal owner sends another valid `publicKey`
- **THEN** the answer is 200 with a new `id`, and the store holds no wrap under the former `id`

#### Scenario: Refused replacement

- **WHEN** the replacement answers 409
- **THEN** every wrap under the current `id` is still stored

### Requirement: Replacing the stored file key of another recipient

`setEncryptionInfo` SHALL replace a file key already stored for another user or link only when the caller may change
the access of the room, or when the stored `publicKeyId` is not the id of a key pair the recipient holds now, for a
link its own id. Otherwise the entry MUST NOT be stored: the stored key stays, the recipient is returned in
`refusedUserIds`, and the other entries are handled as they are. A caller's own key is always replaced.

#### Scenario: Room manager replaces

- **WHEN** the owner of the room or a Room manager sends a key for a member who holds one for a current key pair
- **THEN** the new key is stored and `refusedUserIds` is empty

#### Scenario: Content creator and a current key

- **WHEN** a Content creator sends a key for a member who holds one made for a key pair of their current set, together
  with a key for themselves
- **THEN** the answer is 200 with the member in `refusedUserIds`, the member reads the earlier key with
  `getEncryptionInfo`, and the caller's own key is the new one

#### Scenario: Key of a former pair

- **WHEN** a member deleted their key pair and created one under a new `id`, and a Content creator sends a key for them
  with the new `publicKeyId`
- **THEN** the key is stored and `refusedUserIds` is empty

#### Scenario: Own key

- **WHEN** a Content creator sends a key for themselves for a file they hold a key for
- **THEN** the new key is stored

#### Scenario: Member who may not add content

- **WHEN** a Read member sends a key for themselves, with or without a key stored for them
- **THEN** the answer is 403 and nothing is stored: the rule admits no caller that "Issuing file keys" refuses

#### Scenario: Wrap of a link

- **WHEN** a Content creator sends a key for a working link that already holds a wrap of the file, and then a Room
  manager does
- **THEN** the first answer names the link in `refusedUserIds` and the second stores the wrap

#### Scenario: On SaaS

- **WHEN** a Content creator of a private room of a SaaS portal sends a key for a member who holds a current one
- **THEN** the member is returned in `refusedUserIds` and keeps the earlier key

### Requirement: The first file key of a recipient is written by whoever may add content

An entry of `setEncryptionInfo` for a recipient who holds no file key of the file SHALL be stored for any caller the
call admits, as before. When two such writes for one recipient meet, one key is stored; a caller who may not replace
it MUST get the recipient in `refusedUserIds` and the stored key stays. The answer of `setEncryptionInfo` and every
item of the answer of `PUT files/access` carry `refusedUserIds`, empty when nothing was refused.

#### Scenario: First key

- **WHEN** a Content creator sends keys for two members who hold none for the file
- **THEN** both are stored and `refusedUserIds` is empty

#### Scenario: Two first writes at once

- **WHEN** two Content creators send a key for the same member, who holds none, at the same time
- **THEN** both answers are 200, one key is stored, and the other answer names the member in `refusedUserIds`

#### Scenario: In a batch

- **WHEN** an item of `PUT files/access` holds an entry the single call would return in `refusedUserIds`
- **THEN** the item carries that id in its `refusedUserIds` and no `error`

### Requirement: A file key has a bounded size

`privateKeyEnc` of an entry of `setEncryptionInfo` for a user or a link SHALL hold from 1 to 4096 characters. A longer
or an empty value MUST be refused with 400, storing nothing for any recipient; in `PUT files/access` the item carries
`error` with `statusCode` 400. Nothing else of the value is checked. The wrap for the recovery key keeps its own
format.

#### Scenario: At and over the limit

- **WHEN** a member sends a `privateKeyEnc` of 4096 characters, and then one of 4097
- **THEN** the first is stored, and the second answers 400 and leaves the first stored

#### Scenario: Empty value

- **WHEN** `privateKeyEnc` of an entry is empty or missing
- **THEN** the answer is 400

#### Scenario: In a batch

- **WHEN** one item of `PUT files/access` holds a `privateKeyEnc` of 4097 characters
- **THEN** that item carries `error` with `statusCode` 400 and the other items are stored

### Requirement: The portal owner keeps the list of recovery administrators

On a self-hosted installation `PUT privacyroom/recoveryKey/admins` SHALL store `userIds` as the whole list of recovery
administrators and answer 200 with `ownerId` and the stored `userIds`. Only the portal owner may call it: anybody else
gets 403, anonymous 401. Every id MUST be an active DocSpace admin, else the call answers 400 and the list stays. The
portal owner is always a recovery administrator and is not stored. Without a recovery key in `state` `active` the
answer is 404.

#### Scenario: Owner sets the list

- **WHEN** the portal owner sends the ids of two active DocSpace admins
- **THEN** the answer is 200 with `ownerId` and both ids, and `GET privacyroom/recoveryKey/admins` answers the same

#### Scenario: Somebody who is no DocSpace admin

- **WHEN** the list holds the id of a user, of a guest, of a disabled DocSpace admin or of nobody
- **THEN** the answer is 400 and the stored list is unchanged

#### Scenario: Somebody else calls

- **WHEN** a listed recovery administrator, a DocSpace admin, a user or a guest sends a list
- **THEN** the answer is 403 and the stored list is unchanged

#### Scenario: Portal without a key, and anonymous

- **WHEN** the portal owner sends a list on a portal without a recovery key, and the route is called without signing in
- **THEN** the answers are 404 and 401

### Requirement: The list of recovery administrators is bounded

`userIds` of `PUT privacyroom/recoveryKey/admins` SHALL hold from 0 to 100 ids. An id named twice is stored once, and
the id of the portal owner is left out. More than 100 ids, an id that is not a GUID, or a body without `userIds` MUST
answer 400. An empty list answers 200 and leaves the portal owner as the only recovery administrator.

#### Scenario: At and over the limit

- **WHEN** `userIds` holds 101 different ids
- **THEN** the answer is 400 and the stored list is unchanged

#### Scenario: Empty list

- **WHEN** the portal owner sends an empty `userIds` after a list of two
- **THEN** the answer is 200 with an empty `userIds`, and the two are refused by the recovery routes

#### Scenario: Twice, and the owner

- **WHEN** `userIds` names one DocSpace admin twice and the portal owner
- **THEN** the answer is 200 with that DocSpace admin once and without the owner in `userIds`

#### Scenario: Not a GUID, or no list

- **WHEN** an entry of `userIds` is not a GUID, or the body has no `userIds`
- **THEN** the answer is 400

### Requirement: Reading the list of recovery administrators

`GET privacyroom/recoveryKey/admins` SHALL answer 200 with `ownerId` and `userIds`, the listed users who are recovery
administrators now, to the portal owner and to every recovery administrator. Anybody else gets 403, anonymous 401, a
portal without a recovery key in `state` `active` 404.

#### Scenario: Listed administrator reads

- **WHEN** a listed recovery administrator reads the list
- **THEN** the answer is 200 with `ownerId` and every listed id

#### Scenario: DocSpace admin outside the list

- **WHEN** a DocSpace admin who is not listed, a user or a guest reads the list
- **THEN** the answer is 403

### Requirement: A recovery administrator is an active DocSpace admin

A recovery administrator SHALL be the portal owner, or a listed user who is an active account and a DocSpace admin at
the moment of the call. A listed user who is demoted, disabled or deleted MUST be refused by every recovery route and
left out of `GET privacyroom/recoveryKey/admins` from the next call on. The stored list drops such an id no later than
its next read or save. A later promotion does not bring the user back: the owner adds them again.

#### Scenario: Demoted

- **WHEN** a listed DocSpace admin is made a user and then calls `GET privacyroom/recoveryKey/users/{userId}/rooms`
- **THEN** the answer is 403, and the portal owner's `GET privacyroom/recoveryKey/admins` no longer names them

#### Scenario: Disabled

- **WHEN** a listed DocSpace admin is disabled and enabled again
- **THEN** `GET privacyroom/recoveryKey/admins` does not name them, and their recovery calls answer 403

#### Scenario: Deleted

- **WHEN** a listed DocSpace admin is disabled and deleted
- **THEN** the stored list does not hold their id

#### Scenario: Promoted again

- **WHEN** a listed DocSpace admin is made a user, the portal owner reads the list, and the user is made a DocSpace
  admin again
- **THEN** `GET privacyroom/recoveryKey/admins` does not name them and their recovery calls answer 403, until the
  portal owner sends a list that holds their id

### Requirement: Changing the list of recovery administrators is recorded and announced

A `PUT privacyroom/recoveryKey/admins` that changes the list SHALL record the audit event `RecoveryKeyAdminsChanged`
with the caller and the ids of the new list, and send `s:change-recovery-key-admins` without a payload to the
connections of the portal owner and of each user the list gained or lost. While the socket service does not answer,
the call still answers 200 and no event arrives. A refused call and one that changes nothing record and send nothing.

#### Scenario: User added

- **WHEN** the portal owner adds a DocSpace admin while that admin's client and another user's client listen
- **THEN** the admin's client gets `s:change-recovery-key-admins`, the other client gets nothing, and one
  `RecoveryKeyAdminsChanged` event names the owner and the id

#### Scenario: Same list again

- **WHEN** the portal owner sends the list that is stored
- **THEN** the answer is 200, and no event is sent or recorded

### Requirement: The recovery routes admit recovery administrators only

The routes under `privacyroom/recoveryKey/users/{userId}` SHALL serve a recovery administrator, a member of the room
or not, and MUST answer 403 to anybody else, anonymous 401. They answer 404 while the `e2e-rooms` app is off, without
a recovery key in `state` `active`, and when `userId` names no active account. A route with `roomId` answers 404 for
an unknown room, 400 for one that is not private, and 403 for an archived room or one the user cannot read.

#### Scenario: Listed administrator and owner outside the room

- **WHEN** a listed recovery administrator and the portal owner, neither a member of the room, call the routes for a
  member of it
- **THEN** each call answers 200

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not listed, the owner of the room, a member of it or a guest calls any of the routes
- **THEN** the answer is 403

#### Scenario: Nothing else opens

- **WHEN** a listed recovery administrator who is not a member reads the room, a file of it, `getUserKeysForRoom` or
  `getEncryptionInfo` of a file
- **THEN** each answers as it does to a DocSpace admin outside the room

#### Scenario: App off, no key, unknown or disabled user

- **WHEN** the app is off, the portal has no recovery key, or `userId` names nobody or a disabled account
- **THEN** each answer is 404

#### Scenario: Room refusals

- **WHEN** `roomId` names no room, a room that is not private, an archived private room, and a private room the user
  is not a member of
- **THEN** the answers are 404, 400, 403 and 403

### Requirement: Files that need recovery for a user

A file needs recovery for a user when it is an encrypted file of a private room the user reads and the user holds no
file key of it whose `publicKeyId` is the id of a key pair of their current set. A recovery route SHALL count, list
and serve only such files; a file whose key the user holds for a current pair and a file stored without encryption
are left out. A user without a key pair needs recovery for every encrypted file.

#### Scenario: New key pair

- **WHEN** a member who holds keys of two files deletes their key pair and creates one under a new `id`
- **THEN** both files need recovery, and after a key with the new `publicKeyId` is stored for one, the other alone does

#### Scenario: File never issued

- **WHEN** a member holds no file key of an encrypted file of the room
- **THEN** the file needs recovery

### Requirement: Private rooms of a user that have files to recover

`GET privacyroom/recoveryKey/users/{userId}/rooms` SHALL answer 200 with `rooms`: one entry per private room, not
archived, that the user reads and that has files that need recovery, with `roomId`, `title`, `filesToRecover` and
`recoverableFiles`, those of them that hold a wrap for the recovery key. Entries are in ascending order of `roomId`,
`count` at most (default 100, from 1 to 100) after `startIndex` (default 0); a value out of range answers 400.

#### Scenario: Two rooms

- **WHEN** the user needs recovery for 3 files of one room, 2 of them with a wrap, and for none of another
- **THEN** `rooms` holds the first room alone with its `title`, 3 and 2

#### Scenario: Archived room

- **WHEN** the only room with files to recover is archived
- **THEN** `rooms` is empty

#### Scenario: At and over the limit, zero and negative values

- **WHEN** `count` is 100, then 101, 0 or -1, or `startIndex` is -1
- **THEN** the first answer is 200 and each other is 400

### Requirement: Files of a room to recover are read in pages

`GET privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/files` SHALL answer 200 with `fileIds` and `hasMore`: the
ids of the files of the room, in all its folders, that need recovery for the user and hold a wrap for the recovery
key, greater than `afterFileId` (default 0), ascending, `count` at most (default 1000). `count` MUST be from 1 to 1000
and `afterFileId` 0 or more; any other value answers 400.

#### Scenario: File without a wrap

- **WHEN** the user needs recovery for two files, one in a subfolder, and only one holds a wrap for the recovery key
- **THEN** `fileIds` names that one alone

#### Scenario: Two pages

- **WHEN** three files are to recover and it is called with `count` 2, and then with `afterFileId` set to the last id
- **THEN** the first answer holds the two smallest ids with `hasMore` true, the second the third with `hasMore` false

#### Scenario: Recovered between the pages

- **WHEN** the files of the first page get their keys before the second page is asked with `afterFileId`
- **THEN** the second page still holds the third id

#### Scenario: At and over the limit, zero and negative values

- **WHEN** `count` is 1000, then 1001, 0 or -1, or `afterFileId` is -1
- **THEN** the first answer is 200 and each other is 400

### Requirement: Wraps of the recovery key are handed out for recovery

`POST privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/wraps` SHALL take `fileIds`, at most 200 numeric ids, an
id named twice counting once, and answer 200 with a list, one item per file of the room that needs recovery for the
user and holds a wrap: `fileId` and `privateKeyEnc`, the wrap of the recovery key. Any other id is left out. More than 200 ids,
an id that is not a number, or no `fileIds` MUST answer 400; an empty list answers an empty list.

#### Scenario: Files to recover

- **WHEN** a recovery administrator names two files that need recovery and hold a wrap
- **THEN** the answer holds both with the wraps stored for the recovery key

#### Scenario: Ids that are not served

- **WHEN** `fileIds` names a file of another room, a file the user holds a current key for, and a file without a wrap
- **THEN** the answer is 200 with an empty list

#### Scenario: At and over the limit

- **WHEN** `fileIds` holds 200 different ids, and then 201
- **THEN** the first answer is 200 and the second is 400

#### Scenario: Empty list, or no list

- **WHEN** `fileIds` is empty, and then the body has no `fileIds`
- **THEN** the answers are 200 with an empty list, and 400

### Requirement: The public keys of the user to recover

`GET privacyroom/recoveryKey/users/{userId}/keys` SHALL answer 200 with one entry per key pair the user holds now, `id`
and `publicKey`, and never `privateKeyEnc`. A user without a key pair gets an empty list.

#### Scenario: User with a new pair

- **WHEN** the user deleted their key pair and created another, and a recovery administrator reads their keys
- **THEN** the answer holds the `id` and the `publicKey` of the new pair alone, without `privateKeyEnc`

#### Scenario: No key pair

- **WHEN** the user holds no key pair
- **THEN** the answer is 200 with an empty list

### Requirement: A recovery administrator writes file keys for the user

`PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` SHALL take a list of `{ fileId, publicKeyId,
privateKeyEnc }`, one entry per file, and store each as the user's one file key of it, answering 200 with one item per
file in the order sent. An item MUST carry `error` and store nothing: 404 when the file is no encrypted file of the
room, 409 when it needs no recovery, 400 when `publicKeyId` is no key id of the user's current set or `privateKeyEnc`
is not of 1 to 4096 characters.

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

### Requirement: The recovery write is limited to 200 files

The list of `PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` SHALL hold from 0 to 200 items, each
with a numeric `fileId` named once. More than 200 items, a `fileId` named twice or not a number, or an empty body MUST
answer 400 for the whole call, storing nothing. An empty list answers 200 with an empty list. When the store fails
for an item, it carries `error` with `statusCode` 500 and the other items are handled.

#### Scenario: At and over the limit

- **WHEN** the list holds 200 items, and then 201
- **THEN** the first answer is 200 with 200 items, and the second is 400 with no key stored

#### Scenario: File named twice, or an empty body

- **WHEN** two items name the same `fileId`, and then the body is empty
- **THEN** each answer is 400

#### Scenario: Empty list

- **WHEN** the list is empty
- **THEN** the answer is 200 with an empty list

### Requirement: Recovery is recorded in the audit trail and nowhere else

A call that handed out at least one wrap SHALL record one `RecoveryKeyWrapsIssued` event, and a call that stored at
least one file key one `RecoveryKeyAccessRestored` event, each with the caller, the user, the `roomId`, the number of
files and their ids. Neither is an entry of the history of a file or a room, and `FileKeysSet` MUST NOT be recorded
for a recovery write. A call that handed out or stored nothing records nothing.

#### Scenario: Wraps handed out

- **WHEN** a recovery administrator is handed the wraps of two files
- **THEN** `getLastAuditEvents` holds one `RecoveryKeyWrapsIssued` event with the administrator, the user, the room
  and both file ids

#### Scenario: Keys written

- **WHEN** a recovery administrator stores keys for two files of the user
- **THEN** one `RecoveryKeyAccessRestored` event names the administrator, the user, the room and both files
- **AND** `getFileHistory` of each file has no entry for the write and no `FileKeysSet` event is recorded

#### Scenario: Nothing served

- **WHEN** a call answers 403, hands out an empty list, or stores no item
- **THEN** no event is recorded

### Requirement: The routes of the restore stage answer 403 where the recovery key does not exist

On an installation that is not self-hosted, `GET` and `PUT privacyroom/recoveryKey/admins` and the five routes under
`privacyroom/recoveryKey/users/{userId}` MUST answer 403 to every signed-in caller, the portal owner included; a query
value out of range is refused with 400 first. A recovery key record or a list already in the portal's settings changes
nothing there.

#### Scenario: New routes on SaaS

- **WHEN** the portal owner of a SaaS portal calls each of the seven routes
- **THEN** each answer is 403

#### Scenario: Stored records on SaaS

- **WHEN** the settings of a SaaS portal already hold a recovery key record and a list, and the portal owner calls the
  seven routes
- **THEN** each answer is 403

### Requirement: Creating and replacing the recovery key need the owner's password

`POST` and `PUT privacyroom/recoveryKey` SHALL take `passwordHash`, the portal owner's password in the form the
sign-in takes it, and check it as the sign-in does. A missing or empty value answers 400, a wrong one 403, and an
owner whose account has no password 422. Wrong attempts are counted with those of the sign-in; while they are blocked
the answer is 403. A refused call changes, records and announces nothing.

#### Scenario: Right password

- **WHEN** the portal owner sends a valid `publicKey` and the hash of their password
- **THEN** the creation answers 201 and the replacement 200

#### Scenario: Wrong password

- **WHEN** the portal owner sends a valid `publicKey` and the hash of another password
- **THEN** the answer is 403, `getFilesSettings` reports the key as before, and the owner's session still works

#### Scenario: No password in the request

- **WHEN** the body has no `passwordHash`, or an empty one
- **THEN** the answer is 400 and nothing changes

#### Scenario: Owner without a password

- **WHEN** the portal owner's account has no password and the call carries any `passwordHash`
- **THEN** the answer is 422 and nothing changes

#### Scenario: The current public key

- **WHEN** the portal owner sends the `publicKey` the current key has with a wrong password, and then with the right one
- **THEN** the first answer is 403 and the second is 200 with the current `id`

#### Scenario: Too many wrong passwords

- **WHEN** the portal owner sends wrong passwords until the sign-in of that account is blocked, and then the right one
- **THEN** the last answer is 403 and the key is as before

#### Scenario: Order of refusals

- **WHEN** a DocSpace admin sends a wrong password, and the portal owner sends a `publicKey` of 31 bytes with one
- **THEN** the answers are 403 and 400, and neither counts as a wrong attempt of a sign-in

## MODIFIED Requirements

### Requirement: The portal owner creates the recovery key

On a self-hosted installation `POST privacyroom/recoveryKey` SHALL create the portal's recovery key from `publicKey`
and answer 201 with `id`, `publicKey` and `state` `active`; the server issues the `id`. Only the portal owner may call
it: anybody else gets 403, anonymous 401. A portal holds one recovery key: a call on a portal that has one MUST answer
409 and change nothing. The request carries the public half of the key and the owner's `passwordHash`.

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

### Requirement: The recovery key is reported with the file settings

Once the recovery key exists, `getFilesSettings` SHALL report it as `recoveryKey` with `id`, `publicKey` and `state` to
every signed-in caller, a guest included, and with `isRecoveryAdmin` true to a recovery administrator alone. The field
MUST be absent while the portal has no recovery key, and for a caller who is not signed in and reads the settings as
the visitor of a link. Nothing else of the answer changes.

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

#### Scenario: Recovery administrator

- **WHEN** the portal owner, a listed DocSpace admin, a DocSpace admin who is not listed and a user read
  `getFilesSettings` through the instance that stored the list
- **THEN** `recoveryKey` of the first two holds `isRecoveryAdmin` true, and that of the other two does not hold true

### Requirement: Issuing file keys

`setEncryptionInfo` SHALL store the key of each named recipient who can read the file, a working link that covers the
file being one, and return the others in `skippedUserIds`, whatever their order in the request, instead of refusing the
whole call. An entry that would replace a stored key the caller may not replace is returned in `refusedUserIds`. A
write that stores a key of a user or a link is recorded in the file's history; any other records nothing.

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

#### Scenario: Every entry refused

- **WHEN** a Content creator sends one entry, for a member who holds a key made for a current key pair
- **THEN** the answer is 200 with the member in `refusedUserIds`, and `getFileHistory` has no entry for the write

### Requirement: An item of the batch write holds at most 500 keys

`keys` of one item of `PUT files/access` SHALL hold from 0 to 500 entries. An item with more MUST carry `error` with
`statusCode` 400 and store nothing for its file; the other items are handled as they are. An item with no entry is
answered without `error` and stores nothing. `setEncryptionInfo` has the same limit: more than 500 entries answer 400
for the call and store nothing.

#### Scenario: At and over the limit

- **WHEN** one item holds 500 entries and another item of the same call 501
- **THEN** the first item is answered without `error`, and the second carries `error` with `statusCode` 400 and no key
  of it is stored

#### Scenario: Item without entries

- **WHEN** an item holds an empty `keys`, or no `keys`
- **THEN** the item is answered with empty lists and without `error`

#### Scenario: The single call at and over the limit

- **WHEN** `setEncryptionInfo` is called with 500 entries, and then with 501
- **THEN** the first answer is 200, and the second is 400 with no key of it stored

### Requirement: The portal owner replaces a recovery key that has no wraps

On a self-hosted installation `PUT privacyroom/recoveryKey` SHALL replace the portal's recovery key with one made from
`publicKey` and answer 200 with a new `id`, the sent `publicKey` and `state` `active`. Only the portal owner may call
it: anybody else gets 403, anonymous 401. While a file that `GET privacyroom/recoveryKey/coverage` counts holds a wrap
for the current key the call MUST answer 409 and change nothing. No key answers 404; the current `publicKey` 200.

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

#### Scenario: Wrap of a file the summary does not count

- **WHEN** the only wrap for the key belongs to a file that is no longer inside a private room
- **THEN** the answer is 200 with a new `id`

### Requirement: Coverage of the portal by the recovery key

`GET privacyroom/recoveryKey/coverage` SHALL answer the portal owner 200 with `totalFiles`, the encrypted files of all
private rooms, archived ones included, `uncoveredFiles`, those of them without a wrap for the recovery key, and `rooms`:
one entry per room that has such files with `roomId`, `title`, `totalFiles`, `uncoveredFiles`, `archived`, `ownerId`
and `ownerRemoved`. Anybody else gets 403, anonymous 401, a portal without a key or with the `e2e-rooms` app off 404.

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

#### Scenario: App off

- **WHEN** the portal owner calls it on a portal with a recovery key while the `e2e-rooms` app is off
- **THEN** the answer is 404 and names no room, and with the app on again the summary is answered as before

### Requirement: The pin record is deleted with its user

On a self-hosted installation deleting a user's personal data SHALL delete their pin record; when the store refuses
the deletion, the deletion of the personal data fails as it does when the user's file keys cannot be deleted. On any
other installation the deletion of a user reads and writes no pin record.

#### Scenario: User deleted

- **WHEN** a user who stored a pin record is deleted
- **THEN** the store holds no pin record of that user

#### Scenario: User deleted on SaaS

- **WHEN** a user of a SaaS portal is deleted while the settings store holds a pin record row of that user
- **THEN** the deletion finishes and that row is still there, unchanged

### Requirement: Membership decides who sees a private room

A private room MUST NOT be listed to an Owner or DocSpace admin who is not a member, unlike an ordinary room. Once
invited, they see it in the section and not in Rooms. Two routes name such a room by `roomId` and `title` and open
nothing of it: `GET privacyroom/recoveryKey/coverage` to the portal owner, for rooms with files without a wrap, and
`GET privacyroom/recoveryKey/users/{userId}/rooms` to a recovery administrator, for rooms of that user with files to
recover.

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

#### Scenario: Recovery administrator outside reads the rooms of a user

- **WHEN** a listed recovery administrator who is not a member reads the rooms of a member who has files to recover
- **THEN** the answer names the room with its `title`
- **AND** the PrivateRooms area still does not list the room to the administrator, and `getUserKeysForRoom` answers 403
