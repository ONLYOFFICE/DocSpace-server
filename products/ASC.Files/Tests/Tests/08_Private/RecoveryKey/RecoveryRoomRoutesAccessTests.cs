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
/// <c>GET privacyroom/recoveryKey/rooms</c> serves the portal owner and a listed recovery administrator and answers
/// 403 to anybody else, 404 while the app is off or without an active recovery key, and 400 for a page out of range.
/// <c>PUT privacyroom/recoveryKey/rooms/{roomId}/members</c> refuses a DocSpace admin outside the list and a room that is
/// unknown (404), not private (400) or archived (403).
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryRoomRoutesAccessTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AListedAdministratorAndTheOwner_AreServed()
    {
        await RecoveryRoomOfAnother();
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        foreach (var caller in new[] { Owner, admin })
        {
            await _filesClient.Authenticate(caller);
            (await RecoveryRoute("rooms")).Status.Should().Be(200);
        }
    }

    [Fact]
    public async Task ADocSpaceAdminOutsideTheList_Is403()
    {
        await RecoveryRoomOfAnother();
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(admin);
        var (status, answer) = await RecoveryRoute("rooms");

        status.Should().Be(403);
        answer.ValueKind.Should().Be(JsonValueKind.Undefined);
    }

    [Fact]
    public async Task TheRoomOwner_AMember_AndAGuest_Are403_AndAnonymous401()
    {
        var scene = await RecoveryRoomOfAnother();
        var guest = await InviteGuest();

        foreach (var caller in new[] { scene.RoomOwner, scene.Member, guest })
        {
            await _filesClient.Authenticate(caller);
            (await RecoveryRoute("rooms")).Status.Should().Be(403);
        }

        await _filesClient.Authenticate(null);
        (await RecoveryRoute("rooms")).Status.Should().Be(401);
    }

    [Fact]
    public async Task NoKey_AndTheAppOff_Are404()
    {
        await RecoveryRoomOfAnother(withRecoveryKey: false);

        await _filesClient.Authenticate(Owner);
        (await RecoveryRoute("rooms")).Status.Should().Be(404, "the portal has no recovery key");

        await CreateRecoveryKeyAsOwner();
        (await RecoveryRoute("rooms")).Status.Should().Be(200);

        await SetApp(false);
        try
        {
            (await RecoveryRoute("rooms")).Status.Should().Be(404, "the app is off");
        }
        finally
        {
            await SetApp(true);
        }
    }

    [Theory]
    [InlineData("?count=0")]
    [InlineData("?count=101")]
    [InlineData("?count=-1")]
    [InlineData("?count=abc")]
    [InlineData("?afterRoomId=-1")]
    public async Task APageOutOfRange_Is400(string query)
    {
        await RecoveryRoomOfAnother();

        await _filesClient.Authenticate(Owner);
        (await RecoveryRoute("rooms" + query)).Status.Should().Be(400);
    }

    [Fact]
    public async Task TheCount_TakesUpToAHundred()
    {
        await RecoveryRoomOfAnother();

        await _filesClient.Authenticate(Owner);
        (await RecoveryRoute("rooms?count=100")).Status.Should().Be(200);
        (await RecoveryRoute("rooms?count=101")).Status.Should().Be(400);
    }

    [Fact]
    public async Task ADocSpaceAdminOutsideTheList_CannotAddAMember()
    {
        var scene = await RecoveryRoomOfAnother();
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        var newcomer = await InviteWithKeys(EmployeeType.RoomAdmin);
        var before = await MembersOf(scene);

        await _filesClient.Authenticate(admin);
        (await AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.Editing)).Status.Should().Be(403);

        (await MembersOf(scene)).Should().Equal(before).And.NotContainKey(newcomer.Id);
    }

    [Fact]
    public async Task TheMemberRoute_RefusesAnUnknown_AnOrdinary_AndAnArchivedRoom()
    {
        var scene = await RecoveryRoomOfAnother();
        var newcomer = await InviteWithKeys(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(scene.RoomOwner);
        var ordinaryRoomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest ordinary", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;
        var archivedRoomId = (await CreatePrivateRoom("Autotest Recovery archived", RoomType.CustomRoom)).Id;
        await ArchiveRoomAndWait(archivedRoomId);

        await _filesClient.Authenticate(Owner);
        (await AddRecoveryMember(int.MaxValue, newcomer.Id, FileShare.Editing)).Status.Should().Be(404);
        (await AddRecoveryMember(ordinaryRoomId, newcomer.Id, FileShare.Editing)).Status.Should().Be(400);
        (await AddRecoveryMember(archivedRoomId, newcomer.Id, FileShare.Editing)).Status.Should().Be(403);
    }
}
