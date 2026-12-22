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

namespace ASC.Files.Tests.Tests._03_Rooms.FormFilling;

/// <summary>
/// The Forms section together with a room type filter: the area and the filter are both conditions of one
/// listing, so a room has to meet the two.
/// </summary>
[Trait("Category", "Rooms")]
public class FormFillingRoomSectionTypeFilterTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task FilteringFormsSectionByAnotherRoomType_ReturnsNoFormRoom()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var formRoom = await CreateFillingFormsRoom("Form Room " + Guid.NewGuid().ToString()[..8]);
        var customRoom = await CreateCustomRoom("Custom Room " + Guid.NewGuid().ToString()[..8]);

        // Act
        var forms = (await _roomsApi.GetRoomsFolderAsync(
            type: [RoomType.CustomRoom],
            searchArea: SearchArea.Forms,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        forms.Folders.Should().NotContain(r => r.Title == formRoom.Title, "the form room is not of the type asked for");
        forms.Folders.Should().NotContain(r => r.Title == customRoom.Title, "the custom room does not belong to the Forms section");
    }

    [Fact]
    public async Task FilteringFormsSectionByFormRoomType_ReturnsTheFormRoom()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var formRoom = await CreateFillingFormsRoom("Form Room " + Guid.NewGuid().ToString()[..8]);
        var customRoom = await CreateCustomRoom("Custom Room " + Guid.NewGuid().ToString()[..8]);

        // Act
        var forms = (await _roomsApi.GetRoomsFolderAsync(
            type: [RoomType.FillingFormsRoom],
            searchArea: SearchArea.Forms,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        forms.Folders.Should().Contain(r => r.Title == formRoom.Title);
        forms.Folders.Should().NotContain(r => r.Title == customRoom.Title);
    }
}
