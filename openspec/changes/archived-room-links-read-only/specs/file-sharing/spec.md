# Spec Delta

## MODIFIED Requirements

### Requirement: The last opened link is remembered for Shared with me

When a signed-in account opens an entry it does not own and that is not in an archived room through a link, and the entry is recorded as
recent, the system SHALL remember that link for the account and SHALL use the link's rights for the entry in
Shared with me and when the entry is later read by its identifier without the link. Opening the same entry
through another link SHALL replace the remembered link, so only the last opened link counts.

#### Scenario: Opening a file through three links in turn

- **WHEN** an account opens a file from someone else's My documents through a Read link, then a Comment link, then an Editing link, recording it as recent each time
- **THEN** after each opening the file read by its identifier, without any link, reports the access of the link opened last

#### Scenario: Unused link deleted

- **WHEN** a file has two Read links, an account opened it through the first and the owner deletes the second
- **THEN** the file stays in the account's Shared with me with access Read — deleting a link the account never opened does not remove the entry from its Shared with me

#### Scenario: File of an archived room

- **WHEN** a portal User who is not a member adds a file of an archived room to Recent through its Read link
- **THEN** the User's Shared with me does not list the file after the room is restored

### Requirement: The Shared with me section

The system SHALL expose a Shared with me section to every signed-in account. It SHALL list the files and
folders other members shared with the account from their My documents, and the files and folders the
account reached through a link outside archived rooms, each with the access the account holds. Each entry read through a share
SHALL carry `sharedBy` and `ownedBy` next to its author, and the listing SHALL accept a `sharedBy` filter.
The section SHALL support the ordinary listing filters.

#### Scenario: Shared file appears with its access

- **WHEN** a file from the owner's My documents is shared with an account at Read
- **THEN** the account's Shared with me lists the file with access Read

#### Scenario: Folder opened through a link

- **WHEN** a signed-in account resolves a Read link to a folder in someone else's My documents with `getExternalShareData`
- **THEN** the account's Shared with me lists the folder with access Read once the link has been resolved

#### Scenario: File of an archived room opened through a link

- **WHEN** a member of an archived room adds a file of it to Recent through the file's Read link, and the member is removed from the room after it is restored
- **THEN** the account's Shared with me does not list the file, while it lists a file of a room that was active when the link was used

#### Scenario: Shared by and owned by

- **WHEN** an entry is read through a share
- **THEN** `sharedBy` names who gave the access and `ownedBy` who owns the place it is shared from
- **AND** the listing filtered by `sharedBy` holds only what that one member handed out

#### Scenario: Parent the caller cannot open

- **WHEN** a file reached through a share lies in a folder the caller cannot open
- **THEN** the file reports the Shared with me section as its folder

#### Scenario: Sub-folder of another member's My documents

- **WHEN** a User reads a folder in the owner's My documents that was not shared with them
- **THEN** the request is refused (403)

#### Scenario: New-item count

- **WHEN** two files are shared with an account one after the other
- **THEN** the account's Shared with me reports 1 and then 2 new items — a newly shared file counts as new

#### Scenario: PDF form filter

- **WHEN** a docx, a plain PDF and a PDF form are shared with an account and the account lists Shared with me with the PDF form filter
- **THEN** only the PDF form is listed; with the PDF filter only the plain PDF is listed

### Requirement: The Recent section

The system SHALL keep a personal Recent section per account: the files the account opened, newest first,
files only. Files from My documents, rooms of every type and links are recorded, in an archived room not all; the listing accepts a folder-type filter. A file is recorded when opened through the file
handler and MAY be added with `addFileToRecent`, which needs read access and is idempotent. `deleteRecent`
SHALL clear the listed files from the caller's own history without checking access.

#### Scenario: File from My documents added to Recent

- **WHEN** an account adds a file from its My documents, or from a sub-folder of it, to Recent
- **THEN** the Recent listing contains the file exactly once

#### Scenario: File from a room added to Recent

- **WHEN** an account with at least Read access to a file in a room (the room owner, a member with any role, or a guest) adds it to Recent
- **THEN** the operation succeeds and the file is listed in Recent with its origin folder and room

#### Scenario: Another member's private file

- **WHEN** an account adds a file from another member's My documents that was not shared with it to Recent, an unauthenticated caller adds any file, or a file that does not exist is added
- **THEN** the answers are 403, 401 and 404 respectively

#### Scenario: Filtering by folder type

- **WHEN** the Recent listing is requested with the My documents folder type, the rooms folder types, one room type, or several types
- **THEN** only the files whose origin matches the requested types are listed — the filter narrows to My documents, to all rooms or to one room type

#### Scenario: Deleting from Recent

- **WHEN** an account deletes one or several files from its Recent, or a file that is not in it
- **THEN** the files are no longer listed and the call succeeds either way with no body; an unauthenticated caller is refused (401)

#### Scenario: History bounded

- **WHEN** an account has opened more than 1000 files
- **THEN** the server keeps at most the 1000 most recent marks of that account

## ADDED Requirements

### Requirement: A file of an archived room in Recent

A file of an archived room that the account can read only through a link SHALL NOT be recorded in the account's Recent, neither when it is opened nor with `addFileToRecent`, which still answers with the file. For a member of the room, its owner and a DocSpace admin the file SHALL be recorded as any other.

#### Scenario: File of an archived room opened through its link

- **WHEN** a portal User who is not a member calls `addFileToRecent` for a file of an archived room through its Read link, and later joins the restored room
- **THEN** the User's Recent does not list the file
- **AND** for a member of the archived room, its owner or a DocSpace admin the same call lists it
