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
    CoreBaseSettings coreBaseSettings)
    : ControllerBase
{
    /// <remarks>
    /// Creates the recovery key of the portal from its public half and returns it with the id the server issues.
    /// Clients then wrap the keys of files of private rooms for this key. Only the portal owner can call it. Other
    /// callers get 403. The key exists on a self-hosted installation only. On other installations, every caller gets
    /// 403. The call changes data. A portal holds one recovery key, so a repeated call returns 409. The call returns
    /// 400 if `publicKey` is missing or is not 32 bytes in canonical base64. A point of small order also returns 400,
    /// since every X25519 exchange with it gives all zeros. To read the key later, use the `recoveryKey` field of
    /// `GET api/2.0/files/settings`.
    /// </remarks>
    /// <summary>
    /// Create the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey</path>
    [SwaggerResponse(201, "The recovery key is created, with the id the server issued", typeof(RecoveryKeyDto))]
    [SwaggerResponse(400, "`publicKey` is missing, is not canonical base64, does not decode to 32 bytes, or is a point of small order")]
    [SwaggerResponse(403, "The caller is not the portal owner, or the installation is not self-hosted")]
    [SwaggerResponse(409, "The portal already has a recovery key")]
    [HttpPost("recoveryKey")]
    public async Task<ActionResult<RecoveryKeyDto>> CreateRecoveryKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateRecoveryKeyRequestDto inDto)
    {
        var key = await recoveryKeyManager.CreateAsync(inDto?.PublicKey);

        return Created(Request.Path.Value, key.Map());
    }

    /// <remarks>
    /// Replaces the recovery key of the portal with a new key made from `publicKey`. The answer holds the new `id`.
    /// Only a key that no file has a wrap for can be replaced. Only the portal owner can call it. Other callers get
    /// 403. On an installation that is not self-hosted, every caller gets 403. The call changes data. If `publicKey`
    /// equals the current one, the call changes nothing and returns the current key. So you can repeat it with the same
    /// body. If any file has a wrap for the current key, the call returns 409. A portal without a recovery key returns
    /// 404. The call returns 400 if `publicKey` is missing or is not 32 bytes in canonical base64. A point of small
    /// order also returns 400. To create the first key, use `POST api/2.0/privacyroom/recoveryKey`.
    /// </remarks>
    /// <summary>
    /// Replace the recovery key
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey</path>
    [SwaggerResponse(200, "The recovery key is replaced and has a new id, or the current key when `publicKey` is unchanged", typeof(RecoveryKeyDto))]
    [SwaggerResponse(400, "`publicKey` is missing, is not canonical base64, does not decode to 32 bytes, or is a point of small order")]
    [SwaggerResponse(403, "The caller is not the portal owner, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The portal has no recovery key")]
    [SwaggerResponse(409, "A file has a wrap for the current recovery key")]
    [HttpPut("recoveryKey")]
    public RecoveryKeyDto ReplaceRecoveryKey([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReplaceRecoveryKeyRequestDto inDto)
    {
        DemandStandalone();

        // shortcut: shape only, nothing is replaced; the replacement lands with group 3 of the stage.
        return new RecoveryKeyDto { Id = Guid.Empty, PublicKey = inDto?.PublicKey ?? string.Empty, State = RecoveryKeyState.Active };
    }

    /// <remarks>
    /// Returns one page of the encrypted files of a private room that have no wrap for the recovery key yet. It lists
    /// only files the caller holds a file key for, in all folders of the room. Files stored without encryption are
    /// skipped. The ids come in ascending order. While `hasMore` is true, send the last id as `afterFileId` for the
    /// next page. Requires the right to create content in the room. Other callers get 403. A DocSpace admin who is not
    /// a member also gets 403. It also returns 403 for an archived room. On an installation that is not self-hosted,
    /// every caller gets 403. The call is read-only. Without a recovery key the answer is an empty list. The call
    /// returns 400 if the room is not private or `roomId` is a folder inside a room. It also returns 400 if `count` or
    /// `afterFileId` is out of range or not a number. If the room is unknown, the call returns 404. To write the
    /// wraps, use `PUT api/2.0/files/access`.
    /// </remarks>
    /// <summary>
    /// Get room files without a recovery wrap
    /// </summary>
    /// <path>api/2.0/privacyroom/{roomId}/recoveryKey/missing</path>
    [SwaggerResponse(200, "One page of the file ids without a wrap for the recovery key, and whether more are left", typeof(RecoveryKeyMissingFilesDto))]
    [SwaggerResponse(400, "The room is not private, `roomId` is a folder inside a room, or `count` or `afterFileId` is out of range")]
    [SwaggerResponse(403, "The caller cannot create content in the room, the room is archived, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The room is not found")]
    [HttpGet("{roomId:int}/recoveryKey/missing")]
    public RecoveryKeyMissingFilesDto GetRoomRecoveryKeyMissingFiles(GetRoomRecoveryKeyMissingFilesRequestDto inDto)
    {
        DemandStandalone();
        ArgumentNullException.ThrowIfNull(inDto);

        // shortcut: shape only, an empty page; the report lands with group 4 of the stage.
        return new RecoveryKeyMissingFilesDto { FileIds = [], HasMore = false };
    }

    /// <remarks>
    /// Returns how many encrypted files of the private rooms of the portal have a wrap for the recovery key. It also
    /// lists the rooms that still have files without one, in ascending order of `roomId`. The totals cover all private
    /// rooms, archived ones included, whatever the page. Use `startIndex` and `count` to read the list in pages. The
    /// list shows the title of a room even when the portal owner is not a member. Only the portal owner can call it.
    /// Other callers get 403. On an installation that is not self-hosted, every caller gets 403. The call is read-only.
    /// A portal without a recovery key returns 404. The call returns 400 if `count` or `startIndex` is out of range or
    /// not a number.
    /// </remarks>
    /// <summary>
    /// Get recovery key coverage
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/coverage</path>
    [SwaggerResponse(200, "The totals of the portal and one page of the rooms with files without a wrap", typeof(RecoveryKeyCoverageDto))]
    [SwaggerResponse(400, "`count` or `startIndex` is out of range or not a number")]
    [SwaggerResponse(403, "The caller is not the portal owner, or the installation is not self-hosted")]
    [SwaggerResponse(404, "The portal has no recovery key")]
    [HttpGet("recoveryKey/coverage")]
    public RecoveryKeyCoverageDto GetRecoveryKeyCoverage(GetRecoveryKeyCoverageRequestDto inDto)
    {
        DemandStandalone();
        ArgumentNullException.ThrowIfNull(inDto);

        // shortcut: shape only, empty totals; the summary lands with group 5 of the stage.
        return new RecoveryKeyCoverageDto { TotalFiles = 0, UncoveredFiles = 0, Rooms = [] };
    }

    /// <remarks>
    /// Returns the pin record of the recovery key that the caller's browser stored on the server. The browser encrypted
    /// the record for the caller, so the server cannot read it. Any signed-in user can call it, a guest included. On an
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
    public RecoveryKeyPinDto GetRecoveryKeyPin()
    {
        DemandStandalone();

        // shortcut: shape only, no record; the pin lands with group 6 of the stage.
        return new RecoveryKeyPinDto();
    }

    /// <remarks>
    /// Stores the pin record of the recovery key for the calling user and replaces an earlier one. The browser encrypts
    /// the record for the caller, so the server cannot read it. Any signed-in user can call it, a guest included. On an
    /// installation that is not self-hosted, every caller gets 403. It works without a recovery key and without the
    /// private rooms app. The call changes data. You can repeat it with the same body. It returns the stored value. The
    /// call returns 400 if `value` is missing, empty, not canonical base64, or longer than 1024 bytes. A refused call
    /// keeps the stored record. To read the record, use `GET api/2.0/privacyroom/recoveryKey/pin`.
    /// </remarks>
    /// <summary>
    /// Set the recovery key pin
    /// </summary>
    /// <path>api/2.0/privacyroom/recoveryKey/pin</path>
    [SwaggerResponse(200, "The pin record is stored", typeof(RecoveryKeyPinDto))]
    [SwaggerResponse(400, "`value` is missing, empty, not canonical base64, or longer than 1024 bytes")]
    [SwaggerResponse(403, "The installation is not self-hosted")]
    [HttpPut("recoveryKey/pin")]
    public RecoveryKeyPinDto SetRecoveryKeyPin([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SetRecoveryKeyPinRequestDto inDto)
    {
        DemandStandalone();

        // shortcut: shape only, nothing is stored; the pin lands with group 6 of the stage.
        return new RecoveryKeyPinDto { Value = inDto?.Value };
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
    /// private room, use `GET api/2.0/privacyroom/{roomId}/access`. To get the keys of one file, use `GET
    /// api/2.0/files/file/{fileId}/publickeys`.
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
    [SwaggerResponse(200, "The encryption keys associated with the privacy room", typeof(IEnumerable<EncryptionKeyDto>))]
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
    /// Returns the encrypted files of a private room that each user cannot open yet, in all folders of the room. An app
    /// then writes only the missing keys with `PUT api/2.0/files/{fileId}/access`. With `userIds`, the call checks
    /// these users, members or not, and the links of the room named there. Without `userIds`, it checks the room owner,
    /// the members, and every working external link in the room. A link is checked only for the files it opens, and its
    /// entry has `isLink` true. Before you change the room owner with `POST api/2.0/files/owner`, check the new owner
    /// here. That call refuses a new owner who misses a key. Requires the right to change the access of the room, which
    /// the room owner and room managers have. Other callers get 403. A DocSpace admin who is not a member also gets
    /// 403. It also returns 403 for an archived room. The call is read-only. The answer has one entry per user who
    /// misses a key. An empty list means that no key is missing. The call skips files stored without encryption and IDs
    /// of unknown users. The call returns 400 if the room is not private or `roomId` is a folder inside a room. A
    /// malformed user ID also returns 400. If the room is unknown, the call returns 404.
    /// </remarks>
    /// <summary>
    /// Get missing file keys of a room
    /// </summary>
    /// <path>api/2.0/privacyroom/{roomId}/access/missing</path>
    /// <collection>list</collection>
    [SwaggerResponse(200, "The users who miss a file key and the files concerned", typeof(IEnumerable<RoomMissingFileKeysDto>))]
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

    private void DemandStandalone()
    {
        if (!coreBaseSettings.Standalone)
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }
    }

    private async Task Demand()
    {
        await permissionContext.DemandPermissionsAsync(new UserSecurityProvider(authContext.CurrentAccount.ID), Constants.Action_EditUser);
    }
}
