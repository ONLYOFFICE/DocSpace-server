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

namespace ASC.Files.Tests.Tests._03_Rooms.Listing;

/// <summary>
/// What a room of a GET /files/rooms listing takes from the section it lies in: the root of the section, no external
/// link above it and no order of its own. A link on the room itself is still reported on the room.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomsFolderSectionPartsTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private async Task<List<FolderDto>> ListAsync(SearchArea? searchArea = null)
    {
        var content = (await _roomsApi.GetRoomsFolderAsync(searchArea: searchArea, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return content.Folders.OfType<FolderDto>().ToList();
    }

    [Fact]
    public async Task GetRoomsFolder_ActiveRooms_CarryTheRoomsRootNoLinkAboveAndNoOrder()
    {
        await _filesClient.Authenticate(Owner);
        var custom = await CreateCustomRoom("Section Parts Custom");
        var indexed = (await _roomsApi.CreateRoomAsync(
            new CreateRoomRequestDto("Section Parts Indexed", indexing: true, roomType: RoomType.VirtualDataRoom),
            TestContext.Current.CancellationToken)).Response;

        var rooms = await ListAsync();

        rooms.Select(r => r.Id).Should().BeEquivalentTo([custom.Id, indexed.Id]);
        rooms.Should().AllSatisfy(room =>
        {
            room.RootFolderType.Should().Be(FolderType.VirtualRooms);
            room.ParentShared.Should().BeFalse();
            room.Order.Should().BeNullOrEmpty();
        });
    }

    [Fact]
    public async Task GetRoomsFolder_PublicRoom_ReportsItsOwnLinkAndNoneAbove()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Section Parts Public");
        var custom = await CreateCustomRoom("Section Parts Without Link");

        var rooms = await ListAsync();

        var listedPublic = rooms.Single(r => r.Id == room.Id);
        listedPublic.Shared.Should().BeTrue();
        listedPublic.ParentShared.Should().BeFalse();
        var listedCustom = rooms.Single(r => r.Id == custom.Id);
        listedCustom.Shared.Should().BeFalse();
        listedCustom.ParentShared.Should().BeFalse();
    }

    [Fact]
    public async Task GetRoomsFolder_ArchivedRoom_CarriesTheArchiveRoot()
    {
        await _filesClient.Authenticate(Owner);
        var archived = await CreateCustomRoom("Section Parts Archived");
        var active = await CreateCustomRoom("Section Parts Active");
        await ArchiveRoom(archived.Id);

        var archive = await ListAsync(SearchArea.Archive);
        var rooms = await ListAsync();

        var listedArchived = archive.Should().ContainSingle().Subject;
        listedArchived.Id.Should().Be(archived.Id);
        listedArchived.RootFolderType.Should().Be(FolderType.Archive);
        listedArchived.ParentShared.Should().BeFalse();
        var listedActive = rooms.Should().ContainSingle().Subject;
        listedActive.Id.Should().Be(active.Id);
        listedActive.RootFolderType.Should().Be(FolderType.VirtualRooms);
    }

    [Fact]
    public async Task GetRoomsFolder_AsAMemberOfOneRoom_CarriesTheRoomsRootNoLinkAboveAndNoOrder()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Section Parts Member Room");
        await CreateCustomRoom("Section Parts Other Room");
        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        var rooms = await ListAsync();

        var listed = rooms.Should().ContainSingle().Subject;
        listed.Id.Should().Be(room.Id);
        listed.RootFolderType.Should().Be(FolderType.VirtualRooms);
        listed.ParentShared.Should().BeFalse();
        listed.Order.Should().BeNullOrEmpty();
    }
}
