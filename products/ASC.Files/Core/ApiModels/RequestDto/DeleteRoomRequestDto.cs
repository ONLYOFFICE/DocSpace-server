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

namespace ASC.Files.Core.ApiModels.RequestDto;

/// <summary>
/// The body of a room deletion request.
/// </summary>
public class DeleteRoomRequest
{
    /// <summary>
    /// Whether the portal may delete the record of the finished job as soon as the work is done: `false` keeps it
    /// readable by its `id` through `GET api/2.0/files/fileops` for the limited time that call describes. The deletion
    /// of an AI agent reads this field; `DELETE api/2.0/files/rooms/{id}` ignores it and keeps the record. The
    /// deletion itself is the same either way.
    /// </summary>
    /// <example>false</example>
    public bool DeleteAfter { get; set; }
}

/// <summary>
/// The request parameters for deleting a room.
/// </summary>
public class DeleteRoomRequestDto<T>
{
    /// <summary>
    /// The room to delete, named by the identifier that `GET api/2.0/files/rooms` reports for it.
    /// </summary>
    /// <example>10</example>
    [FromRoute(Name = "id")]
    public required T Id { get; set; }

    /// <summary>
    /// The body of the request. It is required even though the deletion does not depend on what it holds.
    /// </summary>
    [FromBody]
    public required DeleteRoomRequest DeleteRoom { get; set; }
}