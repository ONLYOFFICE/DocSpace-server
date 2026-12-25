# Proposal

## Why

An integration keeps a closed chat as an archived room and gives people its link, but the portal answers the link of any archived room as invalid, so the integration validates such links with its own key. Members of an archived room still read it; a link to it can do the same without making the room writable.

## What Changes

- **BREAKING** A link of an archived room that is not a private room, and a link of an item in such a room, is served while the room is archived, read-only: `getExternalShareData` (`GET api/2.0/files/share/{key}`) answers `Ok` instead of `Invalid`, and what the link opens can be read, browsed and downloaded as the room's Archive rules allow.
- A link whose role is above Viewer (Editor, Reviewer, Commenter, Form filler) gives read access only while the room is archived: the Archive rules refuse every write through it as in the archived room itself, and the editor opened through it opens for viewing. The stored role is not touched; after the room is restored, the link has its own role again. The answer of `getExternalShareData` has no `access` field, and an entry read through the link keeps reporting the link's role in its `access`, as for a member of an archived room.
- A signed-in caller who resolves such a link gets the room or item read-only as well; it does not join the caller's Rooms or Shared lists, unlike the link of an active room (`room-types`, "A room reached through its link joins the caller's lists", modified): no recent-by-link mark, and no socket event that adds the item to those lists, when the link is resolved, when its password is sent, or when a file is added to Recent or downloaded through it. A file the caller can read only through the link is not added to Recent either; a caller who can read the room without the link (a member, its owner, a DocSpace admin) keeps the Recent entry and its socket event. A room the caller knows only by a link opened before it was archived leaves the listing of all sections (`searchArea=Any` of `getRoomsFolder`, and of `getFolderByFolderId` for the rooms root, there with its subfolders and files) while it is archived, as it leaves the Rooms section.
- Unchanged: a link in Trash stays invalid; a link of an archived private room stays invalid ("Links of an archived private room are not served"); creating or changing a link of an archived room still answers 403; expiry, password, the external-sharing switch and the internal-only option apply as for an active room.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `file-sharing` "The last opened link is remembered for Shared with me", "The Shared with me section" and "The Recent section": limited for an entry of an archived room opened through a link, with a scenario for the archived side; a new requirement "A file of an archived room in Recent" states the limit of the last one.
- `room-types` "A room reached through its link joins the caller's lists": limited to a room that is not archived, with a scenario for a link resolved after the archiving and one for a link resolved before it.
- `shared-links` (found by `getExternalShareData`, `GET api/2.0/files/share/{key}`, and the room link operations `setRoomLink`/`getRoomLinks`): a new requirement "Links of an archived room" states that such links are served read-only and which ones stay invalid. "Links of an archived private room are not served" of `private-rooms`, "Archiving and restoring a room" of `room-types` and "Archived room is read-only" of `room-role-permissions` keep their text; the archived room stays read-only.

## Breaks current behaviour

- No requirement of the specs says that a link of an archived room that is not private is invalid; the code does it (`ExternalLinkHelper.ValidateAsync`, `ExternalShare.ValidateRecordAsync`), and the remarks of `getExternalShareData` say it ("The status is invalid ... for a link to an archived or trashed entry"). What a caller sees differently: `getExternalShareData` for such a link answers `status` Ok where it answered Invalid, and the content the link opens is served to the link holder instead of being refused.
  - the web client (`../client`): on `status` Ok the public room page loads the room and its content (`PublicRoomStore.setRoomData`, `fetchPublicRoom`) with no case of its own for the Archive, so the page that showed "the link is invalid" now opens the room; the actions come from the entries' `security`, which the Archive rules keep read-only. Read in the code, not tried in a browser;
  - the published SDKs and the OpenAPI document: no field or status code is added; the remarks of `getExternalShareData` that state when a link is invalid change, so the documents are re-emitted;
  - webhooks: none;
  - socket events: a client that connects with the token of such a link gets a socket session and may listen to the room of that link, where the connection was refused (an anonymous visitor) or had no link (a signed-in account), because the session asks the same check of the link (`web/ASC.Web.Studio/Socket/SocketCallerSource.cs`). Read in the code, not tried. For a signed-in caller a link of an archived room stores no mark by the link and sends no socket event that adds the item to Shared or Rooms; a caller with access of their own still gets the event of the Recent entry (`ExternalLinkHelper.cs::ValidateAsync`, `EntryManager.cs::MarkAsRecent`);
  - `room-types` "A room reached through its link joins the caller's lists": a signed-in caller who resolves the primary link of an archived Public or Form filling room gets `shared` false and the room does not join their Rooms section, where the requirement promised it for every such room;
  - `getRoomsFolder` and `getFolderByFolderId` (the rooms root) with `searchArea=Any`: a room the caller knows only by a link they opened is no longer listed while it is archived, nor are its subfolders and files; before, they were listed although the caller could not open them;
  - `file-sharing` "The last opened link is remembered for Shared with me", "The Shared with me section" and "The Recent section": they promise that an entry opened through a link is remembered and listed; an entry of an archived room is not;
  - backup and restore, the portal migration and stored data: none, no link record changes; links of rooms archived before the change are served from the release that brings it.
- People who kept a link of a room that was later archived can read the room again. This is the point of the change and is stated in the new requirement; an owner who wants the links closed removes them before archiving, as for an active room.

## Deviations

None of `openspec/deviations.md` is touched. R4 (links cannot be created on an archived room) stays as it is: only serving changes, not creating.

## Impact

- `products/ASC.Files/Core/Helpers/ExternalLinkHelper.cs::ValidateAsync`: the Archive check, and no mark or socket event of an archived room or item for a signed-in caller.
- `products/ASC.Files/Core/Utils/EntryManager.cs::MarkAsRecent`: no mark by the link for a file of an archived room, and no Recent entry for a caller whose only access is the link.
- `products/ASC.Files/Core/Core/Security/ExternalShare.cs::ValidateRecordAsync`: the Archive check that refuses the content of the link, the external-sharing switch of the Rooms section, applied to the Archive as well (`IsGlobalRestrictionApplies`), and the address of a folder link of an archived room (`GetLinkDataAsync`). A link of an archived private room stays closed by the gate of private links (`ExternalShare.IsPrivateLinkAllowedIn`), which this change does not touch.
- `products/ASC.Files/Core/Core/Security/FileSecurity.cs::GetVirtualRoomsForMeAsync`: the listing of all sections leaves out an archived room the caller knows only by a link, with its content.
- The remarks of `getRecentFolder` (`FoldersController.cs`), which name the file that is not recorded.
- The remarks of `getExternalShareData` in `products/ASC.Files/Server/Api/` (the controller that serves `share/{key}`).
- Integration tests in `products/ASC.Files/Tests/Tests/03_Rooms/Links/ArchivedRoomLinkTests.cs`.
