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
/// <c>GET /privacyroom/{roomId}/access/missing</c>: who still cannot open which file (the server side of the Access pending
/// state). The call lists, per user, the encrypted files of the room (all folders) that user holds no record for; a user who
/// holds every record is not listed; owner or room manager only.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomMissingKeysTests(AspireAppFixture fixture) : PrivateRoomKeyTestBase(fixture)
{
    [Fact]
    public async Task Missing_NamesExactlyTheFilesEachPersonLacks_AcrossNestedFolders_AndReadingItChangesNothing()
    {
        var s = await BuildKeyScene(3);
        var (m1, m2, m3) = (s.Members[0], s.Members[1], s.Members[2]);
        var all = s.All;

        (await Accesses(s.RoomId)).Where(a => s.Members.Any(m => m.Id == a.Key)).Should().OnlyContain(a => a.Value == FileShare.Read);
        await ExpectMissing(s.RoomId, new() { [Owner.Id] = all, [m1.Id] = all, [m2.Id] = all, [m3.Id] = all }, "nothing granted yet");

        foreach (var f in all)
        {
            await GrantOne(Owner, m1, f);
        }

        await GrantOne(Owner, m2, s.F1);
        await ExpectMissing(s.RoomId, new() { [Owner.Id] = all, [m2.Id] = [s.F2, s.F3], [m3.Id] = all }, "m1 complete, m2 has the root file, m3 nothing");

        var people = new[] { Owner, m1, m2, m3 };
        var snapshot = await RecordsSnapshot(people, all);
        var first = await MissingKeys(s.RoomId);
        var second = await MissingKeys(s.RoomId);
        second.Should().BeEquivalentTo(first);
        (await RecordsSnapshot(people, all)).Should().Be(snapshot, "reading added, removed or altered a record");

        foreach (var f in all)
        {
            (await RecordMarker(m1, f)).Should().Be(Marker("k", m1.Id, f));
        }

        (await RecordMarker(m2, s.F1)).Should().Be(Marker("k", m2.Id, s.F1));
        (await RecordMarker(m2, s.F2)).Should().BeNull();
        (await RecordMarker(m3, s.F3)).Should().BeNull();

        (await MissingKeys(s.RoomId, m3.Id)).Should().BeEquivalentTo(new SortedDictionary<Guid, int[]> { [m3.Id] = [.. all.Order()] }, "asking about one person narrows the answer");

        // The state survives a new sign-in.
        var before = await MissingKeys(s.RoomId);
        await _filesClient.Authenticate(Owner, forceRefresh: true);
        (await MissingKeys(s.RoomId)).Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task Missing_EveryGrantRemovesExactlyTheGrantedPairs_AndLeavesTheOtherPeoplesPairsAlone()
    {
        var s = await BuildKeyScene(3);
        var (m1, m2, m3) = (s.Members[0], s.Members[1], s.Members[2]);
        var all = s.All;

        foreach (var f in all)
        {
            await GrantOne(Owner, Owner, f);
        }

        var state = new Dictionary<Guid, int[]> { [m1.Id] = all, [m2.Id] = all, [m3.Id] = all };
        await ExpectMissing(s.RoomId, state, "everybody pending (control)");

        await GrantOne(Owner, m1, s.F1);
        state[m1.Id] = [s.F2, s.F3];
        await ExpectMissing(s.RoomId, state, "m1 got the root file");

        await GrantOne(Owner, m1, s.F2);
        await GrantOne(Owner, m1, s.F3);
        state.Remove(m1.Id);
        await ExpectMissing(s.RoomId, state, "m1 complete, nobody else moved");

        await Grant(Owner, s.F3, [(m2, Marker("k", m2.Id, s.F3), Guid.Empty), (m3, Marker("k", m3.Id, s.F3), Guid.Empty)]);
        state[m2.Id] = [s.F1, s.F2];
        state[m3.Id] = [s.F1, s.F2];
        await ExpectMissing(s.RoomId, state, "m2 and m3 got the nested file");

        foreach (var f in new[] { s.F1, s.F2 })
        {
            await Grant(Owner, f, [(m2, Marker("k", m2.Id, f), Guid.Empty), (m3, Marker("k", m3.Id, f), Guid.Empty)]);
        }

        await ExpectMissing(s.RoomId, [], "nothing missing any more");

        foreach (var m in s.Members)
        {
            foreach (var f in all)
            {
                (await RecordMarker(m, f)).Should().Be(Marker("k", m.Id, f), $"{m.Id} / {f}");
            }
        }
    }

    [Fact]
    public async Task Missing_TellsTwoFilesWithTheSameTitleApart_AndAnotherRoomsPeopleAndFilesNeverShowUp()
    {
        var (m1, m2) = (await KeyedMember(EmployeeType.User), await KeyedMember(EmployeeType.User));
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        await InviteToRoom(roomA, m1, FileShare.Read);
        await InviteToRoom(roomB, m2, FileShare.Read);
        var subA = (await CreateSubfolder(roomA, "subA")).Id;

        // The server sees titles in the clear and requires a GUID for an encrypted file; the same GUID in two folders is two files.
        const string title = "3f2504e0-4f89-41d3-9a0c-0305e82c3301.docx";
        var fa1 = (await UploadBytes(roomA, title: title)).Id;
        var fa2 = (await UploadBytes(subA, title: title)).Id;
        var fb = (await UploadBytes(roomB)).Id;
        new[] { fa1, fa2, fb }.Distinct().Should().HaveCount(3);

        await ExpectMissing(roomA, new() { [Owner.Id] = [fa1, fa2], [m1.Id] = [fa1, fa2] }, "room A: both same-titled files, and only room A's people");
        await ExpectMissing(roomB, new() { [Owner.Id] = [fb], [m2.Id] = [fb] }, "room B: its own file and its own member");

        await GrantOne(Owner, m1, fa1);
        await ExpectMissing(roomA, new() { [Owner.Id] = [fa1, fa2], [m1.Id] = [fa2] }, "one of the two same-titled files granted: the other is still pending");
        (await RecordMarker(m1, fa1)).Should().Be(Marker("k", m1.Id, fa1));
        (await RecordMarker(m1, fa2)).Should().BeNull();

        // A person named explicitly is checked although they are not a member, but only against THIS room's files.
        (await MissingKeys(roomB, m1.Id)).Should().BeEquivalentTo(new SortedDictionary<Guid, int[]> { [m1.Id] = [fb] });
        await ExpectMissing(roomB, new() { [Owner.Id] = [fb], [m2.Id] = [fb] }, "room B unchanged by room A's grant");
    }

    [Fact]
    public async Task Missing_FollowsTheFilesAndThePeople_NewFile_DeletedFile_DeletedFolder_RemovedMember_MemberInvitedAgain()
    {
        var s = await BuildKeyScene(2);
        var (m1, m2) = (s.Members[0], s.Members[1]);

        foreach (var f in s.All)
        {
            await GrantOne(Owner, Owner, f);
        }

        await GrantOne(Owner, m1, s.F1);
        await GrantOne(Owner, m2, s.F1);
        await ExpectMissing(s.RoomId, new() { [m1.Id] = [s.F2, s.F3], [m2.Id] = [s.F2, s.F3] }, "start (control)");

        var f4 = (await UploadBytes(s.RoomId)).Id;
        await ExpectMissing(s.RoomId, new() { [Owner.Id] = [f4], [m1.Id] = [s.F2, s.F3, f4], [m2.Id] = [s.F2, s.F3, f4] }, "the new file is pending for everybody who lacks it");
        await GrantOne(Owner, Owner, f4);

        await DeleteFileAndWait(s.F2);
        await ExpectMissing(s.RoomId, new() { [m1.Id] = [s.F3, f4], [m2.Id] = [s.F3, f4] }, "after deleting the file in the subfolder");

        await DeleteFolderAndWait(s.Sub);
        await ExpectMissing(s.RoomId, new() { [m1.Id] = [f4], [m2.Id] = [f4] }, "after deleting the folder that held the nested file");

        await InviteToRoom(s.RoomId, m2, FileShare.None);
        (await Accesses(s.RoomId)).Should().NotContainKey(m2.Id);
        (await As(m2, () => EncryptionInfoStatus(s.F1))).Should().Be(403);
        await ExpectMissing(s.RoomId, new() { [m1.Id] = [f4] }, "after removing m2");

        await InviteToRoom(s.RoomId, m2, FileShare.Read);
        // m2 held a record of the root file before the removal; it is not back.
        await ExpectMissing(s.RoomId, new() { [m1.Id] = [f4], [m2.Id] = [s.F1, f4] }, "after inviting m2 again");
        (await RecordMarker(m2, s.F1)).Should().BeNull();

        await GrantOne(Owner, m1, f4);
        await Grant(Owner, s.F1, [(m2, Marker("again", m2.Id, s.F1), Guid.Empty)]);
        await GrantOne(Owner, m2, f4, "again");
        await ExpectMissing(s.RoomId, [], "all granted");

        var f5 = (await UploadBytes(s.RoomId)).Id;
        await ExpectMissing(s.RoomId, new() { [Owner.Id] = [f5], [m1.Id] = [f5], [m2.Id] = [f5] }, "the new file is pending (control)");
        await DeleteFileAndWait(f5);
        await ExpectMissing(s.RoomId, [], "after deleting the only pending file");
    }
}
