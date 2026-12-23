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
/// How many encrypted files of the private rooms of the portal have a wrap for the recovery key, and the rooms that
/// still have files without one.
/// </summary>
public class RecoveryKeyCoverageDto
{
    /// <summary>
    /// The encrypted files of all private rooms of the portal, archived rooms included, whatever the page.
    /// </summary>
    /// <example>5120</example>
    public required int TotalFiles { get; set; }

    /// <summary>
    /// Those of them that have no wrap for the recovery key, whatever the page.
    /// </summary>
    /// <example>340</example>
    public required int UncoveredFiles { get; set; }

    /// <summary>
    /// The files of all private rooms with a wrap that no verification has checked, whatever the page: the
    /// wrap was stored in the second of `verifiedOn` or later, or the current key was never verified.
    /// </summary>
    /// <example>12</example>
    public required int UncheckedFiles { get; set; }

    /// <summary>
    /// Those of `uncoveredFiles` that still have a wrap for the former recovery key, whatever the page. 0 while no such
    /// wrap is stored.
    /// </summary>
    /// <example>0</example>
    public required int FormerKeyFiles { get; set; }

    /// <summary>
    /// When the last full verification of the wraps of the current recovery key finished. Absent while it has never
    /// been verified.
    /// </summary>
    /// <example>2026-12-18T10:15:00.0000000+03:00</example>
    public ApiDateTime VerifiedOn { get; set; }

    /// <summary>
    /// The page of rooms that have files without a wrap, in ascending order of `roomId`. A room whose files all have
    /// one is not listed; an empty list on the first page means every file is covered.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "roomId": 7,
    /// "title": "Contracts",
    /// "totalFiles": 900,
    /// "uncoveredFiles": 340,
    /// "uncheckedFiles": 12,
    /// "formerKeyFiles": 0,
    /// "archived": false,
    /// "ownerId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5",
    /// "ownerRemoved": false
    /// }
    /// ]
    /// </example>
    public required List<RecoveryKeyCoverageRoomDto> Rooms { get; set; }
}

/// <summary>
/// A private room that has encrypted files without a wrap for the recovery key.
/// </summary>
public class RecoveryKeyCoverageRoomDto
{
    /// <summary>
    /// The id of the room.
    /// </summary>
    /// <example>7</example>
    public required int RoomId { get; set; }

    /// <summary>
    /// The title of the room.
    /// </summary>
    /// <example>Contracts</example>
    public required string Title { get; set; }

    /// <summary>
    /// The encrypted files of the room, in all its folders.
    /// </summary>
    /// <example>900</example>
    public required int TotalFiles { get; set; }

    /// <summary>
    /// Those of them that have no wrap for the recovery key.
    /// </summary>
    /// <example>340</example>
    public required int UncoveredFiles { get; set; }

    /// <summary>
    /// Those with a wrap that no verification has checked: the wrap was stored in the second of `verifiedOn` or later, or
    /// the current key was never verified.
    /// </summary>
    /// <example>12</example>
    public required int UncheckedFiles { get; set; }

    /// <summary>
    /// Those of `uncoveredFiles` that still have a wrap for the former recovery key. 0 while no such wrap is stored.
    /// </summary>
    /// <example>0</example>
    public required int FormerKeyFiles { get; set; }

    /// <summary>
    /// True when the room is archived.
    /// </summary>
    /// <example>false</example>
    public required bool Archived { get; set; }

    /// <summary>
    /// The account that owns the room.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public required Guid OwnerId { get; set; }

    /// <summary>
    /// True when the owner of the room is a deleted account.
    /// </summary>
    /// <example>false</example>
    public required bool OwnerRemoved { get; set; }
}
