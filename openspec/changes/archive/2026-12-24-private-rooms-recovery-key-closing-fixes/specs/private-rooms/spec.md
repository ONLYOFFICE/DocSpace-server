# Spec Delta

## ADDED Requirements

### Requirement: The room list of the recovery key names the time it was read

`GET privacyroom/recoveryKey/rooms` SHALL hold `readOn`, the time of the server before it read the rooms of the page. A
verification sends the `readOn` of its first page as `startedOn`, so a wrap stored while the verification runs MUST be
counted in `uncheckedFiles` after the verification is recorded.

#### Scenario: Time of the page

- **WHEN** a recovery administrator reads two pages one after the other
- **THEN** each answer has a `readOn`, that of the second is not earlier than that of the first, and neither is later than
  the time of the server

#### Scenario: Wrap stored during the verification

- **WHEN** a file with a wrap is there two seconds before the first page is read, another file gets its wrap after that
  page, and the verification is then recorded with the `readOn` of the first page
- **THEN** `uncheckedFiles` is 1

### Requirement: The listed recovery administrators get letters about the key and the list

After the recovery key was created or replaced, or the list of recovery administrators was changed, the server SHALL queue
the letter of the portal owner also to every recovery administrator who is on the list after the change, except the
caller; also when the portal owner made the call. A call that changed nothing MUST queue none, and a deletion of wraps
queues none to them. The answer does not depend on the letters.

#### Scenario: The portal owner makes the change

- **WHEN** the list has two recovery administrators, and the portal owner creates the key and then replaces it
- **THEN** two letters are queued for each of the two administrators, and none for the owner

#### Scenario: A listed administrator makes the change

- **WHEN** one of two listed recovery administrators replaces the key
- **THEN** one letter is queued for the portal owner and one for the other administrator, and none for the caller

#### Scenario: Added and removed

- **WHEN** the portal owner changes the list from one administrator to another
- **THEN** one letter is queued for the administrator on the new list, and none for the one who left it

#### Scenario: One letter cannot be queued

- **WHEN** the queue refuses the letter of one of them
- **THEN** the call answers 200, the change stays, and the others are queued

## MODIFIED Requirements

### Requirement: The time of a finished verification is stored and reported

`PUT privacyroom/recoveryKey/verified` SHALL take the `id` of the verified recovery key and `startedOn`, the `readOn` its
verification began with, store that time with the key and answer 200 with `id` and `verifiedOn`. An earlier time than the
stored one changes nothing. Another key's `id` MUST answer 409; a missing `id` or `startedOn`, or one later than the
server's time, 400. The coverage summary and `GET privacyroom/recoveryKey/rooms` report `verifiedOn` at the top, absent
until then.

#### Scenario: Verified

- **WHEN** a recovery administrator sends the `id` of the current key and the `readOn` of the room list as `startedOn`
- **THEN** the answer holds that time as `verifiedOn`, and the coverage summary and the room list report the same value

#### Scenario: Never verified

- **WHEN** nobody has called it for the current key
- **THEN** the coverage summary and the room list have no `verifiedOn`

#### Scenario: Archived room

- **WHEN** the portal has an archived private room, whose wraps and header bytes the routes serve, and a recovery administrator sends the `id` of the current key with a `readOn`
- **THEN** the answer is 200 with `verifiedOn`, and the room list still names that room with `archived` true

#### Scenario: Another key

- **WHEN** `id` names a key that was replaced, and then the body has no `id`, each time with a `readOn` as `startedOn`
- **THEN** the answers are 409 and 400

#### Scenario: Key replaced after a verification

- **WHEN** the key is replaced after a verification
- **THEN** the coverage summary has no `verifiedOn`

#### Scenario: No time, no date and a time to come

- **WHEN** the body has the `id` of the current key without `startedOn`, with a `startedOn` that is no date, and with one an
  hour later than the server's time
- **THEN** each answer is 400, and `verifiedOn` stays as it was

#### Scenario: An earlier verification reported later

- **WHEN** a verification that began later is recorded first, and then one that began before it
- **THEN** both answers are 200 with the `verifiedOn` of the one that began later

### Requirement: A file key nobody could issue again stays

`DELETE files/{fileId}/access/own` MUST answer 409 and delete nothing when the caller holds a key of the file and nobody
else could issue one: no other active user, whatever their role, holds a key for a key pair they have now, and the file has
no wrap for the `active` recovery key. The wrap of a link, a wrap for a former recovery key and a key set that cannot be
read do not count. Of two holders who call at the same time, one keeps the key.

#### Scenario: The only holder

- **WHEN** a member is the only user with a key of a file without a wrap and calls it
- **THEN** the answer is 409 and `getEncryptionInfo` returns the key as before

#### Scenario: The file has a wrap

- **WHEN** the only holder calls it for a file with a wrap for the `active` recovery key
- **THEN** the answer is 204 and the key is deleted

#### Scenario: A wrap for the former key

- **WHEN** the recovery key was replaced, the file has a wrap for the former key alone, and the only holder calls it
- **THEN** the answer is 409 and the key stays, and once the file has a wrap for the current key it is 204

#### Scenario: A disabled recovery key

- **WHEN** the only holder calls it for a file whose wrap is for a key in `state` `disabled`
- **THEN** the answer is 409 and the key stays

#### Scenario: The other holder has a new key pair

- **WHEN** the only other user with a key of the file deleted the key pair it was made for and created one under a new `id`
- **THEN** the answer is 409, and after a key for the new pair is stored for that user it is 204

#### Scenario: The other holder is disabled

- **WHEN** the only other user with a key of a file without a wrap is disabled and their key is still stored
- **THEN** the answer is 409 and the key stays, and once that user is active again it is 204

#### Scenario: The other holder may only read

- **WHEN** the owner of a room calls it for a file without a wrap whose only other holder has read access to the room
- **THEN** the answer is 204, that holder gets 403 for issuing a key to the owner, and issues it once their role is Content
  creator

#### Scenario: A link alone

- **WHEN** besides the caller only a working link of the room holds a wrap of the file
- **THEN** the answer is 409

#### Scenario: Two holders at once

- **WHEN** the only two holders of a key of a file without a wrap call it at the same time
- **THEN** one answer is 204 and the other 409, and one key is stored

### Requirement: Changing the recovery key or the list needs the caller's password

`POST`, `PUT` and `DELETE privacyroom/recoveryKey`, `PUT` of its `disable`, `enable` and `admins`, and `DELETE` of its
`former` SHALL take `passwordHash`, the caller's password hashed as for the sign-in. A missing or empty value answers 400, a
wrong one 403, also without a password of the portal. As many wrong attempts as the sign-in tolerates, and 5 within 60
seconds in any case, block the caller with 403 for at least 60 seconds, from any address. A refused call changes and
announces nothing.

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

#### Scenario: Sign-in settings that tolerate more

- **WHEN** the sign-in of the portal is set to 100 attempts, a check period of 1 second and a block of 1 second, and the
  portal owner sends 5 wrong passwords, the right one 2 seconds later, and the right one 2 seconds after that
- **THEN** the last two answers are 403 with the type of blocked attempts, and the key is as before

#### Scenario: Sign-in settings that tolerate less

- **WHEN** the sign-in of the portal is set to 2 attempts, and the portal owner sends 2 wrong passwords and then the right one
- **THEN** the last answer is 403 with the type of blocked attempts

### Requirement: The id of a former recovery key is not reused

The `id` of a recovery key that was replaced or deleted SHALL stay reserved for the portal: a link MUST NOT be created
under it, a write of file keys stores none under it and returns it in `skippedUserIds`, and revoking a link MUST NOT delete
a file key stored under it. A verification, a confirmed phrase, a new key and a change of the state keep the reserved ids.
`recoveryKey` of `getFilesSettings` and the answers that describe the key return them.

#### Scenario: Link under a former id

- **WHEN** a room manager creates a link whose id is that of a deleted recovery key
- **THEN** the link is refused as it is for the current key

#### Scenario: Kept over later changes

- **WHEN** a key is deleted, another is created, verified, disabled and enabled
- **THEN** a link under the id of the first key is still refused

#### Scenario: File key under a former id

- **WHEN** a Content creator writes the keys of a file for a member, for the `id` of a replaced key and for that of a deleted
  one
- **THEN** the answer is 200 with both ids in `skippedUserIds`, and the member reads the file key

### Requirement: The portal owner gets letters about the recovery key

The server SHALL queue one e-mail to the portal owner after somebody else created or replaced the recovery key, changed
the list of recovery administrators or deleted wraps of a room. The letter names who did it, and the room by its
link and not by its title; it holds no public key, word or file name. A call of the owner and a call that changed
nothing MUST queue none to the owner. The answer does not depend on the letter.

#### Scenario: Created key

- **WHEN** a listed recovery administrator creates the key
- **THEN** the letter says that recovery administrators can return access to files prepared for recovery, and that
  whoever holds the 24 words can open those files

#### Scenario: Another administrator

- **WHEN** a listed recovery administrator replaces the key, changes the list, and deletes two wraps of a room in one
  call
- **THEN** three letters to the portal owner are queued

#### Scenario: The owner

- **WHEN** the portal owner does the same
- **THEN** no letter to the portal owner is queued

#### Scenario: The letter cannot be queued

- **WHEN** the queue refuses the letter
- **THEN** the call answers 200 and the change stays
