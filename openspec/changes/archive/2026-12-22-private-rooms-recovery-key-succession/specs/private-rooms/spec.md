## ADDED Requirements

### Requirement: A file key made for a former key pair is missing

For a user, `getRoomMissingFileKeys` SHALL count a stored file key only when its `publicKeyId` is the id of a key
pair the user holds now. A user without a key pair lacks every encrypted file of the room. When the key set of a
user cannot be read, any stored key of the user counts. The entries for links, the callers and the shape of the
answer do not change, and `changeFileOwner` keeps its own rule.

#### Scenario: New key pair

- **WHEN** a member who holds keys of two files deletes their key pair and creates one under a new `id`
- **THEN** the answer names the member with both files, and after a key with the new `publicKeyId` is stored for
  each, the answer is empty

#### Scenario: No key pair

- **WHEN** a member deletes their only key pair
- **THEN** the answer names the member with every encrypted file of the room

#### Scenario: Link

- **WHEN** a working link of the room holds a wrap of a file
- **THEN** the answer does not name the link for that file

#### Scenario: On SaaS

- **WHEN** a member of a private room of a SaaS portal creates a key pair under a new `id` in place of the former
- **THEN** the answer names the member with the files issued for the former pair

### Requirement: A user removes their own file key

On a self-hosted installation `DELETE files/{fileId}/access/own` SHALL delete the file key stored for the caller
of that file and answer 204, also when none was stored. No other key of the file is touched and nothing is
recorded. It MUST answer 404 for an unknown file, then 403 when the caller cannot read the file, then 400 for a
file that is not an encrypted file of a private room and 403 when its room is archived, and 401 to an anonymous
caller.

#### Scenario: Own key removed

- **WHEN** a member who holds a key of a file calls it, and the owner of the room then reads
  `getRoomMissingFileKeys`
- **THEN** the answer is 204, the report names the member with that file, and the key of every other member is as
  before

#### Scenario: Repeated call

- **WHEN** the member calls it again
- **THEN** the answer is 204

#### Scenario: Not a member

- **WHEN** a DocSpace admin outside the room, or a member who was removed, calls it for a file of the room
- **THEN** the answer is 403 and every stored key is as before

#### Scenario: Other files and rooms

- **WHEN** `fileId` names no file, a file of an ordinary room, a file of a private room stored without
  encryption, and a file of an archived private room
- **THEN** the answers are 404, 400, 400 and 403

#### Scenario: A file the caller cannot read

- **WHEN** a user who reads neither file calls it for a file of a private room and for a file of an ordinary room
- **THEN** both answers are 403

### Requirement: Recovery needs a key pair of the user

`POST privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/wraps` and
`PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` MUST answer 409 when the user holds no key pair
or their key set cannot be read, after the checks of the caller, the user and the room. Such a call hands out
nothing, stores nothing and records nothing. The `GET` routes of the user answer 409 for a key set that cannot be
read; for no key pair, `keys` answers the empty list as before.

#### Scenario: User without a key pair

- **WHEN** a member deletes their only key pair and a recovery administrator asks for the wraps of a file of the
  room, and then sends a key for it
- **THEN** both answers are 409, no file key is stored for the member and no audit event is recorded

#### Scenario: Pair created

- **WHEN** the member then creates a key pair and the recovery administrator repeats the first call
- **THEN** the answer is 200 with the wrap

### Requirement: The events of the recovery key are saved before the answer

The events `RecoveryKeyCreated`, `RecoveryKeyReplaced`, `RecoveryKeyAdminsChanged`, `RecoveryKeyWrapsIssued`,
`RecoveryKeyAccessRestored`, `RoomUserAddedByOrganization`, `RecoveryKeyRoomOwnerAssigned`,
`RecoveryKeyHeadersRead`, `RecoveryKeyWrapsDeleted` and `RecoveryKeyVerified` SHALL be saved before the call
answers. A read of wraps or header bytes MUST answer 500 and hand out nothing without its event; a change stays,
the failure logged. With the audit trail off, nothing is saved or refused.

#### Scenario: Read at once

- **WHEN** a recovery administrator is handed the wraps of a file and reads `getLastAuditEvents` right after the
  answer
- **THEN** the `RecoveryKeyWrapsIssued` event of the call is there

#### Scenario: The event cannot be saved

- **WHEN** the save of the event fails for a call that would hand out wraps
- **THEN** the answer is 500 and carries no wrap

### Requirement: Stored and deleted wraps are announced

When `PUT files/{fileId}/access` or `PUT files/access` stores a wrap of the recovery key, or `DELETE
privacyroom/recoveryKey/rooms/{roomId}/wraps` deletes one, the server SHALL send `s:change-recovery-key-coverage`
without a payload to the portal owner and each recovery administrator. Other changes of the coverage send none.
A failed send is logged; the call answers as without it.

#### Scenario: Wrap stored

- **WHEN** a member writes the keys of a file of a private room with a wrap for the recovery key while the portal
  owner's client listens
- **THEN** the owner's client gets `s:change-recovery-key-coverage`

### Requirement: Changed file keys of a private room are announced

When `PUT files/{fileId}/access`, `PUT files/access`, `PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access`,
`DELETE files/{fileId}/access/own` or `DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` stores or deletes a file
key of a file of a private room, also before a later step fails, the server SHALL send `s:change-room-file-keys`
with the room id to the room, once per room and call. A failed send is logged; the call answers as without it.

#### Scenario: Own key deleted

- **WHEN** a member deletes their own file key of a file of the room while the client of another reader of the
  room listens
- **THEN** that client gets `s:change-room-file-keys` with the id of the room

### Requirement: A listed recovery administrator learns the role before a key exists

On a self-hosted installation, while the portal has no recovery key, `getFilesSettings` SHALL report
`isRecoveryAdmin` true in the settings answer to a listed user who is an active DocSpace admin. The field MUST be
absent for anybody else, the portal owner included, and once the key exists, when `recoveryKey` carries it. An
instance that did not store the list reports it no later than its cache time.

#### Scenario: Listed before the key

- **WHEN** the portal owner lists a DocSpace admin on a portal without a recovery key, and that admin, the owner,
  another DocSpace admin and a user read `getFilesSettings` through the instance that stored the list
- **THEN** the answer of the listed admin holds `isRecoveryAdmin` true and no `recoveryKey`, and the other three
  answers hold neither field

#### Scenario: Key created

- **WHEN** the listed admin then creates the recovery key and reads the settings
- **THEN** `recoveryKey` holds `isRecoveryAdmin` true and the settings answer has no `isRecoveryAdmin` of its own

#### Scenario: Portal without a list

- **WHEN** any caller reads `getFilesSettings` on a portal without a recovery key and without a list
- **THEN** the answer has neither field

### Requirement: The room routes of the recovery key admit recovery administrators only

`GET privacyroom/recoveryKey/rooms`, `PUT privacyroom/recoveryKey/verified` and the routes under
`privacyroom/recoveryKey/rooms/{roomId}` SHALL serve a recovery administrator, a member of the room or not, and
MUST answer 403 to anybody else, anonymous 401. They answer 404 while the `e2e-rooms` app is off and without a
recovery key in `state` `active`. A route with `roomId` answers 404 for an unknown room, 400 for a room not
private, 403 for an archived one except in the owner assignment.

#### Scenario: Listed administrator and owner outside the room

- **WHEN** a listed recovery administrator and the portal owner, neither a member of the room, call the routes
- **THEN** each call is served

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not listed, the owner of the room, a member of it or a guest calls any of the
  routes
- **THEN** the answer is 403

#### Scenario: Nothing else opens

- **WHEN** a listed recovery administrator who is not a member reads the room, a file of it, `getUserKeysForRoom`,
  `getEncryptionInfo` of a file or `getFolderHistory` of the room
- **THEN** each answers as it does to a DocSpace admin outside the room

#### Scenario: App off, or no key

- **WHEN** the app is off, or the portal has no recovery key
- **THEN** each answer is 404

#### Scenario: Room refusals

- **WHEN** `roomId` names no room, a room that is not private, and an archived private room
- **THEN** the answers are 404, 400 and 403, except that `PUT privacyroom/recoveryKey/rooms/{roomId}/owner` serves
  the archived room

### Requirement: The private rooms of the portal are listed to a recovery administrator

`GET privacyroom/recoveryKey/rooms` SHALL answer 200 with `total`, the number of private rooms of Rooms and of the
archive, `hasMore`, and `rooms`: in ascending order of `roomId`, those greater than `afterRoomId` (default 0),
`count` at most (default 100, from 1 to 100), each with `roomId`, `title`, `ownerId`, `ownerDisabled`,
`ownerRemoved`, `archived`, `totalFiles`, its encrypted files, and `uncoveredFiles`, those without a wrap. A value
out of range answers 400.

#### Scenario: Rooms of the portal

- **WHEN** the portal has a private room with 3 encrypted files of which 1 has a wrap, an empty private room and
  an archived one
- **THEN** `total` is 3 and `rooms` holds all three, the first with 3 and 2, the second with 0 and 0, the third
  with `archived` true

#### Scenario: Owner disabled, and owner removed

- **WHEN** the owner of one private room is disabled and the account of the owner of another no longer exists
- **THEN** the first entry has `ownerDisabled` true and the second `ownerRemoved` true

#### Scenario: Two pages

- **WHEN** the portal has three private rooms and it is called with `count` 2, and then with `afterRoomId` set to
  the last id
- **THEN** the first answer holds the two smallest ids with `hasMore` true, the second the third with `hasMore`
  false, and `total` is 3 in both

#### Scenario: At and over the limit, zero and negative values

- **WHEN** `count` is 100, then 101, 0 or -1, or `afterRoomId` is -1
- **THEN** the first answer is 200 and each other is 400

### Requirement: A recovery administrator adds a member to a private room

`PUT privacyroom/recoveryKey/rooms/{roomId}/members` SHALL take `userId` and `access`, add the user to the room
with that role and answer 200 with `roomId`, `userId` and `access`, whoever owns the room. The user then reads the
room, and every encrypted file of it needs recovery for them. The call MUST answer 409 and change nothing when the
user is the owner of the room or already has a role in it.

#### Scenario: Room with an acting owner

- **WHEN** a recovery administrator who is not a member adds a room admin who holds a key pair, as Room manager, to
  a private room whose owner is active
- **THEN** the answer is 200, the user lists the room in the section, and
  `GET privacyroom/recoveryKey/users/{userId}/rooms` names the room with all its encrypted files to recover

#### Scenario: Keys through the recovery routes

- **WHEN** the recovery administrator then writes the file keys of the room for the user with
  `PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access`
- **THEN** the user reads them with `getEncryptionInfo`

#### Scenario: Already a member, or the owner

- **WHEN** `userId` names a member of the room with another role than the one sent, and then the owner of the room
- **THEN** each answer is 409 and the member keeps their role

### Requirement: Who can be added to a private room by the organization

`userId` of `PUT privacyroom/recoveryKey/rooms/{roomId}/members` MUST name an active account that is no guest,
and `access` a role the room offers the type of that user, never the owner's and never `None`. A guest answers
422; any other `userId` or `access` that fails this answers 400. A user without a personal key answers 403 with
the `error.type` of a missing encryption key, which no other refusal of the route carries. A refused call adds
nobody.

#### Scenario: No active account, a group, or no role

- **WHEN** `userId` names nobody, a disabled account or a group, or is missing, and then `access` is `None`,
  missing, or a role the private room does not offer the user
- **THEN** each answer is 400 and the room has no new member

#### Scenario: Guest

- **WHEN** `userId` names a guest, with a role the room offers no guest, and then with one it offers
- **THEN** each answer is 422: the route decides it before the access of the room is written

#### Scenario: User without a personal key

- **WHEN** `userId` names a room admin who holds no key pair
- **THEN** the answer is 403 with the `error.type` of a missing encryption key

#### Scenario: Refusals compared

- **WHEN** a recovery administrator adds a room admin with a key pair to an archived private room, a guest and a
  room admin without a key pair to a private room in Rooms, and a member of that room to it again
- **THEN** the answers are 403 without the `error.type` of a missing encryption key, 422, 403 with it, and 409

### Requirement: A member added by the organization is shown in the room's history

A call of `PUT privacyroom/recoveryKey/rooms/{roomId}/members` that added a member SHALL record the action
`RoomUserAddedByOrganization` with the caller, the user and the role. It is an audit event and an entry of
`getFolderHistory` of the room, which every member who reads the history sees. `RoomCreateUser` MUST NOT be
recorded for the call. A refused call records nothing.

#### Scenario: Entry of the history

- **WHEN** a recovery administrator adds a user to a room and the owner of the room reads `getFolderHistory`
- **THEN** the history holds one `RoomUserAddedByOrganization` entry with the administrator as the initiator and
  the added user, and no `RoomCreateUser` entry for that user

#### Scenario: Audit trail

- **WHEN** the portal owner reads `getLastAuditEvents` after the call
- **THEN** it holds one `RoomUserAddedByOrganization` event that names the room by its id

#### Scenario: Refused call

- **WHEN** the call answers 400, 403, 409 or 422
- **THEN** neither the history nor the audit trail has a new entry

### Requirement: The owner of the room gets a letter about a member added by the organization

After `PUT privacyroom/recoveryKey/rooms/{roomId}/members` added a member, the server SHALL queue one e-mail to
the owner of the room that names the added user and the administrator, and the room by its link and not by its
title. It is sent whatever notification kinds the owner switched off and whether or not the room is muted. No
letter is queued for an owner who is disabled or removed, or who made the call. The call answers 200 whether or not
the letter is delivered.

#### Scenario: Acting owner

- **WHEN** a recovery administrator adds a user to a room whose owner is active, has switched the room
  notifications off and has muted the room
- **THEN** one letter to the owner is queued, and its text holds the names of the user and the administrator and
  not the title of the room

#### Scenario: Owner disabled

- **WHEN** the owner of the room is disabled
- **THEN** the member is added and no letter is queued

### Requirement: A recovery administrator assigns an owner to a room without one

`PUT privacyroom/recoveryKey/rooms/{roomId}/owner` SHALL make `userId` the owner of the room and answer 200 with
`roomId` and `ownerId`, only while the account of the current owner is disabled or removed: otherwise the answer
MUST be 422. `userId` must name a member of the room with an active account, else 400; a room admin or DocSpace
admin with a personal key, else 403; who holds a key for a current key pair of every file of the room that has a
wrap, else 409.

#### Scenario: Owner removed

- **WHEN** the account of the owner no longer exists, and a recovery administrator names a member who holds the
  keys of every file that has a wrap
- **THEN** the answer is 200, the room names the member as its owner, and `getFolderHistory` holds a
  `RoomChangeOwner` entry

#### Scenario: Acting owner

- **WHEN** the owner of the room is an active account
- **THEN** the answer is 422 and the owner stays

#### Scenario: Archived room

- **WHEN** the room is archived and its owner is disabled, and a recovery administrator names a member who holds
  the keys of every file that has a wrap
- **THEN** the answer is 200 and the room, still archived, names the member as its owner

#### Scenario: New owner without the keys

- **WHEN** the new owner was added to the room and holds no key of a file that has a wrap
- **THEN** the answer is 409, and after the keys are written with the recovery routes the same call answers 200

#### Scenario: File without a wrap

- **WHEN** the only file the new owner holds no key of has no wrap for the recovery key
- **THEN** the answer is 200

#### Scenario: Not a member, or nobody

- **WHEN** `userId` names a DocSpace admin with a key pair who has no role in the room, a member whose account is
  disabled, and then nobody
- **THEN** each answer is 400 and the room keeps its owner

#### Scenario: Member who cannot own a room

- **WHEN** `userId` names a member who is a user, and then a member who is a room admin and deleted their key pair
- **THEN** the answers are 403, and 403 with the `error.type` of a missing encryption key

### Requirement: Assigning an owner is recorded

A call of `PUT privacyroom/recoveryKey/rooms/{roomId}/owner` that changed the owner SHALL record the audit event
`RecoveryKeyRoomOwnerAssigned` with the caller, the `roomId`, the former owner and the new one, next to the
`RoomChangeOwner` entry of the room's history. A refused call MUST record neither.

#### Scenario: Owner assigned

- **WHEN** a recovery administrator assigns an owner
- **THEN** `getLastAuditEvents` holds one `RecoveryKeyRoomOwnerAssigned` event with the room, both users and the
  administrator

#### Scenario: Former owner removed

- **WHEN** the account of the former owner no longer exists and a recovery administrator assigns an owner
- **THEN** the event names the id the room had as its owner before the call, not a placeholder account

#### Scenario: Refused

- **WHEN** the call answers 409 or 422
- **THEN** no event is recorded

### Requirement: The wraps of a room are read in pages

`GET privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL answer 200 with `wraps` and `hasMore`: for each encrypted
file of the room, in all its folders, that holds a wrap for the current recovery key, `fileId`, `privateKeyEnc`,
the wrap, and `makerId`, the user who made it; in ascending order of `fileId`, those greater than `afterFileId`
(default 0), `count` at most (default 200). `count` MUST be from 1 to 200 and `afterFileId` 0 or more; any other value answers
400.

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

### Requirement: Header bytes of files that have a wrap

`POST privacyroom/recoveryKey/rooms/{roomId}/headers` SHALL take `fileIds` and answer 200 with a list, one item
per encrypted file of the room that holds a wrap for the current recovery key: `fileId` and `header`, the first
4096 bytes of the stored file in base64, or the whole file when it is shorter, for at most 50 files a call. Any
other id MUST be left out: a file without a wrap, a file of another room, a file stored without encryption.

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

### Requirement: The header read is limited to 50 files

`fileIds` of `POST privacyroom/recoveryKey/rooms/{roomId}/headers` SHALL hold from 0 to 50 numeric ids, an id
named twice counting once. More than 50 different ids, an id that is not a number, or no `fileIds` MUST answer 400
and serve nothing. An empty list answers an empty list.

#### Scenario: At and over the limit

- **WHEN** `fileIds` holds 50 different ids, and then 51
- **THEN** the first answer is 200 and the second is 400

#### Scenario: Empty list, or no list

- **WHEN** `fileIds` is empty, and then the body has no `fileIds`
- **THEN** the answers are 200 with an empty list, and 400

### Requirement: A recovery administrator deletes wraps of the recovery key

`DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL take `fileIds`, from 0 to 200 numeric ids, an id named
twice counting once, delete the wrap for the current recovery key of each that is an encrypted file of the room,
and answer 200 with `fileIds`, the files that lost a wrap. No other file key is deleted. More than 200 different
ids, an id that is not a number, or no `fileIds` MUST answer 400 and delete nothing.

#### Scenario: Wrap deleted

- **WHEN** a recovery administrator names a file that holds a wrap
- **THEN** the answer names the file, every member still reads their own key of it, and
  `GET privacyroom/{roomId}/recoveryKey/missing` and the coverage summary count the file as without a wrap

#### Scenario: Ids without a wrap, and files of another room

- **WHEN** `fileIds` names a file without a wrap and a file of another private room that holds one
- **THEN** the answer is 200 with an empty `fileIds` and the wrap of the other room is still stored

#### Scenario: Deletion and replacement at once

- **WHEN** the deletion of the last wrap and a replacement of the recovery key are sent at the same time
- **THEN** the replacement answers 409 or 200, and in either case no wrap stays under the id of a replaced key

#### Scenario: At and over the limit

- **WHEN** `fileIds` holds 200 different ids, and then 201
- **THEN** the first answer is 200 and the second is 400

#### Scenario: Empty list, or no list

- **WHEN** `fileIds` is empty, and then the body has no `fileIds`
- **THEN** the answers are 200 with an empty `fileIds`, and 400

### Requirement: Deleting wraps needs the caller's password

`DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL take `passwordHash` in its body next to `fileIds`, the
caller's password hashed as for the sign-in, and check it as `POST privacyroom/recoveryKey` does, after the checks
of the caller, the room and the list and before anything is deleted. A missing or empty value MUST answer 400, a
wrong one and a blocked caller 403. A refused call deletes and records nothing.

#### Scenario: Right, wrong and missing password

- **WHEN** a recovery administrator names a file that holds a wrap with the hash of another password, then
  without `passwordHash`, then with the hash of their own password
- **THEN** the answers are 403, 400 and 200, and the wrap is deleted by the third call alone

#### Scenario: Order of refusals

- **WHEN** a DocSpace admin who is not listed sends the right password of their own, and a recovery
  administrator sends 201 ids with a wrong password
- **THEN** the answers are 403 and 400, and the second call is not counted as a wrong attempt

### Requirement: A refused password has refusals of its own

On `POST` and `PUT privacyroom/recoveryKey`, `PUT privacyroom/recoveryKey/admins` and
`DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` a wrong `passwordHash` MUST answer 403 with `error.type`
`ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException`, and a caller whose attempts are blocked 403 with `error.type`
`ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException`. No refusal for the role, the room, the installation or the
kind of sign-in carries either type.

#### Scenario: Refusals told apart on the deletion of wraps

- **WHEN** a recovery administrator sends a wrong password for a private room in Rooms, the right one for an
  archived private room, and then as many wrong ones as the sign-in tolerates and one more
- **THEN** each answer is 403; the first carries `error.type` `ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException`, the second
  neither type, and the last `ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException`

#### Scenario: The key and the list

- **WHEN** the portal owner sends a wrong password to `POST privacyroom/recoveryKey`, to
  `PUT privacyroom/recoveryKey` and to `PUT privacyroom/recoveryKey/admins`, and a DocSpace admin who is not listed
  calls each with the right password of their own
- **THEN** the first three answers are 403 with `error.type` `ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException`, and the
  other three are 403 without it

#### Scenario: Blocked attempts

- **WHEN** a caller whose attempts are blocked sends the right password to any of the four routes
- **THEN** the answer is 403 with `error.type` `ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException`, and the caller's session
  still works

### Requirement: The routes of the recovery key take a browser session only

`privacyroom/recoveryKey` and every route under it but `pin` MUST answer 403 to a caller signed in with an API
key, an OAuth token or Basic authentication, before any other check; the coverage summary is among them. A session
token is admitted in the cookie and in the `Authorization` header alike.
`GET privacyroom/{roomId}/recoveryKey/missing`, the pin routes and `DELETE files/{fileId}/access/own` are routes
of an ordinary member and take every kind of sign-in.

#### Scenario: API key of a recovery administrator

- **WHEN** the portal owner and a listed recovery administrator call each of the routes with an API key of full
  access, with an OAuth token, and with Basic authentication
- **THEN** each answer is 403 and nothing is read, stored or recorded

#### Scenario: Session token in the header

- **WHEN** a recovery administrator sends the token of their session in the `Authorization` header
- **THEN** the routes answer as they do with the cookie

#### Scenario: Other routes

- **WHEN** a member calls `getFilesSettings`, `GET privacyroom/recoveryKey/pin`,
  `GET privacyroom/{roomId}/recoveryKey/missing`, `setEncryptionInfo` and `DELETE files/{fileId}/access/own` with an
  API key that carries the scope of the route
- **THEN** each answers as it does for a session

### Requirement: The time of a finished verification is stored and reported

`PUT privacyroom/recoveryKey/verified` SHALL take `id` of the verified recovery key, store the server's UTC time
with it and answer 200 with `id` and `verifiedOn`. The time means that every private room that is not archived was
checked; an archived room does not prevent it. An `id` other than the current key's MUST answer 409, a missing one
400. The coverage summary and `GET privacyroom/recoveryKey/rooms` report `verifiedOn` once, at the top of the
answer, until then absent.

#### Scenario: Verified

- **WHEN** a recovery administrator sends the `id` of the current key
- **THEN** the answer holds a `verifiedOn` in UTC, and the coverage summary and the room list report the same value

#### Scenario: Never verified

- **WHEN** nobody has called it for the current key
- **THEN** the coverage summary and the room list have no `verifiedOn`

#### Scenario: Archived room

- **WHEN** the portal has an archived private room, whose wraps and header bytes no route serves, and a recovery
  administrator sends the `id` of the current key
- **THEN** the answer is 200 with `verifiedOn`, and the room list still names that room with `archived` true

#### Scenario: Another key

- **WHEN** `id` names a key that was replaced, and then the body has no `id`
- **THEN** the answers are 409 and 400

#### Scenario: Key replaced after a verification

- **WHEN** the key is replaced after a verification
- **THEN** the coverage summary has no `verifiedOn`

### Requirement: Verification is recorded in the audit trail

A call that served header bytes of at least one file SHALL record one `RecoveryKeyHeadersRead` event, and a call
that deleted at least one wrap one `RecoveryKeyWrapsDeleted` event, each with the caller, the `roomId`, the number
of files and their ids. A stored time of verification records one `RecoveryKeyVerified` event with the caller and
the `id` of the key. None is an entry of the history of a file or a room. A call that served, deleted or stored
nothing MUST record nothing.

#### Scenario: Header bytes served

- **WHEN** a recovery administrator is served the header bytes of two files
- **THEN** `getLastAuditEvents` holds one `RecoveryKeyHeadersRead` event with the administrator, the room and both
  file ids, and `getFileHistory` of each file has no entry for it

#### Scenario: Wraps deleted

- **WHEN** a recovery administrator deletes the wraps of two files
- **THEN** one `RecoveryKeyWrapsDeleted` event names the administrator, the room and both files

#### Scenario: Nothing served

- **WHEN** a call answers 403, serves an empty list or deletes no wrap
- **THEN** no event is recorded

### Requirement: The routes of the succession stage answer 403 where the recovery key does not exist

On an installation that is not self-hosted, `DELETE files/{fileId}/access/own`, `GET privacyroom/recoveryKey/rooms`,
`PUT privacyroom/recoveryKey/verified` and the five routes under `privacyroom/recoveryKey/rooms/{roomId}` MUST
answer 403 to every signed-in caller, the portal owner included; a query value out of range is refused with 400
first. A recovery key record or a list already in the portal's settings changes nothing there, and
`getFilesSettings` reports no `isRecoveryAdmin`.

#### Scenario: New routes on SaaS

- **WHEN** the portal owner of a SaaS portal calls each of the eight routes
- **THEN** each answer is 403

#### Scenario: Stored records on SaaS

- **WHEN** the settings of a SaaS portal already hold a recovery key record and a list, and a listed user reads
  `getFilesSettings` and calls the eight routes
- **THEN** the settings answer has no `isRecoveryAdmin` and each route answers 403

## MODIFIED Requirements

### Requirement: The owner or a recovery administrator creates the recovery key

On a self-hosted installation `POST privacyroom/recoveryKey` SHALL create the portal's recovery key from `publicKey`
and answer 201 with `id`, `publicKey`, `state` `active` and `isRecoveryAdmin` true; the server issues the `id`. Anybody but the owner and a recovery administrator gets 403, anonymous 401. A portal holds one recovery key: a call on a portal that has one MUST answer
409 and change nothing. The request carries the public half of the key and the caller's `passwordHash`.

#### Scenario: Owner creates the key

- **WHEN** the portal owner sends a valid `publicKey` on a portal without a recovery key
- **THEN** the answer is 201 with a non-empty `id`, the sent `publicKey` and `state` `active`

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not a recovery administrator, a user or a guest sends a valid `publicKey`
- **THEN** the answer is 403 and `getFilesSettings` reports no `recoveryKey`

#### Scenario: Second key

- **WHEN** the portal owner sends another valid `publicKey` on a portal that has a recovery key
- **THEN** the answer is 409 and `getFilesSettings` reports the first `id` and `publicKey`

#### Scenario: Anonymous

- **WHEN** the route is called without signing in
- **THEN** the answer is 401

#### Scenario: Recovery administrator creates the key

- **WHEN** a listed recovery administrator sends a valid `publicKey` and the hash of their own password on a portal
  without a recovery key
- **THEN** the answer is 201 with a non-empty `id`, and `getFilesSettings` reports the key

### Requirement: A recovery key that has no wraps is replaced

On a self-hosted installation `PUT privacyroom/recoveryKey` SHALL replace the portal's recovery key with one made from
`publicKey` and answer 200 with a new `id`, the sent `publicKey`, `state` `active` and `isRecoveryAdmin` true. Anybody but the owner and a recovery administrator gets 403, anonymous 401. While a file that `GET privacyroom/recoveryKey/coverage` counts holds a wrap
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

- **WHEN** a DocSpace admin who is not a recovery administrator, a user or a guest sends a valid `publicKey`
- **THEN** the answer is 403 and the key stays as it is

#### Scenario: Anonymous

- **WHEN** the route is called without signing in
- **THEN** the answer is 401

#### Scenario: Wrap of a file the summary does not count

- **WHEN** the only wrap for the key belongs to a file that is no longer inside a private room
- **THEN** the answer is 200 with a new `id`

#### Scenario: Recovery administrator replaces the key

- **WHEN** a listed recovery administrator sends another valid `publicKey` and the hash of their own password on a
  portal whose recovery key has no wrap
- **THEN** the answer is 200 with an `id` that differs from the former one

### Requirement: Changing the recovery key or the list needs the caller's password

`POST` and `PUT privacyroom/recoveryKey` and `PUT privacyroom/recoveryKey/admins` SHALL take `passwordHash`, the caller's password hashed as for the sign-in, and check it as the sign-in does. A missing or empty value answers 400 and a wrong one 403, also for a caller who signs in through a directory or a single sign-on and has set no password of the portal. Wrong attempts are limited per caller as at the sign-in; a blocked caller gets 403. A refused call changes,
records and announces nothing.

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

### Requirement: The owner and the recovery administrators keep the list

On a self-hosted installation `PUT privacyroom/recoveryKey/admins` SHALL store `userIds` as the whole list of recovery
administrators and answer 200 with `ownerId` and the stored `userIds`. Anybody but the owner and a recovery administrator gets 403, anonymous 401. Every id MUST be an active DocSpace admin, else the call answers 400 and the list stays. The portal owner is always a recovery administrator and is not stored, so no list removes them.

#### Scenario: Owner sets the list

- **WHEN** the portal owner sends the ids of two active DocSpace admins
- **THEN** the answer is 200 with `ownerId` and both ids, and `GET privacyroom/recoveryKey/admins` answers the same

#### Scenario: Somebody who is no DocSpace admin

- **WHEN** the list holds the id of a user, of a guest, of a disabled DocSpace admin or of nobody
- **THEN** the answer is 400 and the stored list is unchanged

#### Scenario: Somebody else calls

- **WHEN** a DocSpace admin who is not listed, a user or a guest sends a list
- **THEN** the answer is 403 and the stored list is unchanged

#### Scenario: Portal without a key, and anonymous

- **WHEN** the portal owner sends a list on a portal without a recovery key, and the route is called without signing in
- **THEN** the answers are 200 and 401

#### Scenario: Listed administrator changes the list

- **WHEN** a listed recovery administrator sends a list that names another DocSpace admin in place of a listed one
- **THEN** the answer is 200 with the new list, and the user who left it is refused by the recovery routes

#### Scenario: Administrator leaves the list

- **WHEN** a listed recovery administrator sends a list without their own id, and then sends a list again
- **THEN** the first answer is 200 and the second is 403

#### Scenario: Owner in the list of an administrator

- **WHEN** a listed recovery administrator sends an empty list
- **THEN** the answer is 200 with the portal owner as `ownerId`, and the owner still changes the list

### Requirement: The list of recovery administrators is bounded

`userIds` of `PUT privacyroom/recoveryKey/admins` SHALL hold from 0 to 4 ids, counted once repeats and the owner's id are left out. An id named twice is
stored once, and the id of the portal owner is left out. More than 4 such ids, an id that is not a GUID, or a body
without `userIds` MUST answer 400. An empty list answers 200 and leaves the portal owner as the only recovery administrator. A longer list stored earlier is still read until a shorter one is saved.

#### Scenario: At and over the limit

- **WHEN** `userIds` holds the ids of 4 DocSpace admins, and then of 5
- **THEN** the first answer is 200, and the second is 400 and leaves the stored list unchanged

#### Scenario: Empty list

- **WHEN** the portal owner sends an empty `userIds` after a list of two
- **THEN** the answer is 200 with an empty `userIds`, and the two are refused by the recovery routes

#### Scenario: Twice, and the owner

- **WHEN** `userIds` names one DocSpace admin twice and the portal owner
- **THEN** the answer is 200 with that DocSpace admin once and without the owner in `userIds`

#### Scenario: Not a GUID, or no list

- **WHEN** an entry of `userIds` is not a GUID, or the body has no `userIds`
- **THEN** the answer is 400

#### Scenario: Five ids as sent

- **WHEN** `userIds` holds 5 ids of which one is the portal owner's, and then 5 of which one is named twice
- **THEN** each answer is 200 with the 4 others

#### Scenario: Longer list stored earlier

- **WHEN** the settings of the portal hold a list of 6 active DocSpace admins, and the portal owner reads the list,
  sends the same 6 ids, and then 4 of them
- **THEN** the read names all 6, each of whom is served by the recovery routes, the first `PUT` answers 400, and
  the second answers 200 with the 4

### Requirement: Reading the list of recovery administrators

`GET privacyroom/recoveryKey/admins` SHALL answer 200 with `ownerId` and `userIds`, the listed users who are recovery
administrators now, to the portal owner and to every recovery administrator. Anybody else gets 403, anonymous 401. The answer does not depend on a recovery key.

#### Scenario: Listed administrator reads

- **WHEN** a listed recovery administrator reads the list
- **THEN** the answer is 200 with `ownerId` and every listed id

#### Scenario: DocSpace admin outside the list

- **WHEN** a DocSpace admin who is not listed, a user or a guest reads the list
- **THEN** the answer is 403

#### Scenario: Portal without a key

- **WHEN** the portal owner and a listed recovery administrator read the list on a portal without a recovery key
- **THEN** each answer is 200 with `ownerId` and the listed ids

### Requirement: A recovery administrator is an active DocSpace admin

A recovery administrator SHALL be the portal owner, or a listed user who is an active account and a DocSpace admin at
the moment of the call. A listed user who is demoted, disabled or deleted MUST be refused by every recovery route and
left out of `GET privacyroom/recoveryKey/admins` from the next call on. The stored list drops such an id no later than
its next read or save. A promotion after that does not bring the user back: a new list adds them again.

#### Scenario: Demoted

- **WHEN** a listed DocSpace admin is made a room admin and then calls `GET privacyroom/recoveryKey/users/{userId}/rooms`
- **THEN** the answer is 403, and the portal owner's `GET privacyroom/recoveryKey/admins` no longer names them

#### Scenario: Disabled

- **WHEN** a listed DocSpace admin is disabled and enabled again
- **THEN** `GET privacyroom/recoveryKey/admins` does not name them, and their recovery calls answer 403

#### Scenario: Deleted

- **WHEN** a listed DocSpace admin is disabled and deleted
- **THEN** the stored list does not hold their id

#### Scenario: Promoted again

- **WHEN** a listed DocSpace admin is made a room admin, the portal owner reads the list, and the user is made a
  DocSpace admin again
- **THEN** `GET privacyroom/recoveryKey/admins` does not name them and their recovery calls answer 403, until a list that holds their id is saved

### Requirement: The recovery key is reported with the file settings

Once the recovery key exists, `getFilesSettings` SHALL report it as `recoveryKey` with `id`, `publicKey` and `state` to
every signed-in caller, a guest included, and with `isRecoveryAdmin` true to a recovery administrator alone. The field
MUST be absent while the portal has no recovery key, and for a caller who is not signed in and reads the settings as
the visitor of a link. Nothing else of the answer changes but `isRecoveryAdmin` of the settings themselves.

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

### Requirement: Missing file keys of a room

`getRoomMissingFileKeys` SHALL report, as identifiers only, which encrypted files anywhere in a private room each user holds no key of, made for a key pair they hold now, for the listed `userIds`, or for the room's members and working links when none are listed; a link is reported
for the files it covers with `isLink:true`. A user or link missing nothing is left out; an unencrypted file and an id
outside the portal are never reported.

#### Scenario: Until the key is written

- **WHEN** a member has no key for a file and it is then issued with `setEncryptionInfo`
- **THEN** the first answer names the user and `fileIds`, and the second is empty

#### Scenario: Link without a wrap

- **WHEN** a file is uploaded into a folder that has a working link and nobody has wrapped its key for the link
- **THEN** the answer called without `userIds` names the link with `isLink:true` and that file, and not files outside the folder

#### Scenario: No users listed

- **WHEN** it is called without `userIds`
- **THEN** only members and working links of the room are checked, and a non-member is not in the answer

#### Scenario: Key of a former pair

- **WHEN** a member holds a key of a file made for a key pair they deleted, and holds another pair now
- **THEN** the answer names the member with that file

### Requirement: Membership decides who sees a private room

A private room MUST NOT be listed to an Owner or DocSpace admin who is not a member, unlike an ordinary room. Once
invited, they see it in the section and not in Rooms. Three routes name such a room by `roomId` and `title` and open nothing of it: `GET privacyroom/recoveryKey/coverage` to the portal owner, and `GET privacyroom/recoveryKey/users/{userId}/rooms` and `GET privacyroom/recoveryKey/rooms` to a recovery administrator.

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

#### Scenario: Recovery administrator outside reads the room list

- **WHEN** a listed recovery administrator who is not a member of any private room reads
  `GET privacyroom/recoveryKey/rooms`
- **THEN** the answer names every private room with its `title`
- **AND** the PrivateRooms area still lists none of them to the administrator

### Requirement: The public keys of the user to recover

`GET privacyroom/recoveryKey/users/{userId}/keys` SHALL answer 200 with one entry per key pair the user holds now, `id`, `publicKey` and `date`, the date stored with the pair, by which the user's own client chooses the pair it works with, and never `privateKeyEnc`. A user without a key pair gets an empty list.

#### Scenario: User with a new pair

- **WHEN** the user deleted their key pair and created another, and a recovery administrator reads their keys
- **THEN** the answer holds the `id`, the `publicKey` and the `date` of the new pair alone, without `privateKeyEnc`

#### Scenario: No key pair

- **WHEN** the user holds no key pair
- **THEN** the answer is 200 with an empty list

#### Scenario: Two pairs

- **WHEN** the user holds two key pairs created at different times
- **THEN** each entry carries the `date` that `getUserKeys` gives the user for that pair

## RENAMED Requirements

- FROM: `### Requirement: The portal owner creates the recovery key`
- TO: `### Requirement: The owner or a recovery administrator creates the recovery key`
- FROM: `### Requirement: The portal owner replaces a recovery key that has no wraps`
- TO: `### Requirement: A recovery key that has no wraps is replaced`
- FROM: `### Requirement: The portal owner keeps the list of recovery administrators`
- TO: `### Requirement: The owner and the recovery administrators keep the list`
- FROM: `### Requirement: Creating and replacing the recovery key need the owner's password`
- TO: `### Requirement: Changing the recovery key or the list needs the caller's password`
- FROM: `### Requirement: A list shortened without a call of the owner is announced`
- TO: `### Requirement: A list shortened without a call is announced`
