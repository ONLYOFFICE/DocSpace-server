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

namespace ASC.Files.Tests.Tests._01_Files.History;

/// <summary>GET /files/file/{fileId}/edit/history - access control.</summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "Files")]
public class EditHistoryPermissionsTests(
    AspireAppFixture fixture)
    : HistoryTestBase(fixture)
{
    [Fact]
    public async Task GetEditHistory_Owner_CanGetEditHistoryOfTheirFile()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("Autotest Edit History Perm Owner", Owner);

        // Act
        var response = (await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken)).Response;

        // Assert
        response.Should().NotBeNull();
    }

    [Fact]
    public async Task GetEditHistory_DocSpaceAdminWithRoomManagerRole_CanGetEditHistory()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Edit History DocSpaceAdmin Room");

        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await InviteToRoom(room.Id, admin, FileShare.RoomManager);

        var file = await CreateFile("Autotest Edit History DocSpaceAdmin File", room.Id);

        await _filesClient.Authenticate(admin);

        // Act
        var response = (await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken)).Response;

        // Assert
        response.Should().NotBeNull();
    }

    [Fact]
    public async Task GetEditHistory_UserWithEditingRole_CanGetEditHistory()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Edit History User Editing Room");

        var user = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, user, FileShare.Editing);

        var file = await CreateFile("Autotest Edit History Editing File", room.Id);

        await _filesClient.Authenticate(user);

        // Act
        var response = (await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken)).Response;

        // Assert
        response.Should().NotBeNull();
    }

    [Fact]
    public async Task GetEditHistory_UserWithCommentRole_CannotGetEditHistory()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Edit History User Comment Room");

        var user = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, user, FileShare.Comment);

        var file = await CreateFile("Autotest Edit History Comment File", room.Id);

        await _filesClient.Authenticate(user);

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task GetEditHistory_UserWithoutRoomAccess_CannotGetEditHistory()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Edit History No Access Room");

        var user = await InviteMember(EmployeeType.User);

        var file = await CreateFile("Autotest Edit History No Access File", room.Id);

        await _filesClient.Authenticate(user);

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
    }

    /// <summary>
    /// H2: an anonymous caller is answered with 403 instead of 401, because the security failure is
    /// raised as <c>InvalidOperationException</c> inside <c>FileStorageService.GetEditHistoryAsync</c>.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86409")]
    public async Task GetEditHistory_Unauthenticated_Returns401()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("Autotest Edit History Anon", Owner);

        await _filesClient.Authenticate(null);

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(401);
    }

    [Fact]
    public async Task GetEditHistory_Guest_CannotGetEditHistory()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Edit History Guest Room");

        var guest = await InviteMember(EmployeeType.Guest);
        await InviteToRoom(room.Id, guest, FileShare.Read);

        var file = await CreateFile("Autotest Edit History Guest File", room.Id);

        await _filesClient.Authenticate(guest);

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task GetEditHistory_UserWithReadAccess_CannotGetEditHistory()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Edit History User Read Room");

        var user = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, user, FileShare.Read);

        var file = await CreateFile("Autotest Edit History Read File", room.Id);

        await _filesClient.Authenticate(user);

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task GetEditHistory_DocSpaceAdmin_CanGetEditHistoryInOwnRoom()
    {
        // Arrange
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);

        var (_, file) = await CreateRoomWithFile("Autotest Edit History DocSpaceAdmin Own Room", "Autotest Edit History DocSpaceAdmin Own File");

        // Act
        var response = (await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken)).Response;

        // Assert
        response.Should().NotBeNull();
    }

    [Fact]
    public async Task GetEditHistory_RoomAdmin_CanGetEditHistoryInOwnRoom()
    {
        // Arrange
        var roomAdmin = await InviteMember(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(roomAdmin);

        var (_, file) = await CreateRoomWithFile("Autotest Edit History RoomAdmin Own Room", "Autotest Edit History RoomAdmin Own File");

        // Act
        var response = (await _filesApi.GetEditHistoryAsync(file.Id, TestContext.Current.CancellationToken)).Response;

        // Assert
        response.Should().NotBeNull();
    }
}
