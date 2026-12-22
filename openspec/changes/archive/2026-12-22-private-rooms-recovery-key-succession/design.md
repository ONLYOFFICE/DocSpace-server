# Design

## Context

See proposal.md for the motivation. This is part 3b of the recovery key plan, "succession". Stages 1, 2 and 3a are
archived as `openspec/changes/archive/2026-12-12-private-rooms-recovery-key-recipient`,
`openspec/changes/archive/2026-12-14-private-rooms-recovery-key-coverage` and
`openspec/changes/archive/2026-12-17-private-rooms-recovery-key-restore`; their decisions stand unless a decision
below names the one it replaces. Both teams work from a contract draft of stage 3b. It is a proposal: where the code
called for another shape, the decision below says so, and "Differences from the contract draft" lists them. Once a
shape is in this branch, the code is the contract.

Found with CodeGraph (index synced 2026-12-17). Checked again on 2026-12-18 after the merge of task 1.1
(`origin/release/v4.1.0` at `c61da0f76d`): the merged commits change the skills of AI rooms and their resources and
none of the members named below, so every statement stands:

- `RecoveryKeyManager.CreateAsync` and `ReplaceAsync` start with `DemandOwnerWithPasswordAsync`, which calls
  `DemandOwner` (self-hosted and `Tenant.OwnerId` equal to the caller), checks `publicKey` and `passwordHash`, reads
  the account with `UserManager.GetUsersByPasswordHashAsync(tenant, callerId, passwordHash)` and passes the outcome to
  `BruteForceLoginManager.AttemptAsync` with the caller's id as the login. It answers a refused password and blocked
  attempts (`BruteForceCredentialException`, an `AuthenticationException`) with one `SecurityException`. An answer
  carries `error.type`, the full type name of its exception, where `ResponseWrapper` keeps the detail of the case
  (`CommonApiResponse`); for `BruteForceCredentialException` it does not. `AttemptAsync` keeps its count under the
  login and the address of the request (`GetHistoryCacheKey`, `GetBlockCacheKey`), so the count already belongs to
  the caller, whoever that is.
- `RecoveryKeyManager.SetAdminsAsync` calls `DemandOwner`, takes the list alone, and answers 404 without a key
  (`ReadAsync`); `GetAdminsAsync` admits the owner and the listed administrators and answers 404 without a key.
  `RecoveryAdmins.Limit` is 100 and `RecoveryAdmins.Normalize` counts the list as sent, before it drops repeats and
  the owner's id. `GetCoverageAsync` calls
  `DemandOwner`.
- `RecoveryKeyManager.DemandRecoveryAsync` decides "recovery administrator" from the stored list
  (`ReadAdminsAsync`, past the cache) and from `ActiveAdminsAsync`, which reads the members of the admin group and
  the administrators of the files product through `UserManager.GetUsersByGroupAsync`; that reads the group references
  through the cached user service (`UserManager.GetRefsInternalAsync`, `CachedUserService.GetUserGroupRefsAsync`).
  `PruneAdminsAsync` and `GetAdminsAsync` use the same `ActiveAdminsAsync` for the ids of the stored list. Every
  check of the method needs `userId`; no variant exists for a route without a user.
- `RecoveryKeyManager.IsRecoveryAdminAsync` reads the list from the cached record. Its one caller is
  `FilesSettingsDtoConverter.GetRecoveryKeyAsync`, which asks it only when a key exists and sets
  `RecoveryKeyDto.IsRecoveryAdmin`; without a key the settings answer has no `recoveryKey`.
- The audit records of the key are sent with `MessageService.Send` and stored by `DbMessageSender.SendAsync`
  through `MessagesRepository.AddAsync`: in the call for a sign-in event and for an action of
  `_forceSaveAuditActions` (`IsForceSave`), through the event bus for any other action. `MessageService.SendAsync` is the awaited send, for an action and a target without a description or references.
  `FilesMessageService.SendAsync` ends in `MessageService.SendHeadersMessage` or `Send`, the sends that are not
  awaited. `DbMessageSender.SendAsync` answers 0 for a message it did not store. `messaging:enabled` switches the audit
  trail of the installation.
- The announcements: `QuotaSocketManager.ChangeRecoveryKeyAsync` goes to the room of the portal,
  `ChangeRecoveryKeyAdminsAsync` to the users it is given (`RecoveryKeyManager.AnnounceAdminsAsync`: the owner and
  the users of the former and the new list). Neither depends on who made the change.
- Every route of the key refuses an installation that is not self-hosted through `DemandStandalone` or `DemandOwner`
  (`CoreBaseSettings.Standalone`).
- The kind of authentication is chosen per request by the policy scheme `BaseStartup.MultiAuthSchemes`
  (`ForwardDefaultSelector`): no `Authorization` header, or one that is neither of the kinds below, goes to
  `CookieAuthHandler`, which reads the session token from the cookie or from the header; `Basic` goes to
  `BasicAuthHandler`; a JWT to `JwtBearerAuthHandler`; a token that starts with `sk-` to `ApiKeyBearerAuthHandler`.
  Every kind gives the caller `scope` claims, the session sign-in the global one too (`SecurityContext`), which
  `ScopesAuthorizationHandler` compares with the scopes of the route (`AuthorizationExtension.GetAuthorizePolicy`,
  `ScopesMap`); the identity has the same authentication type for all. What differs is the scheme each handler
  writes into its authentication ticket (`AuthenticationTicket` with `Scheme.Name`): `Cookies`, `Basic`, `Bearer`,
  `ApiKeyBearer`. `SecurityContext` assigns `HttpContext.User` when it signs the caller in, after which the ticket
  is read again through `HttpContext.AuthenticateAsync()`.
- `EncryptionKeyPairDtoHelper.GetMissingFileKeysAsync` demands `DemandRoomAccessManagerAsync` and, for each user,
  calls `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync`, which loads the files of the room
  (`IFileDao.GetFilesAsync` with subfolders) and takes out those with any row of the user
  (`FileDao.GetFileIdsWithKeyAsync`, `FilesDbContext.FileIdsWithKeyAsync`, which `GetLinkFilesWithoutKeyAsync` calls
  too). The helper has four callers:
  `GetMissingFileKeysAsync`, `GetLinkFilesWithoutKeyAsync`, `FileStorageService.ChangeOwnerAsync` and
  `PrivateRoomAccountHelper.DemandPrivateRoomsCanPassToAsync`.
- The queries of stage 3a compare `DbFileKeys.PublicKeyId` with the current key ids of a user passed as a parameter
  (`AbstractQueries.RecoveryRoomsAsync`, `FileDao.GetRecoveryFilesAsync`, `GetRecoveryTargetsAsync`), and
  `RecoveryKeyManager.CurrentKeyIdsAsync` reads the ids with `EncryptionKeyPairDtoHelper.ParseKeyIds`, an empty list
  for a user without a key set.
- `FileDao.DeleteFileKeysAsync(fileIds, userIds)` deletes the rows of named recipients of named files; its one
  caller is the branch of `FileSharing.RevokeFileKeysAsync` for a room of a connected storage. The overload by
  recipient, `DeleteFileKeysAsync(userId)`, is called by `RecoveryKeyManager.ReplaceAsync`,
  `FileStorageService.DeletePersonalDataAsync` and `PrivateRoomAccountHelper`. `FilesController` holds `GET` and `PUT files/{fileId}/access`,
  `PUT files/access` and `POST files/access/own`.
- `AbstractQueries.PrivateRoomsCoverageAsync` (`FileDao.GetPrivateRoomsCoverageAsync`) answers every private room
  of Rooms and of the archive, a room without files too, with its id, title, owner, the mark of the archive and both
  counts. The query has no order, limit or "after an id"; `GetCoverageAsync` pages its rooms in memory by offset and sets
  `OwnerRemoved` from `UserManager.GetUsersAsync(EmployeeStatus.All)`.
- `FileSharingAceHelper.SetAceObjectAsync` writes the access of a room. It refuses a caller for whom
  `FileSharingHelper.CanSetAccessAsync` does not hold, unless `beforeOwnerChange` is set, and for a private room runs
  `ValidatePrivateRoomMembersAsync` (a group, a role the room does not offer the user type, a user without a
  personal key; a guest is decided by the role and the key like any user, with no answer of its own) before
  anything is written. `FileStorageService.SetAceObjectAsync` calls it, records
  `MessageAction.RoomCreateUser` through `FilesMessageService.SendAsync` and sends the push notice
  `NotifyClient.SendInvitedToRoom`.
- `FileStorageService.ChangeOwnerAsync` takes `demandFileKeys` and `checkAccess`; with `checkAccess` off it does not ask `FileSecurity.CanChangeOwnerAsync` for a folder, the path of a room (for a
  file it always asks), and it refuses a room outside Rooms, an archived one included. It refuses a new owner who is not active, a guest or a user, demands a
  personal key for a private room (`EncryptionLoginProvider.ThrowIfKeysAreNotSetAsync`), gives the former owner the role of a room manager through `SetAceObjectAsync` with `beforeOwnerChange`, an entry
  the access write skips for an account that is disabled or removed (`ValidatePrivateRoomMembersAsync` and the write
  loop), and records `MessageAction.RoomChangeOwner` with the names it reads from `UserManager.GetUsersAsync`, the
  placeholder user for a removed account. `FileStorageService.ReassignPrivateRoomsAsync` passes the private rooms of a
  deleted user to the portal owner with `FolderDao.ReassignFoldersAsync` when the owner holds a personal key.
- A history entry of a room is an audit event whose action is in `HistoryService.TrackedActions` and has an
  interpreter (`AuditInterpreter`, `RoomInterpreters`); `FilesMessageService.SendAsync` records it with the entry.
- A letter of the files product is a `NotifyAction` of `NotifyConstants` with an `EmailPattern` whose subject and
  body are keys of `FilesPatternResource`, sent by a method of `NotifyClient` (`SendRoomRemovedAsync` sends
  `RoomRemovedNotifyAction` to the managers of a room). `NotifyConstants.GetRoomTitle` prints the placeholder
  `FilesPatternResource.PrivateRoomTitle` for a private room. `FilesPatternResource` exists in the default culture
  and in 29 localized files; a culture without a key falls back to the default one.
- The content of a file is read with a range by `FileDao.GetFileStreamAsync(file, offset, length)`
  (`IDataStore.GetReadStreamAsync`); `DiscDataStore.GetReadStreamAsync` with a length returns the stream from the
  offset to the end of the file. The data access makes no check; its caller for a download,
  `FileHandlerService.DownloadFile`, demands `FileSecurity.CanDownloadAsync` (or `CanReadAsync` for a file the
  viewer shows) and takes the range from the `Range` header (`ProcessRangeHeader`).
- A wrap for the key is 102 bytes with the id of its maker at byte 38 (`RecoveryKeyManager.WrapSize`,
  `WrapMakerOffset`); `IsWrapOf` admits a wrap only when that id is its writer. `DbFileKeys.CreateOn` of a row is
  written with `TenantUtil.DateTimeNow`, the time of the portal's time zone (`FileDao.SetFileKey`,
  `AddFileKeyIfAbsentAsync`).

Found in `../client` with CodeGraph: `fetchHeaderBytes` reads the first 4096 bytes of a file
(`HEADER_FETCH_BYTES`) with a `Range` request, and `parseDSE3Header` reads the fixed part of 33 bytes
(`DSE3_FIXED_HEADER_SIZE`) and the encrypted name after it; a chunk of the content holds up to 1 048 576 bytes
(`DSE3_CHUNK_PLAINTEXT_SIZE`).

Existing behaviour the design relies on, capability `private-rooms`:

- "The recovery routes admit recovery administrators only", "A recovery administrator is an active DocSpace admin":
  the order of the checks and the moment the role is decided; the new routes follow them.
- "Files that need recovery for a user", "Wraps of the recovery key are handed out for recovery", "A recovery
  administrator writes file keys for the user": a successor added to a room reads it, so the routes of stage 3a
  give them the keys of its files with no change.
- "Replacing the stored file key of another recipient": a key made for a former pair may be replaced by whoever may
  add content, which is what lets a released client write the keys the new report names.
- "The new owner must hold the file keys", "The owner always keeps the room and its keys", "Leaving a private room
  revokes file keys": the owner change keeps its own rule.
- "A missing key has a refusal of its own", "Guests cannot own keys": the answers of the access write for a user
  who cannot be a member.
- "Coverage of the portal by the recovery key", "No wrap stays under the id of a replaced key", "A stored change of
  the recovery key is recorded whatever follows": the lock of the key and the order of a change under it.
- "Titles in the audit trail": the new events name a room by its id.
- "The recovery key exists only on a self-hosted installation": every new route repeats its check.

Capability `history-and-audit`: "Actions that produce a history entry" (the tracked set, which gains one action) and
"What the audit trail records". Capability `notifications`: "Queued delivery of e-mail and Telegram" (a letter is
queued, the call does not wait for it) and "Room deleted letter" (the letter this stage models its own on).

## Goals / Non-Goals

**Goals:**

- A portal that never creates a recovery key and names no recovery administrator answers every existing route as
  before, except the report of missing file keys.
- No schema change: no table, column or index.
- The group of recovery administrators runs the key without the portal owner; the owner stays the one who cannot be
  removed.
- A recovery administrator needs no membership: each new route checks its own caller, and `FileSecurity` gets no new
  case.
- What the organization does in a room is seen in the room: its history and a letter to its owner.
- A verification pass can stop anywhere and go on: what is left is read from the server.

**Non-Goals:**

- Disabling the key, replacing a key that has wraps, rewriting every key the organization issued, a screen of the
  coverage summary, a reminder to verify: stage 4.
- A letter to a user whose access was restored, a second administrator who confirms, a successor only for rooms
  without an owner: decided against by the plan owner on 2026-12-17.
- Changing who gets the rooms of a deleted user (`ReassignPrivateRoomsAsync`), or an archived room without an owner.
- Changing `changeFileOwner`, the report for links, or `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync`.
- Checking a header or a wrap on the server: the server cannot open either.
- A recovery key on SaaS.

## Decisions

### Follow-ups of stage 3a

1. **Recovery needs a key pair of the user.** `GetRecoveryWrapsAsync` and `SetRecoveryAccessAsync` answer 409 for
   the call when the key set of the user is empty or cannot be read, after the checks of `DemandRecoveryAsync` and
   before a file is looked up; nothing is handed out, stored or recorded. The lists (`rooms`, `files`) and `keys`
   answer as before, so a client reads the empty `keys` and stops there. Confirmed through CodeGraph on 2026-12-18
   (task 1.4): `EncryptionLoginProvider.GetKeysAsync` answers null for a stored value it cannot decrypt, as for no
   value, and logs it; `EncryptionKeyPairDtoHelper.ParseKeys` throws `JsonException` for a decrypted value that is no
   JSON or does not match the key shape, answers an empty list for `[]` and for a root that is neither an array nor an
   object, and drops a single legacy pair of another user. `RecoveryKeyManager.HeldKeyIdsAsync` takes all of these as
   no key pair: 409, after the checks of the list of the call (400) and before a file is looked up.
2. **The events of the key are saved in the call.** Four changes make it so:
   - the actions `RecoveryKeyCreated`, `RecoveryKeyReplaced`, `RecoveryKeyAdminsChanged`, `RecoveryKeyWrapsIssued`,
     `RecoveryKeyAccessRestored` and the five this stage adds join `MessagesRepository._forceSaveAuditActions`;
   - `MessageService` gets an awaited send that takes the description and the references of an audit event and
     returns the id of the stored record;
   - `FilesMessageService` gets an awaited path to it for `RoomUserAddedByOrganization`, the entry of the room's
     history;
   - for these actions a message that was not stored is told to the caller: the awaited send returns no id, where
     `DbMessageSender.SendAsync` answers 0.
   A route that hands something out (the wraps of stage 3a, the header bytes of decision 22) stores its record
   first and answers 500, handing nothing out, when it got no id. A route that changes something stores the change
   first, as "A stored change of the recovery key is recorded whatever follows" orders it, and logs a record it
   got no id for. `RecoveryKeyWrapsStored` stays as it is: it is recorded by every upload. While the audit trail is
   off (`messaging:enabled`), nothing is stored and no route is refused for it.
3. **The routes of the key take a browser session only** (decided by the plan owner on 2026-12-17). An attribute on the routes reads the scheme of the authentication ticket of the request through
   `HttpContext.AuthenticateAsync()` and admits the scheme `Cookies` of `CookieAuthHandler` alone; any other scheme answers 403, before the route's own checks. The other candidate, a claim set by the session sign-in, is refused: it changes the sign-in code
   of every service, while the scheme is already written by each handler and by the server alone. 403
   and not 401: the caller is signed in. A session token sent in the `Authorization` header goes to
   `CookieAuthHandler` and is a session; the integration tests sign in that way. The routes: `POST` and `PUT
   privacyroom/recoveryKey`, both routes of the list, the coverage summary, which names rooms by their titles, the five routes under
   `recoveryKey/users/{userId}` and the seven routes of this stage under `privacyroom/recoveryKey`. The routes of an
   ordinary member take every kind of sign-in, as a rule: the file settings, the pin routes, the file key writes,
   `GET privacyroom/{roomId}/recoveryKey/missing` and `DELETE files/{fileId}/access/own`.
4. **The missing 401 tests** of the recovery routes of stage 3a are added to their existing classes (task 1.7) and
   change no requirement.
5. **The stored list is shortened on what the store holds.** A read that drops an id from the stored list
   (`PruneAdminsAsync`, under the lock) decides "active DocSpace admin" from the group references read from the
   store, the service `CachedUserService` wraps, and not from the cached references. The decision "may this caller use the route" keeps `ActiveAdminsAsync`.
6. **One sentence of the archived design of stage 3a is reworded** (task 1.8): the risk about a row replaced between
   a read and a write states the behaviour that is kept. It is the one file outside this change the stage edits.

### Who manages the key and the list

Decided by the plan owner on 2026-12-17: the owner names the first recovery administrators, and the group then runs
the key. These decisions replace decisions 11 and 14 of stage 3a where they say "the owner only", "404 without a
key" and "100".

7. **One check for the routes that ask for the password.** `DemandOwnerWithPasswordAsync` becomes the
   check of a caller who is the portal owner or a recovery administrator as stored (the function
   `RecoveryAdmins.Is` on the list read past the cache), with the caller's own password. The order for `POST` and
   `PUT privacyroom/recoveryKey`: 401; 403 not self-hosted, or neither the owner nor a recovery administrator; 400
   for `publicKey` or an absent `passwordHash`; 403 too many attempts, then 403 a wrong password; then the answers
   the routes had. For `PUT privacyroom/recoveryKey/admins` the 400 is for the list (absent, too long, an id that is
   no GUID) or an absent `passwordHash`, and the 400 for an id that is no active DocSpace admin comes after the
   password, under the lock. The hash is checked against the caller's account and counted under the caller's id, as
   the code already does; the owner's password in the call of an administrator is a wrong password. The check throws two exceptions of the
   feature's own, both an `InvalidOperationException` as `EncryptionKeyNotSetException` is, so that the answer is 403
   with their type: `ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException` for a refused password, and
   `ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException` for blocked attempts, which is caught before
   `AuthenticationException`.
8. **The list does not need a key.** `GET` and `PUT privacyroom/recoveryKey/admins` no longer read the key: the
   owner names the administrator who then creates it. The list is still saved under the lock of the key. The owner
   is not stored, so no list removes them; an administrator may send a list without their own id and is refused
   from the next call on.
9. **The list holds at most 4 ids**, 5 people with the owner (`RecoveryAdmins.Limit`), counted after
   `RecoveryAdmins.Normalize` dropped the repeats and the owner's id: a list of 5 as sent that names the owner or
   one id twice is taken.
   A longer list stored earlier is read as it is and gives each of its users the role; a `PUT` takes only a list
   within the limit, and the read that drops ids (decision 5) does not cut a list to the limit.
10. **The role is told without a key.** `getFilesSettings` gets the optional boolean `isRecoveryAdmin` of the
    settings answer itself: true for a listed active DocSpace admin while the portal has no key, absent for
    everybody else, the owner included, who knows the role from the profile. With a key the answer is the one of
    stage 3a, `recoveryKey.isRecoveryAdmin`. `recoveryKey` stays absent without a key, so a client that reads its
    presence as "the portal has a key" stays right. The list is read from the cached record, as before, with the
    window of "Another instance learns of a new recovery key within its cache time". A portal without a key and
    without a list answers as before to everybody.
11. **Nothing else of the key asks for the owner.** The audit records name the caller; the announcements go where
    they went (the portal for the key, the owner and the users of both lists for the list). The coverage summary
    stays the owner's route (`GetCoverageAsync`); the room list of decision 15 gives the administrators the counts.

### Missing file keys by current pairs

Decided by the server developer on 2026-12-17.

12. **A member lacks a file whose key was made for a former pair.** `GetMissingFileKeysAsync` reads, for a user, the
    encrypted current files of the room for which the user holds no row whose `PublicKeyId` is in the user's current
    set: one precompiled query of its own that takes the ids as a parameter and answers file ids, next to the queries of
    stage 3a, so the files of the room are not loaded. The report's call for a user goes to it;
    `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync` and `GetFileIdsWithKeyAsync` are not edited. A user without a key pair lacks every encrypted file, as "Files
    that need recovery for a user" counts it. A key set that cannot be read counts any row, as before: the query
    takes a flag for it. The shape of the answer, the demand, and the branch for links
    (`GetLinkFilesWithoutKeyAsync`) do not change. The other callers of
    `DocSpaceHelper.GetEncryptedFilesWithoutKeyAsync` (`ChangeOwnerAsync`, `DemandPrivateRoomsCanPassToAsync`,
    `GetLinkFilesWithoutKeyAsync`) keep the helper and their rule.
13. **A user removes their own file key of one file.** `DELETE files/{fileId}/access/own` deletes the caller's row
    of the file with `FileDao.DeleteFileKeysAsync` and answers 204, also when no row was stored. Checks in this
    order: 403 not self-hosted; 404 no such file; 400 a file that is not encrypted or not inside a private room;
    403 when the caller cannot read the file (`FileSecurity.CanReadAsync`, the caller's own right) or the room is
    archived, where no key can be issued again. Nothing is recorded: the row is the caller's own. One file per
    call, not a batch: a client finds such a row when it opens one file, and a single call needs no error per item.
    The report of decision 12 reads the store, so it names the file for the caller with the next call.

Query log of one report call (task 4.1, 2026-12-18, MySQL general log of the test stack, a temporary test not kept):
a private room with 3 encrypted files and one member, `getRoomMissingFileKeys` for that member. The call ran one read
of the key sets (`account_links`, all users of the call at once), one read of the link keys (`files_security` joined
with `files_share_link_keys`), the room and app checks, and one query on `files_file`: the precompiled
`FilesWithoutCurrentKey`, `files_folder_tree` and `files_file_keys` in `EXISTS` subqueries, ids only. No other query
read `files_file` or `files_file_keys`, so the files of the room are not loaded; the answer named the 3 files.

### Successor and rooms without an owner

Decided by the plan owner on 2026-12-17: any recovery administrator, any private room.

14. **The checks of a route without a user.** `DemandRecoveryAsync` is split: the part up to the key (self-hosted
    403, a recovery administrator 403, the `e2e-rooms` app 404, an active key 404) and the room (404, 400 for a room
    that is not private, 403 for an archived one) serve the routes of this stage; the part about `userId` stays
    with the routes of stage 3a. No route calls `FileSecurity` for the caller.
15. **The room list has a query of its own.** `GET privacyroom/recoveryKey/rooms` answers `total`, `hasMore`,
    `verifiedOn` of decision 24 once at the top of the answer, and `rooms`: the rooms after `afterRoomId` in
    ascending order of the room id, `count` at most, each with `roomId`, `title`, `ownerId`, `ownerDisabled`,
    `ownerRemoved`, `archived`, `totalFiles` and `uncoveredFiles`, the names of the coverage summary. A new
    precompiled query selects what `PrivateRoomsCoverageAsync` selects, ordered by the room id, after an id and
    limited, read for one row more, as `RecoveryRoomsAsync` and the query of `GetRecoveryFilesAsync` are built; a
    second one counts the private rooms of Rooms and of the archive for `total`. Every such room is listed, one
    without files too. The coverage summary of the owner keeps its query and its paging by offset.
16. **A member is added by the access write, without the caller's right.** `PUT
    privacyroom/recoveryKey/rooms/{roomId}/members` takes `{ userId, access }`. The route refuses with 400 a
    `userId` that names no active account or names a group, and an `access` that is `None` or no role the room
    offers the user's type (the tables the write reads, `FileSecurity.AvailableUserAccesses` and the roles of the
    room); with 422 a guest, which this pre-check alone decides, since the write has no answer of its own for a guest; with 409 a user who is the owner or already has a record in the room: it adds, and
    changes no role. Then it calls `FileSharingAceHelper.SetAceObjectAsync` with a parameter that waives the check
    of the caller's right and nothing else, as `beforeOwnerChange` waives it for the owner change. The write keeps
    its own checks; the one a client meets is the user without a personal key, 403 with the `error.type` of "A
    missing key has a refusal of its own" (`EncryptionKeyNotSetException`). So a client tells the refusals apart
    by the status and, for 403, by that type: 422 a guest, 409 a member, 403 with the type no personal key, and
    403 without it the archived room, the only other 403 a recovery administrator gets from the route.
    `FileSecurity` is not touched. After the helper returns, `FileStorageService.SetAceObjectAsync` does two things
    for a new member of a room: it records `RoomCreateUser` and, when asked to notify, sends the invitation letter.
    The addition keeps neither: decision 17 records its own action and writes to the owner. The helper itself sends
    the socket event of the new member and, when asked to notify, the letter to an existing user; the addition calls
    it with `notify` false, so the event stays and no letter goes to the user. A guest holds no key pair and so is
    never a member of a private room: the 422 and the 409 do not meet on one user.
17. **The room sees it.** The addition records the new action `RoomUserAddedByOrganization` through
    `FilesMessageService.SendAsync` with the room, the user and the role, in place of `RoomCreateUser`: it joins
    `HistoryService.TrackedActions` with an interpreter of its own, so the history of the room shows it, and it is
    the audit event of the call. The acting owner of the room gets a letter: a new `NotifyAction` with an
    `EmailPattern`, sent by a method of `NotifyClient` to the owner alone, by e-mail only, whatever the owner's
    notification switches and the mute of the room say; it names the room by its link and by the words "Encrypted room" of the pattern
    itself, translated in the owner's culture, never by its title, and names the user and the administrator. No letter goes to an owner who is disabled or removed, or who is
    the caller. The texts are two keys of `FilesPatternResource` in the default culture, in their alphabetical
    place, with the hand-written designer; the 29 localized files are filled by the translators and fall back to
    the default until then (`.claude/skills/notify-emails`).
18. **File keys of the successor are the routes of stage 3a.** Once added, the user reads the room and every
    encrypted file of it needs recovery for them; nothing new is written for it.
19. **An owner is assigned only where the room has none.** `PUT privacyroom/recoveryKey/rooms/{roomId}/owner`
    takes `{ userId }`. 422 when the account of the current owner is active, a status of its own next to the 409
    below. 400 when `userId` has no record in the room or its account is not active: the client offers the members
    of the room. The new owner must pass the checks of
    `ChangeOwnerAsync` (active, no guest and no user, a personal key: 403) and hold, for a pair of their current
    set, the key of every file of the room that has a wrap: the query of stage 3a for files to recover, read for
    one row, 409 when it finds one. A file without a wrap cannot be issued by the organization and does not stop
    the assignment. Then `ChangeOwnerAsync` runs with `checkAccess` and `demandFileKeys` off; it records
    `RoomChangeOwner`, which is the history entry. The former owner, whose account is disabled or removed, gets no access record from it, and for a removed account
    `RoomChangeOwner` names the placeholder user. The route therefore reads the id of the former owner from the room
    before the change and records the audit event `RecoveryKeyRoomOwnerAssigned` with the room, that id and the new
    owner. The first test of task 5.4 pins both for a disabled and for a removed owner.
20. **An archived room is refused** by the five routes with a room, two of this group and three of the next, and the verification does not cover
    it: its members
    restore it first. The room list still names it.

### Verification of wraps

21. **Wraps of a room in pages.** `GET privacyroom/recoveryKey/rooms/{roomId}/wraps` answers `wraps`, each with
    `fileId`, `privateKeyEnc` and `makerId`, and `hasMore`: the rows under the current id of the key of the
    encrypted current files of the room, after `afterFileId`, ascending, `count` at most (1 to 200, 200 when left
    out), read for one row more. `makerId` is the id inside the stored wrap, which the write checked
    (`IsWrapOf`). Reading wraps records nothing: a wrap opens nothing without the key, and the header read of the
    same pass is recorded.
22. **Header bytes of files that have a wrap.** `POST privacyroom/recoveryKey/rooms/{roomId}/headers` takes
    `fileIds`, at most 50 different ids, and answers one item per encrypted current file of the room that holds a
    wrap under the current id: `fileId` and `header`, the first 4096 bytes of the stored content in base64, fewer
    for a shorter file. Any other id is left out. The stream is opened with `FileDao.GetFileStreamAsync(file, 0, 4096)`, the read the download uses for a range; the
    route itself reads at most 4096 bytes from it and disposes it, since a storage may return the stream to the end
    of the file (what the storage reads to open the stream is its own: a store that encrypts at rest may read more);
    a file whose stored content is gone is left out, and the other files are served; the demand is the one of decision 14 and the wrap, not
    `FileSecurity.CanDownloadAsync`, which a caller outside the room does not pass. 4096 is the size the client
    reads today for the name of a file. A storage that does not answer fails the call with 500. One
    `RecoveryKeyHeadersRead` record per call that served a file, with the room and the file ids, saved before the
    answer (decision 2).
23. **Wraps are deleted under the lock of the key.** `DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps` takes
    `fileIds`, at most 200 different ids, and `passwordHash`, the caller's own password, checked by the check of
    decision 7 after the checks of the route and the list and before the lock is taken (decided by the plan owner
    on 2026-12-17). It deletes, under the lock `StoreWrapIfCurrentAsync` and `ReplaceAsync`
    hold, the rows under the id the key has at that moment for those ids that are encrypted current files of the
    room (`FileDao.DeleteFileKeysAsync`). A wrong password and blocked attempts answer 403 with the two types of decision 7; a refusal for the role or the
    room carries neither, so a client stops on the
    first two and goes on to the next room on the third. It answers `fileIds`, the files that lost a wrap, and records one
    `RecoveryKeyWrapsDeleted` event when there is one. A file that lost its wrap is uncovered again for the summary
    and for `GET privacyroom/{roomId}/recoveryKey/missing`.
24. **The time of a finished verification is a field of the key's record.** `PUT privacyroom/recoveryKey/verified`
    takes `{ id }`, the id of the key the pass verified, and under the lock stores the server's UTC time in
    `RecoveryKeySettings`; 409 when `id` is not the current key. The answer is `id` and `verifiedOn`. A replaced key
    is a new record and starts without the time. The coverage summary and the room list report `verifiedOn`, absent
    until the first verification. The time says that every private room that is not archived was checked; archived rooms are not part of a pass
    and do not stop it. One `RecoveryKeyVerified` event per call. Nothing of this stage compares the time
    with a row; see open question 4.
25. **The keys of a user carry their date.** `GET privacyroom/recoveryKey/users/{userId}/keys` adds `date` to each
    entry: the stored key set holds `Id`, `Date`, the two halves and the engine of a pair and no mark of an active
    one (`EncryptionKeyDto`, `EncryptionKeyPairDtoHelper.ParseKeys`, which gives a pair stored in the old format
    the earliest date). The client of the administrator then chooses the pair by the rule the user's own client
    applies to `getUserKeys`, which reports the same dates.
26. **Self-hosted only, checked in each new route.** The eight routes answer 403 when the installation is not
    self-hosted.
27. **operationIds**, fixed by the shapes of group 2: `deleteOwnEncryptionInfo`, `getRecoveryKeyRooms`, `addRecoveryRoomMember`,
    `setRecoveryRoomOwner`, `getRecoveryKeyRoomWraps`, `getRecoveryKeyFileHeaders`, `deleteRecoveryKeyWraps`,
    `setRecoveryKeyVerified`.

How the modified requirements stay consistent for existing data:

- The list: a stored list of more than 4 ids is read and honoured; nothing rewrites it but a `PUT` or the removal
  of an id that is no recovery administrator. A list stored for a key stays when the key is replaced, as before.
- The key: a key created by the owner stays as it is; who may replace it is decided at the call.
- "Missing file keys of a room": no stored row is rewritten. A row keeps the `publicKeyId` it was sent with; the
  report reads it as it is, as the recovery routes of stage 3a do.
- "The recovery key is reported with the file settings": the four fields of `recoveryKey` are reported as before.
- "Actions that produce a history entry": the new action has no stored event yet, so no history changes.
- The key's record gains a field that a record stored earlier does not hold; it reads as "never verified".

## Differences from the contract draft

- Removing an own file key is one file per call (decision 13).
- The room list names the counts as the coverage summary does, `totalFiles` and `uncoveredFiles`, and carries
  `verifiedOn`, since an administrator who is not the owner cannot read the summary (decisions 15, 24).
- A user who already has a record in the room is refused with 409, a guest with 422, a room with an acting owner
  with 422 (decisions 16, 19).
- The deletion of wraps takes the caller's password (decision 23); the keys of a user carry `date` (decision 25),
  asked for by the client team.
- The addition is recorded as one new action, which is both the history entry and the audit event (decision 17).
- The new owner must hold the keys of the files that have a wrap, decided by the query of stage 3a for current
  pairs, not by the rule of `changeFileOwner` (decision 19).
- Reading wraps records nothing; reading header bytes does (decisions 21, 22).
- `PUT privacyroom/recoveryKey/verified` names the key it verified and answers 409 for another one (decision 24).
- The role without a key is a field of the settings answer, not of `recoveryKey` (decision 10).
- A user without a key pair lacks every encrypted file in the report; an unreadable set counts as before
  (decision 12).

## Risks / Trade-offs

- [The report changes a released route on every portal, SaaS included] → the shape is the same; the closing group
  runs the client of `release/v4.1.0` against the branch: a member who starts over with a new pair is named for the
  files issued earlier, the owner's client writes the keys, and the report is empty afterwards (task 7.4).
- [A row whose `publicKeyId` a released client wrote as something else than the id of the pair is named again
  after each write] → the same run reads the report after the write; when it is not empty, the task stops and puts
  it to the developer before the stage closes.
- [A member without a key pair is now named for every file, and nobody can write a key for them] → they cannot
  open the files either way; the client shows them as waiting for access until they create a pair.
- [The report and `changeFileOwner` disagree for a new owner whose keys were made for a former pair] → the owner
  change keeps its rule by decision of the server developer; the client checks the report first, as its
  documentation says.
- [One query per subject of the report] → as before; the query reads ids through the folder tree and the key of
  the file keys table instead of loading the files.
- [The letter is queued and may not arrive: no mail service, a full queue] → the call does not wait for it; the
  history entry and the audit event are written in the call.
- [One recovery administrator may shorten the list and, while no file has a wrap, replace the key] → accepted by
  the plan owner; each such call needs the caller's password and is recorded, and the owner cannot be removed.
- [The header of a file holds its encrypted name] → accepted by the plan owner as part of the same risk; each read
  is recorded with its files.
- [4096 bytes do not hold the first chunk of a file without an encrypted name] → the client counts such a file
  apart and does not check it (open question 3).
- [A script that calls the routes of the key with an API key or a token of a recovery administrator stops
  working] → decided by the plan owner; such a caller gets 403 and uses a browser session.
- [The room list counts files per room on each call] → recovery administrators only; paged in memory as the
  summary is.
- [Saving an audit record in the call adds a write to the recovery routes] → one insert per call of at most 200
  files.
- [The Files product reads the group references from the store when it shortens the list] → only on the read that
  found the stored list longer than the current one.

## Tests failing on the base

Moved by the developer on 2026-12-18 from task 1.1 to the wide runs of group 7 (task 7.1): no list was taken on the
merged base. Until then a task that meets a failure outside the tests it names checks it against the base before it
counts it as its own.

Taken by task 7.1 on 2026-12-21 on the merged base `b59110883f`, with the filters of 7.1 (`_08_Privacy*` and
`_07_Settings*` of `ASC.Files.Tests`): 1451 tests, 9 failed:

- `QuotaEnforcementTests`: `MoveFile_IntoAnotherAccountsFullMyDocuments_IsRefusedAndLeavesItsQuota`,
  `MoveFile_IntoRoomWithoutRoomForIt_IsRefusedWithoutOverrun`, `UpdateRoomsQuota_AbovePortalQuota_Returns400`;
- `PrivateRoomPresignedAddressTests`: `AfterTheMemberIsRemoved_NoNewAddressIsIssued_AndTheOldOneNeverOpensForTheirOwnCredentials`,
  `BothPresignedMethods_ServeAMemberTheFile_TheSecondAddsADocumentServiceToken` (the connection to the storage timed out);
- `PrivateRoomInviteTests`: `InvitingTheOwnersOwnId_DoesNotListTheOwnerTwice`, `ADeactivatedAndADeletedUser_AreNotInvited`;
- `PrivateRoomMemberChangesTests.TheSameInvitationRemovalLeaveAndRoleChange_SentTwiceAtOnce_LeaveOneConsistentState`;
- `ThirdPartyAccessPermissionsTests.ChangeAccessToThirdparty_DeletedDocSpaceAdmin_Unauthorized`.

The SaaS suite `ASC.Web.Api.Billing.Tests.Tests.RecoveryKey` on the same base: 10 tests, none failed.

## Closing runs

Written by the tasks of group 7: the totals and the date of the wide runs (7.1), the difference of the OpenAPI
document (7.2), the order of steps and the results of the joint stand run (7.5), the run of the released client
(7.4).

### Wide runs (7.1), 2026-12-21

On the branch at `3aacb7f70e`, on portals that never create a recovery key unless a test of `RecoveryKey` does:

- `ASC.Files.Tests`, `_08_Privacy*` and `_07_Settings*`: 1570 tests, 7 failed. Six of them fail on the base too
  (the three of `QuotaEnforcementTests`, the two of `PrivateRoomPresignedAddressTests`,
  `InvitingTheOwnersOwnId_DoesNotListTheOwnerTwice`). The seventh, `RecoveryAuditTests.TheEventIsThere_WhenTheCallAnswers`,
  read the event through the list of the last audit events, which ends at the moment of its own request; it now
  reads the stored row once, with no polling, and its class passed three runs in a row (4 of 4 each).
- The SaaS suite `ASC.Web.Api.Billing.Tests.Tests.RecoveryKey`: 13 tests, none failed.

No test outside `08_Private/RecoveryKey` needed an edit beyond the classes this change names:
`MissingKeysCurrentPairTests.cs` and `OwnFileKeyDeleteTests.cs` are new, `PrivateRoomFileKeysTests.cs` is named by
task 4.1 and `PrivacyRoomTestBase.cs` gained helpers.

After the merge of `release/v4.1.0` (`10e14e84a3`, the socket hub moved to `ASC.Socket.Server`), at `28ab84cb55`:
the same 1570 tests, 6 failed, the six that fail on the base; the SaaS suite 13 tests, none failed.

### OpenAPI difference (7.2), 2026-12-21

`files_2.0.json` emitted with `-p:GenerateApiDocs=true` from `ASC.Files.csproj` on the merged base `b59110883f`
and on the branch at `0baebf9b4b`, compared by operation and schema; the documents are not committed.

- Operations added (8): `getRecoveryKeyRooms`, `addRecoveryRoomMember`, `setRecoveryRoomOwner`,
  `getRecoveryKeyRoomWraps`, `getRecoveryKeyFileHeaders`, `deleteRecoveryKeyWraps`, `setRecoveryKeyVerified`,
  `deleteOwnEncryptionInfo`. Operations removed: none.
- Schemas added (21): the requests and results of these operations (`*Request`, `*RequestDto`, `*Dto`, `*Wrapper`).
  Schemas removed: none.
- Fields added: `passwordHash` in `SetRecoveryKeyAdminsRequestDto`, `isRecoveryAdmin` in `FilesSettingsDto`,
  `verifiedOn` in `RecoveryKeyCoverageDto`, `date` in `RecoveryUserKeyDto`; `passwordHash` of the deletion of wraps
  is in the new `DeleteRecoveryKeyWrapsRequest`. Fields removed: none.
- `MessageAction` gained five members, 5181–5185: `RoomUserAddedByOrganization`, `RecoveryKeyRoomOwnerAssigned`,
  `RecoveryKeyHeadersRead`, `RecoveryKeyWrapsDeleted`, `RecoveryKeyVerified`. None removed.
- Response texts of ten existing recovery operations changed with the tasks of this stage: the 403 texts name
  the recovery administrators, the session-only sign-in and the password types, `getRecoveryWraps` and
  `setRecoveryAccess` declare 409 (no readable key pair, task 1.4), `getRecoveryWraps` declares 500 with its
  meaning (task 1.5), and the 400 of `setRecoveryKeyAdmins` names the limit of 4 ids. The 404 of
  `getRecoveryKeyAdmins` and `setRecoveryKeyAdmins` is no longer declared: the list is read and changed without a
  key (task 3.3).

### Mutations deferred to the closing group, 2026-12-21

The commits of groups 5 and 6 named their mutations as "prove-red pending". All 21 ran on the branch at
`ae2856bdec` through `.claude/scripts/prove-red.sh --mutate`, each test filtered by its method; every one was red
with the mutation and green without it:

- 5.3: the interpreter of `RoomUserAddedByOrganization` removed (`TheRoomHistory_HoldsTheAddition_AndNoInvitation`);
  the status check of the owner in `NotifyClient` removed (`ADisabledOwner_GetsNoLetter`).
- 5.4: the acting owner check off (`ARoomWithAnActingOwner_Is422_AndTheOwnerStays`), the record check removed
  (`SomebodyOutsideTheRoom_Is400`), `HasRecoverableFilesAsync` off (`ANewOwnerWithoutTheKeys_Is409`).
- 6.1: the room condition of `RoomRecoveryWrapsAsync` (`AFileOfAnotherRoom_IsNotListed`); `MaxCount` 199 and 201
  (`ACountAtTheLimit_IsServed_AndValuesOutOfRange_Are400`).
- 6.2: the key condition and the room condition of `RoomWrappedFilesAsync` (`AFileWithoutAWrap_IsNotServed`,
  `AFileOfAnotherRoom_IsNotServed`); `MaxHeaders` 49 and 51 (`FiftyIds_AreTaken_AndFiftyOne_Are400_AndServeNothing`);
  `HeaderSize` 4095 and 4097 (`AFileLongerThanTheHeader_OnDiskStorage_GivesExactly4096Bytes`).
- 6.3: the room condition of `RoomWrappedFilesAsync` (`AWrapOfAnotherRoom_IsKept_AndAFileWithoutAWrapIsNotNamed`),
  the user filter of `DeleteFileKeysOfUsersInRoomAsync` (`TheKeysOfTheMembers_AreKept`), the password check of
  the deletion (`AWrongPassword_Is403_AndTheWrapStays`), the refusal type of a wrong password
  (`OnTheDeletion_APasswordRefusal_AndARoomRefusal_AreToldApart`), `MaxWraps` 199 and 201
  (`TwoHundredIds_AreTaken_AndTwoHundredOne_Are400_AndDeleteNothing`).
- 6.4: the comparison with the current key id removed (`AnotherKeysId_Is409_AndStoresNothing`).
- The hand-over check and its re-check (`a522610f57`, `89f4eabb58`), run on 2026-12-21, each red with the mutation
  and green without it: the masked room title of `FormSubmittedNotifyAction` (`PrivateRoomTitleInLettersTests`,
  1 of 21 red); 403 for a file that is not there in `POST files/access/own`
  (`AFileThatIsNotThere_GetsTheStatusOfTheSingleCall_AndTheOtherIsRead`); the announcement of
  `deleteRecoveryKeyWraps` (`DeletedWraps_TellTheRoom`); one announcement per room of `PUT files/access`
  (`ABatchOfTwoFilesOfOneRoom_SendsTheEventOnce`); a key set with a null entry read as unreadable
  (`KeySetParseTests`, 2 of 8 red); the coverage event of a stored wrap
  (`AStoredWrap_TellsThePortalOwner_AndTheRoom`); the room event of `deleteOwnEncryptionInfo`
  (`AnOwnKeyDeleted_TellsAnotherReaderOfTheRoom`).

### Specs and coverage (7.6), 2026-12-21

- `openspec validate --specs --no-interactive`: 30 specs, all valid.
- `api_test_coverage.py --spec private-rooms`: 65 operations, 63 called through the SDK; the two not called,
  `getPrivateRoomsFolder` and `privateRoomLinks`, are not operations of this change. `--spec history-and-audit`:
  26 operations, one not called, `terminateLoginHistoryReport`, not of this change.
- The 15 operations of the list in task 7.6 are each called by the test file it names; `getRoomMissingFileKeys`
  through the helper `GetMissing` of `PrivacyRoomTestBase`.
- `scan.py --worktree`: no requirement that the branch adds or lengthens reaches 500 characters.

### Order of steps of the joint runs (7.4, 7.5)

Both runs use one self-hosted stand: the server of this branch at `89f4eabb58` or later, the private rooms app on, the
sockets served by Web.Studio. Each step names who acts and what is checked; the result of each step is written under
it after the run, with the date and the versions of the stand. A step whose result differs stops the run, and it is
put to the developer.

Run of the released client (7.4): the client of `release/v4.1.0`, a portal that has no recovery key and no
recovery administrator.

1. The portal owner creates a private room and invites member M, who holds a key pair. The room owner uploads two
   encrypted files; M opens both.
2. M starts over with a new key pair. `GET privacyroom/{roomId}/access/missing` names M for both files.
3. The room owner on a device that never pinned M's former key opens the room: the client writes M's keys with no
   change of its code. The report is empty.
4. Steps 1–2 again in a second room; the room owner now uses a device that pinned M's former key. The client asks its
   user to accept M's new key and writes nothing before; after the acceptance it writes the keys. The report is empty.
5. The client team confirms from the requests of steps 3 and 4 that no request names a recipient twice.
6. Upload, invitation, link creation and owner change in a private room work as before, and the client sends no
   request it did not send before.

Acceptance of the stage (7.5): the client of the paired client branch.

1. On a portal without a key the portal owner names DocSpace admin A as a recovery administrator, with the owner's
   password. A sees the key settings; `s:change-recovery-key-admins` reaches A.
2. A creates the recovery key with A's own password, names a colleague B as a second administrator, and replaces the
   key while no file has a wrap.
3. In a room with an acting owner, A adds successor S as a room admin: S gets the file keys and opens a file. The
   room history shows the addition by the organization, and the room owner gets the letter.
4. The account of the owner of another room is disabled; A makes a member of that room its owner. A room that was
   archived before takes an owner the same way.
5. A runs the verification: the client reads the wraps and the headers of a room, finds a wrap made with another key,
   deletes it after A confirms with A's password, and stores the time of the check. The coverage page shows the time;
   `s:change-recovery-key-coverage` reaches the owner and A, and `s:change-room-file-keys` reaches the room.

#### Run of 7.5 on 2026-12-21: passed

The developer's local stand (`localhost:8092`, self-hosted): the server of this branch at `1f50875b2b`, the client of
the paired branch at `9644eb1183f`, DocSpace 3.1.0, Document Server 10.0.5.14, a portal with no recovery key, no
recovery administrator and no private room. Run by the server session in the browser, without the client team;
the users A, B (DocSpace admins), S, O (room admins) and M (user) were made for the run. Socket events were read
by a socket.io client connected as each user, joined to `quota` and to the `DIR-` rooms of the run. Every step
matched the step above.

1. The owner added A with the owner's password; the list showed A. `s:change-recovery-key-admins` reached the
   owner and A, not B, S, O or M. Audit: the list change by the owner.
2. A created the key with A's password, added B (the event reached the owner, A and B) and replaced the key while
   no file had a wrap: the fingerprint changed. Audit: created, list changed, replaced.
3. O made a key pair, pinned the key, created a private room and uploaded two files: each got a wrap, the coverage
   showed 2 of 2, and `s:change-recovery-key-coverage` reached the owner, A and B per stored wrap. S made a key
   pair; A added S as room manager with the 24 words: "keys handed over for 2 files". The history showed
   `RoomUserAddedByOrganization` by A; `s:change-room-file-keys` reached S and O; the audit had the addition and the
   restored access. S unlocked, trusted the key and downloaded a decrypted copy with the uploaded text; the client
   then rewrote S's two keys, and the room got one event. The letter to O went out once O's e-mail was
   activated (accounts made through the API start unactivated, and the notify service has no address for them);
   three later additions each sent it, with the room called "Encrypted room".
4. Two more rooms of O with a file each; A added S to both; one was archived. Their owner was moved to a disabled
   account in the database, as the tests do, since the People actions refuse to disable an owner of a private
   room. The list marked both "owner disabled"; A made S the owner of each, the archived one included. History:
   `RoomChangeOwner` by A; audit: the owner assigned with the recovery key, with the former owner. A removed
   former owner was not run on the stand; `RecoveryOwnerAssignTests.cs::AFormerOwnerDisabledOrRemoved_GetsNoRecord_AndTheEventNamesTheirId`
   covers it.
5. A browser patch made O's client store, for one new file, the wrap of another file. A ran the check: rooms 2 of
   3 (the archived one skipped), 4 files good, 1 bad written by O, 0 unchecked; the check time was stored
   (`verifiedOn` in the coverage, "Last full check" on the page, `s:change-recovery-key` to every user). A deleted
   the bad wrap with A's password: the wraps route lost that file, the coverage showed 1 uncovered,
   `s:change-recovery-key-coverage` reached the owner, A and B, and `s:change-room-file-keys` reached S and O.
   Audit: headers read per room, key verified, wraps deleted with the file id.

Seen in the run, outside this stage: a single upload into a private room sends `s:change-room-file-keys` up to three
times, once per write call of the client; the audit line of `RoomChangeOwner` has an empty text, as on the base.
The pickers of "Add a member" and "Assign an owner" also list users the server refuses (the room owner, users who
are not members); the button of the archived room's row is cut off at the window width used.

#### Run of 7.4 on 2026-12-21: passed

The developer's local stand (`localhost:8092`, self-hosted): the server of this branch at `e2acf9a53a`, the client of
`release/v4.1.0` at `bf09f3ef691`. The portal was brought back to no recovery key and no recovery administrator after
the run of 7.5 by removing the key's and the list's settings rows, the pin records and the wraps for the key, then
letting the five-minute settings cache expire. Run by the server session in the browser, without the client team:
the portal owner was the room owner, M (user) the member. A device that never pinned M's former key was made by
deleting the owner's pin store (`docspace-tofu-<ownerId>`) in the browser. Every step matched the step above.

1. The owner made a key pair, created room 31, uploaded two files (71, 72) and invited M: each file got wraps for
   the owner and M. M unlocked the key and downloaded both files decrypted; the texts matched the uploads.
2. M reset the key in the profile and made a new one. `access/missing` named M for 71 and 72.
3. With the pin store deleted, the owner opened room 31 and unlocked the key: the background sweep of the client
   wrote M's entries for 71 and 72 under M's new key (two `PUT files/{id}/access`, 200). The report was empty.
4. Room 32 with files 73 and 74, M invited (the owner's device pinned M's key), M opened both, then reset the key
   again. The owner opened room 32: the sweep skipped M ("skipped members: 1") and wrote nothing; the report named
   M for 73 and 74. The members panel showed M as "Access pending"; its retry opened the key-change dialog, and the
   wraps were still those of M's former key while it was open. After "Trust new key" the client wrote 73 and 74
   (200) and the report was empty. Room 31, which the second reset also left without M's entries, was written by the
   sweep on the next visit, the key now trusted; its report was empty too.
5. Every `PUT files/{id}/access` of steps 3 and 4 was answered 200; the single write answers a recipient named twice
   with 400, and each file holds one row per recipient afterwards. The request bodies were not captured.
6. In room 32 a password link was created (`PUT files/rooms/32/links`, 200), S was invited as room manager and got
   wraps for both files, the link got wraps for both files, and the owner was changed to S (`POST files/owner`, 200).
   Uploads in both rooms worked. Every request of the run was answered 2xx; the requests are those the released
   client sends, read from the network log, not compared with a run against the base server. The reports of both
   rooms were empty at the end.

Seen in the run, outside this stage: one view of room 32 after the link was created sent
`access/missing?userIds=<link id>` about twenty times.

## Migration Plan

Nothing stored changes its form and nothing is migrated: the list keeps its record, the key's record gains an
optional field. The stage ends with the archive of this change; the branch is merged into `release/v4.1.0` once,
after the last stage of the plan. Rollback reverts the code; a list of up to 4 ids and the time of a verification
stay in the settings store, the first read by the code of stage 3a as it reads any list, the second unread.

## Hand-over

Written by task 7.3: the commits of the stage, the limits as constants of the code, the refusals of each route in
their order, and what a mock has to mirror.

Written on 2026-12-21 from the code at `b2588c1050` and brought to the code at `89f4eabb58` after the hand-over
check and its re-check. Names of fields and messages are read from the code at that commit; this section gives what
a mock cannot guess.

### Commits

- Group 1 (follow-ups of stage 3a): `558cbbf2bc` merge of the base, `1f5a560598` session only, `321739e13e` a key pair
  of the user, `e13b283fa0` events stored in the call, `ba142769a2`, `6274a391e0`, `4a2bcfa7d4`, `44c9c3538e` `date`
  of the keys of a user.
- Group 2 (shapes): `640ec3d804`. Group 3 (who manages): `9c171683f4`, `7c8d86f53c`, `d7a0a5623f`, `7ce12ae468`.
- Group 4 (current pairs): `1a58540efe`, `456fcff7b1`. Group 5 (succession): `f94846cde3`, `68a111ee83`,
  `7334b44752`, `b56a3b5e8a`, `d33601cb93`. Group 6 (verification): `9671a42ea6`, `854ac14299`, `80684e659d`,
  `571a4e579c`, `3aacb7f70e`. Group 7: `0baebf9b4b`, `b2588c1050`, `ae2856bdec`, `5092441adc`, `10e14e84a3` merge of
  the base, `28ab84cb55`, `2d8f6812c8`; the hand-over check `a522610f57` and its re-check `89f4eabb58`.

### Limits

| Limit | Constant |
|---|---|
| Recovery administrators in the list, repeats and the owner left out | `RecoveryAdmins.Limit` = 4 |
| Rooms per page of `getRecoveryKeyRooms` | `GetRecoveryKeyRoomsRequestDto.MaxCount` = 100 |
| Wraps per page of `getRecoveryKeyRoomWraps` | `GetRecoveryKeyRoomWrapsRequestDto.MaxCount` = 200 |
| Different file ids of `getRecoveryKeyFileHeaders` | `RecoveryKeyManager.MaxHeaders` = 50 |
| Bytes of a header | `RecoveryKeyManager.HeaderSize` = 4096 |
| Different file ids of `deleteRecoveryKeyWraps` and `getRecoveryWraps` | `RecoveryKeyManager.MaxWraps` = 200 |
| Items of `setRecoveryAccess` | `RecoveryWriteRule.MaxItems` = 200 |
| Files of `PUT files/access` and of `POST files/access/own` | `FilesController.BatchLimit` = 200 |
| Entries of `keys` in one item of `PUT files/access` | `FilesController.BatchItemKeysLimit` = 500 |

### Refusals of each route, in their order

Every route under `privacyroom/recoveryKey` except `pin` carries `[SessionOnly]`: without a sign-in 401, then a
sign-in other than a browser session 403 with an empty body, before the body of the request is read. "Key checks" below is
`RecoveryKeyManager.DemandRecoveryKeyAsync`: not self-hosted 403, not the owner nor a recovery administrator on the
stored list 403, private rooms app off 404, no active key 404. "Room checks" is `DemandRecoveryRoomAsync`: not a room
404, not private 400, archived 403 (not in `setRecoveryRoomOwner`, which takes an archived room). "Password" is `DemandPasswordAsync`: empty 400, blocked attempts 403
`ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException`, wrong password 403
`ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException`.

- `createRecoveryKey`: not self-hosted 403, not owner nor listed administrator 403, unusable public key 400,
  password, then under the lock a key exists 409.
- `replaceRecoveryKey`: as creation up to the password, then under the lock no key 404, the same public key returns
  the current key, a counted file with a wrap 409.
- `getRecoveryKeyAdmins`: not self-hosted 403, neither owner nor on the current list 403. No key needed.
- `setRecoveryKeyAdmins`: not self-hosted 403, not owner nor listed administrator 403, no list or a list over the limit 400,
  password, then under the lock an id that is no active DocSpace admin 400. No key needed.
- `getRecoveryKeyRooms`: paging 400, key checks.
- `addRecoveryRoomMember`: key checks, room checks, no active user 400, a guest 422, a role the room does not offer
  the user 400, the owner or a member 409; a user without a personal key is refused 403 with
  `ASC.Web.Studio.Core.EncryptionKeyNotSetException` by the write of the role.
- `setRecoveryRoomOwner`: key checks, room checks with an archived room taken, then under the lock of the room: an
  active owner 422, no role or no active account 400, a guest or a user 403, no personal key 403
  `ASC.Web.Studio.Core.EncryptionKeyNotSetException`, a key set of the user that cannot be read 409, a file with a wrap
  whose key the user holds for no current pair 409.
- `GET recoveryKey/users/{userId}/rooms`, `.../rooms/{roomId}/files` and `.../keys`: as before, and 409 when the key
  set of the user cannot be read.
- `getRecoveryKeyRoomWraps`: paging 400, key checks, room checks.
- `getRecoveryKeyFileHeaders`: key checks, room checks, no list 400, more than 50 different ids 400.
- `deleteRecoveryKeyWraps`: key checks, room checks, no list 400, more than 200 different ids 400, password.
- `setRecoveryKeyVerified`: key checks, no `id` 400, then under the lock another id than the active key 409.
- `deleteOwnEncryptionInfo` (`files/{fileId}/access/own`, not session-only): not self-hosted 403, no file 404, no read
  access 403, not an encrypted file of a private room 400, archived room 403.
- `PUT files/access`: not self-hosted 403, a list missing, over 200 items, with a file named twice or a null item 400;
  then one item per file in the order sent. An item over 500 keys gets `error` 400; otherwise the item gets the
  refusal `PUT files/{fileId}/access` gives for that file, in its order. A failure of the store while the files are
  read gives every item `error` 500.
- `POST files/access/own`: not self-hosted 403, `fileIds` missing or over 200 400; a file that is not there or that
  the caller cannot read gets `error` 403, as `GET files/{fileId}/access` answers for it.

### What a mock has to mirror

- 403 is told apart by `error.type`: only the two password refusals carry the types above, and only the personal
  key refusal carries `EncryptionKeyNotSetException`; every other 403 is a refusal by role, room or sign-in.
- The order above: a role refusal comes before a body or a password refusal, so a mock that checks the password
  first gives the client a wrong reason.
- Lists of ids are taken without repeats; ids that do not match (no wrap, another room) are left out of the answer,
  not refused. Header bytes are base64 of at most 4096 bytes; a shorter file is returned whole.
- A deletion returns the files that lost a wrap of the current key; the keys of members stay.
- `verifiedOn` is empty until the first `setRecoveryKeyVerified` of the current key and empty again after a
  replacement. Each `setRecoveryKeyVerified` stores a later time.
- Paging: rooms by `afterRoomId`, wraps by `afterFileId`, both ascending, with `hasMore`; the rooms page has `total`.
- Two socket events, both a nudge to read again. `s:change-recovery-key-coverage`, without a payload, to the portal
  owner and the recovery administrators when wraps of the key are stored (`PUT files/{fileId}/access`,
  `PUT files/access`) or deleted (`deleteRecoveryKeyWraps`); not when files are uploaded or a room is archived.
  `s:change-room-file-keys` with `{id}` of the room, to the room `DIR-{roomId}`, once per room and call, when
  `PUT files/{fileId}/access`, `PUT files/access`, `setRecoveryAccess`, `deleteOwnEncryptionInfo` or
  `deleteRecoveryKeyWraps` stores or deletes a file key of the room, also when the call fails after some keys.

## Open Questions

Decided by the plan owner on 2026-12-17 and no longer open: the routes of the key take a browser session only, by
the scheme of the request (decision 3); the deletion of wraps asks for the caller's password (decision 23).

Answers of the server team, written into the journal of the contract page on 2026-12-18 (task 1.2); they stand as
below, the delta carries them, and the code of group 2 is the contract from then on.

1. Names: the routes and operationIds of decision 27; fields `passwordHash` (list, deletion of wraps),
   `isRecoveryAdmin` (settings), `rooms`, `total`, `hasMore`, `afterRoomId`, `roomId`, `title`, `ownerId`,
   `ownerDisabled`, `ownerRemoved`, `archived`, `totalFiles`, `uncoveredFiles`, `verifiedOn`, `userId`, `access`,
   `wraps`, `fileId`, `privateKeyEnc`, `makerId`, `fileIds`, `header`, `id`, `date`; actions
   `RoomUserAddedByOrganization`, `RecoveryKeyRoomOwnerAssigned`, `RecoveryKeyHeadersRead`,
   `RecoveryKeyWrapsDeleted`, `RecoveryKeyVerified`; the letter is one new action with a subject and a body in the
   default culture (decision 17).
2. Removing an own file key: one file per call; the report names the file for the caller with the next call
   (decision 13).
3. Header bytes: 4096 per file, at most 50 files per call (decision 22). A file without an encrypted name cannot
   be checked from them: the client counts such a file apart, and a read of the first chunk, about a megabyte per
   file, is not built in this stage. Accepted: the client change says the same.
4. The time of a verification is stored and reported in UTC and compared with nothing in this stage. A later count
   of wraps written after it converts the time to the portal's time zone as it is then
   (`TenantUtil.DateTimeFromUtc`) before it reads `CreateOn`; a change of the time zone moves the border by the
   difference, which the stage that builds the count accepts or answers.
5. A successor gets any role the private room offers their type but the owner's; the refusals of the addition are
   told apart as decision 16 says, those of the deletion of wraps as decision 23 says.
