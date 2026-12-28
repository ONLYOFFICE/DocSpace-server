# people-and-groups Specification

## Purpose

Defines the accounts and groups of a portal as API objects: reading and editing a profile, its language, its
email address and its photo, the per-account theme, the searches over people and over the groups and accounts
an entry can be shared with, the jobs that reassign or erase the data of a user and watch a type conversion,
linking and unlinking third-party identities on a profile, and creating, editing and filling groups.

Cross-references, not repeated here: which user type may do what in general is `user-type-permissions`;
invitations and invitation links are `invitations`; the audit records are `history-and-audit`; user quota is
`quotas`. Passwords, signing in, two-factor authentication and account recovery belong to a separate
capability; third-party accounts appear here only as profile operations.

Sources: the integration tests of `products/ASC.People/Tests`, the OpenAPI contract
`sdk/docspace-api-spec/docspace-backend.yaml` (operations named by `operationId`), and the product code where
the tests stop. Evidence per requirement, differences and suspected defects are in `verification.md` next to
this file. Every operation here answers 401 to an anonymous caller unless the requirement says otherwise.

## Requirements

### Requirement: Reading another profile by ID

`getProfileByUserId` SHALL return the profile to the Owner, a DocSpace admin and a Room admin, and SHALL answer 403 to a User or a Guest asking for another account. An unknown or deleted ID SHALL answer 404.

#### Scenario: Room admin reads a profile

- **WHEN** a Room admin calls `getProfileByUserId` for a Room admin
- **THEN** the answer holds that account's `id` and `email`

#### Scenario: User asks for the Owner

- **WHEN** a User or a Guest calls `getProfileByUserId` for the Owner
- **THEN** the answer is 403 "Access denied"

#### Scenario: Deleted profile

- **WHEN** the profile has been removed through `removeUsers`
- **THEN** `getProfileByUserId` answers 404

### Requirement: Reading a profile by email

`getProfileByEmail` (`GET people/email`) SHALL return the caller's own profile to every user type and another account's profile only to a caller allowed to see that account. A User or a Guest looking up someone else SHALL get 403, and an address no account holds SHALL get 404.

#### Scenario: Own address

- **WHEN** any user type looks up their own email
- **THEN** the answer is the caller's own profile

#### Scenario: Someone else's address

- **WHEN** a User or a Guest looks up another member's email
- **THEN** the answer is 403 "Access denied"

#### Scenario: Encrypted address

- **WHEN** `email` is empty and `encemail` is given
- **THEN** the server decrypts `encemail` and looks up that address; with neither parameter the answer is 400

### Requirement: Own profile and profile list

`getSelfProfile` SHALL return the caller's own profile to every user type, and `getAllProfiles` SHALL list members with their type flags to the Owner and DocSpace admins and answer 403 to a User or a Guest.

#### Scenario: Guest reads own profile

- **WHEN** a Guest calls `getSelfProfile`
- **THEN** the profile comes back without a personal folder

#### Scenario: User lists profiles

- **WHEN** a User or a Guest calls `getAllProfiles`
- **THEN** the answer is 403

### Requirement: Checking whether an email is taken

`checkUserExistsByEmail` (`GET people/exists`) SHALL tell an authenticated caller or the holder of an invitation or guest-share confirmation key whether an address belongs to an account and, when it does, that account's status, also `Pending` for an invitation not yet accepted and `Terminated` for a deactivated profile, which still holds its address. A missing, blank or malformed address SHALL answer 400.

#### Scenario: Address in use

- **WHEN** the address belongs to a profile
- **THEN** the answer has `exists` true and the `status` of that profile

#### Scenario: Free address

- **WHEN** no profile holds the address
- **THEN** the answer has `exists` false and no `status`

#### Scenario: Pending or deactivated holder

- **WHEN** the address belongs to an invited account that has not accepted, or to a deactivated profile
- **THEN** the answer has `exists` true and the `status` `Pending` or `Terminated`

### Requirement: Token diagnostics

`getClaims` (`GET people/tokendiagnostics`) SHALL return to an authenticated caller the name of their identity and the list of its claims, each as `type:value`.

#### Scenario: Reading own claims

- **WHEN** an authenticated caller calls `getClaims`
- **THEN** the answer holds `name` and `claims` of the identity of that request

### Requirement: Editing a profile

`updateMember` SHALL let every user type change their own names. First and last names SHALL be validated: a name such as `12345` answers 400 "Incorrect firstname or lastname", an overlong one 400, and an unknown ID 404.

#### Scenario: Own names change

- **WHEN** a member of any type sends new letters-only `firstName` and `lastName` for themselves
- **THEN** the answer holds both names and `displayName` built from them

#### Scenario: Invalid name

- **WHEN** `firstName` is `12345`
- **THEN** the answer is 400 and the name is not stored

#### Scenario: Apostrophe accepted

- **WHEN** a member sets their own `lastName` to `O’Brien` (typographic apostrophe) or `O'Brien`
- **THEN** the name is stored as sent

#### Scenario: Full stop refused

- **WHEN** a member sets their own `firstName` to `J. R.` or `example.com` under the name rule the installation ships
- **THEN** the answer is 400 "Incorrect firstname or lastname"

### Requirement: Nobody else edits the Owner

`updateMember` MUST refuse any caller other than the Owner who targets the Owner's profile with 403.

#### Scenario: DocSpace admin edits the Owner

- **WHEN** a DocSpace admin, Room admin, User or Guest calls `updateMember` for the Owner
- **THEN** the answer is 403 "Access denied"

### Requirement: Interface language of a profile

`updateMemberCulture` SHALL change only the caller's own language. Every other caller, the Owner and DocSpace admins included, SHALL get 403. An overlong culture name SHALL answer 400 and an unknown ID 404.

#### Scenario: Own language

- **WHEN** a member of any type sends `es` for themselves
- **THEN** the answer holds `cultureName` `es`

#### Scenario: Owner changes someone else's language

- **WHEN** the Owner calls `updateMemberCulture` for another member
- **THEN** the answer is 403 "Access denied"

### Requirement: Deleting one disabled profile

`deleteMember` SHALL delete only a disabled account and return its profile. An account that is not disabled SHALL answer 403, and an unknown ID 404. Who may delete which type is in `user-type-permissions`. When the OAuth service fails or does not answer, the call SHALL answer 502 and keep the account; when the data deletion queue is busy, 503 with `Retry-After`, keeping the account. An account whose row is deleted SHALL get its audit record and its data deletion job.

#### Scenario: Disabled member

- **WHEN** the Owner or a DocSpace admin deletes a disabled Room admin, User or Guest
- **THEN** the answer holds the deleted account's `id`

#### Scenario: Active guest

- **WHEN** the Owner deletes a Guest who is not disabled
- **THEN** the answer is 403

### Requirement: Deleting several disabled profiles

`removeUsers` (`PUT people/delete`) SHALL delete the disabled accounts listed in `userIds` and return them, SHALL answer 403 when an account is not disabled or the caller is not an administrator, and SHALL answer 400, not a server error, when the list is missing. It deletes the accounts one by one: an OAuth refusal (403), an OAuth failure (502) or a busy data deletion queue (503) stops it at that account, and the accounts before it stay deleted with their audit record.

#### Scenario: Two disabled members

- **WHEN** the Owner or a DocSpace admin removes a disabled Room admin and a disabled User
- **THEN** the answer lists both with `status` Terminated and their type flags

#### Scenario: Wrong field name

- **WHEN** the body carries `userId` instead of `userIds`
- **THEN** the answer is 400

### Requirement: Deleted profile leaves the contact list

A deleted profile SHALL no longer appear in `getAllProfiles`, including when its content had been reassigned first.

#### Scenario: Reassigned, then deleted

- **WHEN** a disabled user's content is reassigned and the user is deleted
- **THEN** `getAllProfiles` does not list that user

### Requirement: Disabling and re-enabling accounts

`updateUserStatus` SHALL set the given status on the listed accounts and return them with their type flags unchanged. The permissions are in `user-type-permissions`.

#### Scenario: Owner disables one account of each type

- **WHEN** the Owner sends a Guest, a User, a Room admin and a DocSpace admin with status Terminated
- **THEN** the answer lists the four with `status` Terminated and each keeps its type flag

### Requirement: Listing accounts by status

`getByStatus` SHALL list accounts of the given status to the Owner and DocSpace admins, SHALL give a Room admin the accounts visible to them and an empty list for disabled accounts, and SHALL answer 403 to a User or a Guest.

#### Scenario: Room admin asks for disabled accounts

- **WHEN** a Room admin calls `getByStatus` with Terminated
- **THEN** the answer is 200 with no accounts

#### Scenario: User asks for active accounts

- **WHEN** a User calls `getByStatus` with Active
- **THEN** the answer is 403

### Requirement: Activation status through a confirmation link

`updateUserActivationStatus` SHALL accept only a caller authorised by an activation confirmation key and only a list naming that caller alone; any other list SHALL answer 400. It SHALL store the status and return the caller's profile.

#### Scenario: Someone else's ID

- **WHEN** the list holds an ID other than the caller's, or more than one ID
- **THEN** the answer is 400

#### Scenario: Owner confirms for the first time

- **WHEN** the portal Owner sets Activated for the first time on this portal
- **THEN** the welcome letter for administrators is sent once

### Requirement: Who may start an email change

`sendEmailChangeInstructions` (`POST people/email`) SHALL allow every user type on their own account, the Owner on anyone else's, and a DocSpace admin on Room admins, Users and Guests. All other pairs, including a DocSpace admin on another DocSpace admin or on the Owner, SHALL answer 403.

#### Scenario: Member on self

- **WHEN** a Room admin, User or Guest targets their own account
- **THEN** the answer is 200 with the instructions-sent message

#### Scenario: Peer administrator

- **WHEN** a DocSpace admin targets another DocSpace admin or the Owner
- **THEN** the answer is 403 "Access denied"

### Requirement: Immediate change versus instructions

`sendEmailChangeInstructions` SHALL change the address at once when the caller is the Owner or a DocSpace admin, and SHALL only send a letter when the caller is anyone else. The response text is the same in both cases. The activation instructions an address got within the repeat period SHALL not be sent to it again.

#### Scenario: Owner changes their own address

- **WHEN** the Owner sends a new `email` for themselves
- **THEN** the answer is 200 and signing in with the new address works

#### Scenario: Member changes their own address

- **WHEN** a User sends a new `email` for themselves
- **THEN** the answer is 200, the letter goes out and the stored address stays until the link is followed

#### Scenario: Address switched back and forth

- **WHEN** an administrator moves an account between two addresses six times in a row
- **THEN** every call succeeds, and each address gets its activation instructions once

### Requirement: Validation of an email change

`sendEmailChangeInstructions` SHALL answer 400 to a malformed address or one longer than 255 characters, to an address another account holds and to an administrator's call with the current address, and SHALL answer 404 to an unknown, disabled or pending target.

#### Scenario: Malformed address

- **WHEN** `email` is not a valid address
- **THEN** the answer is 400 naming the Email field

#### Scenario: Unknown target

- **WHEN** `userId` matches no account
- **THEN** the answer is 404 "The user could not be found"

### Requirement: Applying an email change from a link

`changeUserEmail` (`PUT people/{userId}/email`) SHALL accept only a caller authorised by an email-change confirmation key, SHALL refuse a disabled or pending account and any caller other than the Owner on the Owner's account with 403, and SHALL store the new address in lower case and mark the account activated.

#### Scenario: Link followed

- **WHEN** the key holder sends a valid new address for an active account
- **THEN** the answer is the profile with that address

#### Scenario: Empty address

- **WHEN** neither `email` nor `encEmail` yields an address
- **THEN** the answer is 400

### Requirement: Reading a user photo

`getMemberPhoto` SHALL return the photo URLs of the caller's own profile to every user type, of any profile to the Owner and DocSpace admins, and of any profile except a Guest's to a Room admin. A User or a Guest asking for another account SHALL get 403, and an unknown ID 404.

#### Scenario: Room admin and a guest

- **WHEN** a Room admin asks for a Guest's photo
- **THEN** the answer is 403 "Access denied"

#### Scenario: User and another account

- **WHEN** a User or a Guest asks for anyone else's photo
- **THEN** the answer is 403 "Access denied"

### Requirement: Uploading a photo

`uploadMemberPhoto` SHALL let every user type upload an image for their own profile. With `autosave` the image becomes the avatar and the answer carries its URLs; without it the image is kept as a temporary file and the answer carries its name.

#### Scenario: Own avatar

- **WHEN** any user type uploads an image to their own ID
- **THEN** the answer has `success` true

### Requirement: A refused upload answers 200

`uploadMemberPhoto` SHALL report a refused file part in the body with `success` false rather than through the status code, except that a request with no file part at all SHALL answer 400 and an anonymous one 401.

#### Scenario: Someone else's profile

- **WHEN** any user type, the Owner included, uploads to another account's ID
- **THEN** the answer is 200 with `success` false and `message` "Security error."

#### Scenario: Image too large

- **WHEN** the file is larger than the limit
- **THEN** the answer is 200 with `success` false and a message that the maximum size (5 MB) is exceeded

#### Scenario: Unsupported type

- **WHEN** the file is an SVG image
- **THEN** the answer is 200 with `success` false

#### Scenario: No file part

- **WHEN** the multipart body has no file part
- **THEN** the answer is 400

### Requirement: Setting a photo from a URL

`updateMemberPhoto` (`PUT people/{userId}/photo`) SHALL work only on the caller's own profile: any other ID SHALL answer 403, an empty `files` 400 and an unknown ID 404. The server downloads the image itself after validating the URL and answers 403 to a refused URL.

#### Scenario: Administrator on another profile

- **WHEN** an administrator calls `updateMemberPhoto` for another account
- **THEN** the answer is 403

#### Scenario: Same URL as the current photo

- **WHEN** `files` equals the current photo's address
- **THEN** nothing is downloaded and the current URLs are returned

### Requirement: Cropping a photo

`createMemberPhotoThumbnails` SHALL work only on the caller's own profile. With `tmpFile` it SHALL make that temporary upload the avatar using the given area, and without it SHALL rebuild the sizes of the current avatar. Another ID SHALL answer 403, and an unknown ID or temporary file 404.

#### Scenario: Temporary upload becomes the avatar

- **WHEN** the caller sends `tmpFile` from an upload without `autosave`, with `width` and `height` zero
- **THEN** the whole image becomes the avatar, the temporary file is removed and the URLs are returned

### Requirement: Deleting a photo

`deleteMemberPhoto` SHALL remove the avatar of the caller's own profile for every user type. Any other caller, administrators included, SHALL get 403, and an unknown ID 404.

#### Scenario: Own photo

- **WHEN** a member of any type deletes their own photo
- **THEN** the answer is 200 with the URLs

#### Scenario: Owner on another profile

- **WHEN** the Owner deletes another account's photo
- **THEN** the answer is 403 "Access denied"

### Requirement: People search reads the stored names

The text filter of the people searches SHALL match the stored names and email address directly, not a search index, so an empty result is a real miss. The `displayName` of a profile SHALL be plain text, built from the stored names without HTML encoding, in the full profile and in the short one; every webhook payload that names a person keeps it HTML-encoded.

#### Scenario: Name with an apostrophe

- **WHEN** a profile's surname is `O'Hara`
- **THEN** its `displayName` in `updateMember`, `getProfileByUserId` and `getSimpleByFilter` is the first name, a space and `O'Hara`, not `O&#39;Hara`

### Requirement: Filtered people lists

`getSimpleByFilter` and `searchUsersByExtendedFilter` SHALL find accounts of every type for the Owner and DocSpace admins, SHALL hide from a Room admin a Guest invited by someone else, and SHALL answer 403 to a User or a Guest.

#### Scenario: Room admin and someone else's guest

- **WHEN** a Room admin filters by the name of a Guest the Owner invited
- **THEN** the guest is not in the answer

#### Scenario: User filters

- **WHEN** a User or a Guest calls either operation
- **THEN** the answer is 403 "Access denied"

### Requirement: Type flags in search results

`searchUsersByExtendedFilter` SHALL report each account's type through its flags, and the Owner SHALL be `isOwner` only.

#### Scenario: Searching for the Owner

- **WHEN** a caller finds the Owner through `searchUsersByExtendedFilter`
- **THEN** `isOwner` is true and `isAdmin`, `isRoomAdmin`, `isVisitor` and `isCollaborator` are false

### Requirement: Administrator-only searches

`getSearch`, `searchUsersByQuery` and `searchUsersByStatus` SHALL be available to the Owner and DocSpace admins only and SHALL answer 403 to a Room admin, a User or a Guest.

#### Scenario: Administrator finds any type

- **WHEN** the Owner or a DocSpace admin searches by email or name through `getSearch` or `searchUsersByQuery`
- **THEN** accounts of every type are found

#### Scenario: Room admin searches

- **WHEN** a Room admin calls any of the three
- **THEN** the answer is 403 "Access denied"

### Requirement: Searching by status

`searchUsersByStatus` SHALL look only among accounts of the status in the route.

#### Scenario: User gets disabled

- **WHEN** a User is found with status Active and is then disabled
- **THEN** the same search with status Terminated finds that user

### Requirement: People an entry can be shared with

`getUsersWithRoomShared`, `getUsersWithFoldersShared` and `getUsersWithFilesShared` SHALL answer to any non-guest caller who can read the entry. A User without access to it and every Guest, even one invited to the room, SHALL get 403; an unknown entry SHALL get 404.

#### Scenario: Invited User

- **WHEN** a User invited to a room filters by a fellow member's name
- **THEN** that member is found

#### Scenario: Invited Guest

- **WHEN** a Guest invited to the room calls `getUsersWithRoomShared`
- **THEN** the answer is 403 "Access denied"

### Requirement: Accounts and groups an entry can be shared with

`getAccountsEntriesWithRoomsShared`, `getAccountsEntriesWithFoldersShared` and `getAccountsEntriesWithFilesShared` SHALL answer only to a caller who can manage access to the entry and SHALL answer 403 to everyone else, including a User with editing access and a DocSpace admin outside the room.

#### Scenario: Room manager

- **WHEN** a Room admin who manages the room filters by a member's name
- **THEN** the single matching entry comes back

#### Scenario: Member with editing access

- **WHEN** a User with editing access calls the operation for a file in the room
- **THEN** the answer is 403 "Access denied"

#### Scenario: DocSpace admin outside the room

- **WHEN** a DocSpace admin who is not in the Owner's room calls the operation
- **THEN** the answer is 403 "Access denied"

### Requirement: Whom the share search offers a User or a Guest

For a User or a Guest, `getUsersWithRoomShared`, `getUsersWithFoldersShared`, `getUsersWithFilesShared` and the accounts part of the three accounts searches SHALL offer only the accounts it works with: the owners and members of its rooms, directly or through a group, and, when it may see the entry's access list, the accounts with a granting record on the entry or a parent folder. The Owner, DocSpace admins and Room admins SHALL be offered every member.

#### Scenario: Co-member and stranger

- **WHEN** a User searches for a member of one of its rooms and for an account it shares nothing with
- **THEN** the member is offered and the stranger is not, by name and by email

#### Scenario: Owner of its room

- **WHEN** a User is a member of a room another account owns
- **THEN** that owner is offered

#### Scenario: Archived room

- **WHEN** the room the User shares with a member is moved to the archive
- **THEN** that member is still offered

### Requirement: What does not make an account known

A Restrict record SHALL make nobody known in the share search: not a room the caller is restricted from, personally or through its group, not a member or a group restricted from a room, and not an account whose record on the entry denies access. A group's manager who is no member and the recipients of a room template SHALL not count either. A member restricted from one room SHALL still be known through another room.

#### Scenario: Member restricted from the room

- **WHEN** a member of the caller's room is restricted from it, directly or as a member of a group in the room
- **THEN** the User is not offered that member

#### Scenario: Manager of a group in the room

- **WHEN** a group in the caller's room has a manager who is not its member
- **THEN** the User is offered the members of the group but not that manager

#### Scenario: Room template

- **WHEN** a User was given a room template together with other recipients
- **THEN** those recipients are not offered

### Requirement: Access state in the share search

The `shared` flag and the `includeShared` and `excludeShared` filters of the share search SHALL tell who has access only to a caller who may see the entry's access list: any reader of a room, otherwise who may manage access to the entry. For any other caller `shared` SHALL be false, `includeShared` SHALL return nothing with a total of 0 and `excludeShared` SHALL remove nobody. `shared` SHALL also be true for the owner and for an account whose record denies access.

#### Scenario: Reader of a file

- **WHEN** a User with read access to a file, in My documents, in a room or in a public room, searches for accounts the file is shared with
- **THEN** no other recipient is offered for that record alone, every `shared` is false and `includeShared` returns nothing

### Requirement: Guests and inviters in the share search

A caller who is not a DocSpace admin SHALL be offered only the guests related to it and, with `area` set to All, the guests it sees on the entry's access list; a guest met only in a room SHALL not be offered. An `inviterId` naming another account SHALL be ignored for every caller except a DocSpace admin.

#### Scenario: Guest met in a room

- **WHEN** a User shares a room with a guest it is not related to
- **THEN** that guest is not offered

#### Scenario: Inviter filter

- **WHEN** a Room admin or a User filters by the `inviterId` of another account
- **THEN** the filter is ignored, while a DocSpace admin gets only the accounts that account invited

### Requirement: Profiles in the share search

For a User or a Guest, the share search SHALL return another account with only its id, names, email, avatars, type flags, status and `shared`, without contacts, phones, location, notes or groups. The Owner, DocSpace admins and Room admins SHALL get the full profile.

#### Scenario: User searches

- **WHEN** a User finds a member whose profile has a location, notes and contacts
- **THEN** none of them is in the answer, while a Room admin gets them

### Requirement: Accounts search needs a text

The accounts-and-groups searches SHALL return an empty list with a zero total when `filterValue` is empty, instead of listing everything.

#### Scenario: No filter value

- **WHEN** a caller who can manage access sends no `filterValue`
- **THEN** the answer is 200 with no entries and a total of zero

### Requirement: Theme of an account

`getPortalTheme` and `changePortalTheme` (`people/theme`) SHALL read and set the theme of the calling account, for every user type. The default SHALL be `System`; `Base`, `Dark` and `System` SHALL be accepted.

#### Scenario: Fresh account

- **WHEN** a member who has never changed the theme calls `getPortalTheme`
- **THEN** `theme` is System

#### Scenario: Switching through the themes

- **WHEN** any user type sets Base, then Dark, then System
- **THEN** each answer holds the theme just set

### Requirement: Plugin theme of an account

`changePortalTheme` SHALL keep, next to the theme, an optional `pluginTheme` of at most 255 characters as given: the web client writes `<plugin name>:<theme key>`, and the server checks neither that format nor the plugin. `getPortalTheme` and `getSelfProfile` SHALL return it as `pluginTheme`. A change without `pluginTheme`, or with a blank one of at most 255 characters, SHALL clear it.

#### Scenario: Plugin theme

- **WHEN** a member sets Dark with `pluginTheme` `sepia-theme:sepia`
- **THEN** the answer, `getPortalTheme` and `getSelfProfile` all hold Dark and that plugin theme

#### Scenario: Plain theme clears the plugin theme

- **WHEN** a member who has a plugin theme sets Base without `pluginTheme`, with an empty one, or with up to 255 spaces
- **THEN** `getPortalTheme` holds Base and no plugin theme

#### Scenario: Longest plugin theme

- **WHEN** a member sends a `pluginTheme` of 255 characters with no colon
- **THEN** the answer and `getPortalTheme` hold that value

#### Scenario: Plugin theme too long

- **WHEN** a member sends a `pluginTheme` of 256 characters, letters or spaces
- **THEN** the answer is 400 and its message names the field

### Requirement: Whether a reassignment is necessary

`necessaryReassign` SHALL tell the Owner or a DocSpace admin whether a user still holds rooms, or for a conversion to Guest shared entries. A non-administrator SHALL get 403, and so SHALL a DocSpace admin asking about a DocSpace admin.

#### Scenario: Rooms exist

- **WHEN** the Owner or a DocSpace admin asks and rooms exist
- **THEN** the answer is true

#### Scenario: Room admin asks

- **WHEN** a Room admin, User or Guest calls `necessaryReassign`
- **THEN** the answer is 403 "Access denied"

### Requirement: Starting a data reassignment

`startReassign` SHALL queue the transfer of a disabled user's data to an active Room admin or DocSpace admin and return the running job. An active source, the Owner, the caller or an unsuitable recipient SHALL answer 400; a non-administrator SHALL get 403.

#### Scenario: Disabled source

- **WHEN** the Owner or a DocSpace admin reassigns a disabled Room admin's data to themselves
- **THEN** the job comes back with `isCompleted` false and an empty `error`

#### Scenario: Active source

- **WHEN** the source account is not disabled
- **THEN** the answer is 400 "Can not reassign data"

### Requirement: Watching a data reassignment

`getReassignProgress` SHALL report the job to the Owner and to a DocSpace admin, until it reaches Completed with an empty `error`. A non-administrator SHALL get 403, and so SHALL a DocSpace admin asking about another DocSpace admin or a People administrator, also after the job deleted that profile.

#### Scenario: Polling to the end

- **WHEN** the Owner polls after `startReassign`
- **THEN** the status reaches Completed and `error` is empty

#### Scenario: Peer administrator's job

- **WHEN** a DocSpace admin asks about a job for another DocSpace admin started by the Owner
- **THEN** the answer is 403 "Access denied"

#### Scenario: People administrator's job

- **WHEN** a DocSpace admin reads or cancels the reassignment of a disabled People administrator
- **THEN** the answer is 403 "Access denied"

### Requirement: Cancelling a data reassignment

`terminateReassign` SHALL cancel the queued job and return it with `isCompleted` true and status Canceled. A non-administrator SHALL get 403, and so SHALL a DocSpace admin on the job of another DocSpace admin or a People administrator, also after the job deleted that profile.

#### Scenario: Owner cancels

- **WHEN** the Owner cancels a job just started
- **THEN** the answer has status Canceled and an empty `error`

#### Scenario: Cancelled while it waits

- **WHEN** the Owner cancels a reassignment that waits for another reassignment to end
- **THEN** the answer has status Canceled, and the job does not run: the data stays with its owner
- **AND** if the message of the cancel does not reach the process that holds the job, the answer is the same and the job still runs

### Requirement: Starting a data removal

`startRemove` SHALL queue the erasure of a disabled user's data and return the running job. The rooms of that user SHALL
pass to the caller, except a private room, which follows the `private-rooms` requirement "A deleted user's private room goes
to someone holding a key". The Owner, the caller, an account that is not disabled or an unknown ID SHALL answer 400; a
non-administrator SHALL get 403, and so SHALL a DocSpace admin for another DocSpace admin or a People administrator.

#### Scenario: Room owner removed

- **WHEN** the Owner removes the data of a disabled DocSpace admin or Room admin who owns a room
- **THEN** the job runs to completion and the room's `ownedBy` is the Owner

### Requirement: Watching and cancelling a data removal

`getRemoveProgress` SHALL report the removal job to the Owner and DocSpace admins, and `terminateRemove` SHALL let them cancel one that `startRemove` queued while it waits and the account exists. A removal that already runs, or that the deletion of the account queued or took over, goes on; the call still answers 200. A Room admin, User or Guest SHALL get 403, and so SHALL a DocSpace admin on the job of another DocSpace admin or a People administrator, also after the job deleted that profile.

#### Scenario: Reading the job

- **WHEN** the Owner, or a DocSpace admin on the job of an account that is neither a DocSpace admin nor a People administrator, reads the job after `startRemove`
- **THEN** `error` is empty

#### Scenario: Cancelling

- **WHEN** the Owner, or a DocSpace admin on the job of an account that is neither a DocSpace admin nor a People administrator, calls `terminateRemove`
- **THEN** the call succeeds
- **AND** a removal started with `startRemove` that still waits for another removal to end does not run, unless the message of the cancel does not reach the process that holds it: then it still runs

#### Scenario: Account already deleted

- **WHEN** the Owner deletes an account and calls `terminateRemove` while the removal of its data waits for another removal to end
- **THEN** the call succeeds, the removal still runs and the room of the account passes to the Owner

#### Scenario: Account being deleted

- **WHEN** the Owner calls `terminateRemove` after the deletion of an account has queued the removal of its data and before the account is gone
- **THEN** the call succeeds, the removal still runs and the room of the account passes to the Owner
- **AND** the same holds if a removal from `startRemove` already waited: the deletion takes it over and queues no other one

#### Scenario: Deletion of the account failed

- **WHEN** the deletion of an account fails after it has queued the removal, for example with 503 while the queue is busy, and the account still exists
- **THEN** `terminateRemove` succeeds and leaves the waiting removal, which deletes the data of the account and keeps the account
- **AND** a repeated `deleteMember` finishes the deletion

#### Scenario: Non-administrator

- **WHEN** a Room admin, User or Guest calls either operation
- **THEN** the answer is 403 "Access denied"

#### Scenario: Peer administrator's removal

- **WHEN** a DocSpace admin calls either operation for a disabled DocSpace admin
- **THEN** the answer is 403 "Access denied"

#### Scenario: People administrator's removal

- **WHEN** a DocSpace admin starts, reads or cancels the removal of a disabled People administrator
- **THEN** the answer is 403 "Access denied", and the Owner may start it

### Requirement: Asking to delete one's own profile

`sendInstructionsToDelete` (`PUT people/self/delete`) SHALL send the caller a confirmation letter and name the caller's address in the answer. The Owner and an LDAP account SHALL get 403. A repeat within the repeat period (see `notifications`) SHALL get the same answer and send no second letter; the first link stays valid.

#### Scenario: Member asks

- **WHEN** a DocSpace admin, Room admin, User or Guest calls the operation
- **THEN** the answer holds the caller's email

#### Scenario: Owner asks

- **WHEN** the Owner calls the operation
- **THEN** the answer is 403 "Access denied"

#### Scenario: Repeated request

- **WHEN** a member calls the operation six times in a row
- **THEN** every answer holds the caller's email, and one letter goes out

### Requirement: Closing one's own profile through the confirmation link

`deleteProfile` (`DELETE people/@self`) SHALL be authorised only by the confirmation link `sendInstructionsToDelete` sends. It SHALL set the caller's status to Terminated, end its sessions, notify the DocSpace admins, keep its rooms, files and groups, and return the profile. The Owner and an LDAP or system account SHALL get 403; an invalid or expired link, a repeat with the same link or an account that no longer exists SHALL get 401.

#### Scenario: Confirmed request

- **WHEN** a User signs the request with the confirmation link
- **THEN** the answer is the profile with status Terminated and the account can no longer sign in

#### Scenario: Repeat

- **WHEN** the same link is used a second time
- **THEN** the answer is 401

### Requirement: Deleting a guest's personal folder

`startDeletePersonalFolder` SHALL queue the deletion of the caller's personal folder only for a Guest who has one. Every other user type, and a Guest without such a folder, SHALL get 403.

#### Scenario: Not a guest

- **WHEN** the Owner, a DocSpace admin, a Room admin or a User calls the operation
- **THEN** the answer is 403 "Access denied"

#### Scenario: Guest without a personal folder

- **WHEN** a Guest whose personal folder was never created calls the operation
- **THEN** the answer is 403 "Access denied"

### Requirement: Watching the personal folder deletion

`getDeletePersonalFolderProgress` SHALL report the job of the calling account only, and SHALL answer 200 with an empty body when nothing is queued for it.

#### Scenario: Nothing queued

- **WHEN** a caller with no queued deletion polls
- **THEN** the answer is 200 with an empty body

### Requirement: Watching a type conversion

`getUserTypeUpdateProgress` SHALL report a conversion started by `startUserTypeUpdate` to the Owner and DocSpace admins, ending with `isCompleted` true, `percentage` 100 and an empty `error`. A Room admin, User or Guest SHALL get 403, and so SHALL a DocSpace admin on the conversion of another DocSpace admin while the job has not changed that type. Who may convert whom is in `user-type-permissions`.

#### Scenario: Polling to the end

- **WHEN** the Owner polls a demotion of a DocSpace admin to User
- **THEN** the job ends complete at 100 percent with no error

#### Scenario: Room admin polls

- **WHEN** a Room admin, User or Guest calls the operation
- **THEN** the answer is 403 "Access denied"

#### Scenario: Peer administrator's conversion

- **WHEN** a DocSpace admin reads or cancels the conversion of another DocSpace admin
- **THEN** the answer is 403 "Access denied"

### Requirement: Cancelling a type conversion

`terminateUserTypeUpdate` SHALL cancel the conversion for the Owner and DocSpace admins, whoever started it, and SHALL return it with status Canceled. A Room admin, User or Guest SHALL get 403, and so SHALL a DocSpace admin on the conversion of another DocSpace admin while the job has not changed that type.

#### Scenario: Administrator cancels the Owner's conversion

- **WHEN** a DocSpace admin cancels a demotion of a Room admin the Owner started before it ran
- **THEN** the answer has `isCompleted` true and status Canceled, and the target is still a Room admin
- **AND** if the message of the cancel does not reach the process that holds the job, the answer is the same and the job still runs

### Requirement: Listing third-party providers

`getThirdPartyAuthProviders` SHALL list the providers enabled on the installation, each with its name, login URL and whether it is linked to the caller. It SHALL answer without authentication; for an anonymous caller nothing is linked.

#### Scenario: Fresh account

- **WHEN** any user type with no linked account calls the operation
- **THEN** every entry names its `provider` and none has `linked` true

#### Scenario: Nothing configured

- **WHEN** no provider is enabled on the installation
- **THEN** the list is empty

### Requirement: Linking a third-party account

`linkThirdPartyAccount` SHALL attach the identity in `serializedProfile` to the calling profile. An identity already linked to a profile, or a missing or foreign `serializedProfile`, SHALL answer 400; a tariff without third-party authorization SHALL answer 403. A cancellation at the provider is not an error.

#### Scenario: Authorization cancelled

- **WHEN** the profile carries the provider's cancellation
- **THEN** the answer is 200 and nothing is linked

### Requirement: Unlinking a third-party account

`unlinkThirdPartyAccount` SHALL remove the link between the calling profile and the named `provider` and SHALL answer 200.

#### Scenario: Removing a link

- **WHEN** a caller unlinks a provider
- **THEN** that provider is reported with `linked` false from then on

### Requirement: Joining through a third-party account

`signupThirdPartyAccount` SHALL answer without authentication and, given a valid invitation `key` and `serializedProfile`, SHALL create or find the profile, link the identity and return the profile. An invalid or expired invitation SHALL answer 403. The invitation rules are in `invitations`.

#### Scenario: Invalid invitation

- **WHEN** `key` is not a valid invitation
- **THEN** the answer is 403

#### Scenario: Authorization cancelled

- **WHEN** the profile carries the provider's cancellation
- **THEN** the answer is 200 with an empty body and no profile is created

### Requirement: Who may manage groups

Creating, updating, deleting and changing the membership of a group SHALL be open to the Owner and DocSpace admins and SHALL answer 403 to a Room admin, a User and a Guest, including a regular User who is that group's manager.

#### Scenario: DocSpace admin

- **WHEN** a DocSpace admin calls `addGroup`, `updateGroup`, `addMembersTo`, `setMembersTo`, `moveMembersTo`, `removeMembersFrom` or `setGroupManager`
- **THEN** the call succeeds

#### Scenario: Manager who is a User

- **WHEN** a User who manages the group calls `removeMembersFrom` or `setMembersTo`
- **THEN** the answer is 403

### Requirement: Who may read groups

`getGroups`, `getGroup` and `getGroupByUserId` SHALL answer to the Owner, DocSpace admins and Room admins, and SHALL answer 403 to a User and a Guest, even when they ask for their own groups.

#### Scenario: User asks for their own groups

- **WHEN** a User or a Guest calls `getGroupByUserId` with their own ID
- **THEN** the answer is 403

#### Scenario: Room admin reads a group

- **WHEN** a Room admin calls `getGroup`
- **THEN** the group comes back

### Requirement: Creating a group

`addGroup` SHALL create a group from `groupName` with an optional `groupManager` and `members`, the manager also becoming a member. A missing, empty, blank or overlong name, an empty manager string, an unknown manager or member, and wrongly typed fields SHALL answer 400.

#### Scenario: Manager only

- **WHEN** a group is created with a manager and an empty `members` list
- **THEN** `membersCount` is 1

#### Scenario: No manager

- **WHEN** no `groupManager` is sent
- **THEN** the group is created

#### Scenario: Unknown member

- **WHEN** `members` holds an ID no account has
- **THEN** the answer is 400 and no group is created

#### Scenario: Repeated member

- **WHEN** `members` lists one user twice
- **THEN** that user is a member once

### Requirement: Reading a group

`getGroup` SHALL return the group with its members by default and without them when `includeMembers` is false. An unknown or malformed ID SHALL answer 404.

#### Scenario: Members left out

- **WHEN** `includeMembers` is false
- **THEN** the answer holds no members

#### Scenario: Malformed ID

- **WHEN** the ID in the route is not a GUID
- **THEN** the answer is 404

### Requirement: Groups of a user

`getGroupByUserId` SHALL list summaries of the groups a user belongs to, following later membership changes, and SHALL answer with an empty list for a user with no groups or an unknown ID. A malformed ID SHALL answer 404.

#### Scenario: Membership changes

- **WHEN** a user is added to a group and later removed from it
- **THEN** the group appears and then disappears from the list

#### Scenario: Unknown user

- **WHEN** the ID is a well-formed GUID no account has
- **THEN** the answer is 200 with an empty list

### Requirement: Listing and filtering groups

`getGroups` SHALL filter by `filterValue` (partial name), `userId` and `manager`, SHALL page by `count` and `startIndex` and SHALL sort by name. An unknown `userId` gives an empty list; an unknown `sortBy` is ignored; a malformed `userId` or unknown `sortOrder` answers 400.

#### Scenario: Partial name

- **WHEN** `filterValue` is part of a group's name
- **THEN** that group is returned

#### Scenario: Manager only

- **WHEN** `userId` and `manager` true are sent
- **THEN** only the groups that user manages are returned

#### Scenario: Past the end

- **WHEN** `startIndex` is above the total
- **THEN** the list is empty

### Requirement: Updating a group

`updateGroup` SHALL apply `groupName`, `groupManager`, `membersToAdd` and `membersToRemove` together and leave a group unchanged for an empty body. A user in both lists SHALL end up outside the group. An unknown group SHALL answer 404.

#### Scenario: All fields at once

- **WHEN** all four fields are sent
- **THEN** the name and manager change and the membership reflects both lists

#### Scenario: Same user in both lists

- **WHEN** one user is in `membersToAdd` and `membersToRemove`
- **THEN** the user is not a member afterwards

### Requirement: Update ignores unknown users

`updateGroup` SHALL silently skip an unknown `groupManager` and unknown IDs in `membersToAdd`, and a non-member in `membersToRemove`, answering 200.

#### Scenario: Unknown manager

- **WHEN** `groupManager` is an ID no account has
- **THEN** the answer is 200 and the group's manager is not that ID

### Requirement: Deleting a group

`deleteGroup` SHALL delete the group so that it leaves `getGroups` and `getGroup` answers 404 for it. A second delete and an unknown ID SHALL answer 404.

#### Scenario: Group deleted

- **WHEN** a group is deleted
- **THEN** `getGroup` answers 404 and the group is not in `getGroups`

### Requirement: Moving members between groups

`moveMembersTo` SHALL move every member of `fromId` into `toId`, keeping the target's members and manager and not duplicating a shared member, and SHALL return the target. An unknown or deleted group on either side SHALL answer 404. A group moved onto itself SHALL stay unchanged.

#### Scenario: One member moved

- **WHEN** the source group has one member
- **THEN** the member is in the target and no longer in the source

#### Scenario: Same group on both sides

- **WHEN** `fromId` equals `toId`
- **THEN** the group keeps its members

#### Scenario: Empty source

- **WHEN** the source group has no members
- **THEN** the target is unchanged

### Requirement: Replacing the members of a group

`setMembersTo` SHALL make the group hold exactly the valid listed users. A list with no valid user, empty, or absent SHALL answer 400 and change nothing; so SHALL a list holding only disabled users or a malformed ID. A manager left out SHALL lose both membership and the manager role.

#### Scenario: Manager not in the list

- **WHEN** the new list omits the current manager
- **THEN** the manager is no longer a member and the group has no manager

#### Scenario: Only a disabled user

- **WHEN** the list holds one disabled user
- **THEN** the answer is 400 and the existing members stay

#### Scenario: Only unknown IDs

- **WHEN** the list holds an ID no account has
- **THEN** the answer is 400

### Requirement: Adding members to a group

`addMembersTo` SHALL add the listed users to the existing members and return the group. A repeated user SHALL not be duplicated; unknown IDs, an empty list and absent `members` SHALL leave the group unchanged with 200. An unknown group SHALL answer 404.

#### Scenario: Adding to existing members

- **WHEN** two users are added to a group with members
- **THEN** `membersCount` rises by two and the earlier members stay

#### Scenario: Unknown ID

- **WHEN** `members` holds an ID no account has
- **THEN** the answer is 200 and that ID is not a member

### Requirement: Removing members from a group

`removeMembersFrom` SHALL remove the listed users without deleting their accounts and keep the group's name, manager and other members. Unknown IDs, non-members, an empty list and null `members` SHALL leave the group unchanged. A malformed ID in the list SHALL change nothing and not be a server error.

#### Scenario: Last member removed

- **WHEN** every member is removed
- **THEN** the group still exists with the same `id`

#### Scenario: Valid and malformed IDs together

- **WHEN** the list holds a member and a malformed ID
- **THEN** the status is below 500 and the group is unchanged

#### Scenario: Removed user stays on the portal

- **WHEN** a member is removed
- **THEN** `getProfileByUserId` still returns that user and `getGroupByUserId` no longer lists the group

### Requirement: Setting the group manager

`setGroupManager` SHALL make the user the manager, adding them as a member and keeping the other members and the name, for a member or a non-member alike, and repeating it SHALL change nothing. An unknown group or user SHALL answer 404, and an empty, null or absent `userId` 400.

#### Scenario: New manager from outside

- **WHEN** the new manager is not a member
- **THEN** the user is manager and member, and the earlier members stay

#### Scenario: Unknown user

- **WHEN** `userId` is an ID no account has
- **THEN** the answer is 404

### Requirement: Groups an entry is shared with

`getGroupsWithRoomsShared`, `getGroupsWithFoldersShared` and `getGroupsWithFilesShared` SHALL list the portal's groups, each once, with `shared` true for those holding access and otherwise not true. A group SHALL stay shared after its access level changes, lose the flag when access is removed, and stay listed when a member is disabled.

#### Scenario: Group without access

- **WHEN** one group has access to the file and another has not
- **THEN** the first has `shared` true and the second does not

#### Scenario: Access removed

- **WHEN** the group's access is removed
- **THEN** it is no longer marked shared

### Requirement: Everyone in the group lists

The group lists of a file or folder SHALL include the system group Everyone, marked `isSystem`, counted and paged like any group, marked `shared` when it holds access directly or through a parent folder, and found by its name.

#### Scenario: Fresh portal

- **WHEN** a file is shared with nobody on a fresh portal
- **THEN** Everyone is the only entry, not shared, and the count is 1

#### Scenario: Through the parent folder

- **WHEN** Everyone holds access on the parent folder
- **THEN** Everyone is shared in the file's list, and `excludeShared` hides it

### Requirement: Filtering the group lists

The group lists SHALL hide groups already holding access when `excludeShared` is true and return them when false, SHALL filter by `filterValue` with no error for special characters, treat an empty value as no filter, and page by `count` and `startIndex`.

#### Scenario: Exclude shared

- **WHEN** `excludeShared` is true
- **THEN** groups holding access are not in the answer

#### Scenario: No match

- **WHEN** `filterValue` matches no group
- **THEN** the list is empty

### Requirement: Who may read the group lists

The group lists SHALL answer to a caller who can manage access to the entry, such as its owner, and SHALL answer 403 otherwise, including a DocSpace admin on the Owner's entry, a User or Guest without access and a User invited with read access to the room.

#### Scenario: Owner of the room

- **WHEN** a Room admin who owns a room shared with a group calls `getGroupsWithRoomsShared`
- **THEN** that group has `shared` true

#### Scenario: DocSpace admin and the Owner's room

- **WHEN** a DocSpace admin calls `getGroupsWithRoomsShared` for the Owner's room
- **THEN** the answer is 403

### Requirement: Groups offered to a User or a Guest

For a User or a Guest, the group lists and the group part of the accounts searches SHALL offer only the group Everyone, with a total that counts nothing else, even when another group already holds access to the entry; that group stays on the entry's access list. A name search for another group SHALL find nothing. A Room admin SHALL be offered every group.

#### Scenario: User owns a file shared with a group

- **WHEN** a User who owns a file shared with a group calls `getGroupsWithFilesShared`
- **THEN** Everyone is the only entry and the total is 1, while `getFileSecurityInfo` still lists the group

#### Scenario: Searching a group by name

- **WHEN** the same User searches its file's group list, or `getAccountsEntriesWithFilesShared`, by the name of a portal group
- **THEN** no group is found

### Requirement: Contact details of another account

Wherever a User or a Guest gets the profile of another account, including the access lists `getRoomSecurityInfo`, `getFileSecurityInfo` and `getFolderSecurityInfo`, the group members `getGroupsMembersWithFileSecurity` and `getGroupsMembersWithFolderSecurity`, and form roles, the profile SHALL carry no contacts, mobile phone, location, notes, groups or profile link.

#### Scenario: Room access list

- **WHEN** a User member of a room reads the room's access list
- **THEN** another member's profile has no location, notes or contacts, while the Owner sees them

### Requirement: Unknown entries in the group lists

The group lists SHALL answer 404 for an entry that does not exist, a deleted folder, a negative room ID, a non-numeric ID and an empty ID.

#### Scenario: Non-numeric ID

- **WHEN** the route is `group/file/not-a-number`
- **THEN** the answer is 404

### Requirement: Guests of a Room admin's list

`deleteGuests` SHALL let a Room admin remove guests from their own guest list only, and SHALL answer 403 to the Owner, a DocSpace admin, a User, a Guest and a Room admin naming a guest from someone else's list.

#### Scenario: Own guest

- **WHEN** a Room admin removes a guest they invited
- **THEN** the guest is excluded from that admin's rooms

#### Scenario: Someone else's guest

- **WHEN** a Room admin names a guest invited by another user
- **THEN** the answer is 403

### Requirement: Marking the gift message as read

`markGiftMessageAsRead` (`POST portal/present/mark`) SHALL store for the calling account that the gift message was read and SHALL answer 200 with no content, even when saving the flag fails.

#### Scenario: Reading the message

- **WHEN** an authenticated caller calls the operation
- **THEN** the answer is 200 with no content

### Requirement: Letters after portal registration

`sendCongratulations` (`POST portal/sendcongratulations`) SHALL answer without authentication and, given the `userid` and a confirmation `key` no older than one hour, SHALL send that account the welcome letters on every such call. A `userid` other than the portal owner and any other key SHALL answer 403 and send nothing.

#### Scenario: Valid key

- **WHEN** the key matches the user and is less than an hour old
- **THEN** the answer is 200 and the letters are sent

#### Scenario: Expired key

- **WHEN** the key is older than one hour
- **THEN** the answer is 403 and nothing is sent

#### Scenario: Account other than the owner

- **WHEN** `userid` names an account that is not the portal owner, whatever the key
- **THEN** the answer is 403, nothing is sent and the second factor of the portal stays as it was

### Requirement: Real-time account and group events

The real-time events add-user, update-user, add-guest, update-guest, add-group and update-group SHALL carry only the id of the account or group, never a name, an email, contacts or the members of a group; clients re-read the rest through the API. change-my-type SHALL still carry the profile of the account whose type changed.

#### Scenario: Profile changed

- **WHEN** an account with a location, notes and contacts is added and then updated
- **THEN** a listening User receives add-user and update-user events whose data holds the id alone

#### Scenario: Member of a group changed

- **WHEN** a member of a group is updated
- **THEN** the update-group event holds the id of the group alone
