# Spec Delta

## ADDED Requirements

### Requirement: Links of an archived room

While a room that is not private is archived, a link of the room or of an item in it SHALL get from `getExternalShareData` the `status` it would get in the active room, and what it opens SHALL be read-only whatever the link's role; the editor SHALL open for viewing. Such a resolution SHALL add nothing to the caller's lists. After `unarchiveRoom` the link's role SHALL apply again. A link of an entry in Trash SHALL be invalid.

#### Scenario: Primary link of an archived Public room

- **WHEN** an anonymous visitor resolves the primary link of a Public room with `getExternalShareData` after the room was archived
- **THEN** the answer has `status` Ok, and through the link the visitor lists the room's content and opens a file in it with `access` Read

#### Scenario: Editor link of an archived Custom room

- **WHEN** an anonymous visitor resolves an external Editor link of a Custom room after the room was archived, then opens a file of the room through it with `openEditFile`
- **THEN** `getExternalShareData` answers `status` Ok and the editor configuration has `mode` view

#### Scenario: Existing links blocked for rooms

- **WHEN** external sharing is off for rooms with the existing links blocked, and an anonymous visitor resolves a link of an archived room or of a file in it
- **THEN** `getExternalShareData` answers `status` ExternalAccessDenied and `getFileInfo` of the file is refused, while a signed-in account still gets Ok

#### Scenario: Room restored

- **WHEN** the room of that Editor link is restored with `unarchiveRoom` and the visitor opens the file through the link again
- **THEN** the editor configuration has `mode` edit

#### Scenario: Link of an item of an archived room

- **WHEN** an anonymous visitor resolves the external Read link of a file in a Custom room after the room was archived
- **THEN** the answer has `status` Ok and the file opens through the link

#### Scenario: Signed-in member who is not in the room

- **WHEN** a portal User who is not a member resolves the primary link of an archived Public room, and the room is restored afterwards
- **THEN** the answer has `status` Ok and `shared` false, and the restored room is not in the User's Rooms section

#### Scenario: Link of a file in Trash

- **WHEN** a visitor resolves the external link of a file that was moved to Trash
- **THEN** `getExternalShareData` answers `status` Invalid
