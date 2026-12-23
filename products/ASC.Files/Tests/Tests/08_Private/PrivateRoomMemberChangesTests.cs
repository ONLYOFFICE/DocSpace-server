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
/// Changing the role of, removing or letting go a member of a private room, read back on three levels each time: the
/// membership and role, the account key, and the wrapped file keys a member holds (a caller sees only their own).
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomMemberChangesTests(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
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

    private async Task ReplaceOwnKey(User user, string prefix)
    {
        await As(user, async () =>
        {
            await _privacyRoomApi.ReplaceKeyAsync(
                new EncryptionKeyRequestDto(Guid.Empty, $"{prefix}-pk-{Guid.NewGuid():N}", $"{prefix}-prv"), TestContext.Current.CancellationToken);

            return 0;
        });
    }

    private async Task DeleteOwnKeys(User user)
    {
        await As(user, async () =>
        {
            await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);

            return 0;
        });
    }

    [Fact]
    public async Task ARoleChange_KeepsTheFileKeys_AlsoAfterAKeyReplacement_AndAddsNoneForAMemberWithoutAny()
    {
        var noEntries = await KeyedMember(EmployeeType.User);
        var replaced = await KeyedMember(EmployeeType.User);
        var kept = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate((replaced, FileShare.Read), (kept, FileShare.Read));
        await InviteToRoom(scene.RoomId, noEntries, FileShare.Read);

        (await As(noEntries, () => OwnFileKeys(scene.FileId))).Should().BeEmpty();
        await InviteToRoom(scene.RoomId, noEntries, FileShare.ContentCreator);
        (await Accesses(scene.RoomId))[noEntries.Id].Should().Be(FileShare.ContentCreator);
        (await As(noEntries, () => OwnFileKeys(scene.FileId))).Should().BeEmpty("no entry appears");

        var replacedKeys = await As(replaced, () => OwnFileKeys(scene.FileId));
        replacedKeys.Should().NotBeEmpty("the control: the member holds a key");
        await ReplaceOwnKey(replaced, "role-new");
        await InviteToRoom(scene.RoomId, replaced, FileShare.Editing);
        (await Accesses(scene.RoomId))[replaced.Id].Should().Be(FileShare.Editing);
        (await As(replaced, () => OwnFileKeys(scene.FileId))).Should().Be(replacedKeys);

        var keptKeys = await As(kept, () => OwnFileKeys(scene.FileId));
        foreach (var access in new[] { FileShare.Read, FileShare.ContentCreator, FileShare.Read })
        {
            await InviteToRoom(scene.RoomId, kept, access);

            (await As(kept, () => OwnFileKeys(scene.FileId))).Should().Be(keptKeys, $"as {access}");
        }

        (await GetMissing(scene.RoomId, kept.Id, replaced.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task TwoRoleChangesInOneRequest_BothApply()
    {
        var first = await KeyedMember(EmployeeType.User);
        var second = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate((first, FileShare.Read), (second, FileShare.Read));

        var status = await StatusOf(() => _roomsApi.SetRoomSecurityWithHttpInfoAsync(
            scene.RoomId,
            Invitations((first.Id, FileShare.ContentCreator), (second.Id, FileShare.Editing)),
            TestContext.Current.CancellationToken));

        status.Should().Be(200);
        var access = await Accesses(scene.RoomId);
        access[first.Id].Should().Be(FileShare.ContentCreator);
        access[second.Id].Should().Be(FileShare.Editing);
    }

    [Fact]
    public async Task RemovingMembers_LeavesTheFilesTheFoldersAndTheOtherMembersKeys()
    {
        var reader = await KeyedMember(EmployeeType.User);
        var author = await KeyedMember(EmployeeType.User);
        var partial = await KeyedMember(EmployeeType.User);
        var stays = await KeyedMember(EmployeeType.User);
        var manager = await KeyedMember(EmployeeType.RoomAdmin);
        var scene = await StagePrivate(
            (reader, FileShare.Read), (author, FileShare.ContentCreator), (partial, FileShare.Read), (stays, FileShare.Read), (manager, FileShare.RoomManager));
        var authored = await AsUpload(author, scene.FolderId);
        await IssueFileKey(authored.Id, stays.Id, "rm-authored");
        var staysKeys = await As(stays, () => OwnFileKeys(scene.FileId));
        var contentBefore = await FileIdsIn(scene.FolderId);

        // A Read member goes: the others' entries and the content stay, and their own entry does not come back.
        await InviteToRoom(scene.RoomId, reader, FileShare.None);
        (await Accesses(scene.RoomId)).Should().NotContainKey(reader.Id);
        (await As(stays, () => OwnFileKeys(scene.FileId))).Should().Be(staysKeys);
        (await FileIdsIn(scene.FolderId)).Should().Equal(contentBefore);
        await InviteToRoom(scene.RoomId, reader, FileShare.Read);
        (await As(reader, () => OwnFileKeys(scene.FileId))).Should().BeEmpty("stale entries came back");

        // The author goes: their file stays, with its author.
        await InviteToRoom(scene.RoomId, author, FileShare.None);
        (await FileIdsIn(scene.FolderId)).Should().Equal(contentBefore);
        (await _filesApi.GetFileInfoAsync(authored.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.CreatedBy.Id.Should().Be(author.Id);

        // A manager removes a member; a member who replaced their key goes the same way.
        await ReplaceOwnKey(partial, "rm");
        var status = await As(manager, () => InviteStatus(scene.RoomId, partial.Id, FileShare.None));
        status.Should().Be(200, "a manager may remove members");
        (await Accesses(scene.RoomId)).Should().NotContainKey(partial.Id);
        (await As(stays, () => OwnFileKeys(scene.FileId))).Should().Be(staysKeys);

        // Removing someone who is gone, the owner and the same person twice: nothing crashes, the owner stays.
        (await InviteStatus(scene.RoomId, partial.Id, FileShare.None)).Should().BeLessThan(500);
        (await InviteStatus(scene.RoomId, Owner.Id, FileShare.None)).Should().BeLessThan(500);
        (await As(manager, () => InviteStatus(scene.RoomId, Owner.Id, FileShare.None))).Should().BeLessThan(500);
        (await RoomOwnerId(scene.RoomId)).Should().Be(Owner.Id);
        (await Accesses(scene.RoomId)).Should().ContainKey(Owner.Id);
        (await FileIdsIn(scene.FolderId)).Should().Equal(contentBefore);
    }

    private async Task<Guid> RoomOwnerId(int roomId) =>
        (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.CreatedBy.Id;

    private async Task<Uploaded> AsUpload(User author, int folderId)
    {
        await _filesClient.Authenticate(author);

        try
        {
            return await UploadBytes(folderId, MarkedBytes("MEMBER-AUTHORED"));
        }
        finally
        {
            await _filesClient.Authenticate(Owner);
        }
    }

    /// <summary>
    /// The four ways a member leaves or changes (owner removes, manager removes, role change, leaving) for members whose
    /// account key was deleted, and for members with a key as the control. What a keyless member's request answers is
    /// not fixed; what must hold either way is: no server error, and the answer agrees with the state.
    /// </summary>
    [Theory]
    [InlineData("owner removes", false)]
    [InlineData("manager removes", false)]
    [InlineData("role change", false)]
    [InlineData("leave", false)]
    [InlineData("owner removes", true)]
    [InlineData("manager removes", true)]
    [InlineData("role change", true)]
    [InlineData("leave", true)]
    public async Task AMemberWithoutAnAccountKey_IsRemovedReRoledOrLeaves_AsAMemberWithAKeyIs(string request, bool keyDeleted)
    {
        var subject = await KeyedMember(EmployeeType.User);
        var bystander = await KeyedMember(EmployeeType.User);
        var manager = await KeyedMember(EmployeeType.RoomAdmin);
        var scene = await StagePrivate((subject, FileShare.Read), (bystander, FileShare.Read), (manager, FileShare.RoomManager));

        if (keyDeleted)
        {
            await DeleteOwnKeys(subject);
        }

        var before = await Accesses(scene.RoomId);
        var removes = request != "role change";

        var status = request switch
        {
            "owner removes" => await InviteStatus(scene.RoomId, subject.Id, FileShare.None),
            "manager removes" => await As(manager, () => InviteStatus(scene.RoomId, subject.Id, FileShare.None)),
            "role change" => await InviteStatus(scene.RoomId, subject.Id, FileShare.Editing),
            _ => await As(subject, () => LeaveStatus(scene.RoomId))
        };

        status.Should().BeLessThan(500);
        var after = await Accesses(scene.RoomId);

        if (!keyDeleted)
        {
            status.Should().Be(200, "the control: a member with a key");
        }

        if (status == 200)
        {
            if (removes)
            {
                after.Should().NotContainKey(subject.Id, "200 but the member is still there");
            }
            else
            {
                after[subject.Id].Should().Be(FileShare.Editing, "200 but the role is not applied");
            }
        }
        else
        {
            after[subject.Id].Should().Be(before[subject.Id], "refused but the role changed");
        }

        after[bystander.Id].Should().Be(before[bystander.Id], "another member's role");
        after[manager.Id].Should().Be(before[manager.Id], "another member's role");
        (await RoomOwnerId(scene.RoomId)).Should().Be(Owner.Id);
        (await RoomInfoStatus(scene.RoomId)).Should().Be(200, "the room is intact");
    }

    [Fact]
    public async Task TheSameInvitationRemovalLeaveAndRoleChange_SentTwiceAtOnce_LeaveOneConsistentState()
    {
        var a = await KeyedMember(EmployeeType.User);
        var b = await KeyedMember(EmployeeType.User);
        var c = await KeyedMember(EmployeeType.User);
        var d = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();

        async Task<int[]> Twice(Func<Task<int>> send) => await Task.WhenAll(send(), send());
        async Task<int> Count(Guid id) => (await MemberIds(room)).Count(x => x == id);

        (await Twice(() => InviteStatus(room, a.Id, FileShare.Read))).Should().OnlyContain(s => s < 500);
        (await Count(a.Id)).Should().Be(1, "invitation twice");
        (await Accesses(room))[a.Id].Should().Be(FileShare.Read);

        (await Twice(() => InviteStatus(room, a.Id, FileShare.ContentCreator))).Should().OnlyContain(s => s < 500);
        (await Count(a.Id)).Should().Be(1, "role change twice");
        (await Accesses(room))[a.Id].Should().Be(FileShare.ContentCreator);

        await InviteToRoom(room, b, FileShare.Read);
        (await Twice(() => InviteStatus(room, b.Id, FileShare.None))).Should().OnlyContain(s => s < 500);
        (await Count(b.Id)).Should().Be(0, "removal twice");

        await InviteToRoom(room, c, FileShare.Read);
        await InviteToRoom(room, d, FileShare.Read);
        await _filesClient.Authenticate(c);
        var leaves = await Twice(() => LeaveStatus(room));
        await _filesClient.Authenticate(Owner);

        leaves.Should().OnlyContain(s => s < 500).And.Contain(200, "at least one leave succeeded");
        (await Count(c.Id)).Should().Be(0, "leaving twice");
        (await Count(d.Id)).Should().Be(1, "another member is untouched");
        (await RoomOwnerId(room)).Should().Be(Owner.Id);
    }
}
