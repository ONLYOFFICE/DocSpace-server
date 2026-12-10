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
/// <c>POST /api/2.0/docs/fillForm</c>: the request itself, refused before the fill is queued, and one fill per user.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "FillForm")]
public class FillFormRequestTests(AspireAppFixture fixture) : FillFormTestBase(fixture)
{
    [Fact]
    public async Task FillForm_Anonymous_Returns401()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Anonymous.pdf", Owner);
        await _filesClient.Authenticate(null);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertUnauthorizedAsync(response);
    }

    [Fact]
    public async Task FillForm_UnknownFile_Returns404()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);

        // Act
        using var response = await FillFormAsync(int.MaxValue);

        // Assert
        await AssertRefusedAsync(response, 404, "File not found");
    }

    [Fact]
    public async Task FillForm_NoField_Returns400()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Empty.pdf", Owner);

        // Act
        using var response = await FillFormAsync(form.Id, []);

        // Assert
        await AssertRefusedAsync(response, 400, "Give a value for at least one field (Parameter 'fields')");
    }

    [Fact]
    public async Task FillForm_MoreThan1000Fields_Returns400()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Many.pdf", Owner);
        var fields = Enumerable.Range(0, 1001).ToDictionary(i => "field" + i, _ => "x");

        // Act
        using var response = await FillFormAsync(form.Id, fields);

        // Assert
        await AssertRefusedAsync(response, 400, "At most 1000 fields can be filled at once (Parameter 'fields')");
    }

    [Fact]
    public async Task FillForm_1000Fields_IsQueued()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Thousand.pdf", Owner);
        var fields = Enumerable.Range(0, 1000).ToDictionary(i => "field" + i, _ => "x");

        // Act
        using var response = await FillFormAsync(form.Id, fields);

        // Assert
        await AssertQueuedAsync(response);
    }

    [Fact]
    public async Task FillForm_BlankFieldKey_Returns400()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Blank Key.pdf", Owner);

        // Act
        using var response = await FillFormAsync(form.Id, new Dictionary<string, string> { [" "] = "x" });

        // Assert
        await AssertRefusedAsync(response, 400, "A field key must not be empty (Parameter 'fields')");
    }

    // the first fill is only queued, so the second request meets it still queued or running
    [Fact]
    public async Task FillForm_SecondCallWhileTheFirstIsQueued_Returns403()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Twice.pdf", Owner);
        using var first = await FillFormAsync(form.Id);
        ((int)first.StatusCode).Should().Be(200);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, "A document builder script or form fill of yours is already queued or running; wait until it finishes");

        await WaitLongOperation();
    }
}
