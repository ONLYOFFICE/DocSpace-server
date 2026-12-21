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

    private sealed record Entry(int Action, Guid InitiatorId, Guid? UserId);

    /// <summary>
    /// The room's history as the current caller reads it. Raw: the generated <c>HistoryDataDto</c> keeps no user of an
    /// entry, and the SDK's <c>MessageAction</c> has no member for the new action.
    /// </summary>
    private async Task<List<Entry>> History(int roomId)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync($"api/2.0/files/folder/{roomId}/log", TestContext.Current.CancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue();
        var entries = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return [.. entries.EnumerateArray().Select(e => new Entry(
            e.GetProperty("action").GetProperty("id").GetInt32(),
            e.GetProperty("initiator").GetProperty("id").GetGuid(),
            e.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object && data.TryGetProperty("user", out var user)
                && user.ValueKind == JsonValueKind.Object && user.TryGetProperty("id", out var id) ? id.GetGuid() : null))];
    }

    private async Task<(RecoveryScene Scene, User Newcomer, User Admin)> SceneWithAdmin()
    {
        var scene = await RecoveryRoomOfAnother();
        var newcomer = await InviteWithKeys(EmployeeType.RoomAdmin);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);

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
        var history = await History(scene.RoomId);

        history.Should().ContainSingle(e => e.Action == AddedByOrganization)
            .Which.Should().Be(new Entry(AddedByOrganization, admin.Id, newcomer.Id));
        history.Should().Contain(e => e.Action == CreateUser && e.UserId == scene.Member.Id, "the invitation of the member is in the history")
            .And.NotContain(e => e.Action == CreateUser && e.UserId == newcomer.Id);
    }

    [Fact]
    public async Task TheAuditTrail_HoldsOneEvent_ThatNamesTheRoom()
    {
        var (scene, newcomer, admin) = await SceneWithAdmin();

        await _filesClient.Authenticate(admin);
        (await AddRecoveryMember(scene.RoomId, newcomer.Id, FileShare.Editing)).Status.Should().Be(200);

        await _webApiClient.Authenticate(Owner);
        var events = (await _auditTrailDataApi.GetLastAuditEventsAsync(TestContext.Current.CancellationToken)).Response ?? [];

        var added = events.Where(e => (int?)e.ActionId == AddedByOrganization).Should().ContainSingle().Subject;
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
        var history = await History(scene.RoomId);
        history.Should().Contain(e => e.Action == CreateUser, "the history of the room is read").And.NotContain(e => e.Action == AddedByOrganization);
    }
}
