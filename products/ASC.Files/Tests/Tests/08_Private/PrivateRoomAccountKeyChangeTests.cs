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
/// Account keys changing under a room (deleted, replaced, registered again), the room in the Archive, and the bodies of
/// <c>PUT /files/{fileId}/access</c> that the other suites do not cover. What a deleted or replaced account key does to the
/// records already issued is not defined by the SDK, so those tests pin only what is: membership stays, the two reads agree
/// with each other (a person is listed as missing a file exactly when they hold no record for it), and registering a key
/// grants nothing by itself. Key pairs carry ids of their own, because only a pair with an id can be told apart in a
/// record's <c>publicKeyId</c>.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomAccountKeyChangeTests(AspireAppFixture fixture) : PrivateRoomKeyTestBase(fixture)
{
    private static EncryptionKeyRequestDto NewKey(string tag, Guid? id = null) => new(id ?? Guid.Empty, $"{tag}-pk", $"{tag}-prv");

    private async Task<int> Put(User by, int fileId, string rawBody)
    {
        await _filesClient.Authenticate(by);
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Put, $"api/2.0/files/{fileId}/access", rawBody);
        await _filesClient.Authenticate(Owner);

        return (int)response.StatusCode;
    }

    [Fact]
    public async Task DeletingRegisteringAndReplacingAnAccountKey_LeavesThePeopleInTheRoom_GrantsNothingByItself_AndKeepsTheTwoReadsInAgreement()
    {
        var s = await BuildKeyScene(4);
        var (m1, m2, m3, m4) = (s.Members[0], s.Members[1], s.Members[2], s.Members[3]);
        var all = s.All;

        foreach (var f in all)
        {
            await GrantOne(Owner, Owner, f);
        }

        // m1 holds part of the files, the others all of them.
        foreach (var f in new[] { s.F1, s.F2 })
        {
            await GrantOne(Owner, m1, f);
        }

        foreach (var m in new[] { m2, m3, m4 })
        {
            foreach (var f in all)
            {
                await GrantOne(Owner, m, f);
            }
        }

        User[] everyone = [Owner, .. s.Members];
        await ExpectMissing(s.RoomId, new() { [m1.Id] = [s.F3] }, "start: only m1 lacks one file (control)");
        var m3Before = await AccountKeys(m3);
        var m4Before = await AccountKeys(m4);
        var bystandersBefore = await RecordsSnapshot([m3, m4], all);

        async Task Bystanders() => (await RecordsSnapshot([m3, m4], all)).Should().Be(bystandersBefore, "a bystander's record changed");

        // Deleting the key of a member with partial and with full access keeps them in the room.
        foreach (var m in new[] { m1, m2 })
        {
            await _filesClient.Authenticate(m);
            await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        }

        await _filesClient.Authenticate(Owner);
        (await AccountKeys(m1)).Should().BeEmpty("m1 holds no key now");
        (await AccountKeys(m2)).Should().BeEmpty("m2 holds no key now");
        var members = await Accesses(s.RoomId);
        members[m1.Id].Should().Be(FileShare.Read);
        members[m2.Id].Should().Be(FileShare.Read);

        // What happened to the old records is read, and the two reads agree.
        var afterDelete = await MissingKeys(s.RoomId);
        await ExpectMissingMatchesRecords(s.RoomId, everyone, all, "after the deletion");
        await Bystanders();

        var k1 = KidOf(1);
        var k2 = KidOf(2);

        // Registering a new key grants nothing: the files stay exactly as pending as they were.
        foreach (var (m, id, tag) in new[] { (m1, k1, "m1-new"), (m2, k2, "m2-new") })
        {
            await _filesClient.Authenticate(m);
            (await _privacyRoomApi.SetKeysWithHttpInfoAsync(NewKey(tag, id), TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.Created);
        }

        (await AccountKeys(m1)).Should().HaveCount(1);
        await _filesClient.Authenticate(Owner);
        (await MissingKeys(s.RoomId)).Should().BeEquivalentTo(afterDelete);

        // Replacing the key of a member who holds records changes the key and not the records.
        var recordsBefore = await RecordsSnapshot([m3], all);
        await _filesClient.Authenticate(m3);
        await _privacyRoomApi.ReplaceKeyAsync(NewKey("m3-replaced"), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        (await AccountKeys(m3)).Should().NotEqual(m3Before);
        (await RecordsSnapshot([m3], all)).Should().Be(recordsBefore);
        (await MissingKeys(s.RoomId)).Should().BeEquivalentTo(afterDelete);

        // New records for the new key name its id; part of the files first, then all.
        await Grant(Owner, s.F1, [(m1, Marker("new", m1.Id, s.F1), k1)]);
        var record = await OwnRecords(m1, s.F1);
        record.Select(r => r.PublicKeyId).Should().Equal(k1);
        record.Select(r => r.PrivateKeyEnc).Should().Equal(Marker("new", m1.Id, s.F1));
        await ExpectMissingMatchesRecords(s.RoomId, everyone, all, "after one file");

        foreach (var f in all)
        {
            await Grant(Owner, f, [(m1, Marker("new", m1.Id, f), k1), (m2, Marker("new", m2.Id, f), k2)]);
        }

        await ExpectMissing(s.RoomId, [], "everything restored");

        foreach (var f in all)
        {
            (await OwnRecords(m1, f)).Select(r => r.PublicKeyId).Should().Equal(k1);
            (await OwnRecords(m2, f)).Select(r => r.PublicKeyId).Should().Equal(k2);
        }

        // Replacing the key again and again: each round restores the records of that member and nobody else's.
        var current = k1;

        for (var round = 3; round <= 5; round++)
        {
            var next = KidOf(round);
            await _filesClient.Authenticate(m1);
            await _privacyRoomApi.DeleteKeysAsync(current, TestContext.Current.CancellationToken);
            (await _privacyRoomApi.SetKeysWithHttpInfoAsync(NewKey($"m1-r{round}", next), TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.Created);
            (await _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken)).Response.Select(k => k.Id).Should().Equal([next], $"round {round}: the key set");
            await _filesClient.Authenticate(Owner);
            await Grant(Owner, s.F1, [(m1, Marker($"r{round}", m1.Id, s.F1), next)]);
            (await OwnRecords(m1, s.F1)).Select(r => r.PublicKeyId).Should().Equal(next);
            current = next;
        }

        await Bystanders();
        (await AccountKeys(m4)).Should().Equal(m4Before, "m4's key was never touched");
    }

    [Fact]
    [Trait("Category", "Bug")]
    public async Task ARecordThatNamesAKeyTheAccountHasDeleted_IsRefusedAndNotStored()
    {
        // Same root as the open "publicKeyId of a key the account does not own" defect, but a different input: the id once
        // belonged to the account and the key is gone.
        var s = await BuildKeyScene(1);
        var m1 = s.Members[0];
        Guid live = KidOf(11), gone = KidOf(12);

        await _filesClient.Authenticate(m1);

        foreach (var id in new[] { live, gone })
        {
            await _privacyRoomApi.SetKeysAsync(NewKey($"m1-{id.ToString()[^2..]}", id), TestContext.Current.CancellationToken);
        }

        await _privacyRoomApi.DeleteKeysAsync(gone, TestContext.Current.CancellationToken);
        var ids = (await _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken)).Response.Select(k => k.Id).ToList();
        ids.Should().Contain(live).And.NotContain(gone, "the deleted key is gone, the live one stays");
        await _filesClient.Authenticate(Owner);

        // Control: a record naming the live key is accepted and stored.
        await Grant(Owner, s.F1, [(m1, Marker("live", m1.Id, s.F1), live)]);
        (await OwnRecords(m1, s.F1)).Select(r => r.PublicKeyId).Should().Equal(live);

        var status = await StatusOf(() => _filesApi.SetEncryptionInfoWithHttpInfoAsync(
            s.F2, [new AccessRequestKeyDto(m1.Id, gone, Marker("gone", m1.Id, s.F2))], TestContext.Current.CancellationToken));
        var stored = await OwnRecords(m1, s.F2);

        status.Should().BeInRange(400, 499, "a record naming a deleted key");
        stored.Should().BeEmpty("nothing was stored for the deleted key");
    }

    [Fact]
    public async Task ANullUserOrKeyId_IsRefusedAndStoredNowhere_AndAGuestIsSkipped()
    {
        var s = await BuildKeyScene(1);
        var m1 = s.Members[0];
        var guest = await InviteGuest();
        await _filesClient.Authenticate(Owner);

        foreach (var f in s.All)
        {
            await GrantOne(Owner, Owner, f);
        }

        await ExpectMissing(s.RoomId, new() { [m1.Id] = s.All }, "start (control)");

        (await Put(Owner, s.F1, """[{"userId":null,"publicKeyId":"00000000-0000-0000-0000-000000000000","privateKeyEnc":"null-user"}]"""))
            .Should().BeInRange(400, 499, "a null userId");
        (await Put(Owner, s.F1, $$"""[{"userId":"{{m1.Id}}","publicKeyId":null,"privateKeyEnc":"null-key"}]"""))
            .Should().BeInRange(400, 499, "a null publicKeyId");
        (await RecordMarker(m1, s.F1)).Should().BeNull("nothing was stored for m1");

        // A Guest cannot be a member of a private room, so a record for one is skipped.
        var invited = await StatusOf(() => _roomsApi.SetRoomSecurityWithHttpInfoAsync(
            s.RoomId,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = guest.Id, Access = FileShare.Read }], Notify = false },
            cancellationToken: TestContext.Current.CancellationToken));
        invited.Should().BeInRange(400, 499, "inviting a Guest");
        (await Accesses(s.RoomId)).Should().NotContainKey(guest.Id, "a Guest is not a member");

        await Grant(Owner, s.F1, [(guest, "for-a-guest", Guid.Empty)], guest.Id);
        (await MissingKeys(s.RoomId)).Should().NotContainKey(guest.Id);
        await _filesClient.Authenticate(guest);
        (await EncryptionInfoStatus(s.F1)).Should().Be(403);
        await _filesClient.Authenticate(Owner);
    }

    /// <summary>A record for a member who holds no account key: the spec is silent, so whatever the server decides, the answer matches what was stored.</summary>
    [Fact]
    public async Task ARecordForAMemberWhoHoldsNoAccountKey_TheAnswerMatchesWhatWasStored_AndNobodyElsesRecordsMove()
    {
        var s = await BuildKeyScene(2);
        var (m1, m2) = (s.Members[0], s.Members[1]);
        var files = s.All;

        foreach (var f in files)
        {
            await GrantOne(Owner, Owner, f);
        }

        foreach (var f in new[] { s.F1, s.F2 })
        {
            await GrantOne(Owner, m2, f);
        }

        await _filesClient.Authenticate(m1);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        (await AccountKeys(m1)).Should().BeEmpty("m1 holds no key (control)");

        User[] people = [Owner, m1, m2];
        var before = await RecordsSnapshot(people, files);
        (await OwnRecords(m2, s.F1)).Should().HaveCount(1, "m2 holds a record (control)");
        var othersBefore = await RecordsSnapshot([Owner, m2], files);

        int status;
        List<Guid>? skippedIds = null;

        try
        {
            var response = await _filesApi.SetEncryptionInfoWithHttpInfoAsync(
                s.F1, [new AccessRequestKeyDto(m1.Id, Guid.Empty, "for-a-keyless-member")], TestContext.Current.CancellationToken);
            status = (int)response.StatusCode;
            skippedIds = response.Data.Response.SkippedUserIds;
        }
        catch (ApiException exception)
        {
            status = exception.ErrorCode;
        }

        status.Should().BeLessThan(500, "a record for a member without an account key");

        var after = await RecordsSnapshot(people, files);
        (await RecordsSnapshot([Owner, m2], files)).Should().Be(othersBefore, "somebody else's record changed");

        if (status == 200)
        {
            skippedIds.Should().NotBeNull();

            if (skippedIds!.Contains(m1.Id))
            {
                after.Should().Be(before, "skipped, yet a record was stored");
            }
            else
            {
                skippedIds.Should().BeEmpty("stored, yet others reported skipped");
                (await OwnRecords(m1, s.F1)).Should().ContainSingle().Which.PrivateKeyEnc.Should().Be("for-a-keyless-member", "stored, so exactly that record is there");
            }
        }
        else
        {
            status.Should().BeInRange(400, 499);
            after.Should().Be(before, "refused, yet a record changed");
        }

        await ExpectMissingMatchesRecords(s.RoomId, people, files, "keyless recipient");
        (await Accesses(s.RoomId))[m1.Id].Should().Be(FileShare.Read);

        // The public keys of the file never list a member who holds no key.
        (await _sharingApi.GetEncryptionAccessAsync(s.F1, TestContext.Current.CancellationToken)).Response.Select(k => k.UserId).Should().NotContain(m1.Id);
    }

    [Fact]
    public async Task AnArchivedRoom_RefusesMissingAccessAndHandingKeysOut_NothingChanges_AndEverythingWorksAgainAfterTheRestore()
    {
        var s = await BuildKeyScene(2);
        var (m1, m2) = (s.Members[0], s.Members[1]);
        var all = s.All;

        foreach (var f in all)
        {
            await GrantOne(Owner, Owner, f);
        }

        foreach (var f in new[] { s.F1, s.F2 })
        {
            await GrantOne(Owner, m1, f);
        }

        Dictionary<Guid, int[]> pending = new() { [m1.Id] = [s.F3], [m2.Id] = all };
        await ExpectMissing(s.RoomId, pending, "before the archive (control)");
        (await StatusOf(() => _privacyRoomApi.GetRoomCandidateKeysWithHttpInfoAsync(s.RoomId, [m1.Id], TestContext.Current.CancellationToken))).Should().Be(200, "candidates before the archive (control)");

        User[] people = [Owner, m1, m2];
        var members = await MembersText(s.RoomId);
        var keys = new List<List<string>>();

        foreach (var p in people)
        {
            keys.Add(await AccountKeys(p));
        }

        var recordsBefore = await RecordsSnapshot(people, all);
        recordsBefore.Should().NotBeEmpty();

        await ArchiveAndWait(s.RoomId);

        (await StatusOf(() => _privacyRoomApi.GetRoomMissingFileKeysWithHttpInfoAsync(s.RoomId, cancellationToken: TestContext.Current.CancellationToken))).Should().BeInRange(400, 499, "missing access in the Archive");
        (await StatusOf(() => _privacyRoomApi.GetRoomCandidateKeysWithHttpInfoAsync(s.RoomId, [m1.Id], TestContext.Current.CancellationToken))).Should().BeInRange(400, 499, "candidates in the Archive");

        (await Put(Owner, s.F3, $$"""[{"userId":"{{m1.Id}}","publicKeyId":"00000000-0000-0000-0000-000000000000","privateKeyEnc":"ARCHIVED-add"}]""")).Should().Be(403, "a first record in the Archive");
        (await Put(Owner, s.F1, $$"""[{"userId":"{{m1.Id}}","publicKeyId":"00000000-0000-0000-0000-000000000000","privateKeyEnc":"ARCHIVED-replace"}]""")).Should().Be(403, "replacing a record in the Archive");
        (await RecordsSnapshot(people, all)).Should().Be(recordsBefore);

        (await MembersText(s.RoomId)).Should().Be(members);

        for (var i = 0; i < people.Length; i++)
        {
            (await AccountKeys(people[i])).Should().Equal(keys[i]);
        }

        await UnarchiveAndWait(s.RoomId);

        await ExpectMissing(s.RoomId, pending, "after the restore");
        (await RecordsSnapshot(people, all)).Should().Be(recordsBefore);
        await GrantOne(Owner, m1, s.F3);
        await Grant(Owner, s.F1, [(m2, Marker("k", m2.Id, s.F1), Guid.Empty)]);
        (await MissingKeys(s.RoomId)).Should().BeEquivalentTo(new SortedDictionary<Guid, int[]> { [m2.Id] = [s.F2, s.F3] });
    }
}
