# Spec Delta

## ADDED Requirements

### Requirement: A file key nobody could issue again stays

`DELETE files/{fileId}/access/own` MUST answer 409 and delete nothing when the caller holds a key of the file and nobody
else could issue one: no other user, whatever their role, holds a key made for a key pair they hold now, and the file has no
wrap for the `active` recovery key nor, during a change of the key, for the former one. The wrap of a link and a user's key
set that cannot be read do not count. Of two holders who call at the same time, one keeps the key.

#### Scenario: The only holder

- **WHEN** a member is the only user with a key of a file without a wrap and calls it
- **THEN** the answer is 409 and `getEncryptionInfo` returns the key as before

#### Scenario: The file has a wrap

- **WHEN** the only holder calls it for a file with a wrap for the `active` recovery key
- **THEN** the answer is 204 and the key is deleted

#### Scenario: A wrap for the former key

- **WHEN** the recovery key was replaced, the file has a wrap for the former key alone, and the only holder calls it
- **THEN** the answer is 204, and for a file with no wrap it is 409

#### Scenario: A disabled recovery key

- **WHEN** the only holder calls it for a file whose wrap is for a key in `state` `disabled`
- **THEN** the answer is 409 and the key stays

#### Scenario: The other holder has a new key pair

- **WHEN** the only other user with a key of the file deleted the key pair it was made for and created one under a new `id`
- **THEN** the answer is 409, and after a key for the new pair is stored for that user it is 204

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

## MODIFIED Requirements

### Requirement: A user removes their own file key

On a self-hosted installation `DELETE files/{fileId}/access/own` SHALL delete the file key stored for the caller
of that file and answer 204, also when none was stored. No other key of the file is touched and nothing is
recorded. It MUST answer 404 for an unknown file, then 403 when the caller cannot read it, then 400 for a file that
is no encrypted file of a private room, 403 when its room is archived, and 409 for a key that has to stay; 401 to an
anonymous caller.

#### Scenario: Own key removed

- **WHEN** a member who holds a key of a file calls it, and the owner of the room, who holds one too, then reads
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

### Requirement: A recovery administrator deletes wraps of the recovery key

`DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL take `id`, the current recovery key, and `fileIds`, 0 to 200
numeric ids, an id named twice counting once, delete the wrap for that key of each that is an encrypted file of the
room, and answer 200 with `fileIds`, the files that lost a wrap. No other file key is deleted. More than 200 different
ids, an id that is not a number, no `fileIds` or no `id` MUST answer 400, files with the `id` of another key 409, and
delete nothing.

#### Scenario: Wrap deleted

- **WHEN** a recovery administrator names a file that holds a wrap
- **THEN** the answer names the file, every member still reads their own key of it, and
  `GET privacyroom/{roomId}/recoveryKey/missing` and the coverage summary count the file as without a wrap

#### Scenario: Ids without a wrap, and files of another room

- **WHEN** `fileIds` names a file without a wrap and a file of another private room that holds one
- **THEN** the answer is 200 with an empty `fileIds` and the wrap of the other room is still stored

#### Scenario: The key was replaced

- **WHEN** the recovery key was replaced, a file has a wrap for the new key, and the call names the file with the `id` of the
  former key
- **THEN** the answer is 409, both wraps are stored and no audit event is recorded

#### Scenario: No id

- **WHEN** the body has no `id`, or one of zeros
- **THEN** the answer is 400 and no wrap is deleted

#### Scenario: Deletion and replacement at once

- **WHEN** the deletion of the last wrap and a replacement of the recovery key are sent at the same time
- **THEN** the replacement answers 200, the deletion answers 200 when it came first and 409 when it came second

#### Scenario: At and over the limit

- **WHEN** `fileIds` holds 200 different ids, and then 201
- **THEN** the first answer is 200 and the second is 400

#### Scenario: Empty list, or no list

- **WHEN** `fileIds` is empty, with the `id` of the current key and with another one, and then the body has no `fileIds`
- **THEN** the answers are 200 with an empty `fileIds` for both, and 400

### Requirement: Deleting wraps needs the caller's password

`DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` SHALL take `passwordHash` in its body next to `fileIds`, the
caller's password hashed as for the sign-in, and check it as `POST privacyroom/recoveryKey` does, after the checks
of the caller, the room and the list and before anything is deleted. A missing or empty value MUST answer 400, a
wrong one and a blocked caller 403. A refused call deletes nothing and records nothing but a wrong password.

#### Scenario: Right, wrong and missing password

- **WHEN** a recovery administrator names a file that holds a wrap with the hash of another password, then
  without `passwordHash`, then with the hash of their own password
- **THEN** the answers are 403, 400 and 200, and the wrap is deleted by the third call alone

#### Scenario: Order of refusals

- **WHEN** a DocSpace admin who is not listed sends the right password of their own, and a recovery
  administrator sends 201 ids, and then no `id`, with a wrong password
- **THEN** the answers are 403, 400 and 400, and neither of the last two calls is counted as a wrong attempt

#### Scenario: Another key and a wrong password

- **WHEN** a recovery administrator sends the `id` of a former key with a wrong password, and then with the right one
- **THEN** the answers are 403 and 409
