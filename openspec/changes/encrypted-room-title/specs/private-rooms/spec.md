# Spec Delta

## MODIFIED Requirements

### Requirement: Titles in the audit trail

The audit trail MUST keep the record of a private room's events while naming the room "Encrypted room" and hiding folder titles, for an administrator
outside it as well. Names of users stay. Ordinary rooms keep their titles. Everything else about the audit trail is in `history-and-audit`.

#### Scenario: Created, renamed and moved

- **WHEN** a private room is created and renamed, and a folder in it is created and moved
- **THEN** the events are on record and neither `action` nor `context` holds the old or new title
- **AND** the `context` of the room-created event is "Rooms: Encrypted room"

#### Scenario: Member invited

- **WHEN** a member is invited
- **THEN** the event names the member and not the room

#### Scenario: Quota changed

- **WHEN** a room quota changes for a private room
- **THEN** the event lists "Encrypted room"

#### Scenario: Short title inside a user id or a name

- **WHEN** a private room's title is three characters from the middle of a recipient's user id or a member's name, and
  `setEncryptionInfo` issues file keys to that recipient or the member is invited
- **THEN** the `action` of the `FileKeysSet` event holds the recipient's id whole, and the invitation event holds the
  member's name whole

#### Scenario: Title glued to other characters

- **WHEN** a text of a private room's event other than a user id or a name holds the room title glued to other
  characters, such as an external link
  named with an emoji right before the title, or a Chinese title followed by more characters with no space
- **THEN** the event shows "Encrypted room" in place of the title there too

### Requirement: Titles in letters

Invitations and the room letters and pushes of Files MUST name a private room "Encrypted room" and hide its folder titles. An ordinary room keeps its
title. The letters themselves are in `notifications`.

#### Scenario: Invitation and new role

- **WHEN** an invitation or a new-role letter is sent for a private room
- **THEN** the room is named "Encrypted room"

#### Scenario: Room activity

- **WHEN** a room letter of Files is prepared for a private room
- **THEN** neither the room's nor the folder's title is among its tags
