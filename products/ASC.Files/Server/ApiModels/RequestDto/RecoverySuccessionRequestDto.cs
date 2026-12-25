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

namespace ASC.Files.ApiModels.RequestDto;

/// <summary>
/// The page of the private rooms of the portal listed to a recovery administrator.
/// </summary>
public class GetRecoveryKeyRoomsRequestDto
{
    /// <summary>The most rooms one page holds.</summary>
    public const int MaxCount = 100;

    /// <summary>
    /// The last `roomId` of the previous page; the page starts after it. Leave it out, or send 0, for the first page.
    /// </summary>
    /// <example>1234</example>
    [FromQuery(Name = "afterRoomId")]
    [Range(0, int.MaxValue)]
    public int AfterRoomId { get; set; }

    /// <summary>
    /// The most rooms to return in this page; leave it out for the largest page.
    /// </summary>
    /// <example>50</example>
    [FromQuery(Name = "count")]
    [Range(1, MaxCount)]
    public int Count { get; set; } = MaxCount;
}

/// <summary>
/// The user the organization adds to a private room and the role they get.
/// </summary>
public class AddRecoveryRoomMemberRequest
{
    /// <summary>
    /// The user to add. Take it from the `id` of a user returned by `GET api/2.0/people`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public Guid UserId { get; set; }

    /// <summary>
    /// The role of the user in the room. Only the roles a private room offers the type of the user are accepted; the
    /// room owner is not one of them.
    /// </summary>
    /// <example>9</example>
    [EnumDataType(typeof(FileShare))]
    public FileShare Access { get; set; }
}

/// <summary>
/// The private room and the member the organization adds to it.
/// </summary>
public class AddRecoveryRoomMemberRequestDto
{
    /// <summary>
    /// The private room. Take it from the `roomId` of a room listed by `GET api/2.0/privacyroom/recoveryKey/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The user and the role.
    /// </summary>
    /// <example>{"userId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5", "access": 9}</example>
    [FromBody]
    public AddRecoveryRoomMemberRequest Member { get; set; }
}

/// <summary>
/// The member who becomes the owner of a private room.
/// </summary>
public class SetRecoveryRoomOwnerRequest
{
    /// <summary>
    /// The new owner, a user who already has a role in the room. Take it from the `id` of a user returned by
    /// `GET api/2.0/people`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public Guid UserId { get; set; }
}

/// <summary>
/// The private room and its new owner.
/// </summary>
public class SetRecoveryRoomOwnerRequestDto
{
    /// <summary>
    /// The private room. Take it from the `roomId` of a room listed by `GET api/2.0/privacyroom/recoveryKey/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The new owner.
    /// </summary>
    /// <example>{"userId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5"}</example>
    [FromBody]
    public SetRecoveryRoomOwnerRequest Owner { get; set; }
}

/// <summary>
/// The private room and the page of its wraps for the recovery key.
/// </summary>
public class GetRecoveryKeyRoomWrapsRequestDto
{
    /// <summary>The most wraps one page holds.</summary>
    public const int MaxCount = 200;

    /// <summary>
    /// The private room. Take it from the `roomId` of a room listed by `GET api/2.0/privacyroom/recoveryKey/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The last `fileId` of the previous page; the page starts after it. Leave it out, or send 0, for the first page.
    /// </summary>
    /// <example>12345</example>
    [FromQuery(Name = "afterFileId")]
    [Range(0, int.MaxValue)]
    public int AfterFileId { get; set; }

    /// <summary>
    /// The most wraps to return in this page; leave it out for the largest page.
    /// </summary>
    /// <example>100</example>
    [FromQuery(Name = "count")]
    [Range(1, MaxCount)]
    public int Count { get; set; } = MaxCount;

    /// <summary>
    /// The recovery key whose wraps are asked for: the `id` of `recoveryKey` or of its `formerKey` in
    /// `GET api/2.0/files/settings`. Leave it out for the current key.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    [FromQuery(Name = "keyId")]
    public Guid? KeyId { get; set; }
}

/// <summary>
/// A wrap for the recovery key of one file of a private room.
/// </summary>
public class SetRecoveryKeyWrapRequest
{
    /// <summary>
    /// The file, by its numeric id. Take it from `fileId` of the wraps of
    /// `GET api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps`, asked for with the `id` of the former key as `keyId`.
    /// </summary>
    /// <example>12345</example>
    public int FileId { get; set; }

    /// <summary>
    /// The key of the file, encrypted by the client for the current recovery key, 102 bytes in base64, with the caller
    /// named as its maker. The plain key never reaches the portal.
    /// </summary>
    /// <example>SFBLRQMB...</example>
    public string PrivateKeyEnc { get; set; }
}

/// <summary>
/// The current recovery key and the wraps for it.
/// </summary>
public class SetRecoveryKeyRoomWrapsRequest
{
    /// <summary>
    /// The current recovery key: the `id` of `recoveryKey` of `GET api/2.0/files/settings`.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public Guid? Id { get; set; }

    /// <summary>
    /// The wraps, one per file, at most 200.
    /// </summary>
    /// <example>[{"fileId": 12345, "privateKeyEnc": "SFBLRQMB..."}]</example>
    public List<SetRecoveryKeyWrapRequest> Wraps { get; set; }
}

/// <summary>
/// The private room and the wraps for the recovery key to store for its files.
/// </summary>
public class SetRecoveryKeyRoomWrapsRequestDto
{
    /// <summary>
    /// The private room. Take it from the `roomId` of a room listed by `GET api/2.0/privacyroom/recoveryKey/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The recovery key and the wraps.
    /// </summary>
    /// <example>{"id": "3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b", "wraps": [{"fileId": 12345, "privateKeyEnc": "SFBLRQMB..."}]}</example>
    [FromBody]
    public SetRecoveryKeyRoomWrapsRequest Wraps { get; set; }
}

/// <summary>
/// The page of the users who hold file keys issued with a former recovery key.
/// </summary>
public class GetFormerRecoveryKeyUsersRequestDto
{
    /// <summary>The most users one page holds.</summary>
    public const int MaxCount = 100;

    /// <summary>
    /// The last `userId` of the previous page; the page starts after it. Leave it out for the first page.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    [FromQuery(Name = "afterUserId")]
    public Guid? AfterUserId { get; set; }

    /// <summary>
    /// The most users to return in this page; leave it out for the largest page.
    /// </summary>
    /// <example>100</example>
    [FromQuery(Name = "count")]
    [Range(1, MaxCount)]
    public int Count { get; set; } = MaxCount;
}

/// <summary>
/// The files of a private room whose first bytes are asked for.
/// </summary>
public class GetRecoveryKeyFileHeadersRequest
{
    /// <summary>
    /// The files, by their numeric ids, at most 50. Take them from `fileId` of the wraps of
    /// `GET api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps`.
    /// </summary>
    /// <example>[12345, 12346]</example>
    public List<int> FileIds { get; set; }

    /// <summary>
    /// The recovery key the files have a wrap for: the `id` of `recoveryKey` or of its `formerKey` in
    /// `GET api/2.0/files/settings`. Leave it out for the current key.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public Guid? KeyId { get; set; }
}

/// <summary>
/// The private room and the files whose first bytes are asked for.
/// </summary>
public class GetRecoveryKeyFileHeadersRequestDto
{
    /// <summary>The most files one call takes.</summary>
    public const int MaxCount = 50;

    /// <summary>
    /// The private room. Take it from the `roomId` of a room listed by `GET api/2.0/privacyroom/recoveryKey/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The files.
    /// </summary>
    /// <example>{"fileIds": [12345, 12346]}</example>
    [FromBody]
    public GetRecoveryKeyFileHeadersRequest Headers { get; set; }
}

/// <summary>
/// The recovery key, the files of a private room whose wraps for it are deleted, and the caller's password.
/// </summary>
public class DeleteRecoveryKeyWrapsRequest
{
    /// <summary>
    /// The current recovery key: the `id` of `recoveryKey` of `GET api/2.0/files/settings`.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public Guid? Id { get; set; }

    /// <summary>
    /// The files, by their numeric ids, at most 200. Take them from `fileId` of the wraps of
    /// `GET api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps`.
    /// </summary>
    /// <example>[12345, 12346]</example>
    public List<int> FileIds { get; set; }

    /// <summary>
    /// The caller's own password, hashed the way the client hashes it for `POST api/2.0/authentication`, sent as
    /// `passwordHash` there.
    /// </summary>
    /// <example>a7a4a1c2f0e4b9d6c3e8f1a2b5c4d7e6f9a8b1c2d5e4f7a6b9c8d1e2f5a4b7c6</example>
    public string PasswordHash { get; set; }
}

/// <summary>
/// The private room and the files whose wraps for the recovery key are deleted.
/// </summary>
public class DeleteRecoveryKeyWrapsRequestDto
{
    /// <summary>The most files one call takes.</summary>
    public const int MaxCount = RecoveryKeyManager.MaxWraps;

    /// <summary>
    /// The private room. Take it from the `roomId` of a room listed by `GET api/2.0/privacyroom/recoveryKey/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The recovery key, the files and the password.
    /// </summary>
    /// <example>{"id": "3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b", "fileIds": [12345], "passwordHash": "a7a4a1c2f0e4b9d6c3e8f1a2b5c4d7e6f9a8b1c2d5e4f7a6b9c8d1e2f5a4b7c6"}</example>
    [FromBody]
    public DeleteRecoveryKeyWrapsRequest Wraps { get; set; }
}

/// <summary>
/// The recovery key whose wraps a finished verification checked.
/// </summary>
public class SetRecoveryKeyVerifiedRequestDto
{
    /// <summary>
    /// The id of the recovery key the verification checked: the `id` of `recoveryKey` of `GET api/2.0/files/settings`
    /// read when the verification started.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public Guid? Id { get; set; }

    /// <summary>
    /// When the verification began: the `readOn` of the first page of `GET api/2.0/privacyroom/recoveryKey/rooms` it
    /// read. Send the value back unchanged, with its offset.
    /// </summary>
    /// <example>2026-12-24T09:30:00.0000000+03:00</example>
    public ApiDateTime StartedOn { get; set; }
}
