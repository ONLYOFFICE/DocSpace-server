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
/// A member added with <c>PUT privacyroom/recoveryKey/rooms/{roomId}/members</c> is recorded as
/// <c>RoomUserAddedByOrganization</c>, stored before the call answers: one entry of the room's history with the
/// administrator as the initiator and the added user, no <c>RoomCreateUser</c> for that user, and one audit event that
/// names the room. A refused call records nothing.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryMemberHistoryTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int AddedByOrganization = 5181;
    private const int CreateUser = 5085;

    private async Task<(RecoveryScene Scene, User Newcomer, User Admin)> SceneWithAdmin()
    {
        var scene = await RecoveryRoomOfAnother();
        var newcomer = await InviteWithKeys(EmployeeType.RoomAdmin);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

        // the invitation goes over the event bus: it is in the history before the call under test
        await _filesClient.Authenticate(scene.RoomOwner);
        await PollUntil(() => RoomHistory(scene.RoomId), h => h.Any(e => e.Action == CreateUser && e.UserId == scene.Member.Id));

        return (scene, newcomer, admin);
    }

    [Fact]
    public async Task TheRoomHistory_HoldsTheAddition_AndNoInvitation()
    {
        var (scene, newcomer, admin) = await SceneWithAdmin();

        await _filesClient.Authenticate(admin);
        (await AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.Editing)).Status.Should().Be(200);

        // Read once, with no polling: the event is stored before the call answers.
        await _filesClient.Authenticate(scene.RoomOwner);
        (await RoomHistory(scene.RoomId)).Should().Contain(e => e.Action == AddedByOrganization);

        // An invitation goes over the event bus: once the one of a later member is there, one of the addition would be too.
        var invited = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(scene.RoomOwner);
        await InviteToRoom(scene.RoomId, invited, FileShare.Read);
        var history = await PollUntil(() => RoomHistory(scene.RoomId), h => h.Any(e => e.Action == CreateUser && e.UserId == invited.Id));

        history.Should().ContainSingle(e => e.Action == AddedByOrganization)
            .Which.Should().Be(new HistoryEntry(AddedByOrganization, admin.Id, newcomer.Id));
        history.Should().Contain(e => e.Action == CreateUser && e.UserId == invited.Id, "the later invitation is in the history")
            .And.NotContain(e => e.Action == CreateUser && e.UserId == newcomer.Id);
    }

    [Fact]
    public async Task TheAuditTrail_HoldsOneEvent_ThatNamesTheRoom()
    {
        var (scene, newcomer, admin) = await SceneWithAdmin();

        await _filesClient.Authenticate(admin);
        (await AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.Editing)).Status.Should().Be(200);

        // The stored rows, not the list of last events: that list ends at the moment of its own request.
        var added = (await PollUntil(() => AuditRows(AddedByOrganization), rows => rows.Count > 0)).Should().ContainSingle().Subject;
        added.UserId.Should().Be(admin.Id);
        added.Target.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task ARefusedCall_RecordsNothing()
    {
        var (scene, _, admin) = await SceneWithAdmin();
        var keyless = await InviteContact(EmployeeType.RoomAdmin);
        var guest = await InviteGuest(scene.RoomOwner);

        await _filesClient.Authenticate(admin);
        var statuses = new[]
        {
            (await AddRecoveryMember(scene.RoomId, Guid.NewGuid(), FileShare.Editing)).Status,
            (await AddRecoveryMember(scene.RoomId, keyless.Id, FileShare.Editing)).Status,
            (await AddRecoveryMember(scene.RoomId, scene.Member.Id, FileShare.Editing)).Status,
            (await AddRecoveryMember(scene.RoomId, guest.Id, FileShare.Read)).Status
        };
        statuses.Should().Equal(400, 403, 409, 422);

        (await AuditRecordsOf(AddedByOrganization)).Should().Be(0);
        await _filesClient.Authenticate(scene.RoomOwner);
        var history = await RoomHistory(scene.RoomId);
        history.Should().Contain(e => e.Action == CreateUser, "the history of the room is read").And.NotContain(e => e.Action == AddedByOrganization);
    }
}
