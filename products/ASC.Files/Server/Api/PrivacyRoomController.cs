// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Api.Documents;

/// <summary>
/// Manages the personal encryption keys that end-to-end encrypted private rooms are built on, and reports the keys
/// that give access to such a room.
/// </summary>
[Scope]
[ApiEndpoint("privacyroom")]
[Tags("Rooms / Privacy room")]
public class PrivacyRoomControllerCommon(
    AuthContext authContext,
    PermissionContext permissionContext,
    EncryptionKeyPairDtoHelper encryptionKeyPairHelper,
    MessageService messageService,
    RecoveryKeyManager recoveryKeyManager,
    RecoveryKeyMapper recoveryKeyMapper,
    RecoveryKeyVerificationMapper verificationMapper,
    FileStorageService fileStorageService)
    : ControllerBase
{
    /// <remarks>
    /// Creates the recovery key of the portal from its public half and returns it with the id the server issues. Apps
    /// then wrap the keys of files of private rooms for this key. Only the portal owner or a recovery administrator can
    /// call it. Other callers get 403. A sign-in with an API key, an OAuth token, or basic authentication also gets 403.
    /// The key exists on a self-hosted installation only. On other installations, every caller gets 403. The call
    /// changes data. A portal holds one recovery key, so a repeated call returns 409. The call returns 400 if
    /// `publicKey` is missing or is not 32 bytes in canonical base64. A point of small order also returns 400. The
    /// `passwordHash` field is the caller's own password, hashed as for the sign-in. A missing or empty one returns 400.
    /// A wrong one returns 403, including the owner's password sent by an administrator. Wrong attempts are limited per
    /// caller, whatever address they come from. While they are blocked, the call returns 403. Each of these two refusals
    /// has its own `error.type`. The portal emails the owner and the listed recovery administrators about the change,
    /// except the caller. To read the key later, use the `recoveryKey` field of `GET api/2.0/files/settings`. If the key
    /// cannot be saved, the call returns 500, and you can repeat it.
    /// </remarks>
    /// <summary>
    /// Create the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey</path>
    [SwaggerResponse(201, "The recovery key is created, with the id the server issued", typeof(RecoveryKeyDto))]
    [SwaggerResponse(400, "`publicKey` is missing, is not canonical base64, does not decode to 32 bytes, or is a point of small order; or `passwordHash` is missing or empty")]
    [SwaggerResponse(403, "The caller is neither the portal owner nor a recovery administrator, the installation is not self-hosted, or the request is signed in with an API key, an OAuth token, or basic authentication; or the password is not the caller's own or wrong attempts are blocked, each with an `error.type` of its own")]
    [SwaggerResponse(409, "The portal already has a recovery key")]
    [SwaggerResponse(500, "The key could not be saved; repeat the call")]
    [SessionOnly]
    [HttpPost("recoveryKey")]
    public async Task<ActionResult<RecoveryKeyDto>> CreateRecoveryKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateRecoveryKeyRequestDto inDto)
    {
        var key = await recoveryKeyManager.CreateAsync(inDto?.PublicKey, inDto?.PasswordHash);

        return Created(Request.Path.Value, recoveryKeyMapper.MapKeyWithoutChange(key));
    }

    /// <remarks>
    /// Replaces the recovery key `id` of the portal with a new key made from `publicKey`. The answer holds the new
    /// `id`. The wraps for the former key stay stored under its `id`, and the new key has none yet. File keys issued
    /// with the former key still open their files. But their files need recovery for the user again. Set
    /// `phraseMayBeKnown` to true if somebody who should not know the recovery phrase of the replaced key may know it.
    /// The mark then stays with the replaced key in `formerKeys`. Only the portal owner or a recovery administrator can
    /// call it. Other callers get 403. A sign-in with an API key, an OAuth token, or basic authentication also gets
    /// 403. On an installation that is not self-hosted, every caller gets 403. The call changes data. If `publicKey`
    /// equals the current one, the call changes nothing and returns the current key, whatever `id` you send. So you can
    /// repeat it with the same body. If `id` is not the current key, the call returns 409. Then read the current one
    /// from `GET api/2.0/files/settings`. If the last change of the key is not finished, the call also returns 409. The
    /// portal owner finishes it with `DELETE api/2.0/privacyroom/recoveryKey/former`. The call also returns 409 while
    /// the key is disabled. A portal without a recovery key returns 404. A missing `id` or one of zeros returns 400.
    /// The call also returns 400 if `publicKey` is missing or is not 32 bytes in canonical base64. A point of small
    /// order also returns 400. The field `passwordHash` holds the caller's own password, hashed as for the sign-in. A
    /// missing or empty one returns 400. A wrong one returns 403, including the owner's password sent by an
    /// administrator. Wrong attempts are limited per caller, whatever address they come from. While they are blocked,
    /// the call returns 403. Each of these two refusals has its own `error.type`. If the new key cannot be saved, the
    /// call returns 500, and you can repeat it. The portal emails the owner and the listed recovery administrators
    /// about the change, except the caller. To store wraps for the new key, use `PUT
    /// api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps`. To create the first key, use `POST
    /// api/2.0/privacyroom/recoveryKey`.
    /// </remarks>
    /// <summary>
    /// Replace the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey</path>
    [SwaggerResponse(200, "The recovery key is replaced and has a new id, or the current key when `publicKey` is unchanged", typeof(RecoveryKeyDto))]
    [SwaggerResponse(400, "`id` is missing or is one of zeros; `publicKey` is missing, is not canonical base64, does not decode to 32 bytes, or is a point of small order; or `passwordHash` is missing or empty")]
    [SwaggerResponse(403, "The caller is neither the portal owner nor a recovery administrator, the installation is not self-hosted, or the request is signed in with an API key, an OAuth token, or basic authentication; or the password is not the caller's own or wrong attempts are blocked, each with an `error.type` of its own")]
    [SwaggerResponse(404, "The portal has no recovery key")]
    [SwaggerResponse(409, "`id` is not the id of the current key; the last change of the key is not finished: a wrap of the former key is still stored; or the key is disabled")]
    [SwaggerResponse(500, "The new key could not be saved; repeat the call")]
    [SessionOnly]
    [HttpPut("recoveryKey")]
    public async Task<RecoveryKeyDto> ReplaceRecoveryKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReplaceRecoveryKeyRequestDto inDto)
    {
        return await recoveryKeyMapper.MapKeyAsync(await recoveryKeyManager.ReplaceAsync(inDto?.Id, inDto?.PublicKey, inDto?.PasswordHash, inDto?.PhraseMayBeKnown ?? false), isRecoveryAdmin: true);
    }

    /// <remarks>
    /// Disables the recovery key of the portal. Apps then wrap no new file key for it. The wraps stay stored until
    /// `deletesOn`, by default for 7 days, but no call returns them. After that time the portal deletes the key with its
    /// wraps. Until then, only the portal owner can enable the key again. File keys that users received earlier still
    /// open their files. Requires the portal owner or a recovery administrator. Other callers get 403. A sign-in with an
    /// API key, an OAuth token, or basic authentication also gets 403. On an installation that is not self-hosted, every
    /// caller gets 403. The call changes data, and a repeated call returns 409. Once the portal deleted the key, it
    /// returns 404. The portal emails the owner and the listed recovery administrators about the change, except the
    /// caller. If `id` is not the current recovery key, the call also returns 409. If the last change of the key is not
    /// finished, the call returns 409, too. The portal owner finishes it with `DELETE
    /// api/2.0/privacyroom/recoveryKey/former`. A portal without a recovery key returns 404. The call returns 400 if
    /// `id` or `passwordHash` is missing. The field `passwordHash` holds the caller's own password, hashed as for the
    /// sign-in. A wrong one returns 403. While wrong attempts are blocked, the call also returns 403. Each of these two
    /// refusals has its own `error.type`. If the state cannot be saved, the call returns 500. To enable the key again,
    /// use `PUT api/2.0/privacyroom/recoveryKey/enable`.
    /// </remarks>
    /// <summary>
    /// Disable the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/disable</path>
    [SwaggerResponse(200, "The recovery key is disabled; `deletesOn` says when it is deleted", typeof(RecoveryKeyDto))]
    [SwaggerResponse(400, "`id` or `passwordHash` is missing or empty")]
    [SwaggerResponse(403, "The caller is neither the portal owner nor a recovery administrator, the installation is not self-hosted, or the request is signed in with an API key, an OAuth token, or basic authentication; or the password is not the caller's own or wrong attempts are blocked, each with an `error.type` of its own")]
    [SwaggerResponse(404, "The portal has no recovery key")]
    [SwaggerResponse(409, "`id` is not the id of the current recovery key, the key is already disabled, or a wrap of the former key is still stored")]
    [SwaggerResponse(500, "The state could not be saved; repeat the call")]
    [SessionOnly]
    [HttpPut("recoveryKey/disable")]
    public async Task<RecoveryKeyDto> DisableRecoveryKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ChangeRecoveryKeyStateRequestDto inDto)
    {
        return recoveryKeyMapper.MapKeyWithoutChange(await recoveryKeyManager.DisableAsync(inDto?.Id, inDto?.PasswordHash));
    }

    /// <remarks>
    /// Enables a disabled recovery key of the portal. The key keeps its `id`, its public key, and its wraps. Files
    /// uploaded while it was disabled have no wrap for it. Only the portal owner can call it. Other callers get 403. A
    /// recovery administrator also gets 403 here. A sign-in with an API key, an OAuth token, or basic authentication
    /// also gets 403. On an installation that is not self-hosted, every caller gets 403. The call changes data, and a
    /// repeated call returns 409. It also returns 409 if `id` is not the current recovery key. After `deletesOn`, nobody
    /// can enable the key. The call then returns 409, or 404 once the portal deleted the key. A portal without a
    /// recovery key returns 404. The call returns 400 if `id` or `passwordHash` is missing. The field `passwordHash`
    /// holds the caller's own password, hashed as for the sign-in. A wrong one returns 403. While wrong attempts are
    /// blocked, the call also returns 403. Each of these two refusals has its own `error.type`. If the state cannot be
    /// saved, the call returns 500. To find files without a wrap, use `GET api/2.0/privacyroom/recoveryKey/coverage`.
    /// </remarks>
    /// <summary>
    /// Enable the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/enable</path>
    [SwaggerResponse(200, "The recovery key is active again", typeof(RecoveryKeyDto))]
    [SwaggerResponse(400, "`id` or `passwordHash` is missing or empty")]
    [SwaggerResponse(403, "The caller is not the portal owner, the installation is not self-hosted, or the request is signed in with an API key, an OAuth token, or basic authentication; or the password is not the caller's own or wrong attempts are blocked, each with an `error.type` of its own")]
    [SwaggerResponse(404, "The portal has no recovery key")]
    [SwaggerResponse(409, "`id` is not the id of the current recovery key, the key is active, or its `deletesOn` has come")]
    [SwaggerResponse(500, "The state could not be saved; repeat the call")]
    [SessionOnly]
    [HttpPut("recoveryKey/enable")]
    public async Task<RecoveryKeyDto> EnableRecoveryKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ChangeRecoveryKeyStateRequestDto inDto)
    {
        return recoveryKeyMapper.MapKeyWithoutChange(await recoveryKeyManager.EnableAsync(inDto?.Id, inDto?.PasswordHash));
    }

    /// <remarks>
    /// Deletes a disabled recovery key of the portal and all wraps for it. The call does not wait for `deletesOn`. When
    /// it answers, no wrap is left, and the portal can create a new key. Other file keys stay. Only the portal owner can
    /// call it. Other callers get 403. A recovery administrator also gets 403 here. A sign-in with an API key, an OAuth
    /// token, or basic authentication also gets 403. On an installation that is not self-hosted, every caller gets 403.
    /// The deletion cannot be undone. A repeated call returns 404. If the key is active, the call returns 409. It also
    /// returns 409 if `id` is not the current recovery key. A portal without a recovery key returns 404. The call
    /// returns 400 if `id` or `passwordHash` is missing. The field `passwordHash` holds the caller's own password,
    /// hashed as for the sign-in. A wrong one returns 403. While wrong attempts are blocked, the call also returns 403.
    /// Each of these two refusals has its own `error.type`. If the deletion starts and does not finish, the call returns
    /// 500, and nobody can enable the key. Then repeat the call. To disable the key first, use `PUT
    /// api/2.0/privacyroom/recoveryKey/disable`.
    /// </remarks>
    /// <summary>
    /// Delete the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey</path>
    [SwaggerResponse(204, "The recovery key and its wraps are deleted")]
    [SwaggerResponse(400, "`id` or `passwordHash` is missing or empty")]
    [SwaggerResponse(403, "The caller is not the portal owner, the installation is not self-hosted, or the request is signed in with an API key, an OAuth token, or basic authentication; or the password is not the caller's own or wrong attempts are blocked, each with an `error.type` of its own")]
    [SwaggerResponse(404, "The portal has no recovery key")]
    [SwaggerResponse(409, "`id` is not the id of the current recovery key, or the key is active")]
    [SwaggerResponse(500, "The deletion did not finish; repeat the call")]
    [SessionOnly]
    [HttpDelete("recoveryKey")]
    public async Task<IActionResult> DeleteRecoveryKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ChangeRecoveryKeyStateRequestDto inDto)
    {
        await recoveryKeyManager.DeleteAsync(inDto?.Id, inDto?.PasswordHash);

        return NoContent();
    }

    /// <remarks>
    /// Records that somebody confirmed the recovery phrase of the key, its 24 words. The server gets no words and cannot
    /// verify them. It stores its own time, and the answer returns it. After this call, `phraseConfirmedOn` of the
    /// `recoveryKey` field of `GET api/2.0/files/settings` shows that time. A replaced key starts without a time. Requires the portal
    /// owner or a recovery administrator. Other callers get 403. A sign-in with an API key, an OAuth token, or basic
    /// authentication also gets 403. On an installation that is not self-hosted, every caller gets 403. The call
    /// changes data. You can repeat it, and each call stores a later time. If `id` is not the current recovery key, the
    /// call returns 409. A missing `id` returns 400. A portal without an active recovery key returns 404. If the time
    /// cannot be saved, the call returns 500.
    /// </remarks>
    /// <summary>
    /// Confirm the recovery phrase
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/phraseConfirmed</path>
    [SwaggerResponse(200, "The time of the confirmation is stored for the key", typeof(RecoveryKeyPhraseConfirmedDto))]
    [SwaggerResponse(400, "`id` is missing")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The portal has no active recovery key")]
    [SwaggerResponse(409, "`id` is not the id of the current recovery key")]
    [SwaggerResponse(500, "The time could not be saved; repeat the call")]
    [SessionOnly]
    [HttpPut("recoveryKey/phraseConfirmed")]
    public async Task<RecoveryKeyPhraseConfirmedDto> SetRecoveryKeyPhraseConfirmed([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetRecoveryKeyPhraseConfirmedRequestDto inDto)
    {
        return verificationMapper.MapPhraseConfirmed(await recoveryKeyManager.SetPhraseConfirmedAsync(inDto?.Id));
    }

    /// <remarks>
    /// Returns one page of the encrypted files of a private room that have no wrap for the recovery key yet. It lists
    /// only files the caller holds a file key for, in all folders of the room. Files stored without encryption are
    /// skipped. The ids come in ascending order. While `hasMore` is true, send the last id as `afterFileId` for the
    /// next page. Requires the right to create content in the room. Other callers get 403. A DocSpace admin who is not
    /// a member also gets 403. It also returns 403 for an archived room. On an installation that is not self-hosted,
    /// every caller gets 403. The call is read-only. Without an active recovery key the answer is an empty list. The call
    /// returns 400 if the room is not private or `roomId` is a folder inside a room. It also returns 400 if `count` or
    /// `afterFileId` is out of range or not a number. If the room is unknown, the call returns 404. To write the
    /// wraps, use `PUT api/2.0/files/access`.
    /// </remarks>
    /// <summary>
    /// Get files without a recovery wrap
    /// </summary>
    /// <path>api/2.0/privacyroom/{roomId}/recoveryKey/missing</path>
    [SwaggerResponse(200, "One page of the file ids without a wrap for the recovery key, and whether more are left", typeof(RecoveryKeyMissingFilesDto))]
    [SwaggerResponse(400, "The room is not private, `roomId` is a folder inside a room, or `count` or `afterFileId` is out of range")]
    [SwaggerResponse(403, "The caller cannot create content in the room, the room is archived, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The room is not found")]
    [HttpGet("{roomId:int}/recoveryKey/missing")]
    public async Task<RecoveryKeyMissingFilesDto> GetRoomRecoveryKeyMissingFiles(GetRoomRecoveryKeyMissingFilesRequestDto inDto)
    {
        return (await encryptionKeyPairHelper.GetRecoveryKeyMissingFilesAsync(inDto.RoomId, inDto.AfterFileId, inDto.Count)).Map();
    }

    /// <remarks>
    /// Returns how many encrypted files of the private rooms of the portal have a wrap for the recovery key. It also
    /// lists the rooms that still have files without one, in ascending order of `roomId`. The totals cover all private
    /// rooms, archived ones included, whatever the page. The files whose wrap no verification has checked are counted in
    /// `uncheckedFiles`. Without a verification, these are all files with a wrap. The files that have a wrap for the
    /// former key only are counted in `formerKeyFiles`. They are also part of `uncoveredFiles`. Use `startIndex` and
    /// `count` to read the list in pages. A room leaves the list when its last file gets a wrap. So read all pages
    /// before you store wraps. The list shows room titles. It shows them also when the caller is not a member. Only a
    /// recovery administrator can call it, the portal owner included. Other callers get 403. A sign-in with an API key,
    /// an OAuth token, or basic authentication also gets 403. On an installation that is not self-hosted, every caller
    /// gets 403. The call is read-only. A portal without an active recovery key returns 404. It also returns 404 while
    /// the end-to-end encrypted rooms app is turned off. The call returns 400 if `count` or `startIndex` is out of range
    /// or not a number.
    /// </remarks>
    /// <summary>
    /// Get recovery key coverage
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/coverage</path>
    [SwaggerResponse(200, "The totals of the portal and one page of the rooms with files without a wrap", typeof(RecoveryKeyCoverageDto))]
    [SwaggerResponse(400, "`count` or `startIndex` is out of range or not a number")]
    [SwaggerResponse(403, "The caller is not a recovery administrator, or the installation is not self-hosted; or the request is signed in with an API key, an OAuth token, or basic authentication")]
    [SwaggerResponse(404, "The portal has no active recovery key, or the end-to-end encrypted rooms app is turned off")]
    [SessionOnly]
    [HttpGet("recoveryKey/coverage")]
    public async Task<RecoveryKeyCoverageDto> GetRecoveryKeyCoverage(GetRecoveryKeyCoverageRequestDto inDto)
    {
        return verificationMapper.Map(await recoveryKeyManager.GetCoverageAsync(inDto.StartIndex, inDto.Count));
    }

    /// <remarks>
    /// Returns the portal owner and the listed recovery administrators who are active DocSpace admins now. A recovery
    /// administrator restores access to private room files for a user who lost their personal key. The routes for this
    /// are under `api/2.0/privacyroom/recoveryKey/users/{userId}`. Only the portal owner and the recovery
    /// administrators can call it. Other callers get 403. A sign-in with an API key, an OAuth token, or basic
    /// authentication also gets 403. On an installation that is not self-hosted, every caller gets 403. The portal does
    /// not need a recovery key. The call can change data. It takes ids that are no recovery administrators now out of
    /// the stored list. A later promotion does not bring them back. You can repeat the call. To change the list, use
    /// `PUT api/2.0/privacyroom/recoveryKey/admins`.
    /// </remarks>
    /// <summary>
    /// Get recovery administrators
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/admins</path>
    [SwaggerResponse(200, "The portal owner and the listed recovery administrators", typeof(RecoveryKeyAdminsDto))]
    [SwaggerResponse(403, "The caller is neither the portal owner nor a recovery administrator, or the installation is not self-hosted; or the request is signed in with an API key, an OAuth token, or basic authentication")]
    [SessionOnly]
    [HttpGet("recoveryKey/admins")]
    public async Task<RecoveryKeyAdminsDto> GetRecoveryKeyAdmins()
    {
        return (await recoveryKeyManager.GetAdminsAsync()).Map();
    }

    /// <remarks>
    /// Replaces the list of recovery administrators with `userIds` and returns the stored list. The portal does not need
    /// a recovery key. Every id has to be an active DocSpace admin. If one is not, the call returns 400 and the list
    /// stays. The list holds 0 to 4 ids, counted once repeats and the owner's id are left out. An id sent twice is
    /// stored once. The portal owner is always a recovery administrator and is not stored. A listed user who is no
    /// longer an active DocSpace admin is no longer a recovery administrator. Only the portal owner or a recovery
    /// administrator can call it. Other callers get 403. An administrator who leaves themselves out of the list gets 403
    /// from the next call on. A sign-in with an API key, an OAuth token, or basic authentication also gets 403. On an
    /// installation that is not self-hosted, every caller gets 403. The `passwordHash` field is the caller's own
    /// password, hashed as for the sign-in. A missing or empty one returns 400. A wrong one returns 403, including the
    /// owner's password sent by an administrator. Wrong attempts are limited per caller, whatever address they come
    /// from. While they are blocked, the call returns 403. Each of these two refusals has its own `error.type`. The call
    /// changes data. You can repeat it with the same body. After a change, the portal emails the owner and the listed
    /// recovery administrators, except the caller. If the list cannot be saved, the call returns 500. To read the list,
    /// use `GET api/2.0/privacyroom/recoveryKey/admins`.
    /// </remarks>
    /// <summary>
    /// Set recovery administrators
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/admins</path>
    [SwaggerResponse(200, "The list is stored", typeof(RecoveryKeyAdminsDto))]
    [SwaggerResponse(500, "The list could not be saved; repeat the call")]
    [SwaggerResponse(400, "`userIds` is missing, keeps more than 4 ids without repeats and the owner, has an id that is not a GUID, or an id that is no active DocSpace admin; or `passwordHash` is missing or empty")]
    [SwaggerResponse(403, "The caller is neither the portal owner nor a recovery administrator, the installation is not self-hosted, or the request is signed in with an API key, an OAuth token, or basic authentication; or the password is not the caller's own or wrong attempts are blocked, each with an `error.type` of its own")]
    [SessionOnly]
    [HttpPut("recoveryKey/admins")]
    public async Task<RecoveryKeyAdminsDto> SetRecoveryKeyAdmins([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetRecoveryKeyAdminsRequestDto inDto)
    {
        return (await recoveryKeyManager.SetAdminsAsync(inDto?.UserIds, inDto?.PasswordHash)).Map();
    }

    /// <remarks>
    /// Returns one page of the private rooms of a user that have files to recover. Such a file is encrypted, and the
    /// user holds no file key for it under a current key pair. This happens, for example, after the user deletes a key
    /// pair and creates a new one. A file key issued with a former recovery key does not count. Each room has its title
    /// and the number of such files with a wrap for the recovery key. Only those files can be restored. Archived rooms
    /// are listed too, with `archived` true. Rooms the user cannot read are not listed. A room leaves the list when it
    /// has no files to recover. So read all pages before you restore files. The caller need not be a member of the room.
    /// Only a recovery administrator can call it, the portal owner included. Other callers get 403. A sign-in with an
    /// API key, an OAuth token, or basic authentication also gets 403. On an installation that is not self-hosted, every
    /// caller gets 403. The call returns 404 while the private rooms app is off. It also returns 404 if the portal has
    /// no active recovery key or `userId` is not an active user. A `count` or `startIndex` out of range returns 400. A
    /// key set of the user that cannot be read returns 409. The call is read-only. Then, to list the files of a room,
    /// use `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/files`.
    /// </remarks>
    /// <summary>
    /// Get rooms to recover
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/users/{userId}/rooms</path>
    [SwaggerResponse(200, "One page of the rooms with files to recover", typeof(RecoveryRoomsDto))]
    [SwaggerResponse(400, "`count` or `startIndex` is out of range or not a number")]
    [SwaggerResponse(403, "The caller is not a recovery administrator, or the installation is not self-hosted; or the request is signed in with an API key, an OAuth token, or basic authentication")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, or the user is not an active user")]
    [SwaggerResponse(409, "The key set of the user cannot be read")]
    [SessionOnly]
    [HttpGet("recoveryKey/users/{userId:guid}/rooms")]
    public async Task<RecoveryRoomsDto> GetRecoveryRooms(GetRecoveryRoomsRequestDto inDto)
    {
        return (await recoveryKeyManager.GetRecoveryRoomsAsync(inDto.UserId, inDto.StartIndex, inDto.Count)).Map();
    }

    /// <remarks>
    /// Returns one page of the ids of the files of a private room that can be restored for a user. The page covers the
    /// files in all folders of the room. Such a file is encrypted and has a wrap for the recovery key. The user holds
    /// no file key for it under a current key pair. A file key issued with a former recovery key does not count. Ids
    /// are ascending. While `hasMore` is true, pass the last id as `afterFileId` for the next page. Only a recovery
    /// administrator can call it, the portal owner included. Other callers get 403. A sign-in with an API key, an OAuth
    /// token, or basic authentication also gets 403. On an installation that is not self-hosted, every caller gets 403.
    /// The call returns 404 while the private rooms app is off. It also returns 404 if the portal has no active
    /// recovery key or `userId` is not an active user. An unknown room also returns 404. It returns 400 if the room is
    /// not a private room or a query value is out of range. It returns 403 if the user cannot read the room. An
    /// archived room is served too. A key set of the user that cannot be read returns 409. The call is read-only. Then,
    /// to get the wraps, use `POST api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/wraps`.
    /// </remarks>
    /// <summary>
    /// Get files to recover
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/files</path>
    [SwaggerResponse(200, "One page of the file ids to recover", typeof(RecoveryFilesDto))]
    [SwaggerResponse(400, "The room is not a private room, or `count` or `afterFileId` is out of range or not a number")]
    [SwaggerResponse(403, "The caller is not a recovery administrator, the user cannot read the room, or the installation is not self-hosted; or the request is signed in with an API key, an OAuth token, or basic authentication")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, the user is not an active user, or the room is not found")]
    [SwaggerResponse(409, "The key set of the user cannot be read")]
    [SessionOnly]
    [HttpGet("recoveryKey/users/{userId:guid}/rooms/{roomId:int}/files")]
    public async Task<RecoveryFilesDto> GetRecoveryFiles(GetRecoveryFilesRequestDto inDto)
    {
        return (await recoveryKeyManager.GetRecoveryFilesAsync(inDto.UserId, inDto.RoomId, inDto.AfterFileId, inDto.Count)).Map();
    }

    /// <remarks>
    /// Returns the wraps for the recovery key of files of a private room. With the recovery key, the app of the
    /// recovery administrator opens them. Then it encrypts the file keys for the user again. The call answers only
    /// files of the room that need recovery for the user and have a wrap. It leaves any other id out. An id sent twice
    /// counts once, and `fileIds` holds at most 200 different ids. Only a recovery administrator can call it, the
    /// portal owner included. Other callers get 403. A sign-in with an API key, an OAuth token, or basic authentication
    /// also gets 403. On an installation that is not self-hosted, every caller gets 403. The checks of the user and the
    /// room are those of `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/files`. So the call returns
    /// 404 for an unknown user or room, and 400 for a room that is not private. It returns 403 if the user cannot read
    /// the room. It also returns 400 for a missing or too long `fileIds`. Items come in ascending order of `fileId`. A
    /// user without a readable key pair returns 409. The audit trail records the call before the answer. If that record
    /// cannot be saved, the call returns 500 without wraps. The call is read-only, and you can repeat it. Then, to
    /// write the file keys, use `PUT api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access`.
    /// </remarks>
    /// <summary>
    /// Get wraps to recover
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/wraps</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "One item per file that needs recovery and has a wrap", typeof(IEnumerable<RecoveryWrapDto>))]
    [SwaggerResponse(400, "`fileIds` is missing, has more than 200 different ids or an id that is not a number, or the room is not a private room")]
    [SwaggerResponse(403, "The caller is not a recovery administrator, the user cannot read the room, or the installation is not self-hosted; or the request is signed in with an API key, an OAuth token, or basic authentication")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, the user is not an active user, or the room is not found")]
    [SwaggerResponse(409, "The user holds no key pair, or their key set cannot be read")]
    [SwaggerResponse(500, "The audit record of the call could not be saved; no wrap is returned")]
    [SessionOnly]
    [HttpPost("recoveryKey/users/{userId:guid}/rooms/{roomId:int}/wraps")]
    public async Task<List<RecoveryWrapDto>> GetRecoveryWraps(GetRecoveryWrapsRequestDto inDto)
    {
        var wraps = await recoveryKeyManager.GetRecoveryWrapsAsync(inDto.UserId, inDto.RoomId, inDto.Wraps?.FileIds);

        return [.. wraps.Select(w => w.Map())];
    }

    /// <remarks>
    /// Returns the key pairs a user holds now, with their ids, public halves and dates. Private halves are never
    /// returned. The app of the recovery administrator encrypts each file key for one of these pairs. It picks the pair
    /// by its date, as the user's own app does. It sends the `id` of that pair as `publicKeyId`. A user without a key pair gets an empty list. Only a recovery administrator can call it, the
    /// portal owner included. Other callers get 403. A sign-in with an API key, an OAuth token, or basic authentication
    /// also gets 403. On an installation that is not self-hosted, every caller gets 403. The call returns 404 while the
    /// private rooms app is off. It also returns 404 if the portal has no active recovery key or `userId` is not an
    /// active user. A key set of the user that cannot be read returns 409. The call is read-only.
    /// </remarks>
    /// <summary>
    /// Get user keys to recover
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/users/{userId}/keys</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "The key pairs of the user, without their private halves", typeof(IEnumerable<RecoveryUserKeyDto>))]
    [SwaggerResponse(403, "The caller is not a recovery administrator, or the installation is not self-hosted; or the request is signed in with an API key, an OAuth token, or basic authentication")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, or the user is not an active user")]
    [SwaggerResponse(409, "The key set of the user cannot be read")]
    [SessionOnly]
    [HttpGet("recoveryKey/users/{userId:guid}/keys")]
    public async Task<List<RecoveryUserKeyDto>> GetRecoveryUserKeys(GetRecoveryUserKeysRequestDto inDto)
    {
        var keys = await recoveryKeyManager.GetRecoveryUserKeysAsync(inDto.UserId);

        return [.. keys.Select(k => k.Map())];
    }

    /// <remarks>
    /// Writes the file keys of files of a private room for a user whose access is restored. The call stores one key per
    /// file as the key of the user for that file. It replaces a key issued with a former recovery key. The answer has
    /// one item per file, in the order sent. An item that was not stored has `error`, and its `statusCode` is the HTTP
    /// status that says why. It is Not Found when the file is no encrypted file of the room. It is also Not Found when
    /// the file has no wrap for the recovery key. It is Conflict when the file needs no recovery for the user. This
    /// includes a key stored during the call for a pair the user held when it started. It is also Conflict when
    /// `privateKeyEnc` was issued with a former recovery key. Issue it again with the current one. It is Forbidden when
    /// the user lost the room during the call. It is also Forbidden when the account was disabled or removed during the
    /// call. It is Bad Request when `publicKeyId` is no current key pair of the user. It is also Bad Request when
    /// `privateKeyEnc` is empty or too long. It is Internal Server Error when the store failed. The call still handles
    /// the other items. The list holds 0 to 200 items, each with a numeric `fileId` named once. Otherwise the call
    /// returns 400 and stores nothing. Only a recovery administrator can call it, the portal owner included. Other
    /// callers get 403. A sign-in with an API key, an OAuth token, or basic authentication also gets 403. On an
    /// installation that is not self-hosted, every caller gets 403. The checks of the user and the room are those of
    /// `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/files`. So the call returns 404 when the user
    /// is not an active user or the room is not found. It returns 403 if the user cannot read the room. It returns 400
    /// for a room that is not private. The call also returns 404 while the private rooms app is off or without an
    /// active recovery key. A user without a readable key pair returns 409. Then nothing is stored. The call changes
    /// data. Repeating it stores nothing new.
    /// </remarks>
    /// <summary>
    /// Restore file access
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "One item per file in the order sent, with `error` for a file whose key was not stored", typeof(IEnumerable<RecoveryAccessWrittenDto>))]
    [SwaggerResponse(400, "The body cannot be read, has more than 200 items, names a file twice or has a file id that is not a number, or the room is not a private room")]
    [SwaggerResponse(403, "The caller is not a recovery administrator, the user cannot read the room, or the installation is not self-hosted; or the request is signed in with an API key, an OAuth token, or basic authentication")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, the user is not an active user, or the room is not found")]
    [SwaggerResponse(409, "The user holds no key pair, or their key set cannot be read")]
    [SessionOnly]
    [HttpPut("recoveryKey/users/{userId:guid}/rooms/{roomId:int}/access")]
    public async Task<List<RecoveryAccessWrittenDto>> SetRecoveryAccess(SetRecoveryAccessRequestDto inDto)
    {
        var items = inDto.Items?.Select(i => i == null ? ((int, Guid, string)?)null : (i.FileId, i.PublicKeyId, i.PrivateKeyEnc)).ToList();
        var written = await recoveryKeyManager.SetRecoveryAccessAsync(inDto.UserId, inDto.RoomId, items,
            () => fileStorageService.AnnounceRoomFileKeysAsync(inDto.RoomId));

        return [.. written.Select(w => w.Map())];
    }

    /// <remarks>
    /// Returns one page of the private rooms of the portal for a recovery administrator. Each room has its owner, the
    /// state of the owner's account and four counts. It counts the encrypted files of the room in `totalFiles`, and
    /// those without a wrap in `uncoveredFiles`. The files whose wrap no verification has checked are counted in
    /// `uncheckedFiles`. Without a verification, these are all files with a wrap. The files that have a wrap for the
    /// former key only are counted in `formerKeyFiles`. Archived rooms and rooms without files are listed too. The rooms
    /// come in ascending order of `roomId`. While `hasMore` is true, send the last `roomId` as `afterRoomId` for the
    /// next page. The field `readOn` is the time of the server before it read the page. A verification that starts here
    /// is recorded with `PUT api/2.0/privacyroom/recoveryKey/verified` and the `readOn` of its first page. The caller
    /// need not be a member of a room. Only a recovery administrator can call it, the portal owner included. Other
    /// callers get 403. A sign-in with an API key, an OAuth token, or basic authentication also gets 403. On an
    /// installation that is not self-hosted, every caller gets 403. The call is read-only. It returns 404 while the
    /// private rooms app is off. A portal without an active recovery key also returns 404. A `count` or `afterRoomId`
    /// out of range returns 400. To add a member to a room, use `PUT
    /// api/2.0/privacyroom/recoveryKey/rooms/{roomId}/members`.
    /// </remarks>
    /// <summary>
    /// Get rooms of the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/rooms</path>
    [SwaggerResponse(200, "One page of the private rooms of the portal, with the time it was read and that of the last verification", typeof(RecoveryKeyRoomsDto))]
    [SwaggerResponse(400, "`count` or `afterRoomId` is out of range or not a number")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, or the portal has no active recovery key")]
    [SessionOnly]
    [HttpGet("recoveryKey/rooms")]
    public async Task<RecoveryKeyRoomsDto> GetRecoveryKeyRooms(GetRecoveryKeyRoomsRequestDto inDto)
    {
        return verificationMapper.Map(await recoveryKeyManager.GetRecoveryKeyRoomsAsync(inDto.AfterRoomId, inDto.Count));
    }

    /// <remarks>
    /// Adds a user to a private room with a role, on behalf of the organization. The caller need not be a member, and
    /// the room may have an active owner. The history of the room shows the addition. An active owner who did not make the call gets an email. The
    /// user must be an active user with a personal key, and not a guest. The role in `access` can be any role the room
    /// offers the type of the user, except the owner. After this call, the encrypted files of the room need recovery
    /// for the user. The room is marked as new, `newRoom`, for the user until they open it. To give the user the keys,
    /// use `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms`. Only a recovery administrator can call it, the
    /// portal owner included. Other callers get 403. A sign-in with an API key,
    /// an OAuth token, or basic authentication also gets 403. On an installation that is not self-hosted, every caller
    /// gets 403. The call changes data. A repeated call returns 409. If the user is the owner or already has a role in
    /// the room, the call returns 409. A guest returns 422. A user without a personal key returns 403. The call returns
    /// 400 if `userId` names no active user or a group. It also returns 400 if the room does not offer `access` to the
    /// user, or the room is not private. It returns 403 for an archived room. It returns 404 while the private rooms
    /// app is off. It also returns 404 for an unknown room or a portal without an active recovery key.
    /// </remarks>
    /// <summary>
    /// Add a private room member
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/rooms/{roomId}/members</path>
    [SwaggerResponse(200, "The user is a member of the room with the role sent", typeof(RecoveryRoomMemberDto))]
    [SwaggerResponse(400, "The body cannot be read, `userId` names no active user or names a group, the room does not offer `access` to the user, or the room is not private")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, the user has no personal key, the room is archived, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, or the room is not found")]
    [SwaggerResponse(409, "The user is the owner of the room or already has a role in it")]
    [SwaggerResponse(422, "The user is a guest")]
    [SwaggerResponse(500, "The member could not be stored; repeat the call")]
    [SessionOnly]
    [HttpPut("recoveryKey/rooms/{roomId:int}/members")]
    public async Task<RecoveryRoomMemberDto> AddRecoveryRoomMember(AddRecoveryRoomMemberRequestDto inDto)
    {
        await fileStorageService.AddRecoveryRoomMemberAsync(inDto.RoomId, inDto.Member?.UserId ?? Guid.Empty, inDto.Member?.Access ?? FileShare.None);

        return inDto.Map();
    }

    /// <remarks>
    /// Makes a member of a private room its owner. The account of the current owner can be active, disabled, or
    /// removed. An active former owner stays in the room as a room manager. If the account is a user, it stays as a
    /// content creator. An active former owner who did not make the call gets an email. If `userId` has no role in the
    /// room or no active account, the call returns 400. The new owner must be a room admin or a DocSpace admin with a
    /// personal key. Anybody else returns 403. A key set that cannot be decrypted also returns 403. The new owner must
    /// also hold the key of every file of the room that has a wrap. A wrap for the former recovery key counts too. The
    /// key of a file counts only under a key pair the new owner holds now. If one is missing, the call returns 409. For
    /// a file with a wrap for the former key only, first store one for the current key with
    /// `PUT api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps`. Then restore the access of the new owner. The call
    /// also returns 409 when the decrypted key set of the new owner is not valid. Only a recovery administrator can
    /// call it, the portal owner included. Other callers get 403. A sign-in with an API key, an OAuth token, or basic
    /// authentication also gets 403. On an installation that is not self-hosted, every caller gets 403. The call
    /// changes data. If `userId` already owns the room, the call returns 200 and changes nothing. An archived room is
    /// taken too. The call returns 400 for a room that is not private. It returns 404 while the private rooms app is
    /// off. It also returns 404 for an unknown room or a portal without an active recovery key.
    /// </remarks>
    /// <summary>
    /// Assign a private room owner
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/rooms/{roomId}/owner</path>
    [SwaggerResponse(200, "The user owns the room now", typeof(RecoveryRoomOwnerDto))]
    [SwaggerResponse(400, "The body cannot be read, `userId` has no role in the room or no active account, or the room is not private")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, the user is no room admin or DocSpace admin with a personal key that can be decrypted, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, or the room is not found")]
    [SwaggerResponse(409, "The user holds no key of a file of the room that has a wrap, or their decrypted key set is not valid")]
    [SwaggerResponse(500, "The owner could not be stored; repeat the call")]
    [RaisesWebhook(WebhookTrigger.RoomUpdated, When = "only when the owner changes")]
    [SessionOnly]
    [HttpPut("recoveryKey/rooms/{roomId:int}/owner")]
    public async Task<RecoveryRoomOwnerDto> SetRecoveryRoomOwner(SetRecoveryRoomOwnerRequestDto inDto)
    {
        await fileStorageService.AssignRecoveryRoomOwnerAsync(inDto.RoomId, inDto.Owner?.UserId ?? Guid.Empty);

        return inDto.Map();
    }

    /// <remarks>
    /// Returns one page of the wraps for the recovery key of the encrypted files of a private room. The page covers all
    /// folders of the room. Without `keyId`, the call serves the current key. Send the `id` of the former key to get
    /// the files that still rest on it. They have a wrap for the former key and none for the current one. Each wrap has
    /// the id of the user whose app made it. With the recovery key, the app of a recovery administrator checks that
    /// each wrap opens. Wraps come in ascending order of `fileId`. While `hasMore` is true, send the last `fileId` as
    /// `afterFileId` for the next page. The caller need not be a member. Only a recovery administrator can call it, the
    /// portal owner included. Other callers get 403. A sign-in with an API key, an OAuth token, or basic authentication
    /// also gets 403. On an installation that is not self-hosted, every caller gets 403. The call is read-only. An
    /// archived room is served too. A room that is not private returns 400. A `count` or `afterFileId` out of range
    /// also returns 400. The call returns 404 while the private rooms app is off. It also returns 404 for an unknown
    /// room or a portal without an active recovery key. If `keyId` is another id, or the former key has no wraps left,
    /// the call returns 404. If the portal cannot record the read, the call returns 500 and no wrap. Then repeat the
    /// call. To read the first bytes of the files, use `POST api/2.0/privacyroom/recoveryKey/rooms/{roomId}/headers`.
    /// </remarks>
    /// <summary>
    /// Get recovery key room wraps
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps</path>
    [SwaggerResponse(200, "One page of the wraps of the room, with their makers", typeof(RecoveryKeyRoomWrapsDto))]
    [SwaggerResponse(400, "The room is not private, `count` or `afterFileId` is out of range or not a number, or `keyId` is not an id")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, the room is not found, or `keyId` is neither the current key nor a former key that still has wraps")]
    [SwaggerResponse(500, "The read could not be recorded, so no wrap is returned; repeat the call")]
    [SessionOnly]
    [HttpGet("recoveryKey/rooms/{roomId:int}/wraps")]
    public async Task<RecoveryKeyRoomWrapsDto> GetRecoveryKeyRoomWraps(GetRecoveryKeyRoomWrapsRequestDto inDto)
    {
        return (await recoveryKeyManager.GetRoomWrapsAsync(inDto.RoomId, inDto.AfterFileId, inDto.Count, inDto.KeyId)).Map();
    }

    /// <remarks>
    /// Returns the first 4096 bytes of the stored content of files of a private room, in base64. These bytes hold the
    /// encrypted name of a file, which the key from its wrap opens. A shorter file is returned whole. Items come in
    /// ascending order of `fileId`. The call answers
    /// only encrypted files of the room that have a wrap for the recovery key and stored content. It leaves any other
    /// id out. Without `keyId`, the call serves the current key. Send the `id` of the former key to get the files that
    /// still rest on it. They have a wrap for the former key and none for the current one. An id sent twice counts
    /// once. The list holds at most 50 different ids. The caller need not be a member. Only a recovery administrator
    /// can call it, the portal owner included. Other callers get 403. A sign-in with an API key, an OAuth token, or
    /// basic authentication also gets 403. On an installation that is not self-hosted, every caller gets 403. The call
    /// is read-only, and you can repeat it. It returns 400 for a missing or too long `fileIds`, or for a room that is
    /// not private. An archived room is served too. The call returns 404 while the private rooms app is off. It also
    /// returns 404 for an unknown room or a portal without an active recovery key. If `keyId` is another id, or the
    /// former key has no wraps left, the call returns 404. The audit trail records the call before the answer. If that
    /// record cannot be saved, or the storage does not answer, the call returns 500.
    /// </remarks>
    /// <summary>
    /// Get private room file headers
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/rooms/{roomId}/headers</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "One item per file of the room that has a wrap", typeof(IEnumerable<RecoveryKeyFileHeaderDto>))]
    [SwaggerResponse(400, "`fileIds` is missing, has more than 50 different ids or an id that is not a number, `keyId` is not an id, or the room is not private")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, the room is not found, or `keyId` is neither the current key nor a former key that still has wraps")]
    [SwaggerResponse(500, "The storage did not answer, or the audit record of the call could not be saved; nothing is served")]
    [SessionOnly]
    [HttpPost("recoveryKey/rooms/{roomId:int}/headers")]
    public async Task<List<RecoveryKeyFileHeaderDto>> GetRecoveryKeyFileHeaders(GetRecoveryKeyFileHeadersRequestDto inDto)
    {
        return [.. (await recoveryKeyManager.GetRoomHeadersAsync(inDto.RoomId, inDto.Headers?.FileIds, inDto.Headers?.KeyId)).Select(h => h.Map())];
    }

    /// <remarks>
    /// Deletes the wraps for the recovery key of files of a private room. Use it for wraps that a verification found
    /// broken. Send the key that was verified in `id`. If it is not the current recovery key, the call returns 409 and
    /// deletes nothing. For an empty `fileIds`, the call does not compare `id` and returns an empty `fileIds`. The
    /// answer names the files that lost a wrap, in ascending order. If the call deletes a wrap and the caller is not the
    /// portal owner, the portal emails the portal owner. The recovery key no longer covers such a file. No other key of
    /// a file is deleted, and a wrap for the former key stays. An id sent twice counts once, and `fileIds` holds at most
    /// 200 different ids. Send the caller's password in `passwordHash`, hashed as for the sign-in. Only a recovery
    /// administrator can call it, the portal owner included. Other callers get 403. A sign-in with an API key, an OAuth
    /// token, or basic authentication also gets 403. On an installation that is not self-hosted, every caller gets 403.
    /// The call changes data and cannot be undone. A repeated call deletes nothing more and returns an empty `fileIds`.
    /// The call returns 400 for a missing or too long `fileIds`. It also returns 400 for a missing `id` or
    /// `passwordHash`, or a room that is not private. A wrong password returns 403. Wrong attempts are limited per
    /// caller, whatever address they come from. While they are blocked, the call returns 403. Each of these two refusals
    /// has its own `error.type`. The wraps of an archived room are deleted too. If the wraps cannot be deleted, the call
    /// returns 500. The call returns 404 while the private rooms app is off. It also returns 404 for an unknown room or
    /// a portal without an active recovery key.
    /// </remarks>
    /// <summary>
    /// Delete recovery key room wraps
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps</path>
    [SwaggerResponse(200, "The files that lost their wrap", typeof(RecoveryKeyWrapsDeletedDto))]
    [SwaggerResponse(400, "`id` or `fileIds` is missing, `fileIds` has more than 200 different ids or an id that is not a number, `passwordHash` is missing or empty, or the room is not private")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted; or the password is wrong or wrong attempts are blocked, each with an `error.type` of its own")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, or the room is not found")]
    [SwaggerResponse(409, "`fileIds` is not empty and `id` is not the id of the current recovery key")]
    [SwaggerResponse(500, "The wraps could not be deleted; repeat the call")]
    [SessionOnly]
    [HttpDelete("recoveryKey/rooms/{roomId:int}/wraps")]
    public async Task<RecoveryKeyWrapsDeletedDto> DeleteRecoveryKeyWraps(DeleteRecoveryKeyWrapsRequestDto inDto)
    {
        var deleted = await recoveryKeyManager.DeleteRoomWrapsAsync(inDto.RoomId, inDto.Wraps?.Id, inDto.Wraps?.FileIds, inDto.Wraps?.PasswordHash);
        if (deleted.Count != 0)
        {
            await fileStorageService.AnnounceRoomFileKeysAsync(inDto.RoomId);
        }

        return deleted.Map();
    }

    /// <remarks>
    /// Stores wraps for the current recovery key of files of a private room. Use it after a change of the key. First
    /// read the wraps of the former key with `GET api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps`. Send the id of
    /// that key there as `keyId`. It is the `id` of `formerKey` in the `recoveryKey` of `GET api/2.0/files/settings`.
    /// Open the wraps with that key, and encrypt what they hold for the current key. Then send the new wraps here. The
    /// wraps of the former key stay. The answer has one item per file, in the order sent. An item that was not stored
    /// has `error`, and its `statusCode` is the HTTP status that says why. It is Not Found when the file is no
    /// encrypted file of the room. It is also Not Found when the file has no wrap for the former key. It is Conflict
    /// when the file has a wrap for both keys. It is Bad Request when `privateKeyEnc` is no wrap made by the caller. It
    /// is Internal Server Error when the store failed. The call still handles the other items. The list `wraps` holds 0
    /// to 200 items, each with a `fileId` named once. Otherwise the call returns 400 and stores nothing. A missing `id`
    /// or a room that is not private also returns 400. If `id` is not the current recovery key, the call returns 409.
    /// Only a recovery administrator can call it, the portal owner included. Other callers get 403. A sign-in with an
    /// API key, an OAuth token, or basic authentication also gets 403. On an installation that is not self-hosted,
    /// every caller gets 403. The call returns 404 while the private rooms app is off. It also returns 404 for an
    /// unknown room or a portal without an active recovery key. The call changes data. Repeating it stores nothing new.
    /// To finish the change after all rooms, use `DELETE api/2.0/privacyroom/recoveryKey/former`.
    /// </remarks>
    /// <summary>
    /// Store recovery key room wraps
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "One item per file in the order sent, with `error` for a file whose wrap was not stored", typeof(IEnumerable<RecoveryAccessWrittenDto>))]
    [SwaggerResponse(400, "`id` or `wraps` is missing, `wraps` has more than 200 items, names a file twice or has a file id that is not a number, or the room is not private")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, the portal has no active recovery key, or the room is not found")]
    [SwaggerResponse(409, "`id` is not the id of the current recovery key")]
    [SessionOnly]
    [HttpPut("recoveryKey/rooms/{roomId:int}/wraps")]
    public async Task<List<RecoveryAccessWrittenDto>> SetRecoveryKeyRoomWraps(SetRecoveryKeyRoomWrapsRequestDto inDto)
    {
        var wraps = inDto.Wraps?.Wraps?.Select(w => w == null ? ((int, string)?)null : (w.FileId, w.PrivateKeyEnc)).ToList();

        var written = await recoveryKeyManager.SetRoomWrapsAsync(inDto.RoomId, inDto.Wraps?.Id, wraps);
        if (written.Exists(w => w.Error == null))
        {
            await fileStorageService.AnnounceRoomFileKeysAsync(inDto.RoomId);
        }

        return [.. written.Select(w => w.Map())];
    }

    /// <remarks>
    /// Deletes every wrap of the last former recovery key. This finishes the change to the current key. Send the last
    /// `id` of `formerKeys`, which is in the `recoveryKey` of `GET api/2.0/files/settings`. After this call, the current
    /// key can be disabled or replaced again. A file that has a wrap for the former key only is then covered by no
    /// recovery key. So first check `formerKeyFiles` and `uncoveredFiles` of `GET
    /// api/2.0/privacyroom/recoveryKey/coverage`. Files in Trash lose these wraps too, but the numbers do not count
    /// them. No other file key is deleted, and users keep the keys they received. Only the portal owner can call it.
    /// Other callers get 403. A sign-in with an API key, an OAuth token, or basic authentication also gets 403. On an
    /// installation that is not self-hosted, every caller gets 403. The call changes data and cannot be undone. A
    /// repeated call returns 204 and deletes nothing. If the deletion does not finish, the call returns 500, and you can
    /// repeat it. If `id` is another id, the call returns 409. A portal without a recovery key returns 404. The call
    /// returns 400 if `id` or `passwordHash` is missing. The field `passwordHash` holds the caller's own password,
    /// hashed as for the sign-in. A wrong one returns 403. While wrong attempts are blocked, the call also returns 403.
    /// </remarks>
    /// <summary>
    /// Delete former recovery key wraps
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/former</path>
    [SwaggerResponse(204, "No wrap of the former key is stored")]
    [SwaggerResponse(400, "`id` or `passwordHash` is missing or empty")]
    [SwaggerResponse(403, "The caller is not the portal owner, the installation is not self-hosted, or the request is signed in with an API key, an OAuth token, or basic authentication; or the password is not the caller's own or wrong attempts are blocked, each with an `error.type` of its own")]
    [SwaggerResponse(404, "The portal has no recovery key")]
    [SwaggerResponse(409, "`id` is not the last `id` of `formerKeys`")]
    [SwaggerResponse(500, "The deletion did not finish; repeat the call")]
    [SessionOnly]
    [HttpDelete("recoveryKey/former")]
    public async Task<NoContentResult> DeleteFormerRecoveryKeyWraps([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DeleteFormerRecoveryKeyWrapsRequestDto inDto)
    {
        await recoveryKeyManager.DeleteFormerWrapsAsync(inDto?.Id, inDto?.PasswordHash);

        return NoContent();
    }

    /// <remarks>
    /// Returns one page of the active users who hold file keys issued with a former recovery key. Each item has the
    /// number of such files in private rooms, archived ones included. A former key is one that was replaced or deleted.
    /// To give a user new file keys, restore the access of the user again. The rooms with these files are listed by
    /// `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms`. Users come in ascending order of `userId`. While
    /// `hasMore` is true, send the last `userId` as `afterUserId` for the next page. On a portal without a former key,
    /// the list is empty. Only a recovery administrator can call it, the portal owner included. Other callers get 403.
    /// A sign-in with an API key, an OAuth token, or basic authentication also gets 403. On an installation that is not
    /// self-hosted, every caller gets 403. The call is read-only. A `count` out of range or an `afterUserId` that is not
    /// an id returns 400. The call returns 404 while the private rooms app is off. A portal without an active recovery
    /// key also returns 404.
    /// </remarks>
    /// <summary>
    /// Get former recovery key users
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/former/users</path>
    [SwaggerResponse(200, "One page of the users, with the number of files of each", typeof(FormerRecoveryKeyUsersDto))]
    [SwaggerResponse(400, "`count` is out of range or not a number, or `afterUserId` is not an id")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, or the portal has no active recovery key")]
    [SessionOnly]
    [HttpGet("recoveryKey/former/users")]
    public async Task<FormerRecoveryKeyUsersDto> GetFormerRecoveryKeyUsers(GetFormerRecoveryKeyUsersRequestDto inDto)
    {
        return (await recoveryKeyManager.GetFormerKeyUsersAsync(inDto.AfterUserId, inDto.Count)).Map();
    }

    /// <remarks>
    /// Records that a verification of the wraps of the recovery key finished. Send it after every private room was
    /// checked, archived rooms included. Send the id of the key the verification checked in `id`. Send the time it began in
    /// `startedOn`. Take it from `readOn` of the first page of `GET api/2.0/privacyroom/recoveryKey/rooms` it read. The
    /// answer returns the stored time. After this call, `verifiedOn` of that route shows it. The coverage summary shows it too. A replaced key
    /// starts without a time. Only a recovery administrator can call it, the portal owner included. Other callers get 403.
    /// A sign-in with an API key, an OAuth token, or basic authentication also gets 403. On an installation that is not self-hosted, every caller gets 403.
    /// The call changes data. You can repeat it. A time earlier than the stored one changes nothing, and the answer returns
    /// the stored one. If `id` is not the current recovery key, the call returns 409. A missing `id` returns 400. A
    /// `startedOn` that is missing, unreadable or later than the time of the server also returns 400. The call returns 404 while the private
    /// rooms app is off. A portal without an active recovery key also returns 404. If the time cannot be saved, the call returns 500.
    /// </remarks>
    /// <summary>
    /// Record a recovery key verification
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/verified</path>
    [SwaggerResponse(200, "The time of the verification is stored for the key", typeof(RecoveryKeyVerifiedDto))]
    [SwaggerResponse(400, "`id` or `startedOn` is missing, or `startedOn` is unreadable or later than the time of the server")]
    [SwaggerResponse(403, "The caller is not a recovery administrator or is signed in with an API key, an OAuth token, or basic authentication, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The private rooms app is off, or the portal has no active recovery key")]
    [SwaggerResponse(409, "`id` is not the id of the current recovery key")]
    [SwaggerResponse(500, "The time could not be saved; repeat the call")]
    [SessionOnly]
    [HttpPut("recoveryKey/verified")]
    public async Task<RecoveryKeyVerifiedDto> SetRecoveryKeyVerified([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetRecoveryKeyVerifiedRequestDto inDto)
    {
        return verificationMapper.Map(await recoveryKeyManager.SetVerifiedAsync(inDto?.Id, inDto?.StartedOn?.UtcTime));
    }

    /// <remarks>
    /// Returns the pin record of the recovery key that the caller's browser stored on the server. The server keeps the
    /// value as sent and checks only its size and form. Any signed-in user can call it, a guest included. On an
    /// installation that is not self-hosted, every caller gets 403. It works without a recovery key and without the
    /// private rooms app. The call is read-only. If the caller has stored no record, the answer has no `value`. To
    /// store one, use `PUT api/2.0/privacyroom/recoveryKey/pin`.
    /// </remarks>
    /// <summary>
    /// Get the recovery key pin
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/pin</path>
    [SwaggerResponse(200, "The caller's pin record, or an object without `value` when none is stored", typeof(RecoveryKeyPinDto))]
    [SwaggerResponse(403, "The installation is not self-hosted")]
    [HttpGet("recoveryKey/pin")]
    public async Task<RecoveryKeyPinDto> GetRecoveryKeyPin()
    {
        return (await recoveryKeyManager.GetPinAsync()).Map();
    }

    /// <remarks>
    /// Stores the pin record of the recovery key for the calling user and replaces an earlier one. The server keeps the
    /// value as sent and checks only its size and form. Any signed-in user can call it, a guest included. On an
    /// installation that is not self-hosted, every caller gets 403. It works without a recovery key and without the
    /// private rooms app. The call changes data. You can repeat it with the same body. It returns the stored value. The
    /// call returns 400 if `value` is missing, empty, not canonical base64, or longer than 1024 bytes. A refused call
    /// keeps the stored record. If the record cannot be saved, the call returns 500. To read the record, use
    /// `GET api/2.0/privacyroom/recoveryKey/pin`.
    /// </remarks>
    /// <summary>
    /// Set the recovery key pin
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/pin</path>
    [SwaggerResponse(200, "The pin record is stored", typeof(RecoveryKeyPinDto))]
    [SwaggerResponse(400, "`value` is missing, empty, not canonical base64, or longer than 1024 bytes")]
    [SwaggerResponse(403, "The installation is not self-hosted")]
    [SwaggerResponse(500, "The record could not be saved; the stored record may be the earlier one")]
    [HttpPut("recoveryKey/pin")]
    public async Task<RecoveryKeyPinDto> SetRecoveryKeyPin([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetRecoveryKeyPinRequestDto inDto)
    {
        return (await recoveryKeyManager.SetPinAsync(inDto?.Value)).Map();
    }

    /// <remarks>
    /// Creates an encryption key pair for the calling user. A user needs at least one key before anyone can invite
    /// them to a private room. Any signed-in user can call it, except a guest. A guest gets 403. The call changes data,
    /// and a repeated call with the same `id` returns 409. A body without `id` uses the all-zero `id`, so its repeat
    /// also returns 409. It returns 201 with every key the caller now holds. Before DocSpace 4.0, it returned 200 with
    /// the same body. To change an existing pair, use `PUT api/2.0/privacyroom/keys`. The call returns 400 if the body
    /// is missing, `publicKey` or `privateKeyEnc` is blank, or a key is too long. A malformed `id` also returns 400.
    /// </remarks>
    /// <summary>
    /// Create an encryption key
    /// </summary>
    /// <path>api/2.0/privacyroom/keys</path>
    /// <collection>list</collection>
    [SwaggerResponse(201, "The encryption key is created. Answered 200 before DocSpace 4.0; the response body is unchanged", typeof(IEnumerable<EncryptionKeyDto>))]
    [SwaggerResponse(400, "The key material is missing, blank or too large to be stored")]
    [SwaggerResponse(403, "The caller is a guest, who cannot own encryption keys")]
    [SwaggerResponse(409, "A key with the same identifier already exists")]
    [HttpPost("keys")]
    public async Task<ActionResult<IEnumerable<EncryptionKeyDto>>> SetKeys([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EncryptionKeyRequestDto inDto)
    {
        await Demand();

        var keyPair = inDto?.Map();

        var keys = await encryptionKeyPairHelper.CreateKeyPairAsync(keyPair);

        messageService.Send(MessageAction.PrivacyRoomKeyCreated, MessageTarget.Create(keyPair!.Id), keyPair.Id.ToString());

        return Created(Request.Path.Value, keys);
    }

    /// <remarks>
    /// Replaces the key material of one encryption key pair of the calling user. The call finds the pair by `id` and
    /// leaves the other pairs unchanged. Without `id`, it replaces the pair with the all-zero `id`. The call replaces
    /// both halves, so send the private half even when it does not change. Any signed-in user can call it, except a
    /// guest. A guest gets 403. The call changes data, and you can repeat it with the same body. It returns every key
    /// the caller holds after the change. After this call, `GET api/2.0/privacyroom/{roomId}/access` returns the new
    /// public half. To create a pair, use `POST api/2.0/privacyroom/keys`. If the caller has no pair with this `id`,
    /// the call returns 404. The call returns 400 if the body is missing, `publicKey` or `privateKeyEnc` is blank, or
    /// a key is too long. A malformed `id` also returns 400. A 400 leaves the stored pair unchanged.
    /// </remarks>
    /// <summary>
    /// Rotate an encryption key
    /// </summary>
    /// <path>api/2.0/privacyroom/keys</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "The encryption key is replaced", typeof(IEnumerable<EncryptionKeyDto>))]
    [SwaggerResponse(400, "The key material is missing, blank or too large to be stored")]
    [SwaggerResponse(403, "The caller is a guest, who cannot own encryption keys")]
    [SwaggerResponse(404, "The encryption key to replace is not found")]
    [HttpPut("keys")]
    public async Task<IEnumerable<EncryptionKeyDto>> ReplaceKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EncryptionKeyRequestDto inDto)
    {
        await Demand();

        var keyPair = inDto?.Map();

        var keys = await encryptionKeyPairHelper.ReplaceKeyPairAsync(keyPair);

        messageService.Send(MessageAction.PrivacyRoomKeyUpdated, MessageTarget.Create(keyPair!.Id), keyPair.Id.ToString());

        return keys;
    }

    /// <remarks>
    /// Returns every encryption key pair of the calling user, including the encrypted private half. Any signed-in user
    /// can call it. The call is read-only. If the caller has no key yet, the answer is an empty list or has no body. A
    /// guest cannot create keys, so a guest gets this empty answer unless they had keys before. A user without a key
    /// cannot be invited to a private room. To create a key, use `POST api/2.0/privacyroom/keys`. To get the keys of a
    /// private room, use `GET api/2.0/privacyroom/{roomId}/access`. To get the keys of one file, use
    /// `GET api/2.0/files/file/{fileId}/publickeys`.
    /// </remarks>
    /// <summary>
    /// Get own encryption keys
    /// </summary>
    /// <path>api/2.0/privacyroom/keys</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "The encryption keys of the current user", typeof(IEnumerable<EncryptionKeyDto>))]
    [HttpGet("keys")]
    public async Task<IEnumerable<EncryptionKeyDto>> GetUserKeys()
    {
        await Demand();

        return await encryptionKeyPairHelper.GetKeyPairAsync();
    }

    /// <remarks>
    /// Returns the encryption keys of all members of a private room, one entry per key. An app uses them to encrypt a
    /// file key for every member. Requires membership in the room, with any access level, and a key of the caller's
    /// own. Other callers get 403. A DocSpace admin who is not a member also gets 403. The call is read-only. Only the
    /// caller's own entries include `privateKeyEnc`. The call skips entries without a public key. Each working external
    /// link of the room or of an item in it adds one entry with `isLink` true. A link entry carries the link's id and
    /// public key, never `privateKeyEnc`. A revoked or expired link is not listed. An archived private room still
    /// returns its keys. To get the keys of one file, use `GET api/2.0/files/file/{fileId}/publickeys`. To get the keys
    /// of users before you invite them, use `GET api/2.0/privacyroom/{roomId}/access/candidates`. If the room is not
    /// private, the call returns 400. If the room is unknown or in Trash, the call returns 404.
    /// </remarks>
    /// <summary>
    /// Get private room access keys
    /// </summary>
    /// <path>api/2.0/privacyroom/{roomId}/access</path>
    /// <collection>list</collection>
    /// <param name="roomId">
    /// The private room whose access keys are read. Take it from the `id` of the room returned by
    /// `POST api/2.0/files/rooms` or listed by `GET api/2.0/files/rooms`.
    /// </param>
    [SwaggerResponse(200, "The encryption keys of the private room", typeof(IEnumerable<EncryptionKeyDto>))]
    [SwaggerResponse(400, "The room is not a private room")]
    [SwaggerResponse(403, "The caller has no read access to the room or holds no encryption key of their own")]
    [SwaggerResponse(404, "The room is not found")]
    [HttpGet("{roomId:int}/access")]
    public async Task<IEnumerable<EncryptionKeyDto>> GetUserKeysForRoom(int roomId)
    {
        await Demand();

        return await encryptionKeyPairHelper.GetKeyPairForRoomAsync(roomId);
    }

    /// <remarks>
    /// Returns the public encryption keys of users that you plan to invite to a private room. Use them to encrypt the
    /// file keys of the room for these users before you invite them. Requires the right to change the access of the
    /// room, which the room owner and room managers have. Other callers get 403. A DocSpace admin who is not a member
    /// also gets 403. It also returns 403 for an archived room. The call is read-only and invites nobody. To invite
    /// the users, use `PUT api/2.0/files/rooms/{id}/share`. The answer has one entry per key and never includes
    /// `privateKeyEnc`, even for the caller. It has no entry for a user without a key, a guest, a disabled user, or an
    /// unknown user. A user without a key must first create one with `POST api/2.0/privacyroom/keys`. The call counts
    /// a repeated user ID once. Without `userIds`, it returns an empty list. To get the keys of current members, use
    /// `GET api/2.0/privacyroom/{roomId}/access`. The call returns 400 if the room is not private or `roomId` is a
    /// folder inside a room. A malformed user ID also returns 400. If the room is unknown, the call returns 404.
    /// </remarks>
    /// <summary>
    /// Get public keys of room invitees
    /// </summary>
    /// <path>api/2.0/privacyroom/{roomId}/access/candidates</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "The public encryption keys of the listed users who can be invited", typeof(IEnumerable<EncryptionKeyDto>))]
    [SwaggerResponse(400, "The room is not a private room, or a user ID is malformed")]
    [SwaggerResponse(403, "The caller has no read access to the room or cannot change its access")]
    [SwaggerResponse(404, "The room is not found")]
    [HttpGet("{roomId:int}/access/candidates")]
    public async Task<IEnumerable<EncryptionKeyDto>> GetRoomCandidateKeys(GetRoomCandidateKeysRequestDto inDto)
    {
        await Demand();

        return await encryptionKeyPairHelper.GetKeyPairForRoomCandidatesAsync(inDto.RoomId, inDto.UserIds);
    }

    /// <remarks>
    /// Returns the encrypted files of a private room that each user cannot open yet. It covers all folders of the room.
    /// An app then writes only the missing keys with `PUT api/2.0/files/{fileId}/access`. With `userIds`, the call
    /// checks these users, members or not, and the links of the room named there. Without `userIds`, it checks the room
    /// owner, the members, and every working external link in the room. A link is checked only for the files it opens,
    /// and its entry has `isLink` true. A key counts only under a key pair the user holds now. If the key set of the
    /// user cannot be read, any key counts. Before you change the room owner with `POST api/2.0/files/owner`, check the
    /// new owner here. Of these files, that call refuses only one with no key at all of the new owner. Requires the
    /// right to change the access of the room, which the room owner and room managers have. Other callers get 403. A
    /// DocSpace admin who is not a member also gets 403. It also returns 403 for an archived room. The call is
    /// read-only. The answer has one entry per user who lacks a key. An empty list means that no key is missing. The
    /// call skips files stored without encryption and IDs of unknown users. The call returns 400 if the room is not
    /// private or `roomId` is a folder inside a room. A malformed user ID also returns 400. If the room is unknown, the
    /// call returns 404.
    /// </remarks>
    /// <summary>
    /// Get missing file keys of a room
    /// </summary>
    /// <path>api/2.0/privacyroom/{roomId}/access/missing</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "The users who lack a file key and the files they cannot open", typeof(IEnumerable<RoomMissingFileKeysDto>))]
    [SwaggerResponse(400, "The room is not a private room, or a user ID is malformed")]
    [SwaggerResponse(403, "The caller has no read access to the room or cannot change its access")]
    [SwaggerResponse(404, "The room is not found")]
    [HttpGet("{roomId:int}/access/missing")]
    public async Task<IEnumerable<RoomMissingFileKeysDto>> GetRoomMissingFileKeys(GetRoomMissingFileKeysRequestDto inDto)
    {
        await Demand();

        return await encryptionKeyPairHelper.GetMissingFileKeysAsync(inDto.RoomId, inDto.UserIds);
    }

    /// <remarks>
    /// Deletes one encryption key pair of the calling user. The other pairs stay unchanged. Any signed-in user can call
    /// it, except a guest. A guest gets 403. The deletion cannot be undone, and a repeated call returns 404. The call
    /// returns 204 with no body. Before DocSpace 4.0, it returned 200 with the remaining keys. To read the remaining
    /// keys, use `GET api/2.0/privacyroom/keys`. After the caller deletes the last key,
    /// `GET api/2.0/privacyroom/{roomId}/access` returns 403 for all their private rooms. The rooms and their content
    /// stay unchanged. To restore access, create a key with `POST api/2.0/privacyroom/keys`. If the caller has no
    /// pair with this `id`, the call returns 404. A malformed `id` returns 400.
    /// </remarks>
    /// <summary>
    /// Delete an encryption key
    /// </summary>
    /// <path>api/2.0/privacyroom/keys/{id}</path>
    [SwaggerResponse(204, "The encryption key is deleted. Answered 200 with the remaining keys before DocSpace 4.0")]
    [SwaggerResponse(400, "The key identifier is not a valid GUID")]
    [SwaggerResponse(403, "The caller is a guest, who cannot own encryption keys")]
    [SwaggerResponse(404, "The encryption key is not found")]
    [HttpDelete("keys/{id}")]
    public async Task<IActionResult> DeleteKeys(DeleteEncryptionKeyRequestDto inDto)
    {
        await Demand();

        await encryptionKeyPairHelper.DeleteAsync(inDto.Id);

        messageService.Send(MessageAction.PrivacyRoomKeyDeleted, MessageTarget.Create(inDto.Id), inDto.Id.ToString());

        return NoContent();
    }

    private async Task Demand()
    {
        await permissionContext.DemandPermissionsAsync(new UserSecurityProvider(authContext.CurrentAccount.ID), Constants.Action_EditUser);
    }
}
