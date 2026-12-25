# Spec Delta

## MODIFIED Requirements

### Requirement: A room reached through its link joins the caller's lists

Resolving the primary external link of a Public or Form filling room that is not archived with `getExternalShareData` SHALL, for a
signed-in caller, put the room into the caller's own lists on the first successful resolution (v3.0 "show
public rooms shared by link in the rooms list"), and `getRoomInfo` SHALL report `external:true` for that
caller. For a visitor without an account it opens an anonymous session instead. See `shared-links` for the
link rules themselves.

#### Scenario: Member by link sees the room

- **WHEN** a portal member who was never invited resolves the room link with `getExternalShareData`
- **THEN** `getRoomInfo` reports `external:true` and the room is listed in the section of its type

#### Scenario: Archived room does not join

- **WHEN** a portal member who was never invited resolves the primary link of an archived Public room
- **THEN** the answer has `shared` false, and after the room is restored it is not in the member's Rooms section

#### Scenario: Room archived after its link was resolved

- **WHEN** a portal User who was never invited resolved the primary link of a Public room, the room is archived afterwards, and the User lists the rooms with `getRoomsFolder` and `searchArea=Any`
- **THEN** the archived room is not listed; for a User who was invited to the room as well it is listed
- **AND** the rooms root read with `getFolderByFolderId` and `searchArea=Any` lists the subfolders and files of the room only for the invited User
