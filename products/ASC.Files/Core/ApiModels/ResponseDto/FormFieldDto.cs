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
/// One field of a PDF form, described the way `POST api/2.0/docs/fillForm` takes its value.
/// </summary>
public class FormFieldDto
{
    /// <summary>
    /// The key the form author gave the field: the key of its value in the `fields` of a fill.
    /// </summary>
    /// <example>applicant</example>
    public required string Key { get; set; }

    /// <summary>
    /// What kind of field it is, which decides what value it takes.
    /// </summary>
    /// <example>1</example>
    public required FormFieldType Type { get; set; }

    /// <summary>
    /// True when a fill can set the field; false for a picture, a signature, a button, a kind the portal does not know,
    /// a field that a PDF from another editor marks read-only, and a field with a blank key.
    /// </summary>
    /// <example>true</example>
    public bool Fillable { get; set; }

    /// <summary>
    /// The role the field belongs to; null for a field of no role and for every field of a PDF without the ONLYOFFICE
    /// form layer.
    /// </summary>
    /// <example>Employee</example>
    public string Role { get; set; }

    /// <summary>
    /// True when the field is the caller's to fill: the form is filled without assigned roles, or the field belongs to
    /// the caller's role whose turn it is. With no turn of the caller's roles, a field of any of them.
    /// </summary>
    /// <example>true</example>
    public bool Mine { get; set; }

    /// <summary>
    /// True when a submission needs a value in the field.
    /// </summary>
    /// <example>true</example>
    public required bool Required { get; set; }

    /// <summary>
    /// The hint the form author wrote for the field, which tells what to enter; null when there is none.
    /// </summary>
    /// <example>Your full name as in your passport</example>
    public string Tip { get; set; }

    /// <summary>
    /// The text an empty field shows; null when there is none.
    /// </summary>
    /// <example>Enter your name</example>
    public string Placeholder { get; set; }

    /// <summary>
    /// The names a list or a group of radio buttons offers, one of which is the value; null for other kinds. A PDF
    /// without the ONLYOFFICE form layer lists every item it stores, which may include the hint an empty list shows.
    /// </summary>
    /// <example>["Paid", "Unpaid"]</example>
    public List<string> Options { get; set; }

    /// <summary>
    /// The display format of a date field, such as `dd.MM.yyyy`; null for other kinds.
    /// </summary>
    /// <example>dd.MM.yyyy</example>
    public string Format { get; set; }

    /// <summary>
    /// The most characters a text field takes; null when it has no limit.
    /// </summary>
    /// <example>50</example>
    public int? MaxLength { get; set; }

    /// <summary>
    /// The number of parts of a field made of several parts, whose value is the parts joined by dots; null for other
    /// kinds.
    /// </summary>
    /// <example>3</example>
    public int? Parts { get; set; }

    /// <summary>
    /// The value the field holds now: text as shown, a date in its display format, `true` or `false` for a check box,
    /// the chosen name for a list or radio buttons. Null when the field is empty, for a picture or a signature, and for
    /// every field when the caller may not copy the file or its room puts a watermark on it.
    /// </summary>
    /// <example>Robert Brown</example>
    public string Value { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class FormFieldDtoMapper
{
    [MapProperty(nameof(FormFieldEntry.Type), nameof(FormFieldDto.Type), Use = nameof(MapType))]
    [MapperIgnoreTarget(nameof(FormFieldDto.Fillable))]
    [MapperIgnoreTarget(nameof(FormFieldDto.Mine))]
    public static partial FormFieldDto Map(this FormFieldEntry source);

    private static FormFieldType MapType(string type) => DocumentBuilderFormFiller.ToFieldType(type);
}
