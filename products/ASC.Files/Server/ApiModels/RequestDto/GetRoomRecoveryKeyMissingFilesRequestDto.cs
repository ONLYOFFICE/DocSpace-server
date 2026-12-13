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
/// The private room and the page of the report of its files without a wrap for the recovery key.
/// </summary>
public class GetRoomRecoveryKeyMissingFilesRequestDto
{
    /// <summary>The most file ids one page of the report holds.</summary>
    public const int MaxCount = 1000;

    /// <summary>
    /// The private room to report on. Take it from the `id` of a room listed by `GET api/2.0/files/rooms`.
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
