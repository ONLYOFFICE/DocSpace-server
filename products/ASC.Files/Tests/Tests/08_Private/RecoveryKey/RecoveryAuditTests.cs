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
/// A recovery call that hands out or stores something is recorded once in the audit trail, with the user as the target,
/// and in no history of a file; one that serves nothing records nothing. The record is there when the call answers.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryAuditTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int WrapsIssued = 5179;
    private const int AccessRestored = 5180;
    private const int FileKeysSet = 5164;

    [Fact]
    public async Task WrapsHandedOut_AreOneRecord_OfTheAdministrator_TheUser_TheRoom_AndBothFiles()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(Owner);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, first, second)).Wraps.Should().HaveCount(2);

        var row = (await PollUntil(() => AuditRows(WrapsIssued), rows => rows.Count > 0)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Target.Should().Contain(scene.Member.Id.ToString());
        row.Description.Should().Contain(scene.Member.Id.ToString()).And.Contain(scene.RoomId.ToString()).And.Contain($"2 ({first}, {second})");
    }

    [Fact]
    public async Task TheEventIsThere_WhenTheCallAnswers()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        await _filesClient.Authenticate(Owner);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, fileId)).Wraps.Should().ContainSingle();

        // Read the stored rows once, with no polling: the event is stored before the call answers. The rows are read
        // directly, because the list of last events ends at the moment of its own request.
        (await AuditRows(WrapsIssued)).Should().ContainSingle();
    }

    [Fact]
    public async Task KeysWritten_AreOneRecord_AndNoFileHistoryEntryNorFileKeysSet()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var marker = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);

        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (first, scene.MemberKeyId, "k1"), (second, scene.MemberKeyId, "k2"))).Items
            .Should().Equal((first, null), (second, null));

        var row = (await PollUntil(() => AuditRows(AccessRestored), rows => rows.Count > 0)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Target.Should().Contain(scene.Member.Id.ToString());
        row.Description.Should().Contain(scene.Member.Id.ToString()).And.Contain(scene.RoomId.ToString()).And.Contain($"2 ({first}, {second})");

        // A write of a member's key is the marker: once its FileKeysSet is in, one of the calls above would be too.
        await _filesClient.Authenticate(scene.RoomOwner);
        (await WriteFileKeys(marker, (scene.RoomOwner.Id, "owner-key"))).Status.Should().Be(200);
        var set = await PollUntil(() => AuditRows(FileKeysSet), rows => rows.Exists(r => IsOf(r, marker)));
        set.Where(r => IsOf(r, marker)).Should().ContainSingle();
        set.Where(r => IsOf(r, first) || IsOf(r, second)).Should().BeEmpty();

        await _filesClient.Authenticate(scene.RoomOwner);
        foreach (var fileId in new[] { first, second })
        {
            var history = (await _filesApi.GetFileHistoryAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
            history.Should().NotContain(e => e.Action!.Id == MessageAction.FileKeysSet || (int?)e.Action!.Id == AccessRestored);
        }

        static bool IsOf((Guid UserId, string Target, string Description) row, int fileId) => row.Target.Contains(fileId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusedCall_AnEmptyList_AndAWriteThatStoresNothing_RecordNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var held = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        var toRecover = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(admin);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, toRecover)).Status.Should().Be(403);
        await _filesClient.Authenticate(Owner);
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, held)).Wraps.Should().BeEmpty();
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, [])).Wraps.Should().BeEmpty();
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (held, scene.MemberKeyId, "x"))).Items.Should().Equal((held, 409));

        // The calls that serve a file come last: once their records are there, the earlier ones had their chance.
        (await RecoveryWraps(scene.Member.Id, scene.RoomId, toRecover)).Wraps.Should().ContainSingle();
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (toRecover, scene.MemberKeyId, "k"))).Items.Should().Equal((toRecover, null));

        (await PollUntil(() => AuditRows(WrapsIssued), rows => rows.Count > 0)).Should().ContainSingle()
            .Which.Description.Should().Contain($"1 ({toRecover})");
        (await PollUntil(() => AuditRows(AccessRestored), rows => rows.Count > 0)).Should().ContainSingle()
            .Which.Description.Should().Contain($"1 ({toRecover})");
    }
}
