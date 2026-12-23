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
/// Who <c>PUT privacyroom/recoveryKey/rooms/{roomId}/members</c> adds: an active account that is no guest, with a role
/// the room offers the user's type. A guest is 422, any other account or role 400, a user without a personal key 403
/// with the type of a missing encryption key, a member 409; a refused call adds nobody.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryMemberAddRefusalsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string KeyRefusalType = "ASC.Web.Studio.Core.EncryptionKeyNotSetException";

    [Fact]
    public async Task NoActiveAccount_AGroup_OrNoRoleOfTheRoom_Is400_AndTheRoomHasNoNewMember()
    {
        var scene = await RecoveryRoomOfAnother();
        var before = await MembersOf(scene);
        var disabled = await InviteWithKeys(EmployeeType.RoomAdmin);
        await TerminateUser(disabled);
        await _peopleClient.Authenticate(Owner);
        var groupId = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(members: [scene.Member.Id], groupManager: Owner.Id, groupName: Guid.NewGuid().ToString("N")[..10]),
            TestContext.Current.CancellationToken)).Response.Id;
        var user = await InviteWithKeys(EmployeeType.User);
        var roomAdmin = await InviteWithKeys(EmployeeType.RoomAdmin);

        await _filesClient.Authenticate(Owner);
        var refused = new List<(string Case, int Status)>
        {
            ("nobody", (await AddRecoveryMember(scene.RoomId, Guid.NewGuid(), FileShare.Read)).Status),
            ("disabled", (await AddRecoveryMember(scene.RoomId, disabled.Id, FileShare.Read)).Status),
            ("group", (await AddRecoveryMember(scene.RoomId, groupId, FileShare.Read)).Status),
            ("no userId", (await AddRecoveryMember(scene.RoomId, JsonSerializer.Serialize(new { access = (int)FileShare.Read }))).Status),
            ("access None", (await AddRecoveryMember(scene.RoomId, roomAdmin.Id, FileShare.None)).Status),
            ("no access", (await AddRecoveryMember(scene.RoomId, JsonSerializer.Serialize(new { userId = roomAdmin.Id }))).Status),
            ("RoomManager for a User", (await AddRecoveryMember(scene.RoomId, user.Id, FileShare.RoomManager)).Status),
            ("FillForms in a custom room", (await AddRecoveryMember(scene.RoomId, roomAdmin.Id, FileShare.FillForms)).Status)
        };

        refused.Should().AllSatisfy(r => r.Status.Should().Be(400, r.Case));
        (await MembersOf(scene)).Should().Equal(before);
    }

    [Fact]
    public async Task AGuest_Is422_WithARoleTheRoomOffersAGuest_AndWithOneItDoesNot()
    {
        var scene = await RecoveryRoomOfAnother();
        var guest = await InviteGuest(scene.RoomOwner);
        var before = await MembersOf(scene);

        await _filesClient.Authenticate(Owner);
        (await AddRecoveryMember(scene.RoomId, guest.Id, FileShare.RoomManager)).Status.Should().Be(422, "the room offers no guest that role");
        (await AddRecoveryMember(scene.RoomId, guest.Id, FileShare.Read)).Status.Should().Be(422, "the room offers a guest that role");

        (await MembersOf(scene)).Should().Equal(before).And.NotContainKey(guest.Id);
    }

    [Fact]
    public async Task AUserWithoutAPersonalKey_IsRefused_AndTheRoomHasNoNewMember()
    {
        var scene = await RecoveryRoomOfAnother();
        var keyless = await InviteContact(EmployeeType.RoomAdmin);
        var before = await MembersOf(scene);

        await _filesClient.Authenticate(Owner);
        var (status, answer) = await AddRecoveryMember(scene.RoomId, keyless.Id, FileShare.Editing);

        status.Should().Be(403);
        ErrorType(answer).Should().Be(KeyRefusalType);
        (await MembersOf(scene)).Should().Equal(before).And.NotContainKey(keyless.Id);
    }

    [Fact]
    public async Task TheFiveRefusals_AreToldApart()
    {
        var scene = await RecoveryRoomOfAnother();
        await _filesClient.Authenticate(scene.RoomOwner);
        var archivedRoomId = (await CreatePrivateRoom("Autotest Recovery archived", RoomType.CustomRoom)).Id;
        await ArchiveRoomAndWait(archivedRoomId);
        var withKeys = await InviteWithKeys(EmployeeType.RoomAdmin);
        var keyless = await InviteContact(EmployeeType.RoomAdmin);
        var guest = await InviteGuest(scene.RoomOwner);

        await _filesClient.Authenticate(Owner);
        var archived = await AddRecoveryMember(archivedRoomId, withKeys.Id, FileShare.Editing);
        var ofGuest = await AddRecoveryMember(scene.RoomId, guest.Id, FileShare.Read);
        var ofKeyless = await AddRecoveryMember(scene.RoomId, keyless.Id, FileShare.Editing);
        var ofMember = await AddRecoveryMember(scene.RoomId, scene.Member.Id, FileShare.Editing);
        var ofNobody = await AddRecoveryMember(scene.RoomId, Guid.NewGuid(), FileShare.Editing);

        new[] { archived.Status, ofGuest.Status, ofKeyless.Status, ofMember.Status, ofNobody.Status }.Should().Equal(403, 422, 403, 409, 400);
        ErrorType(archived.Answer).Should().NotBe(KeyRefusalType);
        ErrorType(ofKeyless.Answer).Should().Be(KeyRefusalType);
    }
}
