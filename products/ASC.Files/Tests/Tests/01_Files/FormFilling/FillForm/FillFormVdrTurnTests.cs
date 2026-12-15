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
/// <c>POST /api/2.0/docs/fillForm</c> on a form of a virtual data room with roles: only the role whose turn it is fills
/// it, and not while its filling is stopped. <c>FileSecurity</c> gives the right to fill such a form only to that role
/// while the filling runs, so these refusals come from the right ("Access denied"); the fill's own check of the turn
/// runs again before the save, for a turn that moved during the build, and is covered by the unit tests of
/// <c>FormRoleQueue.Decide</c>.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "FillForm")]
public class FillFormVdrTurnTests(AspireAppFixture fixture) : FillFormTestBase(fixture)
{
    [Fact]
    public async Task FillForm_RoleWhoseTurnItIs_IsQueued()
    {
        // Arrange
        var (room, form, first, second) = await CreateVdrFormAsync();
        await AssignRolesAsync(room.Id, form.Id, first, second);
        await _filesClient.Authenticate(first);

        // Act
        using var response = await FillFormAsync(form.Id, submit: true);

        // Assert
        await AssertQueuedAsync(response);
    }

    [Fact]
    public async Task FillForm_RoleOfALaterStep_Returns403()
    {
        // Arrange
        var (room, form, first, second) = await CreateVdrFormAsync();
        await AssignRolesAsync(room.Id, form.Id, first, second);
        await _filesClient.Authenticate(second);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }

    [Fact]
    public async Task FillForm_MemberWithoutARole_Returns403()
    {
        // Arrange
        var (room, form, first, second) = await CreateVdrFormAsync();
        await AssignRolesAsync(room.Id, form.Id, first);
        await _filesClient.Authenticate(second);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }

    [Fact]
    public async Task FillForm_FillingStopped_Returns403()
    {
        // Arrange
        var (room, form, first, second) = await CreateVdrFormAsync();
        await AssignRolesAsync(room.Id, form.Id, first, second);
        await _filesClient.Authenticate(Owner);
        await StopFormFilling(form.Id);
        await _filesClient.Authenticate(first);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }

    [Fact]
    public async Task FillForm_VdrViewer_Returns403()
    {
        // Arrange
        var (room, form, _, _) = await CreateVdrFormAsync();
        var viewer = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room.Id, viewer, FileShare.Read);
        await _filesClient.Authenticate(viewer);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }
}
