# private-rooms Specification

## Purpose

Defines end-to-end encrypted private rooms as the server's API sees them: the personal key pairs of an account
(`privacyroom/keys`), the keys that give access to a room or are needed before inviting (`privacyroom/{roomId}/access`,
`candidates`, `missing`), the wrapped file keys and who may hold them, what the server refuses so that plaintext and
titles stay out, the protection of an archived private room, and the Private rooms section (`files/@private`).

The server never decrypts anything: encryption happens in the client, and these rules are what the server enforces
around it. A private room is an ordinary room with the `private` flag, so this specification states only the
differences. What each role may do in a room is in `room-role-permissions`; room types, the `private` flag and who may
create rooms are in `room-types`; the audit trail and the entry history are in `history-and-audit`; letters are in
`notifications`; webhook delivery is in `webhooks-and-api-keys`; backups are in `backup-and-restore`.

Sources: the integration tests of `products/ASC.Files/Tests/Tests/08_Private`, the private-room tests of
`web/ASC.Web.Api.Tests` and `common/Tests/ASC.Notify.Tests`, the OpenAPI contract, and the product code where the tests
stop. Evidence per requirement, the differences and the suspected defects are in `verification.md` next to this file.

## Requirements

### Requirement: Creating an encryption key

`setKeys` SHALL add a key pair to the calling account's own set and answer 201 with every key the caller now holds. A
pair is named by `id` and made of `publicKey` and `privateKeyEnc`, which the server keeps as opaque text. An account may
hold several pairs.

#### Scenario: Second pair with a new id

- **WHEN** an account holding one pair calls `setKeys` with a new `id`
- **THEN** the answer is 201 and `getUserKeys` lists both pairs, each with its own `publicKey`

### Requirement: Refused key material stores nothing

`setKeys` and `replaceKey` MUST answer 400 and change nothing when a half is missing or blank, the body is absent, `id`
is malformed, or the set would be too large to store. The stored pairs, including those the request did not name, stay
as they were.

#### Scenario: Blank or missing half on create

- **WHEN** `setKeys` is called with a blank `publicKey`, without a half, or with no body
- **THEN** the answer is 400 and the caller's key set stays empty

#### Scenario: Partial body on rotation

- **WHEN** `replaceKey` is called with only `publicKey`, with a blanked half, or with no body
- **THEN** the answer is 400 and the stored pair keeps both of its halves

#### Scenario: Oversized public key

- **WHEN** `setKeys` or `replaceKey` carries a `publicKey` too large to store
- **THEN** the answer is 400 and every pair the caller already held survives, while an 8192-character key is accepted and stored intact

#### Scenario: Malformed id

- **WHEN** `setKeys` or `replaceKey` carries an `id` that is not a GUID
- **THEN** the answer is 400

### Requirement: A key id cannot be created twice

`setKeys` MUST answer 409 when the `id` is already in the caller's set and leave the stored pair unchanged.

#### Scenario: Repeated id

- **WHEN** `setKeys` is repeated with an `id` already stored and other material
- **THEN** the answer is 409, the set holds one entry for that `id`, and its `publicKey` is the original one

### Requirement: Rotating an encryption key

`replaceKey` SHALL overwrite both halves of the pair named by `id`, leave the caller's other pairs untouched and answer
200 with the whole set. It MUST answer 404 when the `id` is not in the caller's set. Omitting `id` targets the all-zero
pair, so repeated calls update it in place.

#### Scenario: Rotation of one pair

- **WHEN** an account with two pairs rotates one of them
- **THEN** that pair holds the new material, the old value is gone, and the other pair is unchanged

#### Scenario: Nothing to rotate

- **WHEN** `replaceKey` names an `id` the caller does not hold
- **THEN** the answer is 404 and nothing is stored

#### Scenario: No id

- **WHEN** `replaceKey` is called three times without `id`
- **THEN** the set holds one pair with the all-zero id and the last material

#### Scenario: The set cannot be stored

- **WHEN** the store takes no new row while `replaceKey` rotates a pair
- **THEN** the answer is 200 and the stored set holds the new material: the row is changed, not deleted and added

### Requirement: Reading own keys

`getUserKeys` SHALL return exactly the caller's own pairs, each with `id`, `userId`, `date`, `publicKey`, `privateKeyEnc`
and the same `cryptoEngineId`. An account with no key gets an empty answer. There is no parameter for another account.

#### Scenario: Every field

- **WHEN** an account with two pairs calls `getUserKeys`
- **THEN** both come back with `userId` the caller, a recent `date` and one braced GUID as `cryptoEngineId`

#### Scenario: No key yet

- **WHEN** an account that never stored a key calls `getUserKeys`
- **THEN** the answer is 200 with an empty set

### Requirement: Deleting an encryption key

`deleteKeys` SHALL remove the named pair of the caller, leave the other pairs and answer 204. It MUST answer 404 for an
`id` not held, including a second delete of the same `id`, and 400 for a malformed `id`. The collection route has no
DELETE, so a call without an id gets 405.

#### Scenario: One of three pairs

- **WHEN** an account with three pairs deletes one
- **THEN** the answer is 204 and the other two remain

#### Scenario: Unknown or repeated id

- **WHEN** `deleteKeys` names a valid GUID that is not held, or repeats a delete
- **THEN** the answer is 404

### Requirement: Keys are personal

Keys SHALL be managed only by their owner. No portal role, DocSpace admin included, MUST be able to read, rotate or
delete another account's pair through these operations; the same `id` in another account's set is a different pair.

#### Scenario: Same all-zero id in two accounts

- **WHEN** a User or a DocSpace admin rotates or deletes the all-zero pair
- **THEN** only their own pair changes and the Owner's key set is unchanged

### Requirement: Guests cannot own keys

A guest MUST be refused with 403 on `setKeys`, `replaceKey` and `deleteKeys`, and nothing is stored; `getUserKeys` answers
a guest 200 with an empty set. An anonymous caller gets 401 on all four. Owner, DocSpace admin, Room admin and User manage
their own keys.

#### Scenario: Guest stores a key

- **WHEN** a guest calls `setKeys`
- **THEN** the answer is 403 "Access denied" and the guest's key set stays empty

#### Scenario: Anonymous caller

- **WHEN** an unauthenticated caller uses any of the four key operations
- **THEN** the answer is 401

### Requirement: Keys do not touch sign-in links

Storing, rotating or deleting keys MUST NOT remove a sign-in link the account has with an external provider.

#### Scenario: Account with a Google link

- **WHEN** an account linked to Google calls `setKeys`, `replaceKey` or `deleteKeys`
- **THEN** the link is still there afterwards

### Requirement: A key set stored in the old format stays usable

A key stored before key sets existed, as one pair without id or date, SHALL be read as one pair with the all-zero `id` and
the minimal `date`, the same on every read. It MUST survive adding a new pair and SHALL be removable by `deleteKeys` with
the all-zero `id`.

#### Scenario: Reading and extending an old key

- **WHEN** an account with an old-format key calls `getUserKeys` and then `setKeys` with a new `id`
- **THEN** the first answer has the old key under the all-zero `id`, and the second holds both pairs

### Requirement: Access keys of a room

`getUserKeysForRoom` SHALL return one entry per key held by each member of an active or archived private room, and one entry
with `isLink:true` per working link of the room, to any member from read access upwards. Only the caller's own entries carry
`privateKeyEnc`; other entries have the public half alone, and an entry without a public half is not reported.

#### Scenario: Member reads the set

- **WHEN** a Viewer, a Room manager or a DocSpace admin who is a member calls it
- **THEN** the keys of the members come back, the caller's own with `privateKeyEnc` and the others' without it

#### Scenario: Room with a link

- **WHEN** a member calls it on a room that has a working external link
- **THEN** the answer also holds the link's id and `linkPublicKey` with `isLink:true` and no `privateKeyEnc`

#### Scenario: Membership changes

- **WHEN** a member is removed or rotates their key
- **THEN** the removed member gets 403, and the set no longer holds their key or the rotated old value

#### Scenario: Link revoked

- **WHEN** the link is revoked
- **THEN** the set no longer holds its entry

#### Scenario: Archived room

- **WHEN** the owner calls it on an archived private room
- **THEN** the keys are returned

### Requirement: Who is refused the access keys of a room

`getUserKeysForRoom` MUST answer 403 to a non-member, a DocSpace admin who is not a member, and a member holding no key, the
room creator included; 400 for a room that is not private; 404 for an unknown room or one in Trash; 401 to anonymous.

#### Scenario: Creator deleted their last key

- **WHEN** the creator deletes their last key and calls it
- **THEN** the answer is 403 while the room survives and still reports `private`

#### Scenario: Room that does not qualify

- **WHEN** it is called on an ordinary room, a room in Trash, or an unknown or out-of-range id
- **THEN** the answer is 400 for the ordinary room and 404 for the others

### Requirement: Public keys of people to invite

`getRoomCandidateKeys` SHALL return the public keys of the listed `userIds`, never `privateKeyEnc`, not even the caller's.
A user without a key, a guest, a terminated user and an id outside the portal are left out, a duplicate counts once, and
no ids answer an empty list. It grants nothing.

#### Scenario: Non-member candidate

- **WHEN** the owner lists a non-member who holds a key
- **THEN** one entry comes back with their `publicKey`, a null `privateKeyEnc`, and the person can then be invited

#### Scenario: Someone who cannot be a member

- **WHEN** the list names a user without keys, a guest, a terminated user or an account of another portal
- **THEN** that person is absent from the answer

### Requirement: Who may ask for invitee keys

`getRoomCandidateKeys` MUST require the right to change the room's access: the owner or a room manager. Other members,
non-members and a non-member DocSpace admin get 403, as does anyone on an archived room; a room that is not private, a
subfolder, or a malformed id gets 400; an unknown room 404; anonymous 401.

#### Scenario: Member without the right

- **WHEN** a member who cannot manage access calls it
- **THEN** the answer is 403, while a Room manager gets the keys

#### Scenario: Not a private room itself

- **WHEN** it is called with an ordinary room or a subfolder of a private room
- **THEN** the answer is 400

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

### Requirement: Who may ask for missing file keys

`getRoomMissingFileKeys` MUST require the right to change the room's access. A member without it, a non-member DocSpace admin
and any caller on an archived room get 403; a room that is not private or a malformed id gets 400; an unknown room 404;
anonymous 401.

#### Scenario: Archived room

- **WHEN** the owner calls it on an archived private room
- **THEN** the answer is 403

### Requirement: Issuing file keys

`setEncryptionInfo` SHALL store the key of each named recipient who can read the file, a working link that covers the
file being one, and return the others in `skippedUserIds`, whatever their order in the request, instead of refusing the
whole call. An entry that would replace a stored key the caller may not replace is returned in `refusedUserIds`. A
write that stores a key of a user or a link is recorded in the file's history; any other leaves no entry there.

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

### Requirement: Reading file keys and public keys of a file

`getEncryptionAccess` (`files/file/{fileId}/publickeys`) admits an anonymous request, for the visitor of a link in its link
session. `getEncryptionInfo` SHALL return the caller's own key pair and their own wrapped file keys only, and MUST answer
403 to a removed member or a member of another private room. `getEncryptionAccess` SHALL list the public key of every
member who holds one, with `privateKeyEnc` in the caller's own entry only.

#### Scenario: Refused public keys

- **WHEN** `getEncryptionAccess` is called anonymously without a link session, by a caller who is not a member of the
  file's room, for an unknown file or for a file outside a private room
- **THEN** the answer is 403, 403, 404 or 415 respectively

#### Scenario: Member reads

- **WHEN** a Read member asks for the public keys of a file in their room
- **THEN** every member's public key is listed and only the caller's entry carries `privateKeyEnc`

#### Scenario: Not a member

- **WHEN** a user who is not a member of the room asks
- **THEN** the answer is 403 and carries no member's public key

### Requirement: File keys of an archived room stay readable

`getEncryptionAccess` SHALL still answer for a file of an archived private room, so that its readers can open the content.

#### Scenario: Archived file

- **WHEN** the owner asks for the keys of a file in an archived private room
- **THEN** the owner's public key is in the answer

### Requirement: The new owner must hold the file keys

`changeFileOwner` MUST answer 409 and keep the owner when the new owner of a private room lacks a key for an encrypted file
anywhere in it. It succeeds once the keys are written, or when the room holds no encrypted file, and the new owner keeps their
keys.

#### Scenario: Missing key, also in a subfolder

- **WHEN** the new owner lacks a key for an encrypted file of the room or of a subfolder
- **THEN** the answer is 409 and the room's owner is unchanged

#### Scenario: Key written first

- **WHEN** the missing key is issued and the call is repeated
- **THEN** the owner changes and `getRoomMissingFileKeys` reports nothing for the new owner

### Requirement: A deleted user's private room goes to someone holding a key

When the rooms of a user whose data is removed (`startRemove`, `deleteMember`) or transferred (`startReassign`) are
reassigned, a private room MUST go to a user who holds an encryption key: the user who started the removal or the
recipient of the transfer, else the portal owner. When neither holds one, the room stays with its owner and
`keptPrivateRoomIds` of `getRemoveProgress` or `getReassignProgress` names it. A missing file key does not stop it.

#### Scenario: Deleted owner

- **WHEN** the removal of a private room's owner is started by a user who holds a key but no key for an encrypted file
- **THEN** the operation finishes without an error and the room has that user as its owner

#### Scenario: Transfer to a key holder

- **WHEN** the data of a private room's owner is transferred to a user who holds a key
- **THEN** the operation finishes without an error, `keptPrivateRoomIds` is empty, and the room has that user as its owner

#### Scenario: Nobody holds a key

- **WHEN** neither the user who started the removal nor the portal owner holds a key
- **THEN** the operation finishes, the room keeps its owner, `keptPrivateRoomIds` of `getRemoveProgress` holds the room id, and its members still read its files

#### Scenario: Kept room handed over

- **WHEN** a DocSpace admin who is a member of the kept room and holds its file keys calls `changeFileOwner` for it afterwards
- **THEN** the room has the new owner

### Requirement: Leaving a private room revokes file keys

A user who is removed from a private room, or leaves it, SHALL lose their wrapped file keys for the whole room including
subfolders, whether or not any client is online, and the revocation is recorded in the audit trail. The keys are revoked
before the access is removed, so a user who left holds no key. The other members keep theirs, and changing a member's access
or the room's owner does not count as leaving.

#### Scenario: Member removed

- **WHEN** a member of a room with encrypted files, some in subfolders, is removed
- **THEN** `getRoomMissingFileKeys` names them for those files and not the member who stayed, and a revocation record exists

#### Scenario: Access changed

- **WHEN** a member's access level changes
- **THEN** they miss no key

### Requirement: Clearing access on a private room

`removeSecurityInfo` on a private room SHALL remove whoever loses access together with their file keys. The caller stops being
able to read the room (403 on `getRoomInfo`) when they left as a member.

#### Scenario: Member leaves

- **WHEN** a member calls `removeSecurityInfo` on the room
- **THEN** they lose the room and their keys, and the others keep theirs

#### Scenario: Owner clears the access

- **WHEN** the owner calls it
- **THEN** the members lose their keys

#### Scenario: Manager clears the access

- **WHEN** a Room manager calls it
- **THEN** every member but the owner loses the room and their keys, the owner keeps the room and their own key, and a repeated
  call answers 200 and changes nothing

#### Scenario: Member below manager

- **WHEN** a member with Read access calls it
- **THEN** only the caller leaves, and the others keep the room and their keys

### Requirement: The owner always keeps the room and its keys

The owner of a private room MUST stay its owner with their file keys through `removeSecurityInfo`, through their access being
set to none by them or a room manager, and through removal of a share of their own.

#### Scenario: Owner's access set to none

- **WHEN** the owner or a room manager sets the owner's access to none
- **THEN** the owner is still listed as owner and misses no key

### Requirement: An administrator outside cannot empty a private room

`removeSecurityInfo` MUST answer 403 to a DocSpace admin who is not a member of the private room, and the members keep their
access and keys. On an ordinary room the same caller still clears the access.

#### Scenario: Non-member admin

- **WHEN** a DocSpace admin outside the private room calls it
- **THEN** the answer is 403 and the member misses no key

### Requirement: Deleting a user deletes their file keys

Deleting a user's personal data SHALL delete all their wrapped file keys.

#### Scenario: User deleted

- **WHEN** a user holding a file key is deleted
- **THEN** none of their file keys remain

### Requirement: Keys and file keys are not backed up

A portal backup MUST NOT contain the personal key pairs, the wrapped file keys, nor the key material of links: their sealed
keys, proof hashes and the wraps of their secrets.

#### Scenario: What a backup leaves out

- **WHEN** the backed-up tables are compared with the schema
- **THEN** every store of key material is on the list of intentionally skipped tables

#### Scenario: Restored link

- **WHEN** a portal with a link of a private item is restored from a backup
- **THEN** the link opens nothing: a visitor's proof is answered as for an invalid link

### Requirement: Room types that can be private

`createRoom` with `private:true` SHALL work for a Custom, an Editing and a Virtual Data Room. A Public room and a Form filling
room, which create an external link of their own, and an AI agent (`POST api/2.0/ai/agents`) with `private:true` MUST be
refused with 400 before anything is saved, audited or sent by webhook. A key set that is empty counts as holding no key.

#### Scenario: Type that creates a link

- **WHEN** a caller with keys creates a Public or a Form filling room with `private:true`
- **THEN** the answer is 400, no room with that title exists, and no audit record or `RoomCreated` webhook is left

#### Scenario: Private AI agent

- **WHEN** a caller with keys creates an AI agent with `private:true`
- **THEN** the answer is 400 and no agent with that title exists

#### Scenario: Keys deleted before creating

- **WHEN** a caller who deleted their only key creates a private room
- **THEN** the answer is 403

### Requirement: Private rooms need editors that can encrypt

`createRoom` with `private:true` MUST answer 403 and `openEditFile` on an encrypted file of a private room 415 while the document
server does not serve its encryption library; `getFilesSettings` reports this in `docServiceEncryptionSupported`.

#### Scenario: Support reported

- **WHEN** `getFilesSettings` is read on a stack that has the support
- **THEN** `docServiceEncryptionSupported` is true

#### Scenario: No support

- **WHEN** the document server does not serve the library
- **THEN** creating a private room answers 403 and opening its encrypted file answers 415

### Requirement: No private room on a connected storage

`createRoomThirdParty` with `private:true` MUST answer 400 with or without keys, because keys of third-party files cannot be
stored. The connection stays free for an ordinary room.

#### Scenario: Refused, connection unused

- **WHEN** a private room is requested on a connected storage
- **THEN** the answer is 400 naming third-party storage, and an ordinary room can then use the same connection

### Requirement: Settings that need the content in the clear

`createRoom` and `updateRoom` MUST answer 400 when a private room would get indexing, a lifetime or a watermark. Turning them off
and renaming stay allowed. A private room is never made from a template (see "A private room cannot be duplicated or made a
template").

#### Scenario: Enabling on update

- **WHEN** `updateRoom` enables indexing, a lifetime or a watermark on a private room
- **THEN** the answer is 400

#### Scenario: Template with indexing

- **WHEN** a private room is requested from a template with indexing
- **THEN** the answer is 400 and no room with that title exists

### Requirement: Inviting requires a key

`setRoomSecurity`, `setSecurityInfo` and `changeFileOwner` on a private room MUST answer 403 when they give a user without a key
access to the room for the first time; the same call succeeds once they hold one. A member who already has access is not
checked: they can leave, be removed or get another role, and a previous owner without a key does not stop `changeFileOwner`.
A guest, who cannot hold a key, is always refused, though accepted in an ordinary room.

#### Scenario: Keyless invitee

- **WHEN** a user without a key is invited, and then invited again after storing one
- **THEN** the first call is 403 and the second succeeds

#### Scenario: Keyless member

- **WHEN** a member deletes their only key, gets another role, and is then removed
- **THEN** both calls succeed

#### Scenario: Keyless previous owner

- **WHEN** an owner who deleted their only key hands the room to a member who holds every file key
- **THEN** `changeFileOwner` succeeds and the room has the new owner

#### Scenario: Group or address without an account

- **WHEN** a group, which an ordinary room accepts, or an e-mail address with no account is invited into a private room
- **THEN** the group is refused with a 4xx answer and nobody joins the room

### Requirement: Links of a private item need key material

`setRoomLink`, `setFileExternalLink`, `setFolderPrimaryExternalLink`, `createFilePrimaryExternalLink` and
`createFolderPrimaryExternalLink` MUST answer 403 for an invitation link on a private item and for an external link without
key material, because whoever enters by it holds no key. An external link with key material follows "External link of a
private item". Revoking a link stays possible.

#### Scenario: Creating a link

- **WHEN** the owner sets an invitation link, or an external link without `linkPublicKey`, `linkPrivateKeyEnc` and `linkProofHash`
- **THEN** the answer is 403 and nothing is stored

#### Scenario: Creating a link with key material

- **WHEN** the owner or a room manager sets an external link with the read access and the three key fields
- **THEN** the link is stored and the answer carries it with `linkPublicKey` and `passwordRequired`

#### Scenario: Revoking

- **WHEN** a room manager revokes an existing link of a private item
- **THEN** the link is revoked

### Requirement: A private room cannot be duplicated or made a template

`duplicateBatchItems` MUST make no copy of a private room, and `createRoomTemplate` from one MUST answer 403.
`createRoomFromTemplate` with `private:true` MUST answer 400 before the operation starts, because a template's files are not
encrypted. The room's `security` reports `Duplicate`, `Copy` and `IndexExport` as false.

#### Scenario: Duplicate

- **WHEN** the owner duplicates a private room
- **THEN** only the original exists, and nothing lands in Rooms

#### Scenario: Template

- **WHEN** the owner creates a template from a private room
- **THEN** the answer is 403

#### Scenario: Private room from a template

- **WHEN** a caller with keys calls `createRoomFromTemplate` with `private:true`
- **THEN** the answer is 400 and no room with that title exists

### Requirement: Content does not cross the border of a private room

Folders and files MUST NOT be moved or copied into or out of a private room, and nothing MUST be copied inside one: `copyBatchItems`
and `moveBatchItems` answer 403, queue no operation and leave the source, the destination and the issued file keys as they were.
Moving within the room stays allowed and keeps the file's keys.

#### Scenario: Refused at the request

- **WHEN** a file or folder is copied or moved from a private room into another private room, an ordinary room or My documents, a
  file from an ordinary room or My documents into a private room, or a file is copied inside one private room
- **THEN** the answer is 403 and no operation is queued

#### Scenario: Copy across the border

- **WHEN** a member copies a file or folder of their documents into the room, or a room folder out of it
- **THEN** the answer is 403

#### Scenario: Move across the border

- **WHEN** a subfolder is moved out, or an open folder is moved in
- **THEN** each folder stays where it was

#### Scenario: Move inside

- **WHEN** a subfolder is moved into another folder of the same room
- **THEN** it arrives

### Requirement: Copy-as across the border is refused

`copyFileAs` MUST answer 403 when the source is in a private room, or the destination is one or a subfolder of one.

#### Scenario: Out and in

- **WHEN** `copyFileAs` copies out of the room, into the room or into its subfolder
- **THEN** the answer is 403

### Requirement: A private room takes encrypted files only

`createFile` in a private room or its subfolder MUST answer 403, and `createUploadSessionInFolder` without `encrypted:true` MUST answer
403 at session creation. An ordinary room keeps accepting open files.

#### Scenario: Open file

- **WHEN** a member creates a file, or opens a session without the flag
- **THEN** the answer is 403

### Requirement: Who may upload into a private room

`createUploadSessionInFolder` in a private room MUST answer 403 to a Read member, a removed member, a user who is not a member and
the portal owner outside a DocSpace admin's private room, and for an archived private room. A refused call opens no session and adds
no file.

#### Scenario: Other refusals

- **WHEN** the caller is anonymous, the folder does not exist or was deleted, or the `fileSize` is negative or the `fileName` empty
- **THEN** the answer is 401, 404 or 400 respectively and no session is opened

#### Scenario: Read member

- **WHEN** a member with Read access opens a session
- **THEN** the answer is 403 and the room holds no new file

### Requirement: An upload session belongs to its opener and its folder

Only the member who opened a session SHALL abort it: anybody else gets 403 (an anonymous caller 401) and leaves it usable. A session
SHALL store the file in the folder it was opened for, whatever folder the route of a later part names.

#### Scenario: Abort by somebody else

- **WHEN** another member aborts an open session
- **THEN** the answer is 403 and the opener can still send into it

#### Scenario: Part sent through another folder

- **WHEN** a part of a session is sent through the route of another room
- **THEN** the file is stored in the session's own folder and the other room stays empty

### Requirement: File names in a private room are generated

`createUploadSessionInFolder` in a private room MUST answer 400 unless the `fileName` is a lowercase UUID with an optional lowercase
extension, since the server sees it in the clear. An ordinary room accepts any name.

#### Scenario: Readable or wrongly cased name

- **WHEN** the name is readable, an uppercase UUID, has an uppercase extension, or has more after the UUID
- **THEN** the answer is 400

#### Scenario: Generated name

- **WHEN** the name is a lowercase UUID with or without an extension
- **THEN** a session is opened

### Requirement: Aborting a session is bound to its folder

`abortUploadSession` MUST answer 404 and keep the session when the session was opened against another folder.

#### Scenario: Another folder

- **WHEN** the session is aborted through a folder it does not belong to
- **THEN** the answer is 404

### Requirement: Unencrypted saves are refused

In a private room the document server's save callback MUST be refused, writing no version, when it lacks the encrypted flag, is a form
submit, or comes from somebody who has no access or lost it. `saveEditingFileFromForm` without the flag MUST answer 403.

#### Scenario: Refused callback

- **WHEN** a save callback lacks the flag, submits a form, or names a non-member or a removed member
- **THEN** the answer carries the error and the refusal, and the file's version is unchanged

#### Scenario: Valid callback

- **WHEN** a member's callback carries the flag
- **THEN** the server goes on to download the file

#### Scenario: Save through the API

- **WHEN** `saveEditingFileFromForm` is called without the flag
- **THEN** the answer is 403 and the version is unchanged

### Requirement: Operations that need open content are refused

`restoreFileVersion` by URL and `getReferenceData` on a file of a private room, `startFillingFile` on an encrypted form, and
`updateFileComment` on an encrypted file MUST answer 403, also to the room's owner. An encrypted form reports
`security.StartFilling` false in Custom and Virtual Data rooms.

#### Scenario: Each of them

- **WHEN** a member calls one of them
- **THEN** the answer is 403

#### Scenario: Owner comments a version

- **WHEN** the owner of a private room calls `updateFileComment` on an encrypted file
- **THEN** the answer is 403 and the comment is unchanged

### Requirement: Encrypted files are offered on the public address

The document address of an encrypted file MUST keep the portal's public host instead of being rewritten for the document server, because
the browser downloads it.

#### Scenario: Compared with an open file

- **WHEN** the editor configuration of an encrypted and of an open file are read
- **THEN** their document addresses have different hosts

### Requirement: An archived private room keeps its protection

Archiving MUST NOT widen access. A DocSpace admin or the Owner who is not a member MUST get 403 on the content, on deleting and on
unarchiving the room, except that a recovery administrator is served the first bytes of its encrypted files; an archived
ordinary room keeps the administrator's rights.

#### Scenario: Non-member administrator

- **WHEN** a non-member DocSpace admin reads the room's file or folder, deletes the room or unarchives it
- **THEN** the answer is 403 and the room still exists

### Requirement: Nothing is copied out of an archived private room

`Copy` MUST be false for everyone in an archived private room. The creator keeps `Read` and `Delete` on the room, and an invited administrator
keeps `Read`.

#### Scenario: Creator and member

- **WHEN** the creator reads the `security` of the room, or a member copies a file or subfolder out
- **THEN** `Copy` is false, and nothing arrives at the destination

### Requirement: The Private rooms section

`getRoomsFolder` SHALL list private rooms only with `searchArea=PrivateRooms`, or `privacyFilter=Private` on the Active area; Active without
that filter leaves them out, and `privacyFilter=NotPrivate` lists the others. The split follows the room's flag, not its type.

#### Scenario: Each listing

- **WHEN** an ordinary and a private room exist
- **THEN** the PrivateRooms area and Active with `Private` hold the private room only, and Active and Active with `NotPrivate` the ordinary one only

### Requirement: The section's own endpoint

`getPrivateRoomsFolder` SHALL return the private rooms the caller belongs to as `folders`, with empty `files` and `current.rootFolderType`
PrivateRooms. `getRootFolders` exposes the section, and `getFolderByFolderId` with its root lists the same rooms.

#### Scenario: Reading the section

- **WHEN** the owner of an ordinary and of a private room calls `getPrivateRoomsFolder`
- **THEN** only the private room is listed and `files` is empty

### Requirement: The section follows the app

While the end-to-end encrypted rooms app (`e2e-rooms`) is off, `getRootFolders` MUST NOT list the section,
`getPrivateRoomsFolder` MUST answer 404, no area or filter of `getRoomsFolder` lists a private room, and `createRoom` with
`private:true` MUST answer 403. Nothing is deleted: once the app is on, the rooms are listed as before.

#### Scenario: App off

- **WHEN** the app is turned off
- **THEN** the root is absent, the endpoint answers 404, and neither the PrivateRooms area nor Active with `privacyFilter=Private` lists the private room

#### Scenario: Creating while off

- **WHEN** a caller with keys creates a room with `private:true` while the app is off
- **THEN** the answer is 403

#### Scenario: App on again

- **WHEN** the app is turned on again
- **THEN** the PrivateRooms area lists the room again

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

### Requirement: Archived private rooms stay in the shared archive

An archived private room SHALL leave the section and be listed in the Archive area.

#### Scenario: Archiving

- **WHEN** a private room is archived
- **THEN** the Archive area lists it and the PrivateRooms area does not

### Requirement: New marks count in the section

New items of a private room SHALL count in the section's `current.new` and not in the Rooms section's.

#### Scenario: New file

- **WHEN** a member gets a new file in a private room
- **THEN** the section's `new` is above zero and that of Rooms is zero

### Requirement: Recent has no private rooms area

`getRecentFolder` with `searchArea=PrivateRooms` MUST answer 400.

#### Scenario: Recent

- **WHEN** it is called with that area
- **THEN** the answer is 400

### Requirement: Room groups of the section

`addRoomGroup` with `searchArea=PrivateRooms` SHALL take private rooms only, and MUST answer 400 for an ordinary room there and for a private room
in a group of the Active area.

#### Scenario: Matching and mismatching rooms

- **WHEN** groups are added with a private room in PrivateRooms, an ordinary room in PrivateRooms, and a private room in Active
- **THEN** the first has one room and the others answer 400

### Requirement: Titles in the audit trail

The audit trail MUST keep the record of a private room's events while naming the room "Private room" and hiding folder titles, for an administrator
outside it as well. Names of users stay. Ordinary rooms keep their titles. Everything else about the audit trail is in `history-and-audit`.

#### Scenario: Created, renamed and moved

- **WHEN** a private room is created and renamed, and a folder in it is created and moved
- **THEN** the events are on record and neither `action` nor `context` holds the old or new title

#### Scenario: Member invited

- **WHEN** a member is invited
- **THEN** the event names the member and not the room

#### Scenario: Quota changed

- **WHEN** a room quota changes for a private room
- **THEN** the event lists "Private room"

### Requirement: Members still read the titles in the history

The history of a private room SHALL keep showing its members the real titles.

#### Scenario: Member reads the history

- **WHEN** a member reads the history of a room with a folder
- **THEN** the folder's title appears

### Requirement: Titles in letters

Invitations and the room letters and pushes of Files MUST name a private room "Private room" and hide its folder titles. An ordinary room keeps its
title. The letters themselves are in `notifications`.

#### Scenario: Invitation and new role

- **WHEN** an invitation or a new-role letter is sent for a private room
- **THEN** the room is named "Private room"

#### Scenario: Room activity

- **WHEN** a room letter of Files is prepared for a private room
- **THEN** neither the room's nor the folder's title is among its tags

### Requirement: Titles in webhooks

A webhook MUST NOT deliver a private room's or its folder's event to the subscription of somebody outside the room, a DocSpace admin included, also when
a member's subscription is examined first.

#### Scenario: Administrator's subscription

- **WHEN** a private room or a folder in it is created, with subscriptions of a member and of a non-member admin
- **THEN** the member's receives the payload and the admin's log stays empty

### Requirement: A missing key has a refusal of its own

A 403 for a missing encryption key MUST carry an `error.type` that no refusal for rights carries, so that a client can tell
the two apart. The message stays "does not have an encryption key".

#### Scenario: Two refusals compared

- **WHEN** an owner invites a user without a key, and a Viewer of the room invites a user with a key
- **THEN** both answers are 403 and their `error.type` values differ

### Requirement: A refused key check stores nothing

Every key check of a `setRoomSecurity`, `setSecurityInfo` or `changeFileOwner` request on a private room MUST run before its
first write. When one named user is refused, no access of the request is stored, and no socket event, letter, webhook or
audit record is sent for it.

#### Scenario: Mixed list

- **WHEN** one request invites a user with a key and, after them, a user without one
- **THEN** the answer is 403 and neither of them is a member of the room

### Requirement: Groups are not invited to a private room

`setRoomSecurity` and `setSecurityInfo` MUST refuse a group on a private room with 403, whatever keys its people hold, because
file keys are issued per user. The refusal is not the one for a missing key.

#### Scenario: Group invited

- **WHEN** the owner invites a group whose every member holds a key
- **THEN** the answer is 403, its `error.type` is not that of a missing key, and the group is not a member

### Requirement: Who receives the keys of a file

`getEncryptionAccess` SHALL list the public keys of the users with access to the file, and the room's owner always, also
after an owner change. The file's creator is listed only while they are a member of the room. Groups are not listed.

#### Scenario: New owner

- **WHEN** the room is handed to a new owner and `getEncryptionAccess` is read for a file of it
- **THEN** the new owner's public key is in the answer

#### Scenario: Creator left

- **WHEN** the member who uploaded a file is removed from the room
- **THEN** their public key is not in the answer

### Requirement: Private entries answer as missing while the app is off

While the `e2e-rooms` app is off, a private room, its folders and its files MUST answer 404 to every caller, members included,
on `getRoomInfo`, `getFolderByFolderId`, `getFileInfo` and `openEditFile`. The caller's own key operations
(`privacyroom/keys`) stay open.

#### Scenario: Member reads while off

- **WHEN** a member reads the room, a folder and a file of it while the app is off
- **THEN** each answer is 404, and reading their own keys succeeds

### Requirement: Form sections hold no private room

`getRoomsFolder` with `searchArea=Forms` or `searchArea=FormTemplates` MUST NOT list a private room, also a Form filling room
saved as private before such rooms were refused.

#### Scenario: Private form room left from before

- **WHEN** a private Form filling room exists and the Forms area is listed
- **THEN** the room is not in the answer

### Requirement: Private rooms are not favourites

`addFavorites` MUST skip a private room and a folder inside one, and still answer `true`. `getFavoritesFolder` MUST NOT list
them, also when they were marked before this rule. Encrypted files are not added either.

#### Scenario: Marking a private room

- **WHEN** a member adds a private room and one of its folders to Favorites
- **THEN** the answer is `true` and `getFavoritesFolder` lists neither

### Requirement: An encrypted file offers no actions that need its content

The `security` of an encrypted file MUST report `Rename`, `ReadHistory`, `EditHistory`, `Lock`, `CopyLink`, `CustomFilter` and
`SubmitToFormGallery` as false for every caller, the room's owner included.

#### Scenario: Owner reads the file

- **WHEN** the owner of a private room calls `getFileInfo` on an encrypted file
- **THEN** each of those flags is false

### Requirement: Private rooms have no AI

The `security` of a private room MUST report `UseAi` as false, and the editor configuration of an encrypted file returned by
`openEditFile` MUST have `editorConfig.customization.ai.disabled` set to true, whatever the portal's AI setting.

#### Scenario: AI on for the portal

- **WHEN** AI is on for the portal and the owner reads the private room and opens an encrypted file of it
- **THEN** `security.UseAi` is false and `ai.disabled` is true

### Requirement: Disabling a user deletes their file keys

Disabling a user SHALL delete all their wrapped file keys and record the revocation in the audit trail, in the
background once the event of the disabling reaches the Files worker, whatever its way (an LDAP synchronization too). `updateMember`,
`updateUserStatus` and `deleteProfile` also try it before they answer. Their key pair and their memberships stay; once re-enabled, they get file keys only when a member issues them
again.

#### Scenario: Member disabled and re-enabled

- **WHEN** a member holding file keys is disabled and then re-enabled
- **THEN** `getRoomMissingFileKeys` names them for every encrypted file of the room, and a revocation record exists

#### Scenario: Disabled by the directory

- **WHEN** an LDAP synchronization disables a member holding file keys
- **THEN** their file keys are deleted and a revocation record exists, without a request to the API

### Requirement: The owner of a private room cannot be disabled

`updateMember`, `updateUserStatus` and `deleteProfile` MUST answer 403 for a user who owns a private room, with `error.type`
`ASC.Files.Core.Helpers.PrivateRoomOwnershipException`, and change no account of the request, until the room has another
owner. An LDAP synchronization still disables such a user; a member DocSpace admin hands the room over then.

#### Scenario: Owner disabled

- **WHEN** the Owner disables the owner of a private room, and again after `changeFileOwner` gave the room to a member
- **THEN** the first call is 403 and the user stays active, and the second disables them

### Requirement: A member DocSpace admin may hand a private room over

`changeFileOwner` on a private room SHALL be allowed to its owner and to a DocSpace admin who is a member of the room, whatever
their role there. A DocSpace admin or the Owner who is not a member MUST get 403. The new owner must still hold every file key.

#### Scenario: Member administrator

- **WHEN** a DocSpace admin invited to a private room as a viewer gives it to a member who holds its file keys
- **THEN** the room has the new owner

#### Scenario: Administrator outside

- **WHEN** a DocSpace admin who is not a member calls `changeFileOwner` for a private room
- **THEN** the answer is 403 and the owner is unchanged

### Requirement: A user made a guest leaves the private rooms

`startUserTypeUpdate` to `Guest` SHALL give the user's own private rooms to the recipient, take the user out of every
private room, delete their file keys with a revocation record and delete their key pair with a key deletion record; a
later type change restores none of it. If the recipient lacks an encryption key or a key of an encrypted file of such a room, the call MUST answer
403 with the `error.type` of the ownership refusal before anything changes.

#### Scenario: Owner of an archived private room

- **WHEN** the owner of an archived private room is made a guest
- **THEN** the call answers 403 before anything changes

#### Scenario: Member made a guest

- **WHEN** a member of a private room holding file keys is made a guest, and later a user again
- **THEN** they are no member of the room, hold no file key and no key pair, the audit trail holds a key deletion
  record for each of their keys, and inviting them back is refused

#### Scenario: Guest made before this requirement

- **WHEN** the data migration of this change runs on a portal with a guest who is still a member of a private room
- **THEN** the guest is no member of the room and holds no file key and no key pair, and no audit record is written

#### Scenario: Owner made a guest

- **WHEN** the owner of a private room is made a guest and the recipient holds the keys of its files
- **THEN** the room has the recipient as its owner and the previous owner is no member

#### Scenario: Recipient cannot take the room

- **WHEN** the recipient lacks the key of an encrypted file of a private room the user owns
- **THEN** the answer is 403 and the user, the room and the keys are unchanged

### Requirement: Making a member a guest through updateMember leaves the private rooms

`updateMember` with `isUser` true SHALL take the user out of every private room and delete their file keys, link secret
wraps and key pair, as the type change to `Guest` does. If the user owns a private room, the call MUST answer 403 before
anything changes: only the type change hands such a room over.

#### Scenario: Member made a guest through updateMember

- **WHEN** a member of a private room holding file keys is made a guest through `updateMember`
- **THEN** they are no member of the room and hold no file key and no key pair

#### Scenario: Owner made a guest through updateMember

- **WHEN** the owner of a private room is made a guest through `updateMember`
- **THEN** the answer is 403, and they stay a user who owns the room and keeps their keys

### Requirement: External link of a private item

An external link on a private room, or on a folder or file of one, SHALL be stored with `linkPublicKey`, `linkPrivateKeyEnc`
and `linkProofHash`, within the limits, the audience rules and the managing roles `shared-links` gives a room of the same
type. Its access MUST be read; any other access and `denyDownload:true` MUST be refused with 403, storing nothing.

#### Scenario: Limits of the room type

- **WHEN** a private Custom room already has five additional links and another is requested
- **THEN** the answer is 403, as for an ordinary Custom room

#### Scenario: Private Virtual Data Room

- **WHEN** a link is set on a file of a private Virtual Data Room with access for anyone with the link
- **THEN** the link is for DocSpace users only, as in an ordinary Virtual Data Room

#### Scenario: Another access

- **WHEN** the link is requested with the editing, review, comment or form filling access
- **THEN** the answer is 403 and nothing is stored

#### Scenario: Deny-download

- **WHEN** the link is requested with `denyDownload:true`
- **THEN** the answer is 403 and nothing is stored

#### Scenario: Content creator

- **WHEN** a Content creator of the private room sets a link on a file they created
- **THEN** the answer is 403

### Requirement: Links of an item of a private room belong to those who manage the room's links

The links of a folder or a file of a private room SHALL be set, revoked and listed by whoever manages the links of the
room (its owner and room managers), since nobody manages the access of such an item itself. Sharing the item with a user
or a group MUST stay refused with 403, also when the request carries a link as well.

#### Scenario: Sharing an item of a private room with a member

- **WHEN** the room owner shares a file or a folder of a private room with a user
- **THEN** the answer is 403 and nothing is stored

#### Scenario: Revoking a link of an item

- **WHEN** the room owner revokes a link of a file or a folder of a private room, and a Content creator revokes another
- **THEN** the owner's revocation removes the link, and the Content creator's is refused with 403, leaving the link

#### Scenario: Links of an item listed to those who manage the room's links

- **WHEN** the room owner, a reader and a Content creator of a private room list the links of a file or a folder that
  has a link
- **THEN** the owner gets the link, and the reader and the Content creator get an empty list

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

### Requirement: Deleting an item deletes the key material of its links

Deleting a file, a folder or a private room for good SHALL delete the key material and the wraps of the secrets of the
links of every file and folder it removes, the room itself included, together with their share records.

#### Scenario: File deleted

- **WHEN** a file of a private room that has a link is deleted for good
- **THEN** the store holds no material of that link, and its id is free for a new link

#### Scenario: Folder deleted

- **WHEN** a folder of a private room that has a link, and holds a file that has another, is deleted for good
- **THEN** the store holds no material of either link

#### Scenario: Room deleted

- **WHEN** a private room that has a link, and holds a file that has another, is deleted
- **THEN** the store holds no material of either link

### Requirement: Key material of a link has fixed sizes

`linkPublicKey` and `linkProofHash` SHALL each be canonical base64 of exactly 32 bytes; `linkPrivateKeyEnc` SHALL be a
non-empty string of at most 4096 characters. An empty, malformed or oversized value, or one left out while another
of the three is sent, MUST be refused with 400, storing nothing. A new link with none of them gets 403.

#### Scenario: Public key of another length

- **WHEN** `linkPublicKey` decodes to 31 or to 33 bytes
- **THEN** the answer is 400

#### Scenario: Public key that is not base64

- **WHEN** `linkPublicKey` is not valid base64
- **THEN** the answer is 400

#### Scenario: Value padded with white space

- **WHEN** `linkPublicKey` or `linkProofHash` is base64 of 32 bytes with spaces before or after it
- **THEN** the answer is 400

#### Scenario: Empty sealed key

- **WHEN** `linkPrivateKeyEnc` is empty
- **THEN** the answer is 400

#### Scenario: Sealed key at and over the limit

- **WHEN** `linkPrivateKeyEnc` holds 4096 characters, and then 4097
- **THEN** the first is stored and the second answers 400

#### Scenario: Proof hash of another length

- **WHEN** `linkProofHash` decodes to 31 or to 33 bytes, or is empty
- **THEN** the answer is 400

### Requirement: A link of a private item without a password is limited

A link of a private item SHALL carry `passwordRequired:true`, unless it is a link to one file with an expiration date. A
request that breaks the rule, at creation or at a change, MUST be refused with 403. The password MUST NOT reach the server: a
request carrying `password` for such a link MUST be refused with 400.

#### Scenario: File link with an expiration date

- **WHEN** a link to one file with an expiration date and `passwordRequired:false` is set
- **THEN** it is stored

#### Scenario: Outside the rule

- **WHEN** a link with `passwordRequired:false` is set on a folder or a room, or on a file without an expiration date
- **THEN** the answer is 403

#### Scenario: Expiration removed later

- **WHEN** the expiration date of a file link with `passwordRequired:false` is removed
- **THEN** the answer is 403 and the link keeps its date

#### Scenario: Password sent

- **WHEN** the request of a link of a private item carries `password`
- **THEN** the answer is 400 and nothing is stored

### Requirement: A link of a private item is served against its proof

`applyExternalSharePassword` called with `proof` SHALL open the link session and answer `linkPrivateKeyEnc` only when
SHA-256 of the 32 bytes it encodes equals `linkProofHash`. Without that session
`getExternalShareData`, `getEncryptionAccess` and the file content MUST answer as for a link that requires a password,
except to a signed-in member reading a link of the room itself, and `getExternalShareData` SHALL mark the link as private. Wrong proofs SHALL be blocked as wrong passwords.

#### Scenario: Valid proof

- **WHEN** a visitor sends the proof of a link that is neither revoked nor expired
- **THEN** the answer carries `linkPrivateKeyEnc`, and the files the link covers are served as stored, without conversion

#### Scenario: Missing or wrong proof

- **WHEN** a request names the link without a proof, or with a wrong one
- **THEN** the answer carries no sealed key, no wrap and no content

#### Scenario: Visitor's page reads the link before the proof

- **WHEN** `getExternalShareData` is called for a link of a private item without a link session
- **THEN** the status is RequiredPassword, and the answer marks the link as private and carries `passwordRequired`

#### Scenario: Proof sent as the base64 text

- **WHEN** a visitor sends a proof whose base64 text, not the 32 bytes it encodes, hashes to `linkProofHash`
- **THEN** the proof is wrong and no session opens

#### Scenario: Too many wrong proofs

- **WHEN** wrong proofs for one link keep coming from one address
- **THEN** the answer is 403 until the block expires, as for wrong passwords

#### Scenario: Link for DocSpace users only

- **WHEN** a visitor who is not signed in sends a valid proof for a link of a private Virtual Data Room
- **THEN** authentication as a DocSpace user is required first

### Requirement: What a private item holds waits for the proof

While `getExternalShareData` answers RequiredPassword for a link of a private item to a caller who is not a member of
the room, the answer MUST carry none of `id`, `title`, `type`, `isRoom`, `entityId`, `entityTitle` and `entityType`, so
that a bare token cannot probe the ids inside the room. A member SHALL keep them, and so SHALL the link session that the
proof opens.

#### Scenario: Before the proof

- **WHEN** an anonymous visitor or a signed-in non-member reads a room link with `folderId` or `fileId`, or a file link,
  without a link session
- **THEN** the status is RequiredPassword and those fields are empty

#### Scenario: A member before the proof

- **WHEN** a member of the room reads a link of a file or a folder inside it without a link session
- **THEN** the status is RequiredPassword, `isRoomMember` is true, and `id` and `type` name the item

#### Scenario: After the proof

- **WHEN** the visitor reads the link again with the session of a valid proof
- **THEN** the status is Ok and the fields are there

### Requirement: Wraps for a link are served to its visitor

In a link session of a visitor who is not a member, signed in or not, `getEncryptionAccess` SHALL answer, for a file the
link covers, the wrap made for the link and the public keys of the room's members, among them the member who made the
wrap, and 403 for other files; a member's call keeps its answer. A covered file without a wrap SHALL get the link's entry with no wrap, so that the visitor's page can
say it is not ready yet.

#### Scenario: File with a wrap

- **WHEN** a visitor in a link session asks for the keys of a file the link covers
- **THEN** the answer carries the wrap made for the link and the public keys of the members, the author of the wrap among
  them, and no member's private material

#### Scenario: File without a wrap

- **WHEN** a visitor asks for a covered file before any member wrapped its key for the link
- **THEN** the answer holds the link's entry with no wrap

#### Scenario: File outside the link

- **WHEN** the visitor asks for a file of another folder of the room
- **THEN** the answer is 403

#### Scenario: Anonymous caller without a link session

- **WHEN** a caller who is not signed in and has opened no link asks for the keys of a file of a private room
- **THEN** the answer is 403, not 401, since the call is open without signing in, and it carries no key

### Requirement: A visitor of a link reads only

A visitor of a link of a private item SHALL get the read right on the items the link covers and no other: no upload, delete,
move, copy into the room, rename, sharing or members. `openEditFile` SHALL answer the view mode, and a save callback for
such a session MUST be refused as an unencrypted save is.

#### Scenario: Opening a document

- **WHEN** a visitor of a link opens an encrypted document, also asking for the edit mode
- **THEN** the configuration is for viewing and keeps the public document address

#### Scenario: Upload through a link

- **WHEN** a visitor of a link starts an upload into the folder the link covers
- **THEN** the answer is 403 for a signed-in visitor who is not a member, and 401 for a visitor who has not signed in,
  as for every operation that changes data and is not open without signing in

#### Scenario: Signed-in visitor without the session

- **WHEN** a signed-in visitor who is not a member opens a covered file without the cookie of the link session
- **THEN** the answer is 403

### Requirement: The address of a link of a private item carries no secret

The server SHALL build `shareLink` of a link of a private item, and its short address, without a fragment. It SHALL NOT
shorten, store or pass to an external shortener an address a caller sends. The short address MUST redirect to the stored
address with no fragment, so that the browser keeps the secret the creator's page appended after `#`. An unknown short
address MUST redirect to the portal root with an empty fragment, so that the browser drops it.

#### Scenario: Link with key material created

- **WHEN** a manager sets a link with key material on a private file
- **THEN** `shareLink` in the answer and in `getFileLinks` has no `#`, and the stored short address holds that same address

#### Scenario: Short address opened

- **WHEN** a visitor requests the short address of such a link
- **THEN** the answer redirects to the stored address of the visitor's page, and its `Location` has no fragment

#### Scenario: Unknown short address

- **WHEN** a request names a short address that `short_links` does not hold, such as a mistyped or cut one
- **THEN** the answer redirects to the portal root with `Location` ending in `/#`, and the secret appended by the sender
  does not reach the portal's page

### Requirement: A link of a private item opens the visitor's page

`shareLink` of a link of a private item SHALL be the address of the visitor's page, `share/private?key=<key>` for a room
or a file and `share/private?key=<key>&folder=<id>` for a folder, whatever the file type; the address of an ordinary
link, its download address and the editor page MUST NOT be used for it. Ordinary links keep their addresses.

#### Scenario: Link of a document

- **WHEN** a manager sets a link with key material on an encrypted docx
- **THEN** `shareLink` is `share/private?key=<key>`, and the short address redirects there, not to the editor

#### Scenario: Link of a folder

- **WHEN** a manager sets a link with key material on a folder of a private room
- **THEN** `shareLink` is `share/private?key=<key>&folder=<id>` with the folder's id

#### Scenario: Ordinary link

- **WHEN** a link is set on an item outside private rooms
- **THEN** its `shareLink` is the address it had before this change

### Requirement: Managers see how many links a private item has

An item of a private room SHALL report the number of its working external links (`externalLinksCount`) to the room owner
and the room managers, and none to other members; a revoked or expired link is not counted. The link settings of such an item keep reporting no
limit outside the link-setting path.

#### Scenario: Item with two links

- **WHEN** a room manager reads a file of a private room that has two working links and one revoked
- **THEN** the file reports two links

#### Scenario: Reader of the room

- **WHEN** a reader of the room reads the same file
- **THEN** the file reports no link count

### Requirement: The page of a link visitor admits no third-party script

The page that opens a link of a private item SHALL be served with a Content-Security-Policy whose script and connect sources
are only the portal, its storage and its Document Server. The domains of the CSP settings, plugins, support chat and tag
manager MUST NOT be in it. Every other page SHALL keep the portal's policy. `GET security/csp`
SHALL return that value as `privateLinkHeader` beside `header`, and the proxy SHALL serve the page with it.

#### Scenario: Portal with extra domains

- **WHEN** the portal's CSP settings list a domain and `GET security/csp` is read
- **THEN** `privateLinkHeader` does not list the domain, while `header`, the policy of every other page, lists it

#### Scenario: The page itself

- **WHEN** the portal's CSP settings list a domain and a visitor loads `share/private` through the proxy
- **THEN** the page's policy does not list the domain, while another page of the portal lists it

### Requirement: The secret of a link is wrapped for those who manage links

The link operations SHALL accept `linkSecretWraps` for the room owner and room managers only, store them, and answer a wrap
only to the user it was made for. The wraps of a user who stops managing links SHALL be deleted; the links stay.
`getRoomLinks` SHALL name the managers who have no wrap of a link's secret.

#### Scenario: Wrap read by its manager

- **WHEN** a room manager reads the links of the room
- **THEN** each link carries the wrap of its secret made for that manager and no other user's wrap

#### Scenario: Wrap for somebody who does not manage links

- **WHEN** `linkSecretWraps` names an Editor of the room or a non-member
- **THEN** the answer is 400 and nothing is stored

#### Scenario: Manager loses the role

- **WHEN** a room manager is removed from the room or given a lower role
- **THEN** the wraps made for that user are deleted and the links of the room keep working

#### Scenario: New manager

- **WHEN** a member becomes a room manager
- **THEN** `getRoomLinks` names that member among the managers without a wrap until another manager adds one

### Requirement: Replacing the password of a link of a private item

A user who manages links SHALL replace `linkPrivateKeyEnc` and `linkProofHash` of a link, with `passwordRequired`. The link
keeps its id, `linkPublicKey` and its wraps, and the earlier proof MUST be refused from then on. A request that changes
`linkPublicKey` MUST be refused with 400.

#### Scenario: Password replaced

- **WHEN** a manager sends a new sealed key and proof hash for a link
- **THEN** the earlier proof is answered as a wrong one and the new one opens the link session

#### Scenario: Public key in the same request

- **WHEN** the request carries another `linkPublicKey`
- **THEN** the answer is 400 and nothing changes

### Requirement: Revoking a link deletes its key material

Revoking a link of a private item SHALL delete its `linkPrivateKeyEnc`, `linkProofHash`, the wraps made for it and the
wraps of its secret, and end the sessions opened with it. A wrap stored under the `id` of the recovery key stays.

#### Scenario: Link revoked

- **WHEN** a room manager revokes a link and a visitor of it asks for a file key
- **THEN** the store holds no material of the link and the visitor is answered as for an invalid link

### Requirement: The portal switches external links of private rooms

A portal setting, on by default, SHALL allow external links of private items; only the portal owner and DocSpace admins
SHALL change it (`PUT files/settings/external/private`), and `getFilesSettings` SHALL report it as `privateRoomLinks`. While it is off, setting such a link MUST answer 403 and an existing
one MUST be served as an invalid link; nothing is deleted.

#### Scenario: Setting off

- **WHEN** the setting is off and a room manager sets a link on a private item
- **THEN** the answer is 403

#### Scenario: Changed by somebody else

- **WHEN** a room manager who is not a DocSpace admin changes the setting
- **THEN** the answer is 403

#### Scenario: Setting on again

- **WHEN** the setting is turned on again
- **THEN** the links stored before are served as they were

### Requirement: Links of private items follow the app

While the end-to-end encrypted rooms app (`e2e-rooms`) is off, setting an external link on a private item MUST answer 403
and a link the item holds MUST be served as an invalid link. The links SHALL NOT be deleted and SHALL work again when the app
is turned on.

#### Scenario: App off and on

- **WHEN** the app is turned off and a visitor sends a valid proof, and then the app is turned on
- **THEN** the first answer is as for an invalid link and the link is served after

### Requirement: No link in a private Virtual Data Room that restricts downloading

While the room-wide restriction on downloading and copying is on in a private Virtual Data Room, setting an external link on
an item of the room MUST answer 403, and a link the room holds MUST be served as an invalid link. The links SHALL NOT be
deleted and SHALL work again when the restriction is turned off.

#### Scenario: Link requested with the restriction on

- **WHEN** a room manager sets a link on a file of such a room
- **THEN** the answer is 403

#### Scenario: Restriction turned on and off

- **WHEN** the restriction is turned on in a room that holds a link, and then off
- **THEN** the link is served as invalid while it is on and is served again after

### Requirement: Links of an archived private room are not served

Setting an external link on an archived private room, or on an item of one, MUST answer 403, and a link the room held MUST be
served as an invalid link while it is archived. The links SHALL NOT be deleted and SHALL work again when the room is
restored.

#### Scenario: Visitor of a link of an archived room

- **WHEN** a visitor sends a valid proof for a link of a room that has since been archived
- **THEN** the answer is as for an invalid link

#### Scenario: Room restored

- **WHEN** the room is restored
- **THEN** the link is served again

### Requirement: Links of private items are audited

Creating, changing, revoking and opening a link of a private item SHALL be recorded in the audit trail, the room named as
"Titles in the audit trail" states. An opening (`PrivateLinkOpened`) is recorded once per link session, not per file read.

#### Scenario: Created and opened

- **WHEN** a manager creates a link and a visitor opens it with a valid proof
- **THEN** both events are on record and neither names the room by its title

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

### Requirement: Creating the recovery key is announced

After the recovery key is stored, the portal's clients SHALL get the socket event `s:change-recovery-key` with the key's
`id` and `state`, and without `publicKey`: a client reads the key from `getFilesSettings`. While the socket service does
not answer, the creation still answers 201 and no event arrives. A refused creation sends no event. Every client that
listens to the portal's events gets it, a visitor of a link included; the event carries no public key.

#### Scenario: Key created

- **WHEN** the portal owner creates the recovery key while a member's client listens to the portal's events
- **THEN** the client gets `s:change-recovery-key` with the `id` of the creation answer and `state` `active`

#### Scenario: Refused creation

- **WHEN** a DocSpace admin who is not a recovery administrator calls `POST privacyroom/recoveryKey`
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

### Requirement: File keys of several files are written in one call

`PUT files/access` SHALL take a list of `{ fileId, keys }` and check and handle each item as `setEncryptionInfo` handles
that file, besides the limit of 500 keys of an item and the `error` 500 of a store failure. It answers 200 with one item
per file in the order sent. An item the single call would refuse MUST carry `error` with the `statusCode` and `message`
of that refusal, store nothing for its file and leave the other items as they are.

#### Scenario: A later key of an item fails

- **WHEN** the store keeps the key of one recipient of an item and fails on that of the next
- **THEN** the item carries `error` 500, and `getFileHistory` names the first recipient

#### Scenario: Files of two rooms

- **WHEN** a member of two private rooms sends keys for a file of each
- **THEN** the answer is 200 with two items without `error`, and each recipient reads their file key

#### Scenario: One file refused

- **WHEN** the list names a file the caller may issue keys for and a file of a room where the caller is a Read member
- **THEN** the second item carries `error` with `statusCode` 403, and the keys of the first file are stored

#### Scenario: Call on a link of one of the rooms

- **WHEN** a member of a room sends, with the key of an external link of another room, a file of the linked room and one of
  their own room, where they are a Content creator
- **THEN** the first item carries `error` with `statusCode` 403, and the keys of the second file are stored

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

`PUT files/access` SHALL accept from 0 to 200 items, each with a numeric `fileId` named once, and at most 10,000 entries of
`keys` in all of them. More of either, a `fileId` named twice, one that is not a number, an item that is null, or an empty
body MUST answer 400 for the whole call, storing nothing. An empty list answers 200 with an empty list.

#### Scenario: Entries of the whole call

- **WHEN** the items hold 10,000 entries of `keys` together, and then 10,001
- **THEN** the first answer is 200, and the second is 400 with no key stored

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
replacement sends no event and records nothing but a wrong password.

#### Scenario: Key replaced

- **WHEN** the portal owner replaces the key while a member's client listens to the portal's events
- **THEN** the client gets `s:change-recovery-key` with the new `id` and `state` `active`
- **AND** `getLastAuditEvents` holds one `RecoveryKeyReplaced` event that names the owner, both ids and the
  mark of the former key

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
`statusCode` 400 and store nothing for its file; the other items are handled as they are. An item with no entry, for a
file the caller may issue keys for, is answered without `error` and stores nothing. `setEncryptionInfo` keeps its own handling of `keys`.

#### Scenario: At and over the limit

- **WHEN** one item holds 500 entries and another item of the same call 501
- **THEN** the first item is answered without `error`, and the second carries `error` with `statusCode` 400 and no key
  of it is stored

#### Scenario: Item without entries

- **WHEN** an item for a file the caller may issue keys for holds an empty `keys`, or no `keys`
- **THEN** the item is answered with empty lists and without `error`

### Requirement: A batch item that fails outside its checks carries error 500

When the store fails while `PUT files/access` handles an item, that item SHALL carry `error` with `statusCode` 500 and
a message without detail, and the call MUST go on with the other items and answer 200. An item's `error` 403 means that
the caller may not issue keys for that file, never that the store failed.

#### Scenario: Store fails for one file

- **WHEN** the store fails while the keys of the second of three files are written
- **THEN** the answer is 200, the second item carries `error` with `statusCode` 500, and the keys of the first and the
  third file are stored

#### Scenario: Lock of the recovery key not taken

- **WHEN** the lock of the recovery key cannot be taken for the first item that holds a wrap for the key
- **THEN** that item and each later one with such a wrap carry `error` with `statusCode` 500, and the call waits for the
  lock once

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

On a self-hosted installation deleting a user's personal data SHALL delete their pin record, after the rest of that
data; when the store refuses it, the failure is logged and the deletion of the personal data goes on. On any other
installation the deletion of a user reads and writes no pin record.

#### Scenario: User deleted

- **WHEN** a user who stored a pin record is deleted
- **THEN** the store holds no pin record of that user

#### Scenario: User deleted on SaaS

- **WHEN** a user of a SaaS portal is deleted while the settings store holds a pin record row of that user
- **THEN** the deletion finishes and that row is still there, unchanged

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

### Requirement: A stored change of the recovery key is recorded whatever follows

Once a call that changes the recovery key, its state, its list of administrators or the time of its check, or that stores
or deletes wraps for it, has stored its change, it SHALL record its audit event and send its socket event. A failed release
of the lock afterwards SHALL NOT change its answer. Two gaps stay: a process that stops in between records nothing, and an
event the audit trail does not take is only logged. A failure before the change records nothing.

#### Scenario: Lock not released after the save

- **WHEN** the new key of a replacement is saved and the release of the lock fails
- **THEN** the call answers 200 with the new `id`, and `RecoveryKeyReplaced` is recorded once

#### Scenario: Failure before the save

- **WHEN** the save of the new key fails
- **THEN** no audit event is recorded and no socket event is sent

### Requirement: A recipient is named once in a file key write

`keys` of `setEncryptionInfo` SHALL name each `userId` at most once. A request that names a recipient twice, a user, a
link or the recovery key, MUST be refused with 400, storing nothing for any recipient; in `PUT files/access` the item
of that file carries `error` with `statusCode` 400 and the other items are handled as they are. An entry of `keys` that
is null MUST answer 400 for the whole call on both routes.

#### Scenario: Member named twice

- **WHEN** a member sends two entries with the `userId` of the same member and one for another member
- **THEN** the answer is 400 and neither member has a file key for the file

#### Scenario: In a batch

- **WHEN** one item of `PUT files/access` names a recipient twice and another item is valid
- **THEN** the first item carries `error` with `statusCode` 400 and the keys of the second file are stored

#### Scenario: An entry that is null

- **WHEN** `keys` of a file holds a valid entry and null, in the call for one file and in an item of `PUT files/access`
- **THEN** both answers are 400 and no key is stored

### Requirement: Replacing the stored file key of another recipient

`setEncryptionInfo` SHALL replace a file key stored for another user or link only when the caller may change the
access of the room, or when the stored `publicKeyId` is no key pair the recipient holds now (for a link, its own id);
an unreadable key set holds every id. Otherwise the entry MUST NOT be stored: the key stays and the recipient is
returned in `refusedUserIds`; the other entries are handled. A caller's own key is always replaced.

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

#### Scenario: New pair while the call runs

- **WHEN** a Content creator's `PUT files/access` is storing its first file, and a member named in the next one gets a new
  key pair and a key of that file made for it
- **THEN** that item names the member in `refusedUserIds`, and the key made for the new pair stays

#### Scenario: Room owner and a new pair while the call runs

- **WHEN** the owner of the room runs such a call, and the member held a key of the next file for a former pair, or none
- **THEN** that item names the member in `refusedUserIds`, and the key made for the new pair stays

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

### Requirement: The owner and the recovery administrators keep the list

On a self-hosted installation `PUT privacyroom/recoveryKey/admins` SHALL store `userIds` as the whole list of recovery
administrators and answer 200 with `ownerId` and the stored `userIds`. Anybody but the owner and a recovery administrator gets 403, anonymous 401. Every id MUST be an active DocSpace admin, else the call answers 400 and the list stays. The portal owner is always a recovery administrator and is not stored, so no list removes them.

#### Scenario: Owner sets the list

- **WHEN** the portal owner sends the ids of two active DocSpace admins
- **THEN** the answer is 200 with `ownerId` and both ids, and `GET privacyroom/recoveryKey/admins` answers the same

#### Scenario: Somebody who is no DocSpace admin

- **WHEN** the list holds the id of a user, of a guest, of a product administrator of the documents alone, of a disabled DocSpace admin or of nobody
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

#### Scenario: Administrator taken off the list while their call waits

- **WHEN** a listed recovery administrator sends a list while the portal owner's list without them is being stored
- **THEN** their answer is 403 and the owner's list stays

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

#### Scenario: New portal owner while the call waits

- **WHEN** a user named in `userIds` becomes the portal owner while the call waits for another change of the list
- **THEN** the answer is 200 with that user as `ownerId` and not in `userIds`, and the stored list does not hold their id

#### Scenario: Not a GUID, or no list

- **WHEN** an entry of `userIds` is not a GUID, or the body has no `userIds`
- **THEN** the answer is 400

#### Scenario: Five ids as sent

- **WHEN** `userIds` holds 5 ids of which one is the portal owner's, and then 5 of which one is named twice
- **THEN** each answer is 200 with the 4 others

#### Scenario: Longer list stored earlier

- **WHEN** the settings of the portal hold a list of 5 active DocSpace admins, and the portal owner reads the list,
  sends the same 5 ids, and then 4 of them
- **THEN** the read names all 5, each of whom is served by the recovery routes, the first `PUT` answers 400, and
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
left out of `GET privacyroom/recoveryKey/admins` from the next call on. Calls that change data read the owner and the role
from the store. The stored list drops the id in the background, or when it is next read; a promotion does not bring it back.

#### Scenario: Role still in the cache

- **WHEN** the store no longer has a listed user as a DocSpace admin, or the caller as the portal owner, while the cache of
  the process still does, and they create the key, set the list, add a member or assign an owner
- **THEN** the answer is 403 and nothing is changed

#### Scenario: Demoted

- **WHEN** a listed DocSpace admin is made a room admin and then calls `GET privacyroom/recoveryKey/users/{userId}/rooms`
- **THEN** the answer is 403, and the portal owner's `GET privacyroom/recoveryKey/admins` no longer names them

#### Scenario: Role lost without an event

- **WHEN** the store no longer has a listed user as a DocSpace admin, no event names them and nobody reads the list
- **THEN** a background pass, one a minute by default, takes their id off the stored list, and the role given back after
  that brings no standing back

#### Scenario: Demoted, still an administrator of the documents

- **WHEN** a listed DocSpace admin who is also a product administrator of the documents is made a room admin and keeps that role
- **THEN** their recovery calls answer 403, and the stored list does not hold their id once the background removal has run

#### Scenario: Disabled

- **WHEN** a listed DocSpace admin is disabled and enabled again
- **THEN** `GET privacyroom/recoveryKey/admins` does not name them, and their recovery calls answer 403

#### Scenario: Deleted

- **WHEN** a listed DocSpace admin is disabled and deleted
- **THEN** the stored list does not hold their id

#### Scenario: Promoted again

- **WHEN** a listed DocSpace admin is made a room admin, the background removal has run, and the user is made a DocSpace admin again without the list being read in between
- **THEN** `GET privacyroom/recoveryKey/admins` does not name them and their recovery calls answer 403, until a list that holds their id is saved

#### Scenario: Demoted or disabled while being listed

- **WHEN** a DocSpace admin is made a room admin, or disabled, while the call that puts them on the list is being stored
- **THEN** the stored list does not hold their id once the call has answered and the background removal has run

### Requirement: Changing the list of recovery administrators is recorded and announced

A `PUT privacyroom/recoveryKey/admins` that changes the list SHALL record the audit event `RecoveryKeyAdminsChanged`
with the caller, the ids of the new list and the removed ids, and send `s:change-recovery-key-admins` without a
payload to the portal owner and to each user of the former or the new list. While the socket service does not
answer, the call still answers 200. A refused call and one that changes nothing send nothing, and record nothing but a
wrong password.

#### Scenario: User added

- **WHEN** the portal owner adds a DocSpace admin while that admin's client and another user's client listen
- **THEN** the admin's client gets `s:change-recovery-key-admins`, the other client gets nothing, and one
  `RecoveryKeyAdminsChanged` event names the owner and the id

#### Scenario: Same list again

- **WHEN** the portal owner sends the list that is stored
- **THEN** the answer is 200, and no event is sent or recorded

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

### Requirement: A change of the portal owner is announced to recovery administrators

When the portal of a self-hosted installation gets another owner, the server SHALL send `s:change-recovery-key-admins`
without a payload to the former owner, to the new one and to each user of the stored list, with or without a recovery
key. The change of the owner does not depend on it: a failed send is logged. The new owner SHALL leave the stored list, so
they are no recovery administrator once somebody else owns the portal.

#### Scenario: Portal handed over

- **WHEN** the portal owner hands the portal over while the clients of both owners and of a listed recovery
  administrator listen
- **THEN** each of the three gets `s:change-recovery-key-admins`

#### Scenario: The new owner was on the list

- **WHEN** a listed recovery administrator becomes the portal owner and later hands the portal over
- **THEN** the list does not name them, and their recovery calls answer 403

### Requirement: A restored portal names its own users in the settings of the recovery key

A restore of a portal SHALL store the list of recovery administrators and the user who disabled the recovery key with
the ids the accounts have in the restored portal. An id without an account there MUST be left out.

#### Scenario: Accounts with new ids

- **WHEN** a backup with a listed recovery administrator, a listed id without an account and a disabled key is restored
  and the accounts get new ids
- **THEN** the stored list holds the new id of the administrator alone, and the key names the new id of the user who
  disabled it

### Requirement: The recovery routes admit recovery administrators only

The routes under `privacyroom/recoveryKey/users/{userId}` SHALL serve a recovery administrator, a member of the room
or not, and MUST answer 403 to anybody else, anonymous 401. They answer 404 while the `e2e-rooms` app is off, without
a recovery key in `state` `active`, and when `userId` names no active account. A route with `roomId` answers 404 for an
unknown room, 400 for one that is not private, and 403 for one the user cannot read by an access of their own.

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

#### Scenario: Link the user opened earlier

- **WHEN** the user opened an external link of the room earlier, and it is in the user's Recent section
- **THEN** the link is no access of the user's own: the files, the wraps and the write answer 403, and the rooms of the
  user leave the room out

#### Scenario: Request on a link of the room

- **WHEN** a recovery administrator who opened an external link of a private room calls the routes on that link for a user
  without an access of their own to the room, themselves included
- **THEN** the files, the wraps and the write answer 403, and the rooms of the user leave the room out

#### Scenario: Archived room

- **WHEN** a recovery administrator reads the files to recover, their wraps and the keys of a member of an archived
  private room, and writes file keys for that member
- **THEN** each call is served as for a room in Rooms

#### Scenario: Administrator recovers their own access

- **WHEN** a recovery administrator calls the routes with their own `userId`
- **THEN** each call is served, and the audit event names them as the caller and as the user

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

#### Scenario: New pair while the call runs

- **WHEN** the call is storing its first file, and the user gets a new key pair and a key of the next file made for it
- **THEN** the item of that file carries `error` with `statusCode` 409, and the key made for the new pair stays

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

Every audit event of the recovery key a route under `privacyroom/recoveryKey` records SHALL be saved before the call
answers; the `RoomChangeOwner` entry of an assigned owner is written later. A read of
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

### Requirement: Stored and deleted wraps are announced

When `PUT files/{fileId}/access`, `PUT files/access` or `PUT privacyroom/recoveryKey/rooms/{roomId}/wraps` stores a wrap
of the recovery key, or `DELETE` of the last route deletes one, the server SHALL send `s:change-recovery-key-coverage`
without a payload to the portal owner and each recovery administrator. Other changes of the coverage send none.
A failed send is logged; the call answers as without it.

#### Scenario: Wrap stored

- **WHEN** a member writes the keys of a file of a private room with a wrap for the recovery key while the portal
  owner's client listens
- **THEN** the owner's client gets `s:change-recovery-key-coverage`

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
- **THEN** each call is served, and a replacement of a key whose only wraps were in that room leaves no wrap of the
  former key, so the key can be replaced again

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

#### Scenario: A role given at the same moment

- **WHEN** another route gives the user a role after the call has read the members of the room
- **THEN** the answer is 409 and the user keeps that role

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

### Requirement: A recovery administrator assigns an owner to a private room

`PUT privacyroom/recoveryKey/rooms/{roomId}/owner` SHALL make `userId` the owner and answer 200 with `roomId` and
`ownerId`, also when the current owner is disabled or removed; an active one stays a member of the room. `userId` MUST name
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

#### Scenario: Owner made a user

- **WHEN** the owner of an active or an archived room was made a user, and a recovery administrator names a member who
  holds the keys of every file that has a wrap
- **THEN** the answer is 200, the room names the member as its owner, and the former owner is a Content creator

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

#### Scenario: The new owner is not stored

- **WHEN** the store refuses the new owner
- **THEN** the answer is 500, the room keeps its owner, `userId` keeps their role in it, the former owner keeps the link
  secrets they hold, and the same call answers 200 once the store works again

#### Scenario: The earlier role of the new owner is not removed

- **WHEN** the new owner is stored and the removal of the role they had in the room fails
- **THEN** the answer is 200 and `userId` owns the room

#### Scenario: Former owner disabled afterwards

- **WHEN** an administrator disables the former owner after the call, and the former owner owns no other private room
- **THEN** the account is disabled

#### Scenario: File that rests on the former key alone

- **WHEN** during a change of the key the new owner holds no key of a file that has a wrap for the former key alone
- **THEN** the answer is 409 and the room keeps its owner, and after a wrap for the current key and then the key of the new
  owner are written with the recovery routes the same call answers 200

### Requirement: Assigning an owner is recorded

A call of `PUT privacyroom/recoveryKey/rooms/{roomId}/owner` that changed the owner SHALL record the audit event
`RecoveryKeyRoomOwnerAssigned` with the caller, the `roomId`, the former owner and the new one, next to the
`RoomChangeOwner` entry of the room's history. It SHALL also send `s:modify-folder` of the room to the clients that show
it. A refused call MUST record neither and send nothing.

#### Scenario: Owner assigned

- **WHEN** a recovery administrator assigns an owner
- **THEN** `getLastAuditEvents` holds one `RecoveryKeyRoomOwnerAssigned` event with the room, both users and the
  administrator

#### Scenario: Clients told

- **WHEN** a recovery administrator assigns an owner while the client of a member shows the room
- **THEN** that client gets `s:modify-folder` for the room

#### Scenario: Former owner removed

- **WHEN** the account of the former owner no longer exists and a recovery administrator assigns an owner
- **THEN** the event names the id the room had as its owner before the call, not a placeholder account

#### Scenario: Refused

- **WHEN** the call answers 400, 403 or 409, or names the present owner
- **THEN** no event is recorded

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
4096 bytes of the stored file in base64, or the whole shorter file, for at most 50 files a call. Any other id MUST be
left out: a file without a wrap, of another room, stored without encryption, or whose content is gone. The `keyId` of
the former key serves its files.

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

### Requirement: The routes of the succession stage answer 403 where the recovery key does not exist

On an installation that is not self-hosted, `DELETE files/{fileId}/access/own`, `GET privacyroom/recoveryKey/rooms`,
`PUT privacyroom/recoveryKey/verified` and the routes under `privacyroom/recoveryKey/rooms/{roomId}` MUST
answer 403 to every signed-in caller, the portal owner included; an invalid query or body gets 400 first. A key record or a
list already in the settings changes nothing there, and `getFilesSettings` reports no `isRecoveryAdmin`.

#### Scenario: New routes on SaaS

- **WHEN** the portal owner of a SaaS portal calls each of these routes
- **THEN** each answer is 403

#### Scenario: Stored records on SaaS

- **WHEN** the settings of a SaaS portal already hold a recovery key record and a list, and a listed user reads
  `getFilesSettings` and calls these routes
- **THEN** the settings answer has no `isRecoveryAdmin` and each route answers 403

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

### Requirement: Recovered access follows the membership of the room

After `PUT privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access` stored file keys, the server SHALL check again
that the account of the user is active and reads the room. When it is not or does not, the keys stored by the call are deleted, each of their items
carries `error` with `statusCode` 403, and the audit event names the files that kept a key, if any. A deletion that
fails is logged, and its files stay in the event.

#### Scenario: Removed during the call

- **WHEN** the user is removed from the room after the items were checked and before the answer, whether or not the
  request came on a link of the room
- **THEN** the items carry `error` with `statusCode` 403, the user holds no key stored by the call, and no
  `RecoveryKeyAccessRestored` event is recorded

#### Scenario: Disabled during the call

- **WHEN** the account of the user is disabled after the items were checked and before the answer
- **THEN** the answer, the stored keys and the audit trail are as for a user removed from the room

#### Scenario: Member throughout

- **WHEN** the user stays a member
- **THEN** the items have no `error` and the event names every stored file

### Requirement: A disabled key is described to recovery administrators

While the recovery key is disabled, `recoveryKey` of `getFilesSettings` SHALL hold `disabledBy`, `disabledOn` and
`deletesOn`, for the portal owner and the listed recovery administrators, and MUST NOT hold them for
anybody else or while the key is active. `phraseConfirmedOn`, the time the recovery phrase was last confirmed, is
reported to the same callers in either state, and is absent until then.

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
or less left before `deletesOn` queues one more to the portal owner. The next pass queues it again only if its time could
not be stored. None is sent when the owner deletes the key or enables it before. The letters hold no public key and no
word. The answer does not depend on them.

#### Scenario: Disabled by a recovery administrator

- **WHEN** one of two listed recovery administrators disables the key
- **THEN** a letter is queued for the portal owner and for the other administrator, and it says that copies of the
  database made before the deletion still contain the recovery data

#### Scenario: One day left

- **WHEN** the background pass runs twice in the last 24 hours before `deletesOn`
- **THEN** one letter to the portal owner is queued, with the same words about copies of the database

#### Scenario: Enabled in time

- **WHEN** the portal owner enables the key two days before `deletesOn`
- **THEN** no second letter is queued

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

### Requirement: Files not checked since the last verification are counted

The coverage summary and each room of `GET privacyroom/recoveryKey/rooms` SHALL report `uncheckedFiles`: the files that
hold a wrap stored in the second of `verifiedOn` or later, or every file with a wrap while the current key was never verified. The time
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

### Requirement: The time the recovery phrase was confirmed is stored

`PUT privacyroom/recoveryKey/phraseConfirmed` SHALL take `id` of the recovery key, store the server's UTC time with it and
answer 200 with `id` and `phraseConfirmedOn`. A recovery administrator may call it; anybody else gets 403, anonymous 401.
No active key answers 404, a missing `id` 400, an `id` of another key 409. The server gets no phrase and takes the call
as a statement of the caller. The call records `RecoveryKeyPhraseConfirmed` with the caller and the `id`.

#### Scenario: Stored

- **WHEN** a recovery administrator sends the `id` of the active key
- **THEN** the answer holds `phraseConfirmedOn`, `getFilesSettings` reports it to recovery administrators, and
  `s:change-recovery-key` is sent

#### Scenario: Another key, and no id

- **WHEN** `id` names a key that was replaced, and then the body has no `id`
- **THEN** the answers are 409 and 400 and the stored time is unchanged

#### Scenario: Key replaced

- **WHEN** the key is replaced after its phrase was confirmed
- **THEN** the settings hold no `phraseConfirmedOn`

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
- **THEN** one letter to the new owner is queued; it says that whoever holds the 24 words can open the files prepared
  for recovery, and it holds no word and no public key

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
`DELETE privacyroom/recoveryKey` and `PUT privacyroom/recoveryKey/phraseConfirmed` MUST answer 403 to every signed-in
caller, for a valid body and for an empty object, and the background pass SHALL do nothing.

#### Scenario: SaaS portal

- **WHEN** the owner of a SaaS portal calls each of the routes with a valid body and with an empty one
- **THEN** each answer is 403 and nothing is stored or recorded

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

#### Scenario: The deletion fails halfway

- **WHEN** the store fails after a part of the wraps is deleted
- **THEN** the answer is 500, that part stays deleted, the change stays open, and the repeated call deletes the rest and
  answers 204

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
404 for no encrypted file of the room with a wrap for the former key, 409 when it also has one for the current key, 400 for
a value that is no wrap of the caller. Another `id` answers 409 for the whole call. The wraps of
the former key stay.

#### Scenario: Stored by an administrator who is not a member

- **WHEN** a listed recovery administrator outside the room sends wraps for two files that have one for the former key only
- **THEN** both items have no `error`, and each file has both wraps

#### Scenario: Refusals per file

- **WHEN** the list also names a file with a wrap for both keys, one with no wrap, one of another room, and one with a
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
caller, for a valid body and for an empty object.

#### Scenario: SaaS portal

- **WHEN** the owner of a SaaS portal calls each of the three with a valid and with an empty body
- **THEN** every answer is 403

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

After a call created or replaced the recovery key or changed the list of recovery administrators, the server SHALL queue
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
