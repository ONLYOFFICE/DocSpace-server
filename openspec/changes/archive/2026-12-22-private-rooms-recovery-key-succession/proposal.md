# Proposal

## Why

Stage 3a let the portal owner name recovery administrators, who give a user with a new personal key the file keys
of their rooms again (`openspec/changes/archive/2026-12-17-private-rooms-recovery-key-restore`). Three things are
left before the recovery key serves an organization. The portal owner is often its head and not its administrator,
so the group of recovery administrators has to run the key and its own list. A room whose owner or members left has
to get a successor and, where it has none, an owner. And somebody who holds the key has to be able to check that the
stored wraps really open with it. This stage is "succession", part 3b of the plan. It also completes rules of stage
3a that its review named. The web client builds on these shapes in its change of the same name
(`../client/openspec/changes/private-rooms-recovery-key-succession`).

## What Changes

- **BREAKING** for the routes of stages 1 to 3a: `POST` and `PUT privacyroom/recoveryKey` are open to the portal
  owner and to every recovery administrator, each with their own password. `PUT privacyroom/recoveryKey/admins` is
  open to the same callers and takes the caller's `passwordHash` too.
- **BREAKING**: the list of recovery administrators holds at most 4 ids, 5 people with the portal owner, where it
  held 100, counted once repeats and the owner's id are left out. A longer list stored earlier is still read; only
  a list within the limit can be saved.
- `GET` and `PUT privacyroom/recoveryKey/admins` no longer need a recovery key: the owner names the administrator
  who then creates it. The owner is never stored and cannot be removed.
- `getFilesSettings` tells a listed recovery administrator the role while the portal has no key yet, in the field
  `isRecoveryAdmin` of the settings answer.
- **BREAKING** on every portal, SaaS included: `GET privacyroom/{roomId}/access/missing` also names, for a user,
  a file whose stored key was made for a key pair the user no longer holds. The shape does not change; the entries
  for links and the owner change do not change.
- A user removes their own file key of one file: `DELETE files/{fileId}/access/own`.
- A recovery administrator reads the private rooms of the portal in pages by room id, with their total
  (`GET privacyroom/recoveryKey/rooms`), adds a
  user to any of them as a member (`PUT privacyroom/recoveryKey/rooms/{roomId}/members`), and assigns an owner to a
  room whose owner is disabled or removed (`PUT privacyroom/recoveryKey/rooms/{roomId}/owner`). The added member
  gets the file keys through the routes of stage 3a. The addition is an entry of the room's history and a letter to
  the acting owner of the room.
- A recovery administrator verifies the wraps: the wraps of a room in pages
  (`GET privacyroom/recoveryKey/rooms/{roomId}/wraps`), the first bytes of files that have a wrap
  (`POST .../rooms/{roomId}/headers`), the deletion of wraps with the caller's password
  (`DELETE .../rooms/{roomId}/wraps`), and the time of a
  finished verification (`PUT privacyroom/recoveryKey/verified`), which the coverage summary and the room list
  report.
- The rules of stage 3a are completed:
  - handing wraps out and writing file keys for a user answer 409 while the user holds no readable key pair;
  - the audit events of the recovery key are saved before the call answers, and what a call hands out is handed out
    after its record is saved;
  - the stored list of recovery administrators is shortened on what the store holds;
  - the routes of the recovery key and of recovery take a browser session only: an API key, an OAuth token and
    Basic authentication are refused with 403, on the coverage summary too; the routes of an ordinary member
    (the pin, the files of a room without a wrap, the own file key) take every kind of sign-in;
  - `GET privacyroom/recoveryKey/users/{userId}/keys` reports the `date` of each key pair.
- All new routes exist on a self-hosted installation only. On SaaS each answers 403.
- No table, column or index is added: the time of a verification is a field of the key's settings record, and the
  new reports read the existing stores of rooms, files and file keys.

Out of this stage (stage 4): disabling the key, replacing a key that has wraps, rewriting the keys the organization
issued, a screen of the coverage summary, a reminder to verify. Decided against: a letter to a user whose access
was restored, a second administrator who confirms, a successor only for rooms without an owner.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`:
  - modifies "The portal owner creates the recovery key" (`POST privacyroom/recoveryKey`) and "The portal owner
    replaces a recovery key that has no wraps" (`PUT privacyroom/recoveryKey`): a recovery administrator may call
    them; both are renamed;
  - modifies "Creating and replacing the recovery key need the owner's password": the caller's own password, for
    `PUT privacyroom/recoveryKey/admins` too; renamed;
  - modifies "The portal owner keeps the list of recovery administrators", "The list of recovery administrators is
    bounded", "Reading the list of recovery administrators" and "A recovery administrator is an active DocSpace
    admin" (`GET` and `PUT privacyroom/recoveryKey/admins`): the callers, no key needed, the limit of 4; the first
    is renamed;
  - modifies "The recovery key is reported with the file settings" (`getFilesSettings`): the answer may carry
    `isRecoveryAdmin` of its own;
  - modifies "Missing file keys of a room" (`getRoomMissingFileKeys`): a key made for a former pair is missing;
  - modifies "The public keys of the user to recover" (`GET privacyroom/recoveryKey/users/{userId}/keys`): each
    entry carries `date`;
  - modifies "Membership decides who sees a private room" (`GET privacyroom/recoveryKey/rooms`): a recovery
    administrator reads the `roomId` and `title` of every private room;
  - adds the requirements of the own file key (`DELETE files/{fileId}/access/own`), of the seven routes under
    `privacyroom/recoveryKey`, of their history entry, letter and audit events, and the completed rules above.
- `history-and-audit`:
  - modifies "Actions that produce a history entry" (`getFolderHistory`): the tracked set gains
    `RoomUserAddedByOrganization`.

Read and left as they are:

- `private-rooms`: "Who may ask for missing file keys", "The new owner must hold the file keys", "The owner always
  keeps the room and its keys", "Leaving a private room revokes file keys", "The recovery key is not listed as a
  member or a link": the report keeps its callers and its entries for links, and `changeFileOwner` its rule.
- `private-rooms`: "Coverage of the portal by the recovery key": the summary stays the owner's route; the new
  requirement adds `verifiedOn` next to its fields and none of its sentences stops being true.
- `private-rooms`: "The recovery routes admit recovery administrators only", "Files that need recovery for a user",
  "Private rooms of a user that have files to recover", "Files of a room to recover are read in pages", "Wraps of
  the recovery key are handed out for recovery", "A recovery
  administrator writes file keys for the user", "The recovery write is limited to 200 files", "Recovery is recorded
  in the audit trail and nowhere else": the new requirements add a refusal and the order of the record next to
  them.
- `private-rooms`: "Changing the list of recovery administrators is recorded and announced", "A list shortened
  without a call of the owner is announced", "The recovery key leaves a record in the audit trail", "Creating the
  recovery key is announced", "Replacing the recovery key is announced and recorded": each names the caller and not
  the owner, and holds for a recovery administrator as written.
- `private-rooms`: "A missing key has a refusal of its own", "Guests cannot own keys", "Replacing the stored file
  key of another recipient", "Titles in the audit trail", "Private entries answer as missing while the app is
  off", "The routes of the recovery key answer 403 where it does not exist", "The routes of the restore stage
  answer 403 where the recovery key does not exist".
- `notifications`: "Queued delivery of e-mail and Telegram", "Room deleted letter", "Notification kinds a member
  can switch", "Muting single rooms": the new letter is queued like every letter and is no kind a member switches.
- `history-and-audit`: "What the audit trail records" is not changed: the new actions are audit events by its
  rule.

## Breaks current behaviour

- "Missing file keys of a room", on every portal including SaaS, released clients included.
  `GET privacyroom/{roomId}/access/missing` names a user for a file when the user holds no file key made for a key
  pair of their current set; before, any stored key of the user kept the file out of the answer. A member who
  started over with a new key pair is therefore named for the files issued earlier, and a member without a key pair
  for every encrypted file of the room. Status codes, fields and the entries for links are the same. The released
  web client is expected to write the keys the report names, as it does for a new member, on a device that has not
  pinned the member's former key or has accepted the new one; on a device that still holds the former key, once its
  user accepts the new key. The server takes them: the stored key names a former pair ("Replacing the stored file
  key of another recipient"). One request that names a recipient twice answers 400 as before ("A recipient is named
  once in a file key write"). Both points about the released client, the writes and one recipient per request in
  its re-wrap, are open until the joint stand run of task 7.4. Only this route changes: the
  owner change, the reassignment of a deleted user's rooms and the entries for links keep the rule "any stored
  key".
- "The portal owner creates the recovery key" and "The portal owner replaces a recovery key that has no wraps": a
  listed recovery administrator, who got 403, creates and replaces the key with their own password. Nobody who
  could call them before in a browser session is refused now; a caller signed in otherwise gets 403 ("The routes
  of the recovery key take a browser session only").
- "Creating and replacing the recovery key need the owner's password": the password is the caller's own. For the
  portal owner nothing changes.
- "The portal owner keeps the list of recovery administrators": a listed recovery administrator, who got 403,
  changes the list. The request gains `passwordHash`, and a call without it answers 400. A portal without a
  recovery key answers 200 where it answered 404. The route is on this branch only and in no released version; its
  caller is the web client of this branch, whose call of stage 3a is refused with 400 until it sends the field.
- "The list of recovery administrators is bounded": a list of 5 to 100 different ids besides the owner's, taken
  before, answers 400. The limit counts the list after repeats and the owner's id are left out, where it counted
  the list as sent.
- A refused password and blocked attempts on creating and replacing the key and on the list answer 403 with an
  `error.type` of their own each, where both carried the type of a refusal for rights.
- "Reading the list of recovery administrators": a portal without a recovery key answers 200 where it answered
  404.
- "A recovery administrator is an active DocSpace admin": a user who left the list is added again by whoever may
  change it, not by the owner alone.
- "The recovery key is reported with the file settings": while the portal has no recovery key, a listed recovery
  administrator reads `isRecoveryAdmin` true in the settings answer. Everybody else, and every caller on a portal
  without a list, gets the answer as before.
- "Membership decides who sees a private room": a recovery administrator reads, through
  `GET privacyroom/recoveryKey/rooms` only, the `roomId` and `title` of every private room. The room listings, the
  room, its files and its keys answer as before, and the audit trail keeps hiding the titles.
- "Actions that produce a history entry": `getFolderHistory` of a private room may hold an entry with the action
  `RoomUserAddedByOrganization`. A client that does not know the action shows the entry as it shows any unknown
  one.
- The recovery routes of stage 3a: `POST .../rooms/{roomId}/wraps` and `PUT .../rooms/{roomId}/access` answer 409
  for a user without a readable key pair, before any file is looked up. They answer 500 and hand nothing out when
  their audit record cannot be saved.
- The routes of the recovery key (creating and replacing it, the list, the five routes under
  `privacyroom/recoveryKey/users/{userId}`) and the coverage summary take a browser session only: a caller signed in with an API key, an OAuth token or
  Basic authentication gets 403. A script that uses an API key of a recovery administrator stops working on these
  routes; a browser session, its token in the
  `Authorization` header included, works as before. The routes are on this branch only and in no released version.
- "The public keys of the user to recover": each entry gains `date`. A client that does not know it ignores it.
- The web client: a released version calls none of the new routes. On a portal without a recovery key and without
  a list the client of this stage sends none of the new requests.
- The OpenAPI document and the published SDKs get eight operations, `passwordHash` in one request,
  `isRecoveryAdmin` in the settings, `verifiedOn` in the coverage summary and `date` in the keys of a user to
  recover with the next regeneration. No
  existing operation loses a field.
- Webhooks: the addition of a member and the owner change publish what an invitation and `changeFileOwner`
  publish; nothing new.
- Socket events: two new events. `s:change-recovery-key-coverage`, without a payload, goes to the portal owner and
  the recovery administrators when wraps of the recovery key are stored or deleted, and on no other change of the
  coverage, so that an open coverage page reads it again. `s:change-room-file-keys` with the room id goes to the
  readers of a private room when the routes of the key store or delete file keys of its files. A member added by the organization gets the events of an invitation.
- Backup and restore: the list and the key's record are settings and part of a backup like every setting; file
  keys are not. Deviation PR4 stays as it is: the change neither fixes it nor makes it worse.
- The portal migration and stored data: nothing stored changes its form. A stored list of more than 4 ids is read
  until a shorter one is saved; stored file keys are not rewritten.
- A portal without a recovery key and without a list: every existing route answers as before, except the report of
  missing file keys.
- Deviation PR11 (the two writes of a member's removal) is read and not touched. No other row of
  `openspec/deviations.md` is touched.

## Impact

- Code: the privacy room controller (seven routes) and the files controller (one), the recovery key manager (who
  may change the key and the list, the checks of a route without a user, the rooms, the member, the owner, the
  verification), the API core (an attribute that admits a browser session alone), the helper of the list (the
  limit), the settings converter, the report of missing file keys and
  its query, the access write (a parameter that waives the caller's right), the history service and its
  interpreters (one action), the notify client and its constants (one letter, two texts in the default culture),
  the message service and repository (the awaited send, the actions saved in the call), the audit texts and
  mappers.
- API: eight new operations; `passwordHash` in the request of `setRecoveryKeyAdmins`, `isRecoveryAdmin` in the
  settings, `verifiedOn` in the coverage summary, `date` in the keys of a user to recover. The OpenAPI documents and the SDKs are regenerated with the next
  regular regeneration.
- Tests: `products/ASC.Files/Tests/Tests/08_Private` and its folder `RecoveryKey`, unit tests in
  `common/Tests/ASC.Core.Common.Tests`, and the suite on the SaaS stack
  (`web/ASC.Web.Api.Billing.Tests/Tests/RecoveryKey`).
- Paired: `../client` (same change name). `../buildtools` is not touched: every new route starts with
  `api/2.0/privacyroom/` or `api/2.0/files/`, which the proxy already sends to the files service.
