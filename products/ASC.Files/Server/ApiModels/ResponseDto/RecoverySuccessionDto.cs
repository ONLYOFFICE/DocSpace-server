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
/// One page of the private rooms of the portal, with what the recovery key covers in each.
/// </summary>
public class RecoveryKeyRoomsDto
{
    /// <summary>
    /// The private rooms of the portal, archived ones included, whatever the page.
    /// </summary>
    /// <example>12</example>
    public required int Total { get; set; }

    /// <summary>
    /// True when a greater room id is left: ask for the next page with `afterRoomId` set to the last `roomId` of this one.
    /// </summary>
    /// <example>false</example>
    public required bool HasMore { get; set; }

    /// <summary>
    /// When the last full verification of the wraps of the current recovery key began. Absent while it has never
    /// been verified.
    /// </summary>
    /// <example>2026-12-18T10:15:00.0000000+03:00</example>
    public ApiDateTime VerifiedOn { get; set; }

    /// <summary>
    /// The time of the server before it read the rooms of the page. A verification that begins with this page is
    /// recorded with this value.
    /// </summary>
    /// <example>2026-12-24T09:30:00.0000000+03:00</example>
    public required ApiDateTime ReadOn { get; set; }

    /// <summary>
    /// The rooms of the page, in ascending order of `roomId`. Empty when no room is left after `afterRoomId`.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "roomId": 1234,
    /// "title": "Contracts",
    /// "ownerId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5",
    /// "ownerDisabled": false,
    /// "ownerRemoved": true,
    /// "archived": false,
    /// "totalFiles": 3,
    /// "uncoveredFiles": 1,
    /// "uncheckedFiles": 2,
    /// "formerKeyFiles": 0
    /// }
    /// ]
    /// </example>
    public required List<RecoveryKeyRoomDto> Rooms { get; set; }
}

/// <summary>
/// The responses of the recovery key that carry a time, which needs the time zone of the portal.
/// </summary>
[Scope]
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class RecoveryKeyVerificationMapper(ApiDateTimeHelper apiDateTimeHelper)
{
    public partial RecoveryKeyRoomsDto Map(RecoveryKeyRoomsPage source);

    public partial RecoveryKeyCoverageDto Map(RecoveryKeyCoverage source);

    public partial RecoveryKeyVerifiedDto Map(RecoveryKeySettings source);

    public partial RecoveryKeyPhraseConfirmedDto MapPhraseConfirmed(RecoveryKeySettings source);

    private ApiDateTime MapDate(DateTime? value)
    {
        return value is { } date ? apiDateTimeHelper.Get(date) : null;
    }

    private ApiDateTime MapDate(DateTime value) => apiDateTimeHelper.Get(value);
}

/// <summary>
/// A private room of the portal, with what the recovery key covers in it.
/// </summary>
public class RecoveryKeyRoomDto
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
    /// The account that owns the room.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public required Guid OwnerId { get; set; }

    /// <summary>
    /// True when the account of the owner is disabled.
    /// </summary>
    /// <example>false</example>
    public required bool OwnerDisabled { get; set; }

    /// <summary>
    /// True when the account of the owner no longer exists.
    /// </summary>
    /// <example>true</example>
    public required bool OwnerRemoved { get; set; }

    /// <summary>
    /// True when the room is archived.
    /// </summary>
    /// <example>false</example>
    public required bool Archived { get; set; }

    /// <summary>
    /// The encrypted files of the room, in all its folders.
    /// </summary>
    /// <example>3</example>
    public required int TotalFiles { get; set; }

    /// <summary>
    /// Those of them that have no wrap for the recovery key, so the organization cannot give access to them.
    /// </summary>
    /// <example>1</example>
    public required int UncoveredFiles { get; set; }

    /// <summary>
    /// Those with a wrap that no verification has checked: the wrap was stored in the second of `verifiedOn` or later, or
    /// the current key was never verified.
    /// </summary>
    /// <example>2</example>
    public required int UncheckedFiles { get; set; }

    /// <summary>
    /// Those of `uncoveredFiles` that still have a wrap for the former recovery key. 0 while no such wrap is stored.
    /// </summary>
    /// <example>0</example>
    public required int FormerKeyFiles { get; set; }
}

/// <summary>
/// A member the organization added to a private room.
/// </summary>
public class RecoveryRoomMemberDto
{
    /// <summary>
    /// The room.
    /// </summary>
    /// <example>1234</example>
    public required int RoomId { get; set; }

    /// <summary>
    /// The user who was added.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public required Guid UserId { get; set; }

    /// <summary>
    /// The role the user has in the room now.
    /// </summary>
    /// <example>9</example>
    public required FileShare Access { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryRoomMemberDtoMapper
{
    [MapProperty([nameof(AddRecoveryRoomMemberRequestDto.Member), nameof(AddRecoveryRoomMemberRequest.UserId)], [nameof(RecoveryRoomMemberDto.UserId)])]
    [MapProperty([nameof(AddRecoveryRoomMemberRequestDto.Member), nameof(AddRecoveryRoomMemberRequest.Access)], [nameof(RecoveryRoomMemberDto.Access)])]
    public static partial RecoveryRoomMemberDto Map(this AddRecoveryRoomMemberRequestDto source);
}

/// <summary>
/// The owner a recovery administrator assigned to a private room.
/// </summary>
public class RecoveryRoomOwnerDto
{
    /// <summary>
    /// The room.
    /// </summary>
    /// <example>1234</example>
    public required int RoomId { get; set; }

    /// <summary>
    /// The account that owns the room now.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public required Guid OwnerId { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryRoomOwnerDtoMapper
{
    [MapProperty([nameof(SetRecoveryRoomOwnerRequestDto.Owner), nameof(SetRecoveryRoomOwnerRequest.UserId)], [nameof(RecoveryRoomOwnerDto.OwnerId)])]
    public static partial RecoveryRoomOwnerDto Map(this SetRecoveryRoomOwnerRequestDto source);
}

/// <summary>
/// One page of the wraps for the recovery key of the files of a private room.
/// </summary>
public class RecoveryKeyRoomWrapsDto
{
    /// <summary>
    /// The wraps of the page, in ascending order of `fileId`. Empty when no wrap is left after `afterFileId`.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "fileId": 12345,
    /// "privateKeyEnc": "SFBLRQMB...",
    /// "makerId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5"
    /// }
    /// ]
    /// </example>
    public required List<RecoveryKeyRoomWrapDto> Wraps { get; set; }

    /// <summary>
    /// True when a greater file id is left: ask for the next page with `afterFileId` set to the last `fileId` of this one.
    /// </summary>
    /// <example>false</example>
    public required bool HasMore { get; set; }
}

/// <summary>
/// The wrap for the recovery key of one file and the user who made it.
/// </summary>
public class RecoveryKeyRoomWrapDto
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

    /// <summary>
    /// The user whose app made the wrap, as written inside it.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public required Guid MakerId { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryKeyRoomWrapsDtoMapper
{
    public static partial RecoveryKeyRoomWrapsDto Map(this RecoveryKeyRoomWrapsPage source);
}

/// <summary>
/// The first bytes of the stored content of one encrypted file.
/// </summary>
public class RecoveryKeyFileHeaderDto
{
    /// <summary>
    /// The file.
    /// </summary>
    /// <example>12345</example>
    public required int FileId { get; set; }

    /// <summary>
    /// The first 4096 bytes of the stored, encrypted content in base64, or the whole content of a shorter file.
    /// </summary>
    /// <example>RFNFMwEAAAA...</example>
    public required string Header { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryKeyFileHeaderDtoMapper
{
    public static partial RecoveryKeyFileHeaderDto Map(this RecoveryKeyFileHeader source);
}

/// <summary>
/// The files that lost their wrap for the recovery key.
/// </summary>
public class RecoveryKeyWrapsDeletedDto
{
    /// <summary>
    /// The files whose wrap was deleted. Empty when none of the named files had one.
    /// </summary>
    /// <example>[12345]</example>
    public required List<int> FileIds { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class RecoveryKeyWrapsDeletedDtoMapper
{
    [MapPropertyFromSource(nameof(RecoveryKeyWrapsDeletedDto.FileIds))]
    public static partial RecoveryKeyWrapsDeletedDto Map(this List<int> source);
}

/// <summary>
/// The recovery key whose wraps were verified, and when the verification began.
/// </summary>
public class RecoveryKeyVerifiedDto
{
    /// <summary>
    /// The id of the recovery key.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public required Guid Id { get; set; }

    /// <summary>
    /// When the verification began. A later time of another verification that was stored before is returned instead.
    /// </summary>
    /// <example>2026-12-18T10:15:00.0000000+03:00</example>
    public required ApiDateTime VerifiedOn { get; set; }
}

/// <summary>
/// The recovery key whose recovery phrase was confirmed, and when.
/// </summary>
public class RecoveryKeyPhraseConfirmedDto
{
    /// <summary>
    /// The id of the recovery key.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public required Guid Id { get; set; }

    /// <summary>
    /// When the confirmation was recorded.
    /// </summary>
    /// <example>2026-12-18T10:15:00.0000000+03:00</example>
    public required ApiDateTime PhraseConfirmedOn { get; set; }
}

/// <summary>
/// One page of the users who hold file keys issued with a former recovery key.
/// </summary>
public class FormerRecoveryKeyUsersDto
{
    /// <summary>
    /// The users of the page, in ascending order of `userId`. Empty when nobody is left after `afterUserId`.
    /// </summary>
    /// <example type="array">[{"userId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5", "files": 3}]</example>
    public required List<FormerRecoveryKeyUserDto> Users { get; set; }

    /// <summary>
    /// True when more users follow: ask for the next page with `afterUserId` set to the last `userId` of this one.
    /// </summary>
    /// <example>false</example>
    public required bool HasMore { get; set; }
}

/// <summary>
/// A user who holds file keys issued with a former recovery key.
/// </summary>
public class FormerRecoveryKeyUserDto
{
    /// <summary>
    /// The account.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public required Guid UserId { get; set; }

    /// <summary>
    /// The files whose key the user got with a former recovery key.
    /// </summary>
    /// <example>3</example>
    public required int Files { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class FormerRecoveryKeyUsersDtoMapper
{
    public static partial FormerRecoveryKeyUsersDto Map(this IssuedKeysHoldersPage source);
}
