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
/// A form in "My documents", a form filling room or a virtual data room, and the values to fill its fields with.
/// </summary>
/// <example>
/// {
///   "fileId": 1234,
///   "fields": { "applicant": "Robert Brown", "start": "2026-10-01", "kind": "Paid", "approved": "true" },
///   "submit": true
/// }
/// </example>
public class FillFormRequestDto
{
    /// <summary>
    /// The id of the form, as reported by a listing of its folder such as `GET api/2.0/files/{folderId}`. In a form
    /// filling room, the form the room offers or the caller's own draft of it in the "In progress" folder.
    /// </summary>
    /// <example>1234</example>
    public required int FileId { get; set; }

    /// <summary>
    /// Values keyed by the key of each field, as the form author set it. Text as it should appear; a date as
    /// `yyyy-MM-dd` or an ISO 8601 date and time, read in the time zone of the document service when it has no offset; a list item or a radio button by its name; a check box as `true` or
    /// `false`; a field made of several parts as one text per part, as many as it has, joined by dots, with no dot
    /// inside a part, or an empty text for none.
    /// </summary>
    /// <example>{"applicant": "Robert Brown", "start": "2026-10-01", "kind": "Paid", "approved": "true"}</example>
    public required Dictionary<string, string> Fields { get; set; }

    /// <summary>
    /// True submits the filled form, as the Submit button of the editor does; false only saves the values.
    /// </summary>
    /// <example>true</example>
    public bool Submit { get; set; }
}
