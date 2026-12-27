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

namespace ASC.Web.Files.Classes;

/// <summary>
/// How many encrypted files of the private rooms of the portal have a wrap for the recovery key, over all rooms, and one
/// page of the rooms that still have files without one.
/// </summary>
public class RecoveryKeyCoverage
{
    public required int TotalFiles { get; init; }

    public required int UncoveredFiles { get; init; }

    /// <summary>The files whose wrap was stored in the second the last finished verification began, or later; every wrapped one while there was none.</summary>
    public required int UncheckedFiles { get; init; }

    /// <summary>The files with a wrap for the former key and none for the current one.</summary>
    public required int FormerKeyFiles { get; init; }

    public required List<RecoveryKeyRoomCoverage> Rooms { get; init; }

    /// <summary>When the last finished verification of the current key began, or null while it has none.</summary>
    public DateTime? VerifiedOn { get; init; }
}

/// <summary>The counts of <see cref="RecoveryKeyCoverage"/>, over all private rooms of the portal.</summary>
public record RecoveryKeyCoverageTotals(int TotalFiles, int UncoveredFiles, int UncheckedFiles, int FormerKeyFiles);

/// <summary>The encrypted files of one private room and those of them without a wrap for the recovery key.</summary>
public class RecoveryKeyRoomCoverage
{
    public int RoomId { get; init; }

    public string Title { get; init; }

    public int TotalFiles { get; init; }

    public int UncoveredFiles { get; init; }

    /// <summary>The files whose wrap was stored in the second the last finished verification began, or later; every wrapped one while there was none.</summary>
    public int UncheckedFiles { get; init; }

    /// <summary>The files with a wrap for the former key and none for the current one.</summary>
    public int FormerKeyFiles { get; init; }

    public bool Archived { get; init; }

    public Guid OwnerId { get; init; }

    /// <summary>Whether the account of <see cref="OwnerId"/> no longer exists; not read by the query.</summary>
    public bool OwnerRemoved { get; set; }

    /// <summary>Whether the account of <see cref="OwnerId"/> is disabled; not read by the query.</summary>
    public bool OwnerDisabled { get; set; }
}

/// <summary>
/// One page of the private rooms of the portal, in ascending order of the room id, their number, and the UTC time of the
/// server before they were read.
/// </summary>
public record RecoveryKeyRoomsPage(int Total, bool HasMore, List<RecoveryKeyRoomCoverage> Rooms, DateTime? VerifiedOn, DateTime ReadOn);

/// <summary>A private room, an archived one included, with the files that need recovery for a user, and those of them with a wrap.</summary>
public class RecoveryRoom
{
    public int RoomId { get; init; }

    public string Title { get; init; }

    public int FilesToRecover { get; init; }

    public int RecoverableFiles { get; init; }

    public bool Archived { get; init; }
}

/// <summary>One page of the private rooms of a user with files that need recovery.</summary>
public record RecoveryRoomsPage(List<RecoveryRoom> Rooms);

/// <summary>One page of the ids of the files of a room to recover for a user, and whether more follow.</summary>
public record RecoveryFilesPage(List<int> FileIds, bool HasMore);

/// <summary>An encrypted current file of a room with a wrap, named in a recovery write, and whether it needs recovery.</summary>
public class RecoveryTarget
{
    public int FileId { get; init; }

    public bool NeedsRecovery { get; init; }
}

/// <summary>A user who holds file keys issued with a former recovery key, and the number of such files.</summary>
public class IssuedKeysHolder
{
    public Guid UserId { get; init; }

    public int Files { get; init; }
}

/// <summary>One page of those users, and whether more follow.</summary>
public record IssuedKeysHoldersPage(List<IssuedKeysHolder> Users, bool HasMore);

/// <summary>The portal owner as stored, and the listed users who are recovery administrators now.</summary>
public record RecoveryAdminsList(Guid OwnerId, List<Guid> UserIds);

/// <summary>One file of a recovery write: why its key was not stored, or no error when it was.</summary>
public class RecoveryWritten
{
    public int FileId { get; init; }

    public RecoveryWriteError Error { get; init; }
}

public class RecoveryWriteError
{
    public int StatusCode { get; init; }

    public string Message { get; init; }
}

/// <summary>A wrap for the recovery key of a file of a room, with the id of the user whose app made it.</summary>
public record RecoveryKeyRoomWrap(int FileId, string PrivateKeyEnc, Guid MakerId);

/// <summary>One page of the wraps of a room, and whether more follow.</summary>
public record RecoveryKeyRoomWrapsPage(List<RecoveryKeyRoomWrap> Wraps, bool HasMore);

/// <summary>The first bytes of the stored content of an encrypted file, in base64.</summary>
public record RecoveryKeyFileHeader(int FileId, string Header);

/// <summary>The wrap for the recovery key of one file to recover.</summary>
public class RecoveryWrap
{
    public int FileId { get; init; }

    public string PrivateKeyEnc { get; init; }
}
