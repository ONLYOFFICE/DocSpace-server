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

namespace ASC.Files.Tests.Tests._02_Folders.Read;

/// <summary>
/// What <c>GET files/folder/{folderId}</c> and <c>GET files/rooms/{id}</c> say about the marks of the one folder they
/// return: the tags of a room are the same for everybody, while the pin and the favorite mark belong to the calling
/// account only. One read answers all of them, so each case holds a mark of the caller next to one of somebody else.
/// </summary>
[Trait("Category", "Folders")]
public class FolderInfoMarksTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Room_PinnedAndTaggedByTheOwner_ShowsTheTagsToEverybodyAndThePinToTheOwnerOnly(bool asRoom)
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest Room Info Marks");
        await _roomsApi.AddRoomTagsAsync(room.Id, new BatchTagsRequestDto(["AutotestInfoTagA", "AutotestInfoTagB"]), TestContext.Current.CancellationToken);
        await _roomsApi.PinRoomAsync(room.Id, TestContext.Current.CancellationToken);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        var forOwner = await Info(room.Id, asRoom);

        await _filesClient.Authenticate(member);
        var forMember = await Info(room.Id, asRoom);

        // Assert
        forOwner.Tags.Should().BeEquivalentTo("AutotestInfoTagA", "AutotestInfoTagB");
        forMember.Tags.Should().BeEquivalentTo("AutotestInfoTagA", "AutotestInfoTagB");
        forOwner.Pinned.Should().BeTrue();
        forMember.Pinned.Should().BeFalse();
    }

    [Fact]
    public async Task Folder_FavoriteOfTheOwner_IsMarkedForTheOwnerOnly()
    {
        // Arrange
        var room = await CreateCustomRoom("Autotest Room Info Favorite");
        var folder = await CreateFolder("Autotest Folder Info Favorite", room.Id);
        await _filesOperationsApi.AddFavoritesAsync(new BaseBatchRequestDto { FolderIds = [new BaseBatchRequestDtoAllOfFolderIds(folder.Id)] }, TestContext.Current.CancellationToken);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // Act
        var ownerMark = (await Info(folder.Id, asRoom: false)).IsFavorite;

        await _filesClient.Authenticate(member);
        var memberMark = (await Info(folder.Id, asRoom: false)).IsFavorite;

        // Assert
        ownerMark.Should().BeTrue();
        memberMark.Should().NotBe(true);
    }

    private async Task<FolderDto> Info(int folderId, bool asRoom)
    {
        return asRoom
            ? (await _roomsApi.GetRoomInfoAsync(folderId, TestContext.Current.CancellationToken)).Response
            : (await _foldersApi.GetFolderInfoAsync(folderId, TestContext.Current.CancellationToken)).Response;
    }
}
