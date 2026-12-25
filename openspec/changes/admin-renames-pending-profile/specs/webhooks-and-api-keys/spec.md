# Spec Delta

## MODIFIED Requirements

### Requirement: Which actions emit which events, and to whom

The server SHALL publish an event to every enabled subscription whose `triggers` is `0` or contains the event,
whose `targetId` (when set) equals the identifier of the entity, whose creator may still receive the event at
that moment (an active member whose current type may subscribe to it; a DocSpace admin while the Developer
Tools are restricted) and whose creator is allowed to see the entity. The creator always receives events
about their own actions.

#### Scenario: Visibility of the entity to the creator

- **WHEN** an event about a file, folder or room, about an account, or about a group is published
- **THEN** the subscription's creator must be able to read the entry, must be allowed to view that account, or must be a DocSpace admin or hold the right to read groups respectively
- **AND** a User's subscription to `file.created` or `folder.created` gets nothing for an entry in a room the User cannot read; a Room admin's subscription to `room.created` gets nothing for a room they are not in; a User gets `user.updated` about themselves and never about another member; a Room admin's subscription to `group.created` gets the event

#### Scenario: Actions that produce the events

- **WHEN** a product action is performed
- **THEN** `user.created` is produced by adding a member through the people API or signing up through a third-party account; `user.invited` by sending an invitation by e-mail, for every address not yet registered; `user.updated` by profile, status, type, culture, photo and activation changes and by closing one's own profile; `user.deleted` by deleting a member or by a reassignment that deletes the source profile; `group.created` and `group.deleted` once per group; `group.updated` only when the name, the manager or the members actually change — a call that repeats the current values publishes nothing
- **AND** `file.*` and `folder.*` by create, upload, edit, lock, rename, reorder, owner change, trash, delete, restore, copy and move of files and folders; `file.downloaded` and `folder.downloaded` by a bulk download, once per listed entry; `folder.restored` and `file.restored` by a move out of the trash
- **AND** `room.created` by creating a room that is not a room of AI Chat, from a template or by an import; `room.updated` by every room update, owner change, quota change, cover and logo change; `room.archived`, `room.deleted` and `room.restored` by room management; `room.copied` by copying or duplicating a room
- **AND** instead of `room.created`, `room.updated` and `room.deleted`, an AI agent and an AI project raise `agent.created`, `agent.updated` and `agent.deleted`, an Instructions room `skillSet.created`, `skillSet.updated` and `skillSet.deleted`, a Knowledge room `knowledgeBase.created`, `knowledgeBase.updated` and `knowledgeBase.deleted`; a copy or a duplicate of an Instructions room raises `skillSet.copied`, of a Knowledge room `knowledgeBase.copied`, not `room.copied` (an AI agent and an AI project cannot be copied or duplicated); archiving and unarchiving an AI agent raise `room.archived` and `room.restored` (no room of the AI hub section, an Instructions room, a Knowledge room or an AI project, is ever archived)
- **AND** linking or unlinking the sources of an AI project (`linkProjectSources`, `unlinkProjectSources`) raises `agent.updated` for the project only when a room is linked or unlinked, and choosing its model (`setProjectModel`) only when the model changes; the linked rooms raise no event of their own
- **AND** `form.submit`, `form.filled.out` and `form.stopped` as specified in `form-filling-workflow` ("Webhook events of the workflow"); the published contract lists, for every event, the exact REST operations that raise it and under which condition

#### Scenario: Conditions of the file, room and account events

- **WHEN** `moveBatchItems` merges a listed folder into a folder of the same name, `copyBatchItems` copies folders, `deleteFileVersions` gets an empty `versions`, `createRoomTemplate`, `createRoomFromTemplate` or `updateRoomsQuota` runs, or `updateMember` is called
- **THEN** the merged folder raises `folder.copied` instead of `folder.moved` and its subfolders and files `folder.moved` and `file.moved`; the contents of a copied folder raise `folder.copied` and `file.copied` only when the copy stays within one storage; the empty `versions` deletes the file and raises `file.deleted`
- **AND** a new template raises `room.created` (then `room.updated` with `quota`), a template or room built from an AI agent `agent.created` (and `agent.updated` with `quota`) instead; `updateRoomsQuota` raises for every listed room even when its quota stays the same `room.updated`, for an AI agent `agent.updated`, a skill set `skillSet.updated`, a knowledge base `knowledgeBase.updated`, and `folder.updated` for a listed folder
- **AND** `updateMember` raises `user.updated` on every call for the caller's own account, and for another account only when `disable` is sent, `isUser` changes the type or an account in the Pending activation status gets other names; an import raises no event for the users, groups and files it brings in

#### Scenario: Deletion payload describes the entity as it was

- **WHEN** a user, a group, a file or a folder is deleted
- **THEN** the `user.deleted`, `group.deleted`, `file.deleted` or `folder.deleted` payload is built before the deletion and sent after it, so it still carries the user's groups, the group's member count, the file's parent or the folder's file count

#### Scenario: Subscription not covering the event

- **WHEN** an event happens and a subscription's `triggers` mask does not contain it and is not `0`
- **THEN** no delivery is queued for that subscription

#### Scenario: Creator cannot see the entity

- **WHEN** a User's subscription covers `file.created` and another member creates a file the User cannot read
- **THEN** no delivery is queued for that subscription

#### Scenario: Creator no longer entitled

- **WHEN** the creator of a subscription has been terminated, demoted to a type the event is not available to, or is a User or Room admin while the Developer Tools are restricted
- **THEN** no delivery is queued for that subscription, although the creator could subscribe when it was saved

#### Scenario: Target limits the subscription

- **WHEN** a subscription has `targetId` set to the id of one user or one group and another user or group changes
- **THEN** no delivery is queued; the change of the target itself is delivered with `webhook.target` naming the id and the family (`user`, `group`); a subscription without a target carries no `webhook.target`
