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
/// The title a folder is created with or renamed to.
/// </summary>
public class CreateFolderRequest : IValidatableObject
{
    /// <summary>
    /// The title the folder is given. It is trimmed before it is stored and may not be blank or consist of spaces
    /// alone. Tabs, most emoji and the characters `* + : " &lt; &gt; ? | \ /` are replaced with `_`. It need not differ
    /// from the titles of the neighbouring folders.
    /// </summary>
    /// <example>New Folder</example>
    [StringLength(165)]
    public required string Title { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // `required` does not reject "": a blank title is enforced here so that rename gets the
        // same rule create already enforces in the service layer.
        if (string.IsNullOrWhiteSpace(Title))
        {
            yield return new ValidationResult("A folder title cannot be empty or consist of whitespace only.", [nameof(Title)]);
        }
    }
}

/// <summary>
/// The request that creates a folder or gives one a new title.
/// </summary>
public class CreateFolderRequestDto<T>
{
    /// <summary>
    /// The folder the request is addressed to: when a folder is created it is the parent that receives the new
    /// folder, and when a folder is renamed it is the folder that gets the new title.
    /// </summary>
    /// <example>1</example>
    [FromRoute(Name = "folderId")]
    public required T FolderId { get; set; }

    /// <summary>
    /// The title carried by the request body.
    /// </summary>
    /// <example>{"title": "New Folder"}</example>
    [FromBody]
    public required CreateFolderRequest Folder { get; set; }
}