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
/// The fields of a PDF form, and whether the caller can fill it now.
/// </summary>
public class FormFieldsDto
{
    /// <summary>
    /// The roles of the form assigned to the caller in a virtual data room, whatever their turn. Empty when the form
    /// has roles and none is the caller's; null when the form is filled without assigned roles, so every field is the
    /// caller's.
    /// </summary>
    /// <example>["Employee"]</example>
    public List<string> YourRoles { get; set; }

    /// <summary>
    /// True when `POST api/2.0/docs/fillForm` without `submit` would accept this form from the caller now; false when it
    /// would refuse it, for example when the caller has no right to fill it, another role has the turn, the filling is
    /// stopped or done, the form is locked or open in the editor, or the form is a PDF from another editor whose roles the
    /// fill cannot tell apart.
    /// </summary>
    /// <example>true</example>
    public required bool CanFill { get; set; }

    /// <summary>
    /// The fields in the order the form lays them out; empty for a PDF without form fields.
    /// </summary>
    /// <example>[{"key": "applicant", "type": 1, "fillable": true, "role": "Employee", "mine": true, "required": true, "tip": "Your full name", "value": null}]</example>
    public required List<FormFieldDto> Fields { get; set; }
}
