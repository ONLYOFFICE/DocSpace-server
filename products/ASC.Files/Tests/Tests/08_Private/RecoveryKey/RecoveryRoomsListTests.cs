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
/// <c>GET privacyroom/recoveryKey/rooms</c> lists every private room of the portal, archived ones and ones without files
/// included, in ascending order of the room id after <c>afterRoomId</c>, with the owner's account state and the files
/// without a wrap. A recovery administrator outside a room reads its title there and nothing else of it.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryRoomsListTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task EveryPrivateRoom_IsListedWithItsCounts_ArchivedAndEmptyOnesIncluded()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var (withFiles, withFilesTitle, _) = await OwnerRoomWithFiles(keyId, files: 3, covered: 1);
        var (empty, _, _) = await OwnerRoomWithFiles(keyId, files: 0, covered: 0);
        var (archived, _, _) = await OwnerRoomWithFiles(keyId, files: 1, covered: 1);
        await ArchiveRoomAndWait(archived);
        await CreateCustomRoom("Autotest plain room");

        var (status, answer) = await RecoveryRoute("rooms");

        status.Should().Be(200);
        answer.GetProperty("total").GetInt32().Should().Be(3);
        answer.GetProperty("hasMore").GetBoolean().Should().BeFalse();
        var rooms = answer.GetProperty("rooms").EnumerateArray().ToList();
        rooms.Select(r => r.GetProperty("roomId").GetInt32()).Should().Equal(new[] { withFiles, empty, archived }.Order());
        var first = rooms.Single(r => r.GetProperty("roomId").GetInt32() == withFiles);
        first.GetProperty("title").GetString().Should().Be(withFilesTitle);
        first.GetProperty("ownerId").GetGuid().Should().Be(Owner.Id);
        first.GetProperty("ownerDisabled").GetBoolean().Should().BeFalse();
        first.GetProperty("ownerRemoved").GetBoolean().Should().BeFalse();
        first.GetProperty("archived").GetBoolean().Should().BeFalse();
        first.GetProperty("totalFiles").GetInt32().Should().Be(3);
        first.GetProperty("uncoveredFiles").GetInt32().Should().Be(2);
        var last = rooms.Single(r => r.GetProperty("roomId").GetInt32() == archived);
        last.GetProperty("archived").GetBoolean().Should().BeTrue();
        last.GetProperty("uncoveredFiles").GetInt32().Should().Be(0);
        rooms.Single(r => r.GetProperty("roomId").GetInt32() == empty).GetProperty("totalFiles").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task APage_EndsAtCount_AndTheNextStartsAfterItsLastRoom()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add((await OwnerRoomWithFiles(keyId, files: 0, covered: 0)).RoomId);
        }

        var (_, first) = await RecoveryRoute("rooms?count=2");
        var firstIds = RoomIds(first);
        var (_, second) = await RecoveryRoute($"rooms?count=2&afterRoomId={firstIds[^1]}");

        firstIds.Should().Equal(ids.Order().Take(2));
        first.GetProperty("hasMore").GetBoolean().Should().BeTrue();
        RoomIds(second).Should().Equal(ids.Max());
        second.GetProperty("hasMore").GetBoolean().Should().BeFalse();
        first.GetProperty("total").GetInt32().Should().Be(3);
        second.GetProperty("total").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task EachPage_NamesTheTimeOfTheServerBeforeItWasRead()
    {
        await CreateRecoveryKeyAsOwner();
        var before = DateTimeOffset.UtcNow;

        var first = DateTimeOffset.Parse(await ReadOn(), CultureInfo.InvariantCulture);
        var second = DateTimeOffset.Parse(await ReadOn(), CultureInfo.InvariantCulture);

        // The services run on the machine of the test, so the clocks are one.
        first.Should().BeOnOrAfter(before);
        second.Should().BeOnOrAfter(first).And.BeOnOrBefore(DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task TheStateOfTheOwnersAccount_IsReported()
    {
        var disabled = await RecoveryRoomOfAnother();
        var removed = await RecoveryRoomOfAnother(withRecoveryKey: false);
        var disabledOwner = await InviteContact(EmployeeType.RoomAdmin);
        await TerminateUser(disabledOwner);
        // The API refuses to disable or remove the owner of a private room, so both owners are written to the rooms.
        await ExecuteSql($"UPDATE files_folder SET create_by = '{disabledOwner.Id}' WHERE id = {disabled.RoomId};");
        await ExecuteSql($"UPDATE files_folder SET create_by = '{Guid.NewGuid()}' WHERE id = {removed.RoomId};");

        await _filesClient.Authenticate(Owner);
        var rooms = (await RecoveryRoute("rooms")).Answer.GetProperty("rooms").EnumerateArray().ToList();

        var ofDisabled = rooms.Single(r => r.GetProperty("roomId").GetInt32() == disabled.RoomId);
        ofDisabled.GetProperty("ownerId").GetGuid().Should().Be(disabledOwner.Id);
        ofDisabled.GetProperty("ownerDisabled").GetBoolean().Should().BeTrue();
        ofDisabled.GetProperty("ownerRemoved").GetBoolean().Should().BeFalse();
        var ofRemoved = rooms.Single(r => r.GetProperty("roomId").GetInt32() == removed.RoomId);
        ofRemoved.GetProperty("ownerDisabled").GetBoolean().Should().BeFalse();
        ofRemoved.GetProperty("ownerRemoved").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task AnAdministratorOutsideTheRooms_ReadsTheirTitles_AndNothingElseOfThem()
    {
        var scene = await RecoveryRoomOfAnother();
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        await _filesClient.Authenticate(admin);
        var room = (await RecoveryRoute("rooms")).Answer.GetProperty("rooms").EnumerateArray().Should().ContainSingle().Subject;

        room.GetProperty("roomId").GetInt32().Should().Be(scene.RoomId);
        room.GetProperty("title").GetString().Should().Be(scene.Title);
        var listed = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.PrivateRooms, cancellationToken: TestContext.Current.CancellationToken)).Response;
        listed.Folders.Select(f => f.Title).Should().NotContain(scene.Title);
        var keys = await Assert.ThrowsAsync<ApiException>(() => _privacyRoomApi.GetUserKeysForRoomAsync(scene.RoomId, TestContext.Current.CancellationToken));
        keys.ErrorCode.Should().Be(403);
        (await Missing(scene.RoomId)).Status.Should().Be(403);
    }

    [Fact]
    public async Task FilesThatRestOnTheFormerKeyAlone_AreCountedInEachRoom()
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (partly, _, files) = await OwnerRoomWithFiles(former, files: 3, covered: 2);
        var (covered, _, _) = await OwnerRoomWithFiles(former, files: 1, covered: 1);
        var (empty, _, _) = await OwnerRoomWithFiles(former, files: 0, covered: 0);
        async Task<List<(int, int, int)>> Rooms() => [.. (await RecoveryRoute("rooms")).Answer.GetProperty("rooms").EnumerateArray()
            .Select(r => (r.GetProperty("roomId").GetInt32(), r.GetProperty("uncoveredFiles").GetInt32(), r.GetProperty("formerKeyFiles").GetInt32()))];
        (await Rooms()).Should().Equal((partly, 1, 0), (covered, 0, 0), (empty, 0, 0));

        var current = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();
        (await WriteFileKeys(files[0], (current, Wrap(Owner.Id)))).Status.Should().Be(200);

        (await Rooms()).Should().Equal((partly, 2, 1), (covered, 1, 1), (empty, 0, 0));
    }

    private static List<int> RoomIds(JsonElement answer) =>
        [.. answer.GetProperty("rooms").EnumerateArray().Select(r => r.GetProperty("roomId").GetInt32())];
}
