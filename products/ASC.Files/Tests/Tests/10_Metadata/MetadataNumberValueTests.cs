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

namespace ASC.Files.Tests.Tests._10_Metadata;

/// <summary>
/// Covers the boundaries of a number field value on a file and on a folder: the whole numbers within +-(2^53-1),
/// the clearing one, and what lies beyond the range or in another member.
/// </summary>
[Trait("Category", "Metadata")]
public class MetadataNumberValueTests(AspireAppFixture fixture, SharedPortal shared) : MetadataFieldTypeTestBase(fixture), IClassFixture<SharedPortal>
{
    protected override SharedPortal Shared => shared;

    public static TheoryData<MetadataEntryKind, long?> Accepted => MetadataKindData.Both<long?>(
        0, -7, MetadataService.MaxNumberValue, -MetadataService.MaxNumberValue, null);

    public static TheoryData<MetadataEntryKind, string> Refused => MetadataKindData.Both("maximum + 1", "minimum - 1", "string member", "option member");

    [Theory]
    [MemberData(nameof(Accepted))]
    public async Task SetValue_Accepted_IsStored(MetadataEntryKind kind, long? value)
    {
        var a = await ArrangeAsync(kind, NumberField);

        await a.SetAsync(new MetadataValueRequest(a.FieldId(NumberField), numberValue: value));

        if (value is null)
        {
            await a.AssertClearedAsync(NumberField);
        }
        else
        {
            (await a.ValueAsync(NumberField))!.NumberValue.Should().Be(value);
        }

        await a.AssertSiblingKeptAsync();
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task SetValue_Refused_ReturnsBadRequestAndKeepsTheValue(MetadataEntryKind kind, string scenario)
    {
        var a = await ArrangeAsync(kind, NumberField);
        var fieldId = a.FieldId(NumberField);

        var request = scenario switch
        {
            "maximum + 1" => new MetadataValueRequest(fieldId, numberValue: MetadataService.MaxNumberValue + 1),
            "minimum - 1" => new MetadataValueRequest(fieldId, numberValue: -MetadataService.MaxNumberValue - 1),
            "string member" => new MetadataValueRequest(fieldId, stringValue: "x"),
            _ => new MetadataValueRequest(fieldId, optionIds: [a.Options(SingleChoiceField)[0]])
        };

        (await a.TrySetAsync(request)).Should().Be(400, scenario);

        await a.AssertSeedKeptAsync(NumberField);
        await a.AssertSiblingKeptAsync();
    }
}
