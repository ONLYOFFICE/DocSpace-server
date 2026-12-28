# Spec Delta

## ADDED Requirements

### Requirement: A replacement names the key it replaces

`PUT privacyroom/recoveryKey` SHALL take `id`, the recovery key to replace. A missing `id` or one of zeros MUST answer 400
before the password is checked, and an `id` that is not the current key's 409. The current key's `publicKey` answers 200
whatever key `id` names, so a call whose answer was lost can be repeated. Of two calls at once that replace one key with
different public keys, one SHALL answer 200 and the other 409. A refused call changes, announces and records nothing.

#### Scenario: Replaced by somebody else meanwhile

- **WHEN** a recovery administrator replaced the key, and the portal owner then sends the `id` of the former key and another
  valid `publicKey` with `phraseMayBeKnown` true
- **THEN** the answer is 409, `getFilesSettings` reports the key of the administrator, the former key has no mark, and no
  event and no audit record follow

#### Scenario: Unknown key

- **WHEN** the portal owner sends an `id` no key of the portal has and a valid `publicKey`
- **THEN** the answer is 409 and the key stays as it is

#### Scenario: No id

- **WHEN** the portal owner sends a valid `publicKey` without `id`, and then with an `id` of zeros
- **THEN** each answer is 400 and the key stays as it is

#### Scenario: Answer lost

- **WHEN** the portal owner replaced the key and sends the same body again
- **THEN** the answer is 200 with the `id` of the first answer, and no event and no audit record follow

#### Scenario: Two at once

- **WHEN** two recovery administrators replace the same key at once, each with a `publicKey` of their own
- **THEN** one answer is 200, the other is 409, and `getFilesSettings` reports the key of the first

## MODIFIED Requirements

### Requirement: The recovery key is replaced

On a self-hosted installation `PUT privacyroom/recoveryKey` SHALL replace the recovery key `id` with one made from
`publicKey` and answer 200 with a new `id`, that `publicKey`, `state` `active` and `isRecoveryAdmin` true, whether or
not files have wraps. Anybody but the owner and a recovery administrator gets 403, anonymous 401; no key answers 404, a
disabled one 409. The active key's `publicKey` answers 200, changing nothing; another MUST answer 409 while a wrap of a
former key is stored.

#### Scenario: Key without wraps

- **WHEN** the portal owner sends the `id` of the current key and another valid `publicKey` on a portal whose recovery key
  has no wrap
- **THEN** the answer is 200 with an `id` that differs from the former one, the sent `publicKey` and `state` `active`
- **AND** `getFilesSettings` reports the new `id` and `publicKey`

#### Scenario: Key that has a wrap

- **WHEN** members stored wraps for the recovery key of two files and the portal owner then sends the `id` of that key
  and another valid `publicKey`
- **THEN** the answer is 200 with a new `id`, both wraps are stored as before under the former `id`, and both files count as
  files without a wrap for the current key

#### Scenario: Change not finished

- **WHEN** a wrap of the former key is still stored and a recovery administrator sends the `id` of the current key and
  another valid `publicKey`
- **THEN** the answer is 409, `getFilesSettings` reports the current `id` and `publicKey`, and every wrap stays

#### Scenario: Portal without a key

- **WHEN** the portal owner sends any `id` and a valid `publicKey` on a portal without a recovery key
- **THEN** the answer is 404 and `getFilesSettings` reports no `recoveryKey`

#### Scenario: The same public key

- **WHEN** the portal owner sends the `publicKey` the current key has with the `id` of any key, while the current key
  is active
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

- **WHEN** a listed recovery administrator sends the `id` of the current key, another valid `publicKey` and the hash of their
  own password on a portal whose recovery key has no wrap
- **THEN** the answer is 200 with an `id` that differs from the former one

### Requirement: Changing the recovery key or the list needs the caller's password

`POST`, `PUT` and `DELETE privacyroom/recoveryKey`, `PUT` of its `disable`, `enable` and `admins`, and `DELETE` of its
`former` SHALL take `passwordHash`, the caller's password hashed as for the sign-in. A missing or empty value answers 400, a
wrong one 403. After as many wrong attempts as the sign-in tolerates, or 5 within 60 seconds, the next one in that period
gets 403 and blocks the caller for at least 60 seconds, from any address. A refused call changes nothing.

#### Scenario: Caller without a password

- **WHEN** a portal owner who has no password of the portal sends any `passwordHash`
- **THEN** the answer is 403, and nothing is changed or announced

#### Scenario: Right password

- **WHEN** the portal owner sends a valid `publicKey` and the hash of their password, and for the replacement the `id` of
  the current key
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
  wrong password a valid one with an empty `passwordHash`, or a replacement without `id` and with a
  wrong password
- **THEN** the answers are 403 and 400, and the owner's three refused calls are not counted as wrong attempts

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

- **WHEN** the portal owner sends a valid `publicKey` to `POST` and, with the `id` of the disabled key, to
  `PUT privacyroom/recoveryKey`
- **THEN** each answer is 409 and the disabled key stays

#### Scenario: Access returned earlier

- **WHEN** a user reads with `getEncryptionInfo` a file key issued with the recovery key before it was disabled
- **THEN** the answer is as before

### Requirement: The portal owner deletes a disabled key at once

`DELETE privacyroom/recoveryKey` SHALL take `id` and `passwordHash` in its body, delete every wrap of a disabled key
in the call, those of files in the trash and in the archive included, and answer 204 once none is left; from then on
the portal has no recovery key and a new one can be created. No other file key is deleted. Only the portal owner may
call it: anybody else gets 403, anonymous 401. No key answers 404; an `id` of another key and an active key 409.

#### Scenario: Deleted before its date

- **WHEN** the portal owner sends the `id` of the disabled key on the first day
- **THEN** the answer is 204, no wrap of the key is stored any more, `getFilesSettings` reports no `recoveryKey`,
  `s:change-recovery-key` is sent with that `id` and `state` `deleted`, and `POST privacyroom/recoveryKey` right after it answers 201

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
- **THEN** no wrap of the key is stored, every member still reads their own file keys, `s:change-recovery-key` is sent
  with the `id` of the key and `state` `deleted`,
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
