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
/// <c>DELETE files/share</c> on a private room by a member below manager (who leaves alone), by a manager or the owner
/// (who revokes everyone but the owner), and a manager who removes themselves or one member through the room's share.
/// An ordinary room is the control for what does not depend on privacy; the wrapped file keys exist only in the private one.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomLeaveAndClearTests(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    private sealed record People(User Reader, User Author, User Editor, User Manager, User OtherManager);

    private async Task<People> KeyedPeople()
    {
        return new People(
            await KeyedMember(EmployeeType.User),
            await KeyedMember(EmployeeType.User),
            await KeyedMember(EmployeeType.User),
            await KeyedMember(EmployeeType.RoomAdmin),
            await KeyedMember(EmployeeType.RoomAdmin));
    }

    private async Task<Staged> Stage(bool @private, People p)
    {
        (User, FileShare)[] roster =
        [
            (p.Reader, FileShare.Read),
            (p.Author, FileShare.ContentCreator),
            (p.Editor, FileShare.Editing),
            (p.Manager, FileShare.RoomManager),
            (p.OtherManager, FileShare.RoomManager)
        ];

        return @private ? await StagePrivate(roster) : await StageOrdinary(roster);
    }

    private async Task<T> As<T>(User user, Func<Task<T>> read)
    {
        await _filesClient.Authenticate(user);

        try
        {
            return await read();
        }
        finally
        {
            await _filesClient.Authenticate(Owner);
        }
    }

    private async Task<Dictionary<Guid, string>> KeysOf(Staged scene, params User[] users)
    {
        var keys = new Dictionary<Guid, string>();

        foreach (var user in users)
        {
            keys[user.Id] = await As(user, () => OwnFileKeys(scene.FileId));
        }

        return keys;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMemberBelowManager_WhoLeaves_LeavesAlone(bool @private)
    {
        var p = await KeyedPeople();
        var scene = await Stage(@private, p);
        var stay = new[] { p.Author, p.Editor, p.Manager, p.OtherManager };
        var before = await MemberIds(scene.RoomId);
        var keysBefore = @private ? await KeysOf(scene, stay) : [];
        (await As(p.Reader, () => RoomInfoStatus(scene.RoomId))).Should().Be(200, "the control: the member reads the room until they leave");

        var status = await As(p.Reader, () => LeaveStatus(scene.RoomId));

        status.Should().Be(200);
        var after = await MemberIds(scene.RoomId);
        after.Should().BeEquivalentTo(before.Where(id => id != p.Reader.Id), "only the caller went");
        after.Should().Contain(Owner.Id);
        (await As(p.Reader, () => RoomInfoStatus(scene.RoomId))).Should().BeOneOf(403, 404);

        if (@private)
        {
            (await KeysOf(scene, stay)).Should().BeEquivalentTo(keysBefore, "nobody else's keys changed");

            await InviteToRoom(scene.RoomId, p.Reader, FileShare.Read);
            (await As(p.Reader, () => OwnFileKeys(scene.FileId))).Should().BeEmpty("the leaver's wrapped key went with them");
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task AManagerOrTheOwner_WhoClearsTheAccess_RevokesEveryoneButTheOwner(bool @private, bool byOwner)
    {
        var p = await KeyedPeople();
        var scene = await Stage(@private, p);
        var everyone = new[] { p.Reader, p.Author, p.Editor, p.Manager, p.OtherManager };
        (await MemberIds(scene.RoomId)).Should().HaveCount(6, "the setup: the owner and five members");
        var ownerKeys = @private ? await OwnFileKeys(scene.FileId) : "";

        var status = byOwner ? await LeaveStatus(scene.RoomId) : await As(p.Manager, () => LeaveStatus(scene.RoomId));

        status.Should().Be(200);
        (await MemberIds(scene.RoomId)).Should().Equal(Owner.Id);
        (await RoomCreatorId(scene.RoomId)).Should().Be(Owner.Id);

        foreach (var user in everyone)
        {
            (await As(user, () => RoomInfoStatus(scene.RoomId))).Should().BeOneOf(403, 404);
        }

        if (!@private)
        {
            return;
        }

        (await OwnFileKeys(scene.FileId)).Should().Be(ownerKeys, "the owner's own key stays");
        (await FileInfoStatus(scene.FileId)).Should().Be(200);

        if (byOwner)
        {
            (await LeaveStatus(scene.RoomId)).Should().Be(200, "the call is safe to repeat");
            (await MemberIds(scene.RoomId)).Should().Equal(Owner.Id);
        }

        foreach (var user in everyone)
        {
            await InviteToRoom(scene.RoomId, user, FileShare.Read);
            (await As(user, () => OwnFileKeys(scene.FileId))).Should().BeEmpty("a stale file key of a revoked member");
        }
    }

    private async Task<Guid> RoomCreatorId(int roomId) =>
        (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.CreatedBy.Id;

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AManager_WhoSetsTheirOwnAccessToNoneOrRemovesOneMember_RemovesNobodyElse(bool @private, bool themselves)
    {
        var p = await KeyedPeople();
        var scene = await Stage(@private, p);
        var gone = themselves ? p.Manager : p.Reader;
        var stay = new[] { p.Reader, p.Author, p.Editor, p.Manager, p.OtherManager }.Where(u => u.Id != gone.Id).ToArray();
        var before = await MemberIds(scene.RoomId);
        var keysBefore = @private ? await KeysOf(scene, stay) : [];
        (await As(p.Manager, () => RoomInfoStatus(scene.RoomId))).Should().Be(200);

        var status = await As(p.Manager, () => InviteStatus(scene.RoomId, gone.Id, FileShare.None));

        status.Should().Be(200);
        var after = await Accesses(scene.RoomId);
        after.Keys.Should().BeEquivalentTo(before.Where(id => id != gone.Id));
        after[p.OtherManager.Id].Should().Be(FileShare.RoomManager);
        (await As(gone, () => RoomInfoStatus(scene.RoomId))).Should().BeOneOf(403, 404);

        if (!themselves)
        {
            (await As(p.Manager, () => RoomInfoStatus(scene.RoomId))).Should().Be(200, "the manager is still in the room");
        }

        if (@private)
        {
            (await KeysOf(scene, stay)).Should().BeEquivalentTo(keysBefore, "the others' keys");

            await InviteToRoom(scene.RoomId, gone, FileShare.Read);
            (await As(gone, () => OwnFileKeys(scene.FileId))).Should().BeEmpty("a stale file key");
        }
    }

    [Fact]
    public async Task TheSameSession_GoesFromAllowedToForbiddenAtEveryStep_OnceTheMemberIsRemovedOrHasLeft()
    {
        var removed = await KeyedMember(EmployeeType.User);
        var leaver = await KeyedMember(EmployeeType.User);
        var admin = await KeyedMember(EmployeeType.DocSpaceAdmin);
        var scene = await StagePrivate((removed, FileShare.Read), (leaver, FileShare.ContentCreator), (admin, FileShare.Read));

        foreach (var user in new[] { removed, leaver, admin })
        {
            (await As(user, () => Reach(scene))).Should().OnlyContain(s => s == 200, "before the change everything is reachable");
        }

        await InviteToRoom(scene.RoomId, removed, FileShare.None);
        (await As(leaver, () => LeaveStatus(scene.RoomId))).Should().Be(200);
        (await As(admin, () => LeaveStatus(scene.RoomId))).Should().Be(200);

        (await MemberIds(scene.RoomId)).Should().NotContain([removed.Id, leaver.Id, admin.Id]);

        foreach (var user in new[] { removed, leaver, admin })
        {
            (await As(user, () => Reach(scene))).Should().OnlyContain(s => s == 403 || s == 404, "after the change nothing is reachable");
        }

        (await FileInfoStatus(scene.FileId)).Should().Be(200);
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("replaced")]
    [InlineData("left")]
    public async Task ARemovedOrDepartedMember_ComesBackWithoutTheirOldKeys_Once_WithTheOthersUntouched(string how)
    {
        var comer = await KeyedMember(EmployeeType.User);
        var bystander = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate((comer, FileShare.Read), (bystander, FileShare.Read));
        var bystanderKeys = await KeysOf(scene, bystander);

        if (how == "left")
        {
            (await As(comer, () => LeaveStatus(scene.RoomId))).Should().Be(200);
        }
        else
        {
            await InviteToRoom(scene.RoomId, comer, FileShare.None);
        }

        if (how == "replaced")
        {
            await As(comer, async () =>
            {
                await _privacyRoomApi.ReplaceKeyAsync(new EncryptionKeyRequestDto(Guid.Empty, "re-new-pk-" + Guid.NewGuid().ToString("N"), "re-new-prv"), TestContext.Current.CancellationToken);

                return 0;
            });
        }

        (await MemberIds(scene.RoomId)).Should().NotContain(comer.Id);

        await InviteToRoom(scene.RoomId, comer, FileShare.Read);

        (await MemberIds(scene.RoomId)).Count(id => id == comer.Id).Should().Be(1);
        (await As(comer, () => Reach(scene))).Should().OnlyContain(s => s == 200);
        (await As(comer, () => OwnFileKeys(scene.FileId))).Should().BeEmpty("the old entries did not come back");

        await IssueFileKey(scene.FileId, comer.Id, "again");

        (await As(comer, () => OwnFileKeys(scene.FileId))).Should().NotBeEmpty();
        (await KeysOf(scene, bystander)).Should().BeEquivalentTo(bystanderKeys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnArchivedRoom_TakesNoMembershipChange_AndLeavingItIsANoOp(bool @private)
    {
        var first = await KeyedMember(EmployeeType.User);
        var second = await KeyedMember(EmployeeType.User);
        var scene = @private ? await StagePrivate((first, FileShare.Read)) : await StageOrdinary((first, FileShare.Read));
        await ArchiveRoom(scene.RoomId);
        var before = await Accesses(scene.RoomId);

        (await InviteStatus(scene.RoomId, second.Id, FileShare.Read)).Should().BeInRange(400, 499, "an invitation");
        (await InviteStatus(scene.RoomId, first.Id, FileShare.Editing)).Should().BeInRange(400, 499, "a role change");
        (await InviteStatus(scene.RoomId, first.Id, FileShare.None)).Should().BeInRange(400, 499, "a removal");
        (await As(first, () => LeaveStatus(scene.RoomId))).Should().Be(200, "removeSecurityInfo answers true and changes nothing in the archive");

        (await Accesses(scene.RoomId)).Should().BeEquivalentTo(before);
    }
}
