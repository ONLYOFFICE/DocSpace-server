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
/// <c>PUT /files/{fileId}/access</c>: the first hand-out of file keys after a file is created, and handing them out again.
/// The call replaces the records of the accounts it names and leaves every other record as it is.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomKeyDistributionTests(AspireAppFixture fixture) : PrivateRoomKeyTestBase(fixture)
{
    [Fact]
    public async Task TheUploadersFirstHandOut_AManagersPartialOne_AndAFileNobodyWasGranted_StayIndependent()
    {
        // As in TS: the arena has no Editor, so the whole room's missing access is exactly these five people.
        var a = await BuildKeyArena([.. _keyDefs.Where(d => d.Key != "editor")]);
        User[] everyone = [a["owner"], a["mgr"], a["ccAuthor"], a["ccOther"], a["reader"]];
        Guid[] ids = [.. everyone.Select(m => m.Id)];

        var fCC = (await UploadAs(a["ccAuthor"], a.Room)).Id;
        var fMgr = (await UploadAs(a["mgr"], a.Sub)).Id;
        var fOwn = (await UploadAs(Owner, a.Room)).Id;

        var membersBefore = await MembersText(a.Room);
        var keysBefore = new List<List<string>>();

        foreach (var m in everyone)
        {
            keysBefore.Add(await AccountKeys(m));
        }

        foreach (var m in everyone)
        {
            foreach (var f in new[] { fCC, fMgr, fOwn })
            {
                (await RecordMarker(m, f)).Should().BeNull($"{m.Id} / {f}");
            }
        }

        await ExpectMissing(a.Room, ids.ToDictionary(id => id, _ => new[] { fCC, fMgr, fOwn }), "every upload leaves everybody pending");

        // The uploader hands the file key out to everybody holding an account key.
        await Grant(a["ccAuthor"], fCC, everyone.Select(m => (m, Marker("up", m.Id, fCC), Guid.Empty)));

        foreach (var m in everyone)
        {
            (await RecordMarker(m, fCC)).Should().Be(Marker("up", m.Id, fCC));
        }

        var firstFile = await RecordsSnapshot(everyone, fCC);

        // A room manager hands a nested file out to two people only.
        await Grant(a["mgr"], fMgr, [(a["mgr"], Marker("mg", a["mgr"].Id, fMgr), Guid.Empty), (a["ccAuthor"], Marker("mg", a["ccAuthor"].Id, fMgr), Guid.Empty)]);
        (await RecordMarker(a["mgr"], fMgr)).Should().Be(Marker("mg", a["mgr"].Id, fMgr));
        (await RecordMarker(a["ccAuthor"], fMgr)).Should().Be(Marker("mg", a["ccAuthor"].Id, fMgr));

        foreach (var m in new[] { a["owner"], a["ccOther"], a["reader"] })
        {
            (await RecordMarker(m, fMgr)).Should().BeNull();
        }

        // The owner grants a key to the author alone.
        await GrantOne(Owner, Owner, fOwn, "ow");

        await ExpectMissing(
            a.Room,
            new()
            {
                [a["owner"].Id] = [fMgr],
                [a["mgr"].Id] = [fOwn],
                [a["ccAuthor"].Id] = [fOwn],
                [a["ccOther"].Id] = [fMgr, fOwn],
                [a["reader"].Id] = [fMgr, fOwn]
            },
            "exact pending state of all three files");
        (await RecordsSnapshot(everyone, fCC)).Should().Be(firstFile, "the first file's records changed");

        (await MembersText(a.Room)).Should().Be(membersBefore);

        for (var i = 0; i < everyone.Length; i++)
        {
            (await AccountKeys(everyone[i])).Should().Equal(keysBefore[i]);
        }
    }

    [Fact]
    public async Task GivingKeysAgain_ReplacesOnlyThePeopleNamed_AndTouchesNothingElse()
    {
        var s = await BuildKeyScene(3);
        var (m1, m2, m3) = (s.Members[0], s.Members[1], s.Members[2]);
        User[] people = [Owner, m1, m2, m3];
        var file = s.F2;

        await Grant(Owner, file, people.Select(p => (p, Marker("a", p.Id, file), Guid.Empty)));
        var members = await MembersText(s.RoomId);
        var keys = new List<List<string>>();

        foreach (var p in people)
        {
            keys.Add(await AccountKeys(p));
        }

        var fileBefore = await FileFingerprint(file);
        var before = await RecordsSnapshot(people, file);

        foreach (var p in people)
        {
            (await OwnRecords(p, file)).Should().ContainSingle("one record each (control)");
        }

        // The same set sent again leaves one identical record per person.
        await Grant(Owner, file, people.Select(p => (p, Marker("a", p.Id, file), Guid.Empty)));
        (await RecordsSnapshot(people, file)).Should().Be(before);

        // A subset replaces its own records and no other.
        await Grant(Owner, file, [(m1, Marker("b", m1.Id, file), Guid.Empty), (m2, Marker("b", m2.Id, file), Guid.Empty)]);
        (await RecordMarker(m1, file)).Should().Be(Marker("b", m1.Id, file));
        (await RecordMarker(m2, file)).Should().Be(Marker("b", m2.Id, file));
        (await RecordMarker(m3, file)).Should().Be(Marker("a", m3.Id, file));
        (await RecordMarker(Owner, file)).Should().Be(Marker("a", Owner.Id, file));

        // A request that names nobody changes nothing.
        var snapshot = await RecordsSnapshot(people, file);
        (await _filesApi.SetEncryptionInfoWithHttpInfoAsync(file, [], TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await RecordsSnapshot(people, file)).Should().Be(snapshot);

        (await FileFingerprint(file)).Should().Be(fileBefore);
        (await MembersText(s.RoomId)).Should().Be(members);

        for (var i = 0; i < people.Length; i++)
        {
            (await AccountKeys(people[i])).Should().Equal(keys[i]);
        }

        foreach (var other in new[] { s.F1, s.F3 })
        {
            foreach (var p in people)
            {
                (await RecordMarker(p, other)).Should().BeNull();
            }
        }
    }

    [Fact]
    public async Task AGrantThatFails_StoresNothing_TheSameGrantSentAgainFinishesTheJob_AndAFailingFileOfASeriesLeavesItsNeighboursAlone()
    {
        var s = await BuildKeyScene(1);
        var m1 = s.Members[0];

        foreach (var f in s.All)
        {
            await GrantOne(Owner, Owner, f);
        }

        await ExpectMissing(s.RoomId, new() { [m1.Id] = s.All }, "m1 pending for every file (control)");

        // The series a client sends: one request per file. The middle one is malformed.
        await GrantOne(Owner, m1, s.F1);
        using var failed = await SendRawPrivacyRoomRequest(
            HttpMethod.Put,
            $"api/2.0/files/{s.F2}/access",
            """[{"userId":"not-a-guid","publicKeyId":"00000000-0000-0000-0000-000000000000","privateKeyEnc":"x"}]""");
        failed.StatusCode.Should().Be(HttpStatusCode.BadRequest, "the malformed request is refused");
        await GrantOne(Owner, m1, s.F3);

        await ExpectMissing(s.RoomId, new() { [m1.Id] = [s.F2] }, "the refused file is still pending, its neighbours are done");
        (await RecordMarker(m1, s.F2)).Should().BeNull();
        (await RecordMarker(m1, s.F1)).Should().Be(Marker("k", m1.Id, s.F1));
        (await RecordMarker(m1, s.F3)).Should().Be(Marker("k", m1.Id, s.F3));
        var neighbours = await RecordsSnapshot([m1], s.F1, s.F3);

        await GrantOne(Owner, m1, s.F2, "retry");
        await ExpectMissing(s.RoomId, [], "nothing is missing any more");
        (await RecordMarker(m1, s.F2)).Should().Be(Marker("retry", m1.Id, s.F2));
        (await RecordsSnapshot([m1], s.F1, s.F3)).Should().Be(neighbours, "the retry altered the neighbours' records");
    }
}
