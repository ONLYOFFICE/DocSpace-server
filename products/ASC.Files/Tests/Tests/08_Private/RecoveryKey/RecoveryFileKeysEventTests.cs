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
/// A stored wrap of the recovery key sends <c>s:change-recovery-key-coverage</c> to the portal owner. A route that stores
/// or deletes file keys of a private room sends <c>s:change-room-file-keys</c> with the room id to the room, once per
/// room and call.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryFileKeysEventTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string CoverageEvent = "s:change-recovery-key-coverage";
    private const string RoomEvent = "s:change-room-file-keys";
    private static readonly TimeSpan _noDeliveryWindow = TimeSpan.FromSeconds(2);

    private async Task<PortalSocket> RoomSocket(User user, int roomId)
    {
        var socket = await ConnectSocket(user);
        await socket.SubscribeAsync(true, TestContext.Current.CancellationToken, $"DIR-{roomId}");

        return socket;
    }

    private static Func<JsonElement, bool> OfRoom(int roomId) => payload => payload.GetProperty("id").GetInt32() == roomId;

    [Fact]
    public async Task AStoredWrap_TellsThePortalOwner_AndTheRoom()
    {
        var scene = await RecoveryRoomOfAnother();
        await using var ownerSocket = await ConnectSocket(Owner);
        await using var memberSocket = await RoomSocket(scene.Member, scene.RoomId);

        await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        await ownerSocket.WaitForAsync(CoverageEvent, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await memberSocket.WaitForAsync(RoomEvent, OfRoom(scene.RoomId), cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AnOwnKeyDeleted_TellsAnotherReaderOfTheRoom()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await using var ownerSocket = await RoomSocket(scene.RoomOwner, scene.RoomId);

        await _filesClient.Authenticate(scene.Member);
        using var response = await _filesClient.DeleteAsync($"api/2.0/files/{fileId}/access/own", TestContext.Current.CancellationToken);

        ((int)response.StatusCode).Should().Be(204);
        await ownerSocket.WaitForAsync(RoomEvent, OfRoom(scene.RoomId), cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ABatchOfTwoFilesOfOneRoom_SendsTheEventOnce()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);
        var marker = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);
        await using var memberSocket = await RoomSocket(scene.Member, scene.RoomId);

        await _filesClient.Authenticate(scene.RoomOwner);
        var (status, items) = await WriteBatch(new[] { Item(first, (scene.Member.Id, "member-key")), Item(second, (scene.Member.Id, "member-key")) });

        status.Should().Be(200);
        items.EnumerateArray().Select(ErrorStatus).Should().AllSatisfy(e => e.Should().BeNull());

        // One write of one file after the batch: its event comes after every event of the batch.
        (await WriteFileKeys(marker, (scene.Member.Id, scene.MemberKeyId, "member-key"))).Status.Should().Be(200);
        await memberSocket.WaitForCountAsync(RoomEvent, OfRoom(scene.RoomId), 2, cancellationToken: TestContext.Current.CancellationToken);
        var third = () => memberSocket.WaitForCountAsync(RoomEvent, OfRoom(scene.RoomId), 3, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await third.Should().ThrowAsync<TimeoutException>("the batch announces the room once after both files");
    }

    [Fact]
    public async Task DeletedWraps_TellTheRoom()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await using var memberSocket = await RoomSocket(scene.Member, scene.RoomId);

        await _filesClient.Authenticate(Owner);
        var (status, answer) = await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(Owner.Password), fileId);

        status.Should().Be(200);
        DeletedFiles(answer).Should().Equal(fileId);
        await memberSocket.WaitForAsync(RoomEvent, OfRoom(scene.RoomId), cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WrapsAnAdministratorStores_TellThePortalOwner_AndTheRoom()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        await using var ownerSocket = await ConnectSocket(Owner);
        await using var memberSocket = await RoomSocket(scene.Member, scene.RoomId);

        await _filesClient.Authenticate(Owner);
        (await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(Owner.Id)))).Items.Should().Equal((files[0], null));

        await ownerSocket.WaitForAsync(CoverageEvent, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await memberSocket.WaitForAsync(RoomEvent, OfRoom(scene.RoomId), cancellationToken: TestContext.Current.CancellationToken);
    }
}
