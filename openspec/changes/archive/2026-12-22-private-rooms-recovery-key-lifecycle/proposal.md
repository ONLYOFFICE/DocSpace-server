# Proposal

## Why

Stage 3b let a small group run the recovery key, hand rooms over and check the stored wraps
(`private-rooms-recovery-key-succession`). A portal still cannot end the life of a key: it can be created and, while
it has no wraps, replaced, but not switched off. Until it can be, the key is created on test stands only. This stage,
4a, adds the end of a key: a recovery administrator disables it, the portal owner takes that back or deletes it, and
after 7 days the wraps are deleted by themselves. It also shows recovery administrators how much of the portal is
covered and reminds them of the 24 words.

The first task group completes rules of stages 3a and 3b; the change has the same name in `../client`. Changing a key
that has wraps is stage 4b (`private-rooms-recovery-key-rotation`), proposed after this stage is accepted.

## What Changes

- Four routes: `PUT privacyroom/recoveryKey/disable`, `PUT privacyroom/recoveryKey/enable`,
  `DELETE privacyroom/recoveryKey` and `PUT privacyroom/recoveryKey/words-checked`.
- A recovery key has a second state, `disabled`. A disabled key takes no wrap and serves none; the file keys issued with
  it earlier go on being read.
- The portal owner deletes a disabled key at once: its wraps are deleted in the call. When the owner does nothing, a
  background pass deletes them seven days after the key was disabled. Then the portal has no recovery key any more. The ids of replaced and deleted keys stay reserved.
- The coverage summary is served to recovery administrators as well, is paged by the database, and counts the files
  not checked since the last verification; the room list counts them too.
- **BREAKING** (routes of this branch only) `PUT privacyroom/recoveryKey/rooms/{roomId}/owner` serves a room with an
  acting owner; it answered 422.
- **BREAKING** (routes of this branch only) the recovery routes and the routes of wraps serve an archived room; adding
  a member to one is still refused.
- **BREAKING** (routes of this branch only) the recovery write answers 404 in the item of a file without a wrap.
- The read of the wraps of a room and a wrong password of a key route are recorded in the audit trail.
- Wrong passwords on the routes of the key are counted per caller. The sign-in is not touched.
- A demoted administrator leaves the stored list in the background.
- Letters: to the portal owner about changes somebody else made to the key, the list or the wraps; to the owner and the
  recovery administrators about the end of a key; to a former room owner; to a new portal owner.
- An item of `POST files/access/own` carries `viewUrl`.

Out of this stage: changing a key that has wraps, reading wraps of a former key, moving wraps into a backup, legal
texts and the outside review (stages 4b and 5).

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`: found by the routes under `privacyroom/recoveryKey`, by `POST files/access/own`, `PUT files/access`,
  `setEncryptionInfo` and by `getFilesSettings`. Added: the state of a key, its three routes, the background deletion, the
  letters, the time of the check of the words, the reserved ids. Modified: the requirements named under "Breaks current
  behaviour".

Read and left as they are:

- `private-rooms`: "Creating the recovery key is announced", "Replacing the recovery key is announced and recorded": the
  same event announces the state. "The owner of a private room cannot be disabled": after an owner is replaced the
  requirement lets the former owner be disabled. "A user keeps a pin record for the recovery key": the pin routes need
  no key and stay open after a deletion. "Links of an archived private room are not served", "An archived private room
  keeps its protection", "File keys of an archived room stay readable". "Deleting the key material of a link keeps the
  wraps of the recovery key": the reserved ids add to it. "A user removes their own file key": still 403 in an archived
  room.
- `notifications`: "Queued delivery of e-mail and Telegram", "Notification kinds a member can switch": the new letters
  are queued like every letter and are no kind a member switches.
- `history-and-audit`: "What the audit trail records": the new actions are audit events by its rule. "Actions that
  produce a history entry": the owner assignment keeps writing `RoomChangeOwner`; nothing is added.

## Breaks current behaviour

No route named here is in a released version, except `getFilesSettings` and the sign-in, which is not changed.

- "The recovery key is reported with the file settings": `state` may be `disabled`, and `recoveryKey` disappears after a
  deletion. The web client counts a key only while its state is `active` ("The recovery key of the portal is read from
  the files settings" in `../client`), so a client that does not know the state works as without a key.
- "The recovery key is a recipient of file keys" (not modified): a disabled key falls under its last sentence, the `id`
  comes back in `skippedUserIds`.
- "The owner or a recovery administrator creates the recovery key", "A recovery key that has no wraps is replaced": 409
  while a key is disabled.
- "A recovery administrator assigns an owner to a room without one" (renamed): 200 for a room with an acting owner,
  who becomes a room manager; naming the present owner answers 200 and changes nothing.
- "The recovery routes admit recovery administrators only", "The room routes of the recovery key admit recovery
  administrators only", "Private rooms of a user that have files to recover", "The time of a finished verification is
  stored and reported": archived rooms are served, listed with `archived`, and meant by the time of a verification.
- "A recovery administrator writes file keys for the user": 404 in the item of a file without a wrap.
- "The wraps of a room are read in pages", "Verification is recorded in the audit trail", "The events of the recovery key
  are saved before the answer": the read of a page with wraps is recorded and answers 500 without its event.
- "Changing the recovery key or the list needs the caller's password", "A refused password has refusals of its own": the
  rules hold for the new routes, attempts are counted per caller, and a wrong password leaves an event.
- "A recovery administrator is an active DocSpace admin", "A list shortened without a call is announced": the stored list
  drops a demoted user without being read, and the event is sent.
- "Another instance learns of a new recovery key within its cache time", "A stored change of the recovery key is recorded
  whatever follows": both name the new calls.
- "Coverage of the portal by the recovery key", "The private rooms of the portal are listed to a recovery administrator",
  "Membership decides who sees a private room": the summary answers a listed administrator, who got 403, and both answers
  gain `uncheckedFiles`. The titles it names are those the room list names already.
- The web client: a released version calls none of these routes. The client of this branch reads 422 for an acting owner
  and hides the action; it changes in the paired change.
- The OpenAPI document and the SDKs: four operations, fields in the settings, the summary, the room list, the rooms of a
  user and the batch read of own keys. No operation loses a field.
- Webhooks: the owner change publishes what `changeFileOwner` publishes; nothing new.
- Socket events: no new event. `s:change-recovery-key` is sent on a change of the state and after the deletion.
- Backup and restore, portal migration, stored data: the new values are fields of the stored settings of the key; a
  record without them is read as an active key that has never been disabled. No table changes. File keys are not part of
  a backup, as before.
- A portal without a recovery key: every answer as before, but `viewUrl` in the batch read of own keys.
- `openspec/deviations.md`: no row is touched.

## Impact

- Code: the settings record of the key, the recovery key manager, the privacy room controller (four routes), the settings
  answer, the link checks that know the id of the key, the recovery write, the coverage queries, the owner assignment,
  the user manager (one integration event), the Files worker (one background service, two event handlers), the notify
  client and its texts, the audit actions, their texts and mappers.
- API: four new operations; new fields as listed above.
- Tests: `products/ASC.Files/Tests/Tests/08_Private/RecoveryKey`, unit tests in `common/Tests/ASC.Core.Common.Tests` and
  `common/Tests/ASC.Notify.Tests`, the SaaS suite in `web/ASC.Web.Api.Billing.Tests/Tests/RecoveryKey`.
- Paired: `../client` (same change name). `../buildtools` is not touched: the routes start with `api/2.0/privacyroom/` or
  `api/2.0/files/`.
