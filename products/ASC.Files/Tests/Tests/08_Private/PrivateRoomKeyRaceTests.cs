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
/// <c>PUT /files/{fileId}/access</c> at the same time as other requests: the same pair twice, different people, different
/// files, and a grant racing a removal, a deletion, a key deletion, a key replacement, a demotion of its caller and the
/// archiving of the room. The shared client carries one identity, so a request of another identity goes through a
/// <see cref="FilesSession"/> of its own.
/// </summary>
[Trait("Category", "Concurrency")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomKeyRaceTests(AspireAppFixture fixture) : PrivateRoomKeyTestBase(fixture)
{
    private async Task<(int Status, List<Guid>? Skipped)> Put(FilesApi api, int fileId, User who, string tag)
    {
        try
        {
            var response = await api.SetEncryptionInfoWithHttpInfoAsync(
                fileId, [new AccessRequestKeyDto(who.Id, Guid.Empty, Marker(tag, who.Id, fileId))], TestContext.Current.CancellationToken);

            return ((int)response.StatusCode, response.Data.Response.SkippedUserIds);
        }
        catch (ApiException exception)
        {
            return (exception.ErrorCode, null);
        }
    }

    private async Task<FilesSession> SessionOf(User user)
    {
        var session = CreateFilesSession();
        await session.Client.Authenticate(user);

        return session;
    }

    [Fact]
    public async Task ParallelGrants_ToTheSamePair_ToDifferentPeopleAndToDifferentFiles_EndInOneConsistentState()
    {
        var s = await BuildKeyScene(3);
        var (m1, m2, m3) = (s.Members[0], s.Members[1], s.Members[2]);

        foreach (var f in s.All)
        {
            await GrantOne(Owner, Owner, f);
        }

        // 1. The same pair twice, 2. two people on one file, 3. two files of one person.
        var results = await Task.WhenAll(
            Put(_filesApi, s.F1, m1, "a"),
            Put(_filesApi, s.F1, m1, "b"),
            Put(_filesApi, s.F2, m2, "c"),
            Put(_filesApi, s.F2, m3, "d"),
            Put(_filesApi, s.F3, m2, "e"),
            Put(_filesApi, s.F1, m2, "f"));

        results.Select(r => r.Status).Should().OnlyContain(status => status == 200);

        (await RecordMarker(m1, s.F1)).Should().BeOneOf(Marker("a", m1.Id, s.F1), Marker("b", m1.Id, s.F1));
        (await RecordMarker(m2, s.F2)).Should().Be(Marker("c", m2.Id, s.F2));
        (await RecordMarker(m3, s.F2)).Should().Be(Marker("d", m3.Id, s.F2));
        (await RecordMarker(m2, s.F3)).Should().Be(Marker("e", m2.Id, s.F3));
        (await RecordMarker(m2, s.F1)).Should().Be(Marker("f", m2.Id, s.F1));
        (await RecordMarker(m3, s.F1)).Should().BeNull();
        (await RecordMarker(m1, s.F2)).Should().BeNull();

        (await MissingKeys(s.RoomId)).Should().BeEquivalentTo(new SortedDictionary<Guid, int[]>
        {
            [m1.Id] = [s.F2, s.F3],
            [m3.Id] = [s.F1, s.F3]
        });
    }

    [Fact]
    public async Task AGrantRacingARemoval_ADeletion_AKeyDeletion_AndAKeyReplacement_EndsInAConsistentState_AndMovesNobodyElsesRecords()
    {
        var s = await BuildKeyScene(3);
        var (m1, m2, m3) = (s.Members[0], s.Members[1], s.Members[2]);
        User[] everyone = [Owner, m1, m2, m3];
        var all = s.All;

        foreach (var f in all)
        {
            await GrantOne(Owner, Owner, f);
        }

        // m2 and m3 hold the root file; m1 holds nothing.
        await GrantOne(Owner, m2, s.F1);
        await GrantOne(Owner, m3, s.F1);
        Dictionary<Guid, int[]> baseline = new() { [m1.Id] = all, [m2.Id] = [s.F2, s.F3], [m3.Id] = [s.F2, s.F3] };
        await ExpectMissing(s.RoomId, baseline, "baseline (control)");
        var baselineMap = await RecordsMap(everyone, all);
        var baselineRecords = JsonSerializer.Serialize(baselineMap);

        async Task OthersUnchanged(User except, string label)
        {
            var prefix = $"{except.Id}/";
            var now = (await RecordsMap(everyone, all)).Where(e => !e.Key.StartsWith(prefix, StringComparison.Ordinal));
            var was = baselineMap.Where(e => !e.Key.StartsWith(prefix, StringComparison.Ordinal));

            now.Should().BeEquivalentTo(was, $"{label}: somebody else's record moved");
        }

        // A grant racing the removal of its recipient: the removed member ends with no record.
        for (var round = 0; round < 3; round++)
        {
            var grant = await RaceAsync(
                () => Put(_filesApi, s.F1, m1, "race"),
                () => _roomsApi.SetRoomSecurityAsync(
                    s.RoomId,
                    new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = m1.Id, Access = FileShare.None }], Notify = false },
                    cancellationToken: TestContext.Current.CancellationToken));

            // The owner may always grant; a recipient who lost the file by then is skipped, not an error.
            grant.Status.Should().Be(200, $"grant (round {round})");
            grant.Skipped.Should().NotBeNull();
            grant.Skipped!.Where(id => id != m1.Id).Should().BeEmpty($"round {round}: somebody else was skipped");
            (await Accesses(s.RoomId)).Should().NotContainKey(m1.Id);

            // Invited again, the member is worked out afresh: no record from the race survives.
            await InviteToRoom(s.RoomId, m1, FileShare.Read);
            (await OwnRecords(m1, s.F1)).Should().BeEmpty($"round {round}: a record survived the removal");
            await ExpectMissing(s.RoomId, baseline, $"round {round}: after the removal race");
            await OthersUnchanged(m1, $"round {round}");
        }

        // A grant racing the deletion of its file.
        var doomed = (await UploadBytes(s.RoomId)).Id;
        await GrantOne(Owner, Owner, doomed);
        var racing = await RaceAsync(() => Put(_filesApi, doomed, m2, "race"), () => DeleteFileAndWait(doomed));
        racing.Status.Should().BeOneOf([200, 403], "granted before the deletion, or refused because the file was already gone");

        foreach (var files in (await MissingKeys(s.RoomId)).Values)
        {
            files.Should().NotContain(doomed, "the deleted file is still listed");
        }

        await ExpectMissing(s.RoomId, baseline, "after the deletion race: nothing but the deleted file changed");
        (await RecordsSnapshot(everyone, all)).Should().Be(baselineRecords);

        // A grant racing the deletion of the recipient's key.
        baselineMap = await RecordsMap(everyone, all);
        var m2Session = await SessionOf(m2);
        var grantVsDelete = await RaceAsync(
            () => Put(_filesApi, s.F2, m2, "race"),
            () => m2Session.PrivacyRoom.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken));
        grantVsDelete.Status.Should().Be(200, "the racing grant");
        (await AccountKeys(m2)).Should().BeEmpty();
        // Stored exactly as sent, or not stored: never a damaged or foreign record.
        var stored = await OwnRecords(m2, s.F2);
        (stored.Count == 0 || stored.SequenceEqual([new KeyRecord(m2.Id, s.F2, Guid.Empty, Marker("race", m2.Id, s.F2))]))
            .Should().BeTrue($"stored exactly as sent or not at all, but found {JsonSerializer.Serialize(stored)}");
        await ExpectMissingMatchesRecords(s.RoomId, everyone, all, "after the key deletion race");
        await OthersUnchanged(m2, "after the key deletion race");
        (await Accesses(s.RoomId))[m2.Id].Should().Be(FileShare.Read);

        // A grant racing the replacement of the recipient's key.
        baselineMap = await RecordsMap(everyone, all);
        var keyBefore = await AccountKeys(m3);
        var m3Session = await SessionOf(m3);
        var grantVsReplace = await RaceAsync(
            () => Put(_filesApi, s.F2, m3, "race"),
            () => m3Session.PrivacyRoom.ReplaceKeyAsync(new EncryptionKeyRequestDto(Guid.Empty, "m3-raced-pk", "m3-raced-prv"), TestContext.Current.CancellationToken));
        grantVsReplace.Status.Should().Be(200);
        (await AccountKeys(m3)).Should().NotEqual(keyBefore, "the key was replaced");
        // Replacing a key leaves records alone, so the grant stands exactly as sent.
        (await OwnRecords(m3, s.F2)).Should().BeEquivalentTo([new KeyRecord(m3.Id, s.F2, Guid.Empty, Marker("race", m3.Id, s.F2))]);
        await ExpectMissingMatchesRecords(s.RoomId, everyone, all, "after the key replacement race");
        await OthersUnchanged(m3, "after the key replacement race");
    }

    [Fact]
    public async Task AGrantRacingTheDemotionOfItsCallerOrTheArchivingOfTheRoom_EndsInAStateThatMatchesWhatTheCallerWasTold()
    {
        var s = await BuildKeyScene(2);
        var (issuer, target) = (s.Members[0], s.Members[1]);

        foreach (var f in s.All)
        {
            await GrantOne(Owner, Owner, f);
        }

        await InviteToRoom(s.RoomId, issuer, FileShare.ContentCreator);
        var session = await SessionOf(issuer);
        (await Put(session.Files, s.F1, target, "control")).Status.Should().Be(200, "as a ContentCreator (control)");
        User[] people = [Owner, issuer, target];
        var control = await RecordsSnapshot(people, s.F1);

        // What the caller was told must be what is stored: 200 and the exact record, or 403 and nothing.
        async Task MatchesTheAnswer((int Status, List<Guid>? Skipped) r, int fileId, string tag)
        {
            r.Status.Should().BeOneOf([200, 403], "the racing grant");
            var records = await OwnRecords(target, fileId);

            if (r.Status == 200)
            {
                r.Skipped.Should().BeEmpty("a stored grant skipped somebody");
                records.Should().BeEquivalentTo([new KeyRecord(target.Id, fileId, Guid.Empty, Marker(tag, target.Id, fileId))]);
            }
            else
            {
                records.Should().BeEmpty("refused, yet a record was stored");
            }
        }

        // Racing a demotion to Read.
        var r1 = await RaceAsync(
            () => Put(session.Files, s.F2, target, "demote"),
            () => _roomsApi.SetRoomSecurityAsync(
                s.RoomId,
                new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = issuer.Id, Access = FileShare.Read }], Notify = false },
                cancellationToken: TestContext.Current.CancellationToken));
        await MatchesTheAnswer(r1, s.F2, "demote");
        (await Put(session.Files, s.F3, target, "after")).Status.Should().Be(403, "once the demotion is done the same call is refused");
        (await OwnRecords(target, s.F3)).Should().BeEmpty();
        (await RecordsSnapshot(people, s.F1)).Should().Be(control, "the earlier record moved");

        // Racing the archiving of the room.
        await InviteToRoom(s.RoomId, issuer, FileShare.ContentCreator);
        var r2 = await RaceAsync(
            () => Put(session.Files, s.F3, target, "archive"),
            () => _roomsApi.ArchiveRoomAsync(s.RoomId, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken));
        await WaitLongOperation();
        (await _roomsApi.GetRoomInfoAsync(s.RoomId, TestContext.Current.CancellationToken)).Response.RootFolderType.Should().Be(FolderType.Archive, "the room is in the Archive");
        await MatchesTheAnswer(r2, s.F3, "archive");
        (await Put(session.Files, s.F2, target, "after-archive")).Status.Should().Be(403);
        (await RecordsSnapshot(people, s.F1)).Should().Be(control, "the earlier record moved");
        await UnarchiveAndWait(s.RoomId);
    }

    /// <summary>Starts both requests at once and returns the answer of the first; the second only has to finish.</summary>
    private static async Task<T> RaceAsync<T>(Func<Task<T>> first, Func<Task> second)
    {
        var a = first();
        var b = second();
        await Task.WhenAll(a, b);

        return await a;
    }
}
