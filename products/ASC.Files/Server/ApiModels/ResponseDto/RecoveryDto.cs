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

namespace ASC.Files.Core.ApiModels.ResponseDto;

/// <summary>
/// Who may give users access to their files back with the recovery key of the portal.
/// </summary>
public class RecoveryKeyAdminsDto
{
    /// <summary>
    /// The portal owner, who is always a recovery administrator and is never part of `userIds`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public required Guid OwnerId { get; set; }

    /// <summary>
    /// The DocSpace admins on the stored list who are recovery administrators now. Empty when the portal owner is the
    /// only one.
    /// </summary>
    /// <example>["3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b"]</example>
    public required List<Guid> UserIds { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryKeyAdminsDtoMapper
{
    public static partial RecoveryKeyAdminsDto Map(this RecoveryAdminsList source);
}

/// <summary>
/// One page of the private rooms of a user that have files whose access has to be restored.
/// </summary>
public class RecoveryRoomsDto
{
    /// <summary>
    /// The rooms of the page, in ascending order of `roomId`. Empty when no room of the user is left after
    /// `startIndex`.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "roomId": 1234,
    /// "title": "Contracts",
    /// "filesToRecover": 3,
    /// "recoverableFiles": 2,
    /// "archived": false
    /// }
    /// ]
    /// </example>
    public required List<RecoveryRoomDto> Rooms { get; set; }
}

/// <summary>
/// A private room of the user with files whose access has to be restored.
/// </summary>
public class RecoveryRoomDto
{
    /// <summary>
    /// The id of the room.
    /// </summary>
    /// <example>1234</example>
    public required int RoomId { get; set; }

    /// <summary>
    /// The title of the room.
    /// </summary>
    /// <example>Contracts</example>
    public required string Title { get; set; }

    /// <summary>
    /// The encrypted files of the room, in all its folders, that the user holds no key for under a key pair they
    /// hold now, or only a key issued with a former recovery key.
    /// </summary>
    /// <example>3</example>
    public required int FilesToRecover { get; set; }

    /// <summary>
    /// Those of them that have a wrap for the recovery key, so their access can be restored; the others cannot be.
    /// </summary>
    /// <example>2</example>
    public required int RecoverableFiles { get; set; }

    /// <summary>
    /// True when the room is archived.
    /// </summary>
    /// <example>false</example>
    public required bool Archived { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryRoomDtoMapper
{
    public static partial RecoveryRoomDto Map(this RecoveryRoom source);

    public static partial RecoveryRoomsDto Map(this RecoveryRoomsPage source);
}

/// <summary>
/// One page of the files of a private room whose access can be restored for a user.
/// </summary>
public class RecoveryFilesDto
{
    /// <summary>
    /// The file ids of the page, in ascending order. Empty when no such file is left after `afterFileId`.
    /// </summary>
    /// <example>[12, 15, 40]</example>
    public required List<int> FileIds { get; set; }

    /// <summary>
    /// True when a greater file id is left: ask for the next page with `afterFileId` set to the last id of this one.
    /// </summary>
    /// <example>true</example>
    public required bool HasMore { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryFilesDtoMapper
{
    public static partial RecoveryFilesDto Map(this RecoveryFilesPage source);
}

/// <summary>
/// The wrap for the recovery key of one file.
/// </summary>
public class RecoveryWrapDto
{
    /// <summary>
    /// The file the wrap belongs to.
    /// </summary>
    /// <example>12345</example>
    public required int FileId { get; set; }

    /// <summary>
    /// The key of the file encrypted for the recovery key, as a client stored it: canonical base64 of the wrap
    /// format version 3.
    /// </summary>
    /// <example>SFBLRQMB...</example>
    public required string PrivateKeyEnc { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryWrapDtoMapper
{
    public static partial RecoveryWrapDto Map(this RecoveryWrap source);
}

/// <summary>
/// A key pair the user holds now, without its private half.
/// </summary>
public class RecoveryUserKeyDto
{
    /// <summary>
    /// Names the pair in the user's key set; send it as `publicKeyId` of a file key written for the user.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public required Guid Id { get; set; }

    /// <summary>
    /// The public half of the pair, in the form the user's client published it.
    /// </summary>
    /// <example>MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA...</example>
    public required string PublicKey { get; set; }

    /// <summary>
    /// When the key material of the pair was written, the same value `GET api/2.0/privacyroom/keys` reports to the user
    /// for it. The user's own client chooses the pair it works with by this date, so choose the pair for the user by the
    /// same rule. A pair stored before key sets existed (the all-zero `id`) reports `0001-01-01T00:00:00`.
    /// </summary>
    /// <example>2026-12-18T10:15:00</example>
    public required DateTime Date { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryUserKeyDtoMapper
{
    public static partial RecoveryUserKeyDto Map(this EncryptionKeyDto source);
}

/// <summary>
/// The outcome for one file of a call that stores file keys: for the user being restored, or for the recovery key.
/// </summary>
public class RecoveryAccessWrittenDto
{
    /// <summary>
    /// The file this item is about.
    /// </summary>
    /// <example>12345</example>
    public required int FileId { get; set; }

    /// <summary>
    /// Set only when nothing was stored for this file: the refusal of the file, or a failure of the store. Absent when
    /// the item was stored.
    /// </summary>
    public FileKeysBatchErrorDto Error { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryAccessWrittenDtoMapper
{
    public static partial RecoveryAccessWrittenDto Map(this RecoveryWritten source);
}
