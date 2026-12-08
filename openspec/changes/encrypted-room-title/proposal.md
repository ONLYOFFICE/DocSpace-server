# Proposal

## Why

The web client renamed the private room type to "Encrypted room" (`../client/public/locales/*/Common.json`: "New encrypted
room", "Encrypted rooms"), but the server still says "Private room" in the texts it writes for users: the audit trail, letters and pushes, and
error messages. So the audit trail
names every encrypted room "Rooms: Private room" (bug 85753). The same bug's screenshot also shows a second defect: the
title mask of the audit trail replaced a three-character room title inside a recipient's user id
(`…-351d336cPrivate roomb`), although the requirement says names of users stay. Bug 85837 fixes it in this change (see
"Title mask" below).

## What Changes

- **BREAKING** (texts only): wherever the server hides an encrypted room's title, it uses "Encrypted room" instead of
  "Private room". That covers the `context` and `action` of the audit events (`getAuditEventsByFilter`,
  `getLastAuditEvents`, the report of `createAuditTrailReport`), and the room title in invitations and in the room letters
  and pushes of Files.
- The audit texts of the user's key events (`setKeys`, `replaceKey`, `deleteKeys`) read "Encryption key {0}
  created / updated / deleted" instead of "Private room encryption key {0} …", matching the client's "Encryption keys".
- The ten error messages of Files that name the room type (inviting a group, creating from a template, a third-party
  folder, an action only for such a room, a room type that cannot be encrypted, the archived and owned rooms of an
  account, passing them on, the portal switch) say "encrypted room(s)" or "encrypted".
- Every one of these texts that has translations gets the new term in all 29 server cultures, from the client's own
  terms in each language. Eight of the ten error messages have no translation in any culture and change in English only.
- Title mask: it still replaces a title of three or more characters wherever it stands, except in the parts of an event
  that the writers of its action fill with a user id, a user name, an email or a group name, which it leaves whole
  (bug 85837, `openspec/deviations.md` PR12). A first version of this change left a title in place where it was glued to
  a letter, a digit or a character outside the BMP; it let an external link named with an emoji glued to the room title,
  or a Chinese title inside a longer run of characters, show the title to administrators outside the room, and was
  reverted.
- Not changed: the title of the legacy desktop `Privacy` folder (`FolderType.Privacy`, "Private Room"), which is a
  different feature; the API names (`private`, `PrivateRooms`, `files/@private`) and the stored events; the API
  documentation texts (the `[Description]` of the `PrivacyRoomKey*` members of `MessageAction`, enum and tag texts) and
  log messages, which name the API's `private` feature.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`: requirements "Titles in the audit trail" and "Titles in letters" — the neutral title becomes
  "Encrypted room", and the audit requirement gains a scenario for a short title inside a user id. Found through
  `getAuditEventsByFilter` / `events/filter`, which `history-and-audit` sends to `private-rooms` for titles, and through
  the invitation letters of `setRoomSecurity`.

## Breaks current behaviour

- **"Titles in the audit trail"** (`private-rooms`): `context` reads "Rooms: Encrypted room" and an `action` or list names
  "Encrypted room" where they read "Private room". Visible to the owner and DocSpace admins in the audit trail and its
  report. Stored events are not touched: the mask is applied on read, so old events read the new text too.
- **"Titles in letters"** (`private-rooms`): invitations, new-role letters and the room letters and pushes of Files name the
  room "Encrypted room". Letters already sent keep the old text.
- Web client: it shows `context` and `action` as they come and has no logic on the text; no change needed.
- Published SDKs and the OpenAPI document: no change, the texts are values, not schema.
- Webhooks and socket events: they do not carry these texts.
- Backup and restore, portal migration, stored data: nothing stored changes; the audit rows keep the real titles as before.
- Integration tests that assert the old literal change with it (see tasks).

`openspec/deviations.md` has no row for either defect.

## Impact

- Resources: `AuditReportResource` (4 keys), `FilesPatternResource` and `WebstudioNotifyPatternResource` (1 key each),
  `FilesCommonResource` (the error messages that name the type), English and 29 cultures each.
- Code: the resources, and the title mask of the audit trail (`PrivateTitleMask`, bug 85837); no API, DTO or schema
  change.
- Tests: the audit title tests, the private link audit test, the private room letter tests of the notify suite, and a
  unit table of the mask (`PrivateTitleMaskTests`) that holds it to hiding a glued title.
