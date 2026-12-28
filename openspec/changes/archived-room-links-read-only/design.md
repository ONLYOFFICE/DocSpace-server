# Design

## Context

Two checks refuse a link today when its entry's root is the Archive or Trash: the resolution of the link (`getExternalShareData`) and the check every request made with the link's token passes before it reaches the content. What a holder may do inside an archived room is decided by the Archive rules of the file security, which allow reading, history, copying, downloading, reading the links and index export, and deleting and moving of the room itself, and refuse everything else for every caller (`room-types`, "Archiving and restoring a room": an archived room is read-only; `room-role-permissions`, "Archived room is read-only", says it for the roles of members). What a link holder may do there is stated by the new requirement of `shared-links`, "Links of an archived room". The rule of `private-rooms` "Links of an archived private room are not served" has a gate of its own: every link of a private item carries key material, and the gate of private links closes it while its room is archived.

## Goals / Non-Goals

**Goals:**
- Serve a link of an archived room that is not private, and of an item in it, with read access.
- Keep a link in Trash and a link of an archived private room invalid, as today.

**Non-Goals:**
- No new field in the answer of `getExternalShareData` (an "archived" flag was the integration's other option; `status` Ok and the content served read-only give it what it needs).
- No change to creating or changing links of an archived room (still 403, R4 and `SetRoomLink_ArchivedRoom_Returns403`).
- No change to the AI rooms section, whose rooms are never archived.

## Decisions

- **Drop the Archive check from both places, keep Trash.** The Archive rules already make an archived room read-only for any holder, a link included, so serving the link cannot write anything. Alternative: a read-only "view" mode for the link only; rejected, it would duplicate the Archive rules.
- **No check of its own for private rooms.** The gate of private links already answers Invalid for a link of an archived private room (`PrivateLinkGateTests.cs::AnArchivedRoom_ShutsItsLinks_AndTheRestoreOpensThem` stays green). A second check by the room's private setting was tried and dropped: with it switched off the private link tests stayed green (35 of 35), so it pinned nothing.
- **No join for an archived room.** A signed-in caller who resolves a link of an active room gets the room into their lists (a recent-by-link mark and a socket event that announces it under the Rooms root). For an archived room the resolution, the password step and a file added to Recent through the link skip that step: the event would place the room in the wrong section, and joining a read-only room was not asked for. The caller reads the room through the link, as an anonymous visitor does. A file they can read only through the link is not added to their Recent either. A link remembered while the room was active does not list the archived room for them, in no section: reading an archived room by its id does not use remembered links, and a room listed with read rights that its own page refuses would mislead the client. The room is listed again once it is restored.
- **The external-sharing switch of the Rooms section covers the Archive.** An archived room keeps its links, so the switch that blocks the existing links of rooms applies to them with the same setting; there is no setting of its own for the Archive.
- **The link's role is not rewritten.** Reporting Read instead of a higher role inside the link validation was tried and dropped: with or without it the editor opened through an Editor link of an archived room opens for viewing, because the Archive rules refuse editing. The answer of `getExternalShareData` has no `access` field, and an entry read through the link reports the link's role in `access`, as an entry does for a member of an archived room.

## Risks / Trade-offs

- [People who kept a link of an archived room can read it again after the release] → stated in the requirement and the proposal; an owner removes links before archiving to close them.
- [An entry read through an Editor link of an archived room reports `access` Editing] → the same holds for a member of the room; the client decides from `security`, which the Archive rules keep read-only.
- [A third-party room in the Archive] → it has the same root type and goes through the same checks; not covered by a test.

## Migration Plan

Nothing is stored or migrated; a resolution of a link of an archived room stores no mark. Rolling back the code makes the links invalid again.
