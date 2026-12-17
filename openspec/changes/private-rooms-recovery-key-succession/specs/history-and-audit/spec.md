## MODIFIED Requirements

### Requirement: Actions that produce a history entry

The system SHALL write a history entry for a fixed set of tracked actions and for no others; an audit
event whose action is not tracked SHALL never appear in an entry history even when it references the
entry. The entry is written by the initiator of the action. The tracked set covers files, folders, room
lifecycle and settings, room links, room members, forms (see `form-filling-workflow`), AI agents, skill sets
and knowledge bases; an AI project and the entries inside it have no history.

#### Scenario: The complete tracked set

- **WHEN** an action of the tracked set is performed on an entry
- **THEN** a history entry is written for the file actions `FileCreated`, `FileUploaded`, `FileUploadedWithOverwriting`, `UserFileUpdated`, `FileRenamed`, `FileMoved`, `FileMovedWithOverwriting`, `FileMovedToTrash`, `FileCopied`, `FileCopiedWithOverwriting`, `FileVersionRemoved`, `FileDeleted`, `FileConverted`, `FileRestoreVersion`, `FileIndexChanged`, `FileLocked`, `FileUnlocked`, `FileCustomFilterEnabled`, `FileCustomFilterDisabled`, `FileSavedButUserQuotaExceeded`, `FileNotSavedDueToUserQuota`, `FileSavedButRoomQuotaExceeded`, `FileNotSavedDueToRoomQuota` and `FileKeysSet`
- **AND** an entry of `FileRestoreVersion` or `FileUploadedWithOverwriting` is shown with `action.id` `UserFileUpdated`, the action it is presented as
- **AND** for the folder actions `FolderCreated`, `FolderRenamed`, `FolderMoved`, `FolderMovedWithOverwriting`, `FolderCopied`, `FolderCopiedWithOverwriting`, `FolderMovedToTrash`, `FolderDeleted`, `FolderIndexChanged` and `FolderIndexReordered`
- **AND** for the room actions `RoomCreated`, `RoomCopied`, `RoomRenamed`, `RoomArchived`, `RoomUnarchived`, `AddedRoomTags`, `DeletedRoomTags`, `RoomLogoCreated`, `RoomLogoDeleted`, `RoomColorChanged`, `RoomCoverChanged`, `RoomIndexingEnabled`, `RoomIndexingDisabled`, `RoomLifeTimeSet`, `RoomLifeTimeDisabled`, `RoomDenyDownloadEnabled`, `RoomDenyDownloadDisabled`, `RoomWatermarkSet`, `RoomWatermarkDisabled` and `RoomIndexExportSaved`
- **AND** for the link actions `RoomExternalLinkCreated`, `RoomExternalLinkRenamed`, `RoomExternalLinkDeleted` and `RoomExternalLinkRevoked`
- **AND** for the member actions `RoomCreateUser`, `RoomUpdateAccessForUser`, `RoomRemoveUser`, `RoomChangeOwner`, `RoomUserAddedByOrganization`, `RoomGroupAdded`, `RoomUpdateAccessForGroup`, `RoomGroupRemove` and `RoomInviteResend`
- **AND** for the form actions `FormSubmit`, `FormOpenedForFilling`, `FormStartedToFill`, `FormPartiallyFilled`, `FormCompletelyFilled` and `FormStopped`, the agent actions `AgentCreated` and `AgentRenamed` (an AI agent room; an AI project writes them to the audit trail only), the skill set actions `SkillSetCreated`, `SkillSetRenamed` and `SkillSetCopied` (an Instructions room) and the knowledge base actions `KnowledgeBaseCreated`, `KnowledgeBaseRenamed` and `KnowledgeBaseCopied` (a Knowledge room)

#### Scenario: Room creation, rename, archive and restore

- **WHEN** a room is created, renamed through `PUT rooms/{id}`, archived and then restored from the archive
- **THEN** the room history contains `RoomCreated`, `RoomRenamed`, `RoomArchived` and `RoomUnarchived`, each with the owner as initiator

#### Scenario: Files inside a room

- **WHEN** a file is created, uploaded through `POST files/{folderId}/upload` or through a chunked upload session, renamed, moved or copied to another room, moved to trash, deleted permanently, locked and unlocked, or its index is changed in an indexed room
- **THEN** the room history contains `FileCreated`, `FileUploaded`, `FileRenamed`, `FileMoved` / `FileCopied` (in the source room), `FileMovedToTrash`, `FileDeleted`, `FileLocked`, `FileUnlocked` and `FileIndexChanged`

#### Scenario: Folders inside a room and in My documents

- **WHEN** a subfolder is created, renamed, moved or copied to another room, moved to trash or deleted permanently, or a folder is created inside My documents
- **THEN** the history of the room (or of the My documents subfolder) contains `FolderCreated`, `FolderRenamed`, `FolderMoved` / `FolderCopied`, `FolderMovedToTrash` and `FolderDeleted`
- **AND** `SetFolderOrder` on a subfolder of an indexed room writes `FolderIndexChanged` into the subfolder's own history

#### Scenario: Room settings

- **WHEN** tags are added and removed, a logo is set and deleted, the icon colour or the cover is changed, a lifetime is set and disabled, indexing is enabled and disabled, an indexed room is reordered, a watermark is set and disabled, download is restricted and allowed again
- **THEN** the room history contains `AddedRoomTags`, `DeletedRoomTags`, `RoomLogoCreated`, `RoomLogoDeleted`, `RoomColorChanged`, `RoomCoverChanged`, `RoomLifeTimeSet`, `RoomLifeTimeDisabled`, `RoomIndexingEnabled`, `RoomIndexingDisabled`, `FolderIndexReordered`, `RoomWatermarkSet`, `RoomWatermarkDisabled`, `RoomDenyDownloadEnabled`, `RoomDenyDownloadDisabled`

#### Scenario: Room links

- **WHEN** a Public room is created, an additional link is created and renamed, the primary link is revoked (`access: None`) and an additional link is deleted (`access: None`)
- **THEN** the room history contains `RoomExternalLinkCreated` (written at room creation for the primary link), `RoomExternalLinkRenamed`, `RoomExternalLinkRevoked` and `RoomExternalLinkDeleted`

#### Scenario: Members, groups, owner and invitations

- **WHEN** a user is invited with Read, changed to Content creator and removed (`access: None`); a group is invited, changed to Editing and removed; the room owner is changed through `changeFileOwner`; invitations are resent
- **THEN** the room history contains `RoomCreateUser`, `RoomUpdateAccessForUser`, `RoomRemoveUser`, `RoomGroupAdded`, `RoomUpdateAccessForGroup`, `RoomGroupRemove`, `RoomChangeOwner` and `RoomInviteResend`

#### Scenario: User type change is not room history

- **WHEN** a member of the room is promoted to DocSpace admin through `people/type`
- **THEN** the room history does not contain `UsersUpdatedType`

#### Scenario: Member added by the organization

- **WHEN** a recovery administrator adds a user to a private room with
  `PUT privacyroom/recoveryKey/rooms/{roomId}/members`
- **THEN** the room history contains `RoomUserAddedByOrganization` and no `RoomCreateUser` for that user
