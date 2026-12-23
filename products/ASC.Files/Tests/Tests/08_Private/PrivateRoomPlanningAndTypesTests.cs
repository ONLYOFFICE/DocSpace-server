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


namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// What a client reads before it hands a private room over or grants access to it (<c>getRoomMissingFileKeys</c> for
/// people who are not members yet), and the leftovers of a refused creation of a private room of a type that cannot be private.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomPlanningAndTypesTests(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    [Fact]
    public async Task Missing_UserIds_ChecksSomebodyWhoIsNotAMemberOfTheRoom()
    {
        var outsider = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate();

        (await GetMissing(scene.RoomId)).Select(m => m.UserId).Should().NotContain(outsider.Id, "without ids only members are checked");

        // Asked before handing the room to a new owner: the person is checked although they are nobody in the room yet.
        var named = (await GetMissing(scene.RoomId, outsider.Id)).Should().ContainSingle().Subject;

        named.UserId.Should().Be(outsider.Id);
        named.FileIds.Should().Equal(scene.FileId);
    }

    [Fact]
    public async Task Missing_AnIdThatNamesNobodyOnThePortal_IsIgnoredBesideSomebodyWhoReallyMissesAKey()
    {
        var member = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate();

        var answer = await GetMissing(scene.RoomId, Guid.Empty, member.Id);

        var missing = answer.Should().ContainSingle("the unknown id is passed over, the call neither fails nor answers nothing").Subject;
        missing.UserId.Should().Be(member.Id);
        missing.FileIds.Should().Equal(scene.FileId);
    }

    /// <summary>
    /// A refused request must not leave a private room of that type behind. Public and Form filling rooms create an external
    /// link of their own, which a private room cannot have. The creation answered 403 after the room was saved, and the
    /// room stayed (deviation PR7); the type is now checked first and the call answers 400 with nothing created.
    /// </summary>
    [Theory]
    [InlineData(RoomType.PublicRoom)]
    [InlineData(RoomType.FillingFormsRoom)]
    public async Task APrivateRoomOfATypeThatCannotBePrivate_IsRefusedAndLeavesNoRoomBehind(RoomType roomType)
    {
        await _filesClient.Authenticate(Owner);
        await EnsureEncryptionKeys();
        var before = await RoomIds(SearchArea.Any);
        var privateBefore = await RoomIds(SearchArea.PrivateRooms);

        var status = await StatusOf(() => _roomsApi.CreateRoomWithHttpInfoAsync(
            new CreateRoomRequestDto($"Types private {roomType}", roomType: roomType, @private: true), TestContext.Current.CancellationToken));

        status.Should().Be(400);
        (await RoomIds(SearchArea.PrivateRooms)).Should().Equal(privateBefore, "a private room appeared in the private rooms list");
        (await RoomIds(SearchArea.Any)).Should().Equal(before, "a room appeared in the list");
    }

    /// <summary>
    /// The developers confirmed that only a Custom room can be private. Today the call creates a private Editing and a private
    /// virtual data room, so the test fails until the product refuses them. No bug number is known for it yet.
    /// </summary>
    [Theory]
    [Trait("Category", "Bug")]
    [InlineData(RoomType.EditingRoom)]
    [InlineData(RoomType.VirtualDataRoom)]
    public async Task APrivateRoomOfATypeOtherThanCustom_IsRefusedAndLeavesNoRoomBehind(RoomType roomType)
    {
        await _filesClient.Authenticate(Owner);
        await EnsureEncryptionKeys();

        // The control: an ordinary room of this type is created by the same account.
        (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto($"Types ordinary {roomType}", roomType: roomType), TestContext.Current.CancellationToken))
            .Response.RoomType.Should().Be(roomType);

        var before = await RoomIds(SearchArea.Any);
        var privateBefore = await RoomIds(SearchArea.PrivateRooms);

        var status = await StatusOf(() => _roomsApi.CreateRoomWithHttpInfoAsync(
            new CreateRoomRequestDto($"Types private {roomType}", roomType: roomType, @private: true), TestContext.Current.CancellationToken));

        (await RoomIds(SearchArea.PrivateRooms)).Should().Equal(privateBefore, "a private room appeared in the private rooms list");
        (await RoomIds(SearchArea.Any)).Should().Equal(before, "a room appeared in the list");
        status.Should().BeInRange(400, 499);
    }

    private async Task<List<int>> RoomIds(SearchArea area)
    {
        var rooms = (await _roomsApi.GetRoomsFolderAsync(searchArea: area, count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return [.. rooms.Folders.OfType<FolderDto>().Select(f => f.Id).Order()];
    }
}
