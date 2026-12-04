# Spec Delta

## MODIFIED Requirements

### Requirement: Titles in the audit trail

The audit trail MUST keep the record of a private room's events while naming the room "Encrypted room" and hiding folder titles, for an administrator
outside it as well. Names of users stay, except a word of one that is a title itself. Ordinary rooms keep their titles. Everything else about the audit trail is in `history-and-audit`.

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

- **WHEN** a private room's title is three characters that occur inside a recipient's user id or a member's name, glued
  to a letter or digit on both sides, and `setEncryptionInfo` issues file keys to that recipient or the member is invited
- **THEN** the `action` of the `FileKeysSet` event holds the recipient's id unchanged, and the invitation event holds the
  member's name unchanged

#### Scenario: Title that is a word of a name

- **WHEN** a private room's title is a whole word of a member's name, and the member is invited
- **THEN** that word of the name reads "Encrypted room"

### Requirement: Titles in letters

Invitations and the room letters and pushes of Files MUST name a private room "Encrypted room" and hide its folder titles. An ordinary room keeps its
title. The letters themselves are in `notifications`.

#### Scenario: Invitation and new role

- **WHEN** an invitation or a new-role letter is sent for a private room
- **THEN** the room is named "Encrypted room"

#### Scenario: Room activity

- **WHEN** a room letter of Files is prepared for a private room
- **THEN** neither the room's nor the folder's title is among its tags
