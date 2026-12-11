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
/// The kind of a PDF form field, which decides the value it takes.
/// </summary>
public enum FormFieldType
{
    /// <summary>A kind the portal does not know; a fill cannot set it.</summary>
    [Description("Other")]
    Other = 0,

    /// <summary>A text field: any text, within its `maxLength`.</summary>
    [Description("Text")]
    Text = 1,

    /// <summary>A field made of several parts: the parts joined by dots.</summary>
    [Description("Complex")]
    Complex = 2,

    /// <summary>A check box: `true` or `false`.</summary>
    [Description("Check box")]
    CheckBox = 3,

    /// <summary>A group of radio buttons under one key: one of its `options`.</summary>
    [Description("Radio button")]
    RadioButton = 4,

    /// <summary>A combo box: one of its `options`.</summary>
    [Description("Combo box")]
    ComboBox = 5,

    /// <summary>A drop-down list: one of its `options`.</summary>
    [Description("Drop-down list")]
    DropDown = 6,

    /// <summary>A date: `yyyy-MM-dd` or an ISO 8601 date and time.</summary>
    [Description("Date")]
    Date = 7,

    /// <summary>A picture; a fill cannot set it.</summary>
    [Description("Picture")]
    Picture = 8,

    /// <summary>A signature; a fill cannot set it.</summary>
    [Description("Signature")]
    Signature = 9
}
