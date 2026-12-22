## ADDED Requirements

### Requirement: A wrong password of a key route is recorded

A call of a route of the recovery key that takes `passwordHash` SHALL record one `RecoveryKeyPasswordRefused` event
with the caller when the password is wrong. A call refused because the attempts of the caller are blocked, a call
without a password and a call refused before the password is checked MUST record none. The answer does not depend on
whether the event was saved.

#### Scenario: Wrong password

- **WHEN** a recovery administrator sends a wrong password to `PUT privacyroom/recoveryKey/admins`
- **THEN** the answer is 403 and `getLastAuditEvents` holds one `RecoveryKeyPasswordRefused` event of that caller

#### Scenario: Blocked caller

- **WHEN** a caller whose attempts are blocked sends ten more passwords
- **THEN** each answer is 403 and no event is recorded for them

#### Scenario: Refused before the password

- **WHEN** a DocSpace admin who is not listed sends a wrong password, and the portal owner sends none
- **THEN** the answers are 403 and 400 and no event is recorded

### Requirement: The former owner gets a letter about a new owner

After `PUT privacyroom/recoveryKey/rooms/{roomId}/owner` changed the owner, the server SHALL queue one e-mail to the
former owner that names the new owner and the administrator, and the room by its link and not by its title. It is
sent whatever notification kinds the former owner switched off. No letter is queued for a former owner who is
disabled or removed, or who made the call. The answer does not depend on the letter.

#### Scenario: Acting owner replaced

- **WHEN** a recovery administrator assigns another owner to a room whose owner is active
- **THEN** one letter to the former owner is queued, with both names and without the title of the room

#### Scenario: Owner disabled

- **WHEN** the former owner is disabled
- **THEN** the owner is changed and no letter is queued

### Requirement: The portal owner gets letters about the recovery key

The server SHALL queue one e-mail to the portal owner after somebody else created or replaced the recovery key, changed
the list of recovery administrators or deleted wraps of a room. The letter names who did it, and the room by its
link and not by its title; it holds no public key, word or file name. A call of the owner and a call that changed
nothing MUST queue none. The answer does not depend on the letter.

#### Scenario: Another administrator

- **WHEN** a listed recovery administrator replaces the key, changes the list, and deletes two wraps of a room in one
  call
- **THEN** three letters to the portal owner are queued

#### Scenario: The owner

- **WHEN** the portal owner does the same
- **THEN** no letter is queued

#### Scenario: The letter cannot be queued

- **WHEN** the queue refuses the letter
- **THEN** the call answers 200 and the change stays

### Requirement: Recovered access follows the membership of the room

After `PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` stored file keys, the server SHALL check again
that the user reads the room. When the user does not, the keys stored by the call are deleted, each of their items
carries `error` with `statusCode` 403, and the audit event names the files that kept a key, if any. A deletion that
fails is logged, and its files stay in the event.

#### Scenario: Removed during the call

- **WHEN** the user is removed from the room after the items were checked and before the answer
- **THEN** the items carry `error` with `statusCode` 403, the user holds no key stored by the call, and no
  `RecoveryKeyAccessRestored` event is recorded

#### Scenario: Member throughout

- **WHEN** the user stays a member
- **THEN** the items have no `error` and the event names every stored file

### Requirement: A disabled key is described to recovery administrators

While the recovery key is disabled, `recoveryKey` of `getFilesSettings` SHALL hold `disabledBy`, `disabledOn` and
`deletesOn`, for the portal owner and the listed recovery administrators, and MUST NOT hold them for
anybody else or while the key is active. `wordsCheckedOn`, the time the words were last checked, is reported to the
same callers in either state, and is absent until then.

#### Scenario: Recovery administrator and member

- **WHEN** the key is disabled, and a listed recovery administrator and a user read the settings
- **THEN** the first answer names who disabled it, when, and a `deletesOn` 7 days later by default, and the second holds
  `state` `disabled` and none of the three fields

#### Scenario: Active key

- **WHEN** a recovery administrator reads the settings while the key is active
- **THEN** the answer holds none of the three fields

### Requirement: A recovery administrator disables the recovery key

`PUT privacyroom/recoveryKey/disable` SHALL take `id` of the key and `passwordHash`, set the key to `disabled` with a
deletion date, by default 7 days later, and answer 200 with the key as the settings report it. The portal owner and a listed
recovery administrator may call it; anybody else gets 403, anonymous 401. No key answers 404, a missing `id` 400, an
`id` of another key and a key already disabled 409. No stored wrap is deleted by the call.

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

### Requirement: A disabled key takes and gives nothing

While the recovery key is disabled, the server SHALL store no wrap for it and return its `id` in `skippedUserIds`, and
every route that needs a key in `state` `active` MUST answer 404. A batch in progress stores no wrap after the change
of the state. The other file keys, the file keys issued earlier with the recovery key and the list of recovery
administrators are read and written as before. `POST` and `PUT privacyroom/recoveryKey` answer 409.

#### Scenario: Wrap for a disabled key

- **WHEN** a Content creator writes the keys of a file for a member and for the disabled key
- **THEN** the answer is 200 with the `id` of the key in `skippedUserIds`, and the member reads the file key

#### Scenario: Disabled during a batch

- **WHEN** the key is disabled while `PUT files/access` handles a batch with a wrap for it in every item
- **THEN** no wrap is stored after `PUT privacyroom/recoveryKey/disable` answered, and the other keys of the batch are

#### Scenario: Recovery routes

- **WHEN** a recovery administrator reads the rooms of a user, the wraps of a room and the coverage summary
- **THEN** each answer is 404

#### Scenario: Another key

- **WHEN** the portal owner sends a valid `publicKey` to `POST` and to `PUT privacyroom/recoveryKey`
- **THEN** each answer is 409 and the disabled key stays

#### Scenario: Access returned earlier

- **WHEN** a user reads with `getEncryptionInfo` a file key issued with the recovery key before it was disabled
- **THEN** the answer is as before

### Requirement: The portal owner enables a disabled key

`PUT privacyroom/recoveryKey/enable` SHALL take `id` and `passwordHash`, set a disabled key to `active` with the same
`id`, `publicKey`, wraps and time of verification, and answer 200 with it. Only the portal owner may call it: anybody
else gets 403, a listed recovery administrator included, anonymous 401. No key answers 404; an `id` of another key, an
active key, and a key whose `deletesOn` has come 409.

#### Scenario: Enabled

- **WHEN** the portal owner enables the key before `deletesOn`
- **THEN** the answer is 200 with `state` `active`, the wraps stored before are served, the files uploaded meanwhile are
  counted as without a wrap, and `s:change-recovery-key` is sent

#### Scenario: Listed recovery administrator

- **WHEN** the recovery administrator who disabled the key sends the right password of their own
- **THEN** the answer is 403 and the key stays disabled

#### Scenario: Deletion date reached

- **WHEN** `deletesOn` has come and the wraps are not deleted yet
- **THEN** the answer is 409 and the key stays disabled

### Requirement: The portal owner deletes a disabled key at once

`DELETE privacyroom/recoveryKey` SHALL take `id` and `passwordHash` in its body, delete every wrap of a disabled key
in the call, those of files in the trash and in the archive included, and answer 204 once none is left; from then on
the portal has no recovery key and a new one can be created. No other file key is deleted. Only the portal owner may
call it: anybody else gets 403, anonymous 401. No key answers 404; an `id` of another key and an active key 409.

#### Scenario: Deleted before its date

- **WHEN** the portal owner sends the `id` of the disabled key on the first day
- **THEN** the answer is 204, no wrap of the key is stored any more, `getFilesSettings` reports no `recoveryKey`,
  `s:change-recovery-key` is sent, and `POST privacyroom/recoveryKey` right after it answers 201

#### Scenario: Broken off

- **WHEN** the call answers 500 because the wraps could not be deleted
- **THEN** the key stays disabled and cannot be enabled, and a repeated call or the background pass deletes it

#### Scenario: Sent again

- **WHEN** the call is repeated after it answered 204
- **THEN** the answer is 404

#### Scenario: Active key

- **WHEN** the portal owner sends the `id` of an active key
- **THEN** the answer is 409 and nothing is deleted

#### Scenario: Listed recovery administrator

- **WHEN** a listed recovery administrator calls it for a disabled key
- **THEN** the answer is 403

### Requirement: The wraps of a disabled key are deleted on its date

Once `deletesOn` has come, a background pass SHALL delete every wrap of the key, those of files in the trash, in the
archive and outside private rooms included, and then report no recovery key for the portal. It runs whether or not the
`e2e-rooms` app is on, and waits while the portal is not active. A pass that was interrupted is finished by the next one. No other file key is deleted. A new
key can be created once the pass has ended; until then `POST privacyroom/recoveryKey` answers 409.

#### Scenario: Date reached

- **WHEN** `deletesOn` has come and the pass has run
- **THEN** no wrap of the key is stored, every member still reads their own file keys, `s:change-recovery-key` is sent,
  and `POST privacyroom/recoveryKey` answers 201 with another `id`

#### Scenario: Files in the trash and in the archive

- **WHEN** wraps belong to a file in the trash and to a file of an archived private room
- **THEN** both are deleted

#### Scenario: App off

- **WHEN** the `e2e-rooms` app is off when `deletesOn` comes
- **THEN** the wraps are deleted all the same

#### Scenario: Interrupted

- **WHEN** a pass cannot delete the wraps and a later one can
- **THEN** the later one deletes them, and one event of the deletion is recorded

#### Scenario: Another portal

- **WHEN** another portal of the installation has a key that is active, or disabled with a later date
- **THEN** nothing of it is deleted

### Requirement: The end of a recovery key is recorded in the audit trail

The calls that disable and enable the recovery key SHALL record `RecoveryKeyDisabled` and `RecoveryKeyEnabled` with the
caller and the `id` of the key. A deletion records one `RecoveryKeyDeleted` event with the `id` and the number of
wraps deleted by the run that ended the key: with the portal owner as its author when the owner's call ended it, and the
system when a pass did.
A refused call MUST record nothing but a wrong password.

#### Scenario: Whole life

- **WHEN** a recovery administrator disables the key, and the portal owner enables it, disables it and deletes it
- **THEN** `getLastAuditEvents` holds two `RecoveryKeyDisabled` events, one `RecoveryKeyEnabled` and one
  `RecoveryKeyDeleted` with the owner and the number of wraps

#### Scenario: Date reached

- **WHEN** the background pass deletes the wraps on `deletesOn`
- **THEN** one `RecoveryKeyDeleted` event names the system as its author

#### Scenario: Refused

- **WHEN** a call answers 400, 404 or 409
- **THEN** no event is recorded

### Requirement: Letters about the end of a recovery key

After the key was disabled, the server SHALL queue an e-mail with who did it and the deletion date to the portal owner
and to every recovery administrator but the caller. The first background pass that finds 24 hours
or less left before `deletesOn` queues one more to the portal owner; none is sent when the owner deletes the key or
enables it before. The letters hold no public key and no word. The answer does not depend on them.

#### Scenario: Disabled by a recovery administrator

- **WHEN** one of two listed recovery administrators disables the key
- **THEN** a letter is queued for the portal owner and for the other administrator

#### Scenario: One day left

- **WHEN** the background pass runs twice in the last 24 hours before `deletesOn`
- **THEN** one letter to the portal owner is queued

#### Scenario: Enabled in time

- **WHEN** the portal owner enables the key two days before `deletesOn`
- **THEN** no second letter is queued

### Requirement: The id of a former recovery key is not reused

The `id` of a recovery key that was replaced or deleted SHALL stay reserved for the portal: a link MUST NOT be created
under it, and revoking a link MUST NOT delete a file key stored under it. The time of a verification, the time the
words were checked, a new key and a change of the state keep the reserved ids. No route returns them.

#### Scenario: Link under a former id

- **WHEN** a room manager creates a link whose id is that of a deleted recovery key
- **THEN** the link is refused as it is for the current key

#### Scenario: Kept over later changes

- **WHEN** a key is deleted, another is created, verified, disabled and enabled
- **THEN** a link under the id of the first key is still refused

### Requirement: Files not checked since the last verification are counted

The coverage summary and each room of `GET privacyroom/recoveryKey/rooms` SHALL report `uncheckedFiles`: the files that
hold a wrap stored after `verifiedOn`, or every file with a wrap while the current key was never verified. The time
of a wrap is read in the time zone the portal is set to at the call: a change of the zone after the wrap was stored
shifts it. The summary counts the whole portal at its top.

#### Scenario: Wraps before and after a verification

- **WHEN** two files got a wrap before the verification and one after it
- **THEN** `uncheckedFiles` is 1

#### Scenario: Never verified

- **WHEN** three files hold a wrap and nobody verified the current key
- **THEN** `uncheckedFiles` is 3

#### Scenario: Time zone of the portal

- **WHEN** the portal is set to a zone 9 hours ahead of UTC, and a wrap is stored an hour before the verification
- **THEN** the file is not counted

### Requirement: The time the words were checked is stored

`PUT privacyroom/recoveryKey/words-checked` SHALL take `id` of the recovery key, store the server's UTC time with it and
answer 200 with `id` and `wordsCheckedOn`. A recovery administrator may call it; anybody else gets 403, anonymous 401.
No active key answers 404, a missing `id` 400, an `id` of another key 409. The server gets no words and takes the call
as a statement of the caller. The call records `RecoveryKeyWordsChecked` with the caller and the `id`.

#### Scenario: Stored

- **WHEN** a recovery administrator sends the `id` of the active key
- **THEN** the answer holds `wordsCheckedOn`, `getFilesSettings` reports it to recovery administrators, and
  `s:change-recovery-key` is sent

#### Scenario: Another key, and no id

- **WHEN** `id` names a key that was replaced, and then the body has no `id`
- **THEN** the answers are 409 and 400 and the stored time is unchanged

#### Scenario: Key replaced

- **WHEN** the key is replaced after its words were checked
- **THEN** the settings hold no `wordsCheckedOn`

#### Scenario: Somebody else

- **WHEN** a DocSpace admin who is not listed calls it
- **THEN** the answer is 403

### Requirement: A new portal owner gets a letter about the recovery key

When the owner of a portal that has a recovery key changes, the server SHALL queue one e-mail to the new owner that says
that the key exists, whether it is disabled and until when, and that the 24 words have to be handed over by the people
who keep them. It MUST queue none without a recovery key, once `deletesOn` has come, and to a user who is no longer the
owner when the change is handled. The change of the owner does not depend on the letter.

#### Scenario: Portal with a key

- **WHEN** the owner of a portal with an active recovery key hands the portal over
- **THEN** one letter to the new owner is queued and it holds no word and no public key

#### Scenario: Portal without a key

- **WHEN** the portal has no recovery key
- **THEN** no letter of the recovery key is queued

#### Scenario: Date reached, or handed over again

- **WHEN** `deletesOn` of the key has come, or the new owner handed the portal over before the change was handled
- **THEN** no letter is queued for that user

### Requirement: The batch read of own file keys names the content of the file

An item of `POST files/access/own` SHALL carry `viewUrl`, the address `getFileInfo` gives the caller for the content of
the same file, next to the caller's keys. An item with `error` MUST NOT carry it. Nothing else of the answer changes.

#### Scenario: File of the caller

- **WHEN** a member reads their own keys of two files of a private room and of a file they cannot read
- **THEN** the first two items carry the `viewUrl` that `getFileInfo` returns for the file, and the third carries
  `error` and no `viewUrl`

### Requirement: The routes of the end of a recovery key answer 403 where it does not exist

On an installation that is not self-hosted, `PUT privacyroom/recoveryKey/disable`, `PUT privacyroom/recoveryKey/enable`,
`DELETE privacyroom/recoveryKey` and `PUT privacyroom/recoveryKey/words-checked` MUST answer 403 to every signed-in
caller, whatever the body, and the background pass SHALL do nothing.

#### Scenario: SaaS portal

- **WHEN** the owner of a SaaS portal calls each of the routes with a valid body and with an empty one
- **THEN** each answer is 403 and nothing is stored or recorded

## MODIFIED Requirements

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

#### Scenario: The read is recorded

- **WHEN** a recovery administrator reads a page that holds two wraps, and then a page without any
- **THEN** `getLastAuditEvents` holds one `RecoveryKeyRoomWrapsRead` event with the room and the two file ids, and
  none for the second page

#### Scenario: The event cannot be saved

- **WHEN** the save of the event fails for a page that holds a wrap
- **THEN** the answer is 500 and carries no wrap

### Requirement: Verification is recorded in the audit trail

A call that served wraps of a room SHALL record one `RecoveryKeyRoomWrapsRead` event, one that served header bytes one
`RecoveryKeyHeadersRead`, and one that deleted wraps one `RecoveryKeyWrapsDeleted`, each with the caller, the
`roomId`, the number of files and their ids. A stored time of verification records `RecoveryKeyVerified` with the
caller and the `id` of the key. None is an entry of a history. A call that served, deleted or stored nothing MUST
record nothing.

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

#### Scenario: Wraps of a room served

- **WHEN** a recovery administrator is served the wraps of two files of a room
- **THEN** one `RecoveryKeyRoomWrapsRead` event names the administrator, the room and both files, and
  `getFolderHistory` of the room has no entry for it

### Requirement: The events of the recovery key are saved before the answer

Every audit event a route under `privacyroom/recoveryKey` records SHALL be saved before the call answers. A read of
wraps, of one user's files or of a room, and a read of header bytes MUST answer 500 and hand out nothing without its
event. A change stays when its event cannot be saved, and a refusal stays a refusal; the failure is logged. With the
audit trail off, nothing is saved or refused.

#### Scenario: Read at once

- **WHEN** a recovery administrator is handed the wraps of a file and reads `getLastAuditEvents` right after the
  answer
- **THEN** the `RecoveryKeyWrapsIssued` event of the call is there

#### Scenario: The event cannot be saved

- **WHEN** the save of the event fails for a call that would hand out wraps
- **THEN** the answer is 500 and carries no wrap

#### Scenario: The event of a change cannot be saved

- **WHEN** the save of the event fails for a call that disables the key
- **THEN** the answer is 200 and the key is disabled

### Requirement: Changing the recovery key or the list needs the caller's password

`POST`, `PUT` and `DELETE privacyroom/recoveryKey`, `PUT` of its `disable` and `enable`, and `PUT` of its `admins`
SHALL take `passwordHash`, the caller's password hashed as for the sign-in. A missing or empty value answers 400, a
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

### Requirement: A refused password has refusals of its own

On every route of the recovery key that takes it, a wrong `passwordHash` MUST answer 403 with `error.type`
`ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException`, and a caller whose attempts are blocked 403 with `error.type`
`ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException`. No refusal for the role, the room, the installation or the
kind of sign-in carries either type.

#### Scenario: Refusals told apart on the deletion of wraps

- **WHEN** a recovery administrator sends a wrong password for a private room, a DocSpace admin who is not listed the
  right one of their own, and then the administrator as many wrong ones as the sign-in tolerates and one more
- **THEN** each answer is 403; the first carries `error.type` `ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException`, the second
  neither type, and the last `ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException`

#### Scenario: The key and the list

- **WHEN** the portal owner sends a wrong password to `POST privacyroom/recoveryKey`, to
  `PUT privacyroom/recoveryKey` and to `PUT privacyroom/recoveryKey/admins`, and a DocSpace admin who is not listed
  calls each with the right password of their own
- **THEN** the first three answers are 403 with `error.type` `ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException`, and the
  other three are 403 without it

#### Scenario: Blocked attempts

- **WHEN** a caller whose attempts are blocked sends the right password to any of these routes
- **THEN** the answer is 403 with `error.type` `ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException`, and the caller's session
  still works

### Requirement: A recovery administrator writes file keys for the user

`PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` SHALL take a list of `{ fileId, publicKeyId,
privateKeyEnc }`, one per file, and store each as the user's file key of it, answering 200 with one item per file in the order sent. An item MUST carry `error` and store nothing: 404 for no encrypted file of the room with a wrap, 409 when it needs no recovery, 400 when `publicKeyId` is no key id of the user's current set or `privateKeyEnc`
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

#### Scenario: File without a wrap

- **WHEN** one item names a file that needs recovery and holds a wrap, and another a file that needs recovery and
  holds none
- **THEN** the first is stored, the second carries `error` with `statusCode` 404, and the `RecoveryKeyAccessRestored`
  event names the first file alone

### Requirement: A recovery administrator is an active DocSpace admin

A recovery administrator SHALL be the portal owner, or a listed user who is an active account and a DocSpace admin at
the moment of the call. A listed user who is demoted, disabled or deleted MUST be refused by every recovery route and
left out of `GET privacyroom/recoveryKey/admins` from the next call on. The stored list drops such an id in the
background, or at the next read of the list. A promotion after that does not bring the user back.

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

- **WHEN** a listed DocSpace admin is made a room admin, the background removal has run, and the user is made a DocSpace admin again without the list being read in between
- **THEN** `GET privacyroom/recoveryKey/admins` does not name them and their recovery calls answer 403, until a list that holds their id is saved

### Requirement: The recovery routes admit recovery administrators only

The routes under `privacyroom/recoveryKey/users/{userId}` SHALL serve a recovery administrator, a member of the room
or not, and MUST answer 403 to anybody else, anonymous 401. They answer 404 while the `e2e-rooms` app is off, without
a recovery key in `state` `active`, and when `userId` names no active account. A route with `roomId` answers 404 for an unknown room, 400 for one that is not private, and 403 for one the user cannot read, archived or not.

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

- **WHEN** `roomId` names no room, a room that is not private, and a private room the user is not a member of
- **THEN** the answers are 404, 400 and 403

#### Scenario: Archived room

- **WHEN** a recovery administrator reads the files to recover, their wraps and the keys of a member of an archived
  private room, and writes file keys for that member
- **THEN** each call is served as for a room in Rooms

#### Scenario: Administrator recovers their own access

- **WHEN** a recovery administrator calls the routes with their own `userId`
- **THEN** each call is served, and the audit event names them as the caller and as the user

### Requirement: The room routes of the recovery key admit recovery administrators only

`GET privacyroom/recoveryKey/rooms`, `PUT privacyroom/recoveryKey/verified` and the routes under
`privacyroom/recoveryKey/rooms/{roomId}` SHALL serve a recovery administrator, a member of the room or not, and
MUST answer 403 to anybody else, anonymous 401. They answer 404 while the `e2e-rooms` app is off and without a
recovery key in `state` `active`. A route with `roomId` answers 404 for an unknown room, 400 for a room not private; adding a member alone answers 403 for an archived one.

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
- **THEN** the answers are 404 and 400, and the archived room is served by every route but `PUT privacyroom/recoveryKey/rooms/{roomId}/members`, which answers 403

#### Scenario: Wraps of an archived room

- **WHEN** a recovery administrator reads the wraps and the header bytes of an archived private room and deletes its
  wraps with the right password
- **THEN** each call is served, and a key whose only wraps were in that room can be replaced

### Requirement: Private rooms of a user that have files to recover

`GET privacyroom/recoveryKey/users/{userId}/rooms` SHALL answer 200 with `rooms`: one entry per private room, archived ones included, that the user reads and that has files that need recovery, with `roomId`, `title`, `archived`, `filesToRecover` and `recoverableFiles`, those that hold a wrap. Entries are in ascending order of `roomId`,
`count` at most (default 100, from 1 to 100) after `startIndex` (default 0); a value out of range answers 400.

#### Scenario: Two rooms

- **WHEN** the user needs recovery for 3 files of one room, 2 of them with a wrap, and for none of another
- **THEN** `rooms` holds the first room alone with its `title`, 3 and 2

#### Scenario: Archived room

- **WHEN** the only room with files to recover is archived
- **THEN** `rooms` holds it with `archived` true

#### Scenario: At and over the limit, zero and negative values

- **WHEN** `count` is 100, then 101, 0 or -1, or `startIndex` is -1
- **THEN** the first answer is 200 and each other is 400

### Requirement: The time of a finished verification is stored and reported

`PUT privacyroom/recoveryKey/verified` SHALL take `id` of the verified recovery key, store the server's UTC time
with it and answer 200 with `id` and `verifiedOn`. The time means that every private room was checked, archived ones included. An `id` other than the current key's MUST answer 409, a missing one
400. The coverage summary and `GET privacyroom/recoveryKey/rooms` report `verifiedOn` once, at the top of the
answer, until then absent.

#### Scenario: Verified

- **WHEN** a recovery administrator sends the `id` of the current key
- **THEN** the answer holds a `verifiedOn`, and the coverage summary and the room list report the same value

#### Scenario: Never verified

- **WHEN** nobody has called it for the current key
- **THEN** the coverage summary and the room list have no `verifiedOn`

#### Scenario: Archived room

- **WHEN** the portal has an archived private room, whose wraps and header bytes the routes serve, and a recovery administrator sends the `id` of the current key
- **THEN** the answer is 200 with `verifiedOn`, and the room list still names that room with `archived` true

#### Scenario: Another key

- **WHEN** `id` names a key that was replaced, and then the body has no `id`
- **THEN** the answers are 409 and 400

#### Scenario: Key replaced after a verification

- **WHEN** the key is replaced after a verification
- **THEN** the coverage summary has no `verifiedOn`

### Requirement: A recovery administrator assigns an owner to a private room

`PUT privacyroom/recoveryKey/rooms/{roomId}/owner` SHALL make `userId` the owner of the room and answer 200 with
`roomId` and `ownerId`, whether the current owner is active, disabled or removed; a former owner whose account is active stays as a room manager. `userId` MUST name a member of the room with an active account, else 400; a room admin or DocSpace
admin with a personal key, else 403; who holds a key for a current key pair of every file of the room that has a
wrap, else 409.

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

- **WHEN** the only file the new owner holds no key of has no wrap for the recovery key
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

- **WHEN** the call answers 400, 403 or 409, or names the present owner
- **THEN** no event is recorded

### Requirement: The recovery key is reported with the file settings

While the portal has a recovery key, `getFilesSettings` SHALL report it as `recoveryKey` with `id`, `publicKey` and
`state`, `active` or `disabled`, to every signed-in caller, a guest included, and with `isRecoveryAdmin` true to a
recovery administrator alone. The field MUST be absent before a key is created, after it was deleted, and for a
caller who is not signed in and reads the settings as the visitor of a link.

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

#### Scenario: Key disabled, and deleted

- **WHEN** the key is disabled and a user reads `getFilesSettings`, and again after the key was deleted
- **THEN** the first answer holds the same `id` and `publicKey` with `state` `disabled`, and the second has no
  `recoveryKey`

### Requirement: The owner or a recovery administrator creates the recovery key

On a self-hosted installation `POST privacyroom/recoveryKey` SHALL create the portal's recovery key from `publicKey`
and answer 201 with `id`, `publicKey`, `state` `active` and `isRecoveryAdmin` true; the server issues the `id`. Anybody but the owner and a recovery administrator gets 403, anonymous 401. A portal holds one recovery key: a call on a portal that has one, disabled or not, MUST answer 409. The request carries the public half of the key and the caller's `passwordHash`.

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
`publicKey` and answer 200 with a new `id`, the sent `publicKey`, `state` `active` and `isRecoveryAdmin` true. Anybody but the owner and a recovery administrator gets 403, anonymous 401. While a file the coverage summary counts holds a wrap, or the key is disabled, the call MUST answer 409 and change nothing. No key answers 404; the current `publicKey` 200.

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
- **THEN** the answer is 200 with a new `id`

#### Scenario: Recovery administrator replaces the key

- **WHEN** a listed recovery administrator sends another valid `publicKey` and the hash of their own password on a
  portal whose recovery key has no wrap
- **THEN** the answer is 200 with an `id` that differs from the former one

### Requirement: Coverage of the portal by the recovery key

`GET privacyroom/recoveryKey/coverage` SHALL answer a recovery administrator 200 with `totalFiles`, the encrypted files of all
private rooms, archived ones included, `uncoveredFiles`, those without a wrap, `uncheckedFiles`, and `rooms`: one
entry per room with uncovered files, with `roomId`, `title`, the three counts, `archived`, `ownerId` and
`ownerRemoved`. Anybody else gets 403, anonymous 401; without an active key or with the `e2e-rooms` app off 404.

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

- **WHEN** a DocSpace admin who is not a recovery administrator, or a member of every room, calls it
- **THEN** the answer is 403

#### Scenario: Portal without a key

- **WHEN** the portal owner calls it on a portal without a recovery key
- **THEN** the answer is 404

#### Scenario: App off

- **WHEN** the portal owner calls it on a portal with a recovery key while the `e2e-rooms` app is off
- **THEN** the answer is 404 and names no room, and with the app on again the summary is answered as before

#### Scenario: Listed recovery administrator

- **WHEN** a listed recovery administrator who is a member of no private room calls it
- **THEN** the answer is 200 and equals that of the portal owner

### Requirement: The private rooms of the portal are listed to a recovery administrator

`GET privacyroom/recoveryKey/rooms` SHALL answer 200 with `total`, the number of private rooms of Rooms and of the
archive, `hasMore`, and `rooms`: in ascending order of `roomId`, those greater than `afterRoomId` (default 0),
`count` at most (default 100, from 1 to 100), each with `roomId`, `title`, `ownerId`, `ownerDisabled`,
`ownerRemoved`, `archived`, `totalFiles`, `uncoveredFiles` and `uncheckedFiles`. A value out of range answers 400.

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

### Requirement: Membership decides who sees a private room

A private room MUST NOT be listed to an Owner or DocSpace admin who is not a member, unlike an ordinary room. Once
invited, they see it in the section and not in Rooms. Three routes name such a room by `roomId` and `title` to a recovery administrator and open nothing of it: `GET privacyroom/recoveryKey/coverage`, `GET privacyroom/recoveryKey/rooms` and `GET privacyroom/recoveryKey/users/{userId}/rooms`.

#### Scenario: Administrator outside, then invited

- **WHEN** a non-member DocSpace admin lists the PrivateRooms area, is invited, and lists it again
- **THEN** the room is absent the first time and present the second

#### Scenario: Owner outside reads the coverage summary

- **WHEN** the portal owner, who is not a member of a private room with an uncovered file, reads the coverage summary
- **THEN** the summary names the room with its `title`
- **AND** the PrivateRooms area still does not list the room to the owner, and `getUserKeysForRoom` and
  `GET privacyroom/{roomId}/recoveryKey/missing` answer 403 for it

#### Scenario: DocSpace admin outside asks for the coverage summary

- **WHEN** a DocSpace admin who is not a recovery administrator calls `GET privacyroom/recoveryKey/coverage`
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

### Requirement: Another instance learns of a new recovery key within its cache time

An instance of the files service other than the one that created, replaced, disabled, enabled or deleted the recovery
key MAY, while it answers from a settings record it cached before, report the former state of `recoveryKey` in
`getFilesSettings`. The instance that made the change SHALL report it at once. `setEncryptionInfo`, `PUT files/access` and the `linkId` check of a new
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

### Requirement: A list shortened without a call is announced

When an id leaves the stored list of recovery administrators because its account was disabled or is no longer a
DocSpace admin, or because a read of the list found it no recovery administrator now, the server SHALL send `s:change-recovery-key-admins` without a payload
to the portal owner and to each user of the former list, and record no audit event. A failed save of such a read is
logged, and the read still answers 200.

#### Scenario: Administrator disabled

- **WHEN** the portal owner disables a listed recovery administrator while the owner's client and another listed
  administrator's client listen
- **THEN** both clients get `s:change-recovery-key-admins`

#### Scenario: Administrator demoted

- **WHEN** a listed DocSpace admin is made a room admin and nobody reads the list
- **THEN** the id leaves the stored list in the background, and the portal owner's client gets
  `s:change-recovery-key-admins`

### Requirement: A stored change of the recovery key is recorded whatever follows

Once a call that creates, replaces, disables, enables or deletes the recovery key or stores the time of a check with
it, `setEncryptionInfo` or `PUT files/access` has stored its change, the call SHALL answer as stored, record its audit event and send its socket event, also
when the lock of the key cannot be released afterwards. A failure before the change is stored records and sends
nothing.

#### Scenario: Lock not released after the save

- **WHEN** the new key of a replacement is saved and the release of the lock fails
- **THEN** the call answers 200 with the new `id`, and `RecoveryKeyReplaced` is recorded once

#### Scenario: Failure before the save

- **WHEN** the save of the new key fails
- **THEN** no audit event is recorded and no socket event is sent

## RENAMED Requirements

- FROM: `### Requirement: A recovery administrator assigns an owner to a room without one`
- TO: `### Requirement: A recovery administrator assigns an owner to a private room`
