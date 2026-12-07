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

namespace ASC.Files.Tests.Tests._01_Files.FormFilling.FillForm;

/// <summary>
/// <c>GET /api/2.0/docs/formFields/{fileId}</c>: what is refused before the document builder reads the form. A listing
/// that reaches the builder cannot succeed on this host, so the fields themselves, <c>mine</c> and <c>canFill</c> are
/// covered by the unit tests of <c>DocumentBuilderFormFiller</c> only.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "FillForm")]
public class FormFieldsTests(AspireAppFixture fixture) : FillFormTestBase(fixture)
{
    [Fact]
    public async Task GetFormFields_Anonymous_Returns401()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FormFields Anonymous.pdf", Owner);
        await _filesClient.Authenticate(null);

        // Act
        using var response = await GetFormFieldsAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 401);
    }

    [Fact]
    public async Task GetFormFields_UnknownFile_Returns404()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);

        // Act
        using var response = await GetFormFieldsAsync(int.MaxValue);

        // Assert
        await AssertRefusedAsync(response, 404);
    }

    [Fact]
    public async Task GetFormFields_NotAPdf_Returns400()
    {
        // Arrange
        var file = await CreateFileInMy("Autotest FormFields Text.docx", Owner);

        // Act
        using var response = await GetFormFieldsAsync(file.Id);

        // Assert
        await AssertRefusedAsync(response, 400);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetFormFields_FileTheCallerCannotRead_Returns403(bool mine)
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FormFields Foreign.pdf", Owner);
        var user = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await GetFormFieldsAsync(form.Id, mine);

        // Assert
        await AssertRefusedAsync(response, 403);
    }

    [Fact]
    public async Task GetFormFields_FormOfAFillingRoomTheCallerIsNotIn_Returns403()
    {
        // Arrange
        var (_, form, _) = await CreateStartedFillingRoomAsync();
        var outsider = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(outsider);

        // Act
        using var response = await GetFormFieldsAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403);
    }
}
