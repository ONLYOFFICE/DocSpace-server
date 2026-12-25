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
/// The whole list of recovery administrators that the portal owner or a recovery administrator sets.
/// </summary>
public class SetRecoveryKeyAdminsRequestDto
{
    /// <summary>The most ids the list holds, counted once repeats and the owner's id are left out.</summary>
    public const int MaxCount = RecoveryAdmins.Limit;

    /// <summary>
    /// The DocSpace admins who may give users access to their files back with the recovery key, besides the portal
    /// owner, at most 4. Take each from the `id` of a DocSpace admin returned by `GET api/2.0/people`.
    /// </summary>
    /// <example>["9924256B-447C-4F19-9dbd-8ad8c39e8ff5"]</example>
    public List<Guid> UserIds { get; set; }

    /// <summary>
    /// The caller's own password, hashed the way the client hashes it for `POST api/2.0/authentication`, sent as
    /// `passwordHash` there.
    /// </summary>
    /// <example>a7a4a1c2f0e4b9d6c3e8f1a2b5c4d7e6f9a8b1c2d5e4f7a6b9c8d1e2f5a4b7c6</example>
    public string PasswordHash { get; set; }
}

/// <summary>
/// The user whose access is restored and the page of their private rooms that have files to recover.
/// </summary>
public class GetRecoveryRoomsRequestDto
{
    /// <summary>The most rooms one page holds.</summary>
    public const int MaxCount = 100;

    /// <summary>
    /// The user to restore access for. Take it from the `id` of a user returned by `GET api/2.0/people`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    [FromRoute(Name = "userId")]
    public required Guid UserId { get; set; }

    /// <summary>
    /// How many rooms to skip before the page starts; 0 for the first page.
    /// </summary>
    /// <example>0</example>
    [FromQuery(Name = "startIndex")]
    [Range(0, int.MaxValue)]
    public int StartIndex { get; set; }

    /// <summary>
    /// The most rooms to return in this page; leave it out for the largest page.
    /// </summary>
    /// <example>50</example>
    [FromQuery(Name = "count")]
    [Range(1, MaxCount)]
    public int Count { get; set; } = MaxCount;
}

/// <summary>
/// The user, the private room and the page of its files to recover.
/// </summary>
public class GetRecoveryFilesRequestDto
{
    /// <summary>The most file ids one page holds.</summary>
    public const int MaxCount = 1000;

    /// <summary>
    /// The user to restore access for. Take it from the `id` of a user returned by `GET api/2.0/people`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    [FromRoute(Name = "userId")]
    public required Guid UserId { get; set; }

    /// <summary>
    /// The private room of the user. Take it from the `roomId` of a room listed by
    /// `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The last file id of the previous page; the page starts after it. Leave it out, or send 0, for the first page.
    /// </summary>
    /// <example>15</example>
    [FromQuery(Name = "afterFileId")]
    [Range(0, int.MaxValue)]
    public int AfterFileId { get; set; }

    /// <summary>
    /// The most file ids to return in this page; leave it out for the largest page.
    /// </summary>
    /// <example>200</example>
    [FromQuery(Name = "count")]
    [Range(1, MaxCount)]
    public int Count { get; set; } = MaxCount;
}

/// <summary>
/// The files of one private room whose wraps for the recovery key are asked for.
/// </summary>
public class GetRecoveryWrapsRequest
{
    /// <summary>
    /// The files to hand the wraps of out, by their numeric ids, at most 200. Take them from `fileIds` of
    /// `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/files`.
    /// </summary>
    /// <example>[12345, 12346]</example>
    public List<int> FileIds { get; set; }
}

/// <summary>
/// The user, the private room and the files whose wraps for the recovery key are asked for.
/// </summary>
public class GetRecoveryWrapsRequestDto
{
    /// <summary>The most files one call takes.</summary>
    public const int MaxCount = RecoveryKeyManager.MaxWraps;

    /// <summary>
    /// The user to restore access for. Take it from the `id` of a user returned by `GET api/2.0/people`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    [FromRoute(Name = "userId")]
    public required Guid UserId { get; set; }

    /// <summary>
    /// The private room the files lie in. Take it from the `roomId` of a room listed by
    /// `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// The files whose wraps are asked for.
    /// </summary>
    /// <example>{"fileIds": [12345, 12346]}</example>
    [FromBody]
    public GetRecoveryWrapsRequest Wraps { get; set; }
}

/// <summary>
/// The user whose public keys are read for a recovery.
/// </summary>
public class GetRecoveryUserKeysRequestDto
{
    /// <summary>
    /// The user to restore access for. Take it from the `id` of a user returned by `GET api/2.0/people`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    [FromRoute(Name = "userId")]
    public required Guid UserId { get; set; }
}

/// <summary>
/// The file key of one file written for the user being restored.
/// </summary>
public class SetRecoveryAccessItemRequest
{
    /// <summary>
    /// The file the key is written for, a file of the room in the address. Take it from `fileId` of an item of
    /// `POST api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/wraps`.
    /// </summary>
    /// <example>12345</example>
    public int FileId { get; set; }

    /// <summary>
    /// The key pair of the user the file key is encrypted for: the `id` of a key returned by
    /// `GET api/2.0/privacyroom/recoveryKey/users/{userId}/keys`.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public Guid PublicKeyId { get; set; }

    /// <summary>
    /// The key of the file, encrypted by the client for that key pair of the user, so that the plain key never
    /// reaches the portal. It holds 1 to 4096 characters.
    /// </summary>
    /// <example>SFBLRQIB...</example>
    public string PrivateKeyEnc { get; set; }
}

/// <summary>
/// The user, the private room and the file keys written for the user.
/// </summary>
public class SetRecoveryAccessRequestDto
{
    /// <summary>The most files one call takes.</summary>
    public const int MaxCount = RecoveryWriteRule.MaxItems;

    /// <summary>
    /// The user to restore access for. Take it from the `id` of a user returned by `GET api/2.0/people`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    [FromRoute(Name = "userId")]
    public required Guid UserId { get; set; }

    /// <summary>
    /// The private room the files lie in. Take it from the `roomId` of a room listed by
    /// `GET api/2.0/privacyroom/recoveryKey/users/{userId}/rooms`.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "roomId")]
    public required int RoomId { get; set; }

    /// <summary>
    /// One file key per file, at most 200.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "fileId": 12345,
    /// "publicKeyId": "3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b",
    /// "privateKeyEnc": "SFBLRQIB..."
    /// }
    /// ]
    /// </example>
    [FromBody]
    public List<SetRecoveryAccessItemRequest> Items { get; set; }
}
