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
/// How a folder is to be deleted.
/// </summary>
public class DeleteFolderRequest
{
    /// <summary>
    /// Whether `GET api/2.0/files/fileops` still reports the finished deletion: `true` stops reporting it when it
    /// ends, so its result cannot be read; `false` keeps it readable by its `id` for the limited time that call
    /// describes.
    /// </summary>
    /// <example>false</example>
    public bool DeleteAfter { get; set; }

    /// <summary>
    /// Where the folder goes. With `false`, it moves to the trash, from where it can be restored. With `true`, it is
    /// deleted for good. A folder in the trash or in a connected storage is deleted for good either way. The root
    /// folder of a connected storage, or a room in it, is only disconnected. A room needs `true`.
    /// </summary>
    /// <example>false</example>
    public bool Immediately { get; set; }
}

/// <summary>
/// The request that deletes one folder.
/// </summary>
public class DeleteFolderRequestDto<T>
{
    /// <summary>
    /// The folder to delete, together with everything it holds.
    /// </summary>
    /// <example>10</example>
    [FromRoute(Name = "folderId")]
    public required T FolderId { get; set; }

    /// <summary>
    /// How the deletion is to be carried out.
    /// </summary>
    /// <example>{"deleteAfter": false, "immediately": false}</example>
    [FromBody]
    public required DeleteFolderRequest Delete { get; set; }
}