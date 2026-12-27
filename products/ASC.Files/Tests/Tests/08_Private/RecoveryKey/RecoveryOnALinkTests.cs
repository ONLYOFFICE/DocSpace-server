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

namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// The recovery routes decide whether the user reads the room by an access of the user's own: an external link the request
/// comes on opens the room for no user of these routes, the recovery administrator who sent it included, and neither does
/// a link the user opened earlier.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryOnALinkTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheRoomsOfAUser_LeaveOutARoomTheLinkOpens(bool ofTheCaller)
    {
        var (scene, _, userId, link) = await RoomOnALink(ofTheCaller);

        await OnLink(link, async () =>
        {
            await AssertTheLinkOpensTheRoom(scene.RoomId);

            var (status, rooms) = await RecoveryRooms(userId);
            status.Should().Be(200);
            rooms.Should().BeEmpty();

            (await RecoveryRooms(scene.Member.Id)).Rooms.Select(r => r.RoomId).Should().Equal(scene.RoomId);
        });
    }

    [Theory]
    [InlineData("files", false)]
    [InlineData("files", true)]
    [InlineData("wraps", false)]
    [InlineData("wraps", true)]
    [InlineData("access", false)]
    [InlineData("access", true)]
    public async Task ARoomTheLinkOpens_Is403ForAUserWithoutAccess(string route, bool ofTheCaller)
    {
        var (scene, fileId, userId, link) = await RoomOnALink(ofTheCaller);
        var publicKeyId = Guid.NewGuid();

        await OnLink(link, async () =>
        {
            await AssertTheLinkOpensTheRoom(scene.RoomId);

            (await StatusOf(userId, publicKeyId)).Should().Be(403);
            (await StatusOf(scene.Member.Id, scene.MemberKeyId)).Should().Be(200);
        });

        (await StoredKeys(fileId, userId)).Should().BeEmpty();

        async Task<int> StatusOf(Guid id, Guid keyId) => route switch
        {
            "files" => (await RecoveryFiles(id, scene.RoomId)).Status,
            "wraps" => (await RecoveryWraps(id, scene.RoomId, fileId)).Status,
            _ => (await RecoveryWrite(id, scene.RoomId, (fileId, keyId, "restored"))).Status
        };
    }

    /// <summary>The session of the link is on the requests of the portal owner, who opened it in the same browser.</summary>
    [Fact]
    public async Task ALinkTheUserOpenedEarlier_IsNoAccessOfTheirOwn()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var visitor = await InviteWithKeys(EmployeeType.User);
        var link = await OpenedRoomLink(scene, openedBy: visitor);
        await _filesClient.Authenticate(visitor);
        await OnLink(link, () => AssertTheLinkOpensTheRoom(scene.RoomId));
        (await Scalar($"SELECT COUNT(*) FROM files_tag WHERE tenant_id = {TenantId} AND owner = '{visitor.Id}' AND flag = {(int)TagType.RecentByLink};"))
            .Should().Be("1", "the portal remembers the link the user opened (control)");

        await _filesClient.Authenticate(Owner);
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", link.Cookies);
        try
        {
            var (status, rooms) = await RecoveryRooms(visitor.Id);
            status.Should().Be(200);
            rooms.Should().BeEmpty();
            (await RecoveryFiles(visitor.Id, scene.RoomId)).Status.Should().Be(403);
            (await RecoveryWraps(visitor.Id, scene.RoomId, fileId)).Status.Should().Be(403);
            (await RecoveryWrite(visitor.Id, scene.RoomId, (fileId, Guid.Empty, "restored"))).Status.Should().Be(403);
        }
        finally
        {
            TakeOffLink();
        }

        (await StoredKeys(fileId, visitor.Id)).Should().BeEmpty();
        (await RecoveryRooms(scene.Member.Id)).Rooms.Select(r => r.RoomId).Should().Equal(scene.RoomId);
    }

    /// <summary>
    /// A room with a file to recover and a link the portal owner, no member of it, has opened; the user is a stranger to the
    /// room or the portal owner. The client is left on the portal owner.
    /// </summary>
    private async Task<(RecoveryScene Scene, int FileId, Guid UserId, LinkSession Link)> RoomOnALink(bool ofTheCaller)
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var userId = ofTheCaller ? Owner.Id : (await InviteWithKeys(EmployeeType.User)).Id;
        var link = await OpenedRoomLink(scene);

        return (scene, fileId, userId, link);
    }

    private async Task AssertTheLinkOpensTheRoom(int roomId) =>
        (await _roomsApi.GetRoomInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response.Id.Should().Be(roomId);
}
