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
/// Who may write and who may read the file key records of a private room, and what a person can do to the records of a file
/// somebody else created. <c>PUT /files/{fileId}/access</c> needs read access to the file and the right to create content in
/// the room; a caller without that right is refused with 403. <c>GET /privacyroom/{roomId}/access/missing</c> and
/// <c>/access/candidates</c> need the right to change the room's access. The contract does not say whether the author of a file
/// is the only ContentCreator who may replace records on it, so the ContentCreator study pins only what the contract fixes (a
/// refusal stores nothing, unnamed records stay, a demoted member is refused).
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomKeyForeignTests(AspireAppFixture fixture) : PrivateRoomKeyTestBase(fixture)
{
    private static readonly (string Key, EmployeeType Type, FileShare Local)[] _defs = [.. _keyDefs, ("exc", EmployeeType.User, FileShare.Read)];

    private static readonly string[] _everyoneKeys = ["owner", "mgr", "ccAuthor", "ccOther", "editor", "reader"];

    private static AccessRequestKeyDto Entry(User who, string text, Guid? keyId = null) => new(who.Id, keyId ?? Guid.Empty, text);

    private Task<int> Overwrite(int fileId, params AccessRequestKeyDto[] entries) =>
        StatusOf(() => _filesApi.SetEncryptionInfoWithHttpInfoAsync(fileId, [.. entries], TestContext.Current.CancellationToken));

    /// <summary>The status and the text of a call: the body on success, the error content when the SDK throws.</summary>
    private static async Task<(int Status, string Text)> TextOf<T>(Func<Task<ApiResponse<T>>> call)
    {
        try
        {
            var response = await call();

            return ((int)response.StatusCode, response.RawContent ?? string.Empty);
        }
        catch (ApiException exception)
        {
            return (exception.ErrorCode, exception.ErrorContent?.ToString() ?? string.Empty);
        }
    }

    [Fact]
    public async Task PeopleOutsideTheRoom_ARemovedMember_AGuest_AndAnAnonymousCaller_AreRefused_AndNothingChanges()
    {
        var a = await BuildKeyArena(_defs);
        var everyone = _everyoneKeys.Select(k => a[k]).ToArray();
        var file = (await UploadAs(a["ccAuthor"], a.Room)).Id;
        await Grant(Owner, file, everyone.Select(p => (p, Marker("orig", p.Id, file), Guid.Empty)));

        var dsaOut = await KeyedMember(EmployeeType.DocSpaceAdmin);
        var userOut = await KeyedMember(EmployeeType.User);
        var guest = await InviteGuest();
        var exc = a["exc"];
        await InviteToRoom(a.Room, exc, FileShare.None);
        (await Accesses(a.Room)).Should().NotContainKey(exc.Id, "removed");

        var membersBefore = await MembersText(a.Room);
        var fileBefore = await FileFingerprint(file);
        var target = a["reader"];
        var stateBefore = await RecordsSnapshot(everyone, file);

        foreach (var p in everyone)
        {
            (await OwnRecords(p, file)).Select(r => r.PrivateKeyEnc).Should().Equal([Marker("orig", p.Id, file)], $"the record of {p.Id} is in place (control)");
        }

        (string Name, User? Who, int Status)[] callers =
        [
            ("a DocSpaceAdmin who is not a member", dsaOut, 403),
            ("a User who is not a member", userOut, 403),
            ("a removed member", exc, 403),
            ("a Guest", guest, 403),
            ("an anonymous caller", null, 401)
        ];

        foreach (var (name, who, status) in callers)
        {
            await _filesClient.Authenticate(who);
            (await StatusOf(() => _privacyRoomApi.GetRoomMissingFileKeysWithHttpInfoAsync(a.Room, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(status, $"{name}: missing access");
            (await StatusOf(() => _privacyRoomApi.GetRoomCandidateKeysWithHttpInfoAsync(a.Room, [target.Id], TestContext.Current.CancellationToken))).Should().Be(status, $"{name}: candidates");
            (await Overwrite(file, Entry(target, "FORGED-by-outsider"))).Should().Be(status, $"{name}: overwriting a record");
            (await EncryptionInfoStatus(file)).Should().Be(status, $"{name}: reading the file's records");
        }

        await _filesClient.Authenticate(Owner);
        (await RecordsSnapshot(everyone, file)).Should().Be(stateBefore, "nothing was written");
        (await MembersText(a.Room)).Should().Be(membersBefore);
        (await FileFingerprint(file)).Should().Be(fileBefore);

        // Control: the same calls work for the owner and for a room manager.
        foreach (var who in new[] { a["owner"], a["mgr"] })
        {
            await _filesClient.Authenticate(who);
            (await StatusOf(() => _privacyRoomApi.GetRoomMissingFileKeysWithHttpInfoAsync(a.Room, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(200);
            await Grant(who, file, [(target, Marker("by", target.Id, file), Guid.Empty)]);
            (await RecordMarker(target, file)).Should().Be(Marker("by", target.Id, file));
        }
    }

    [Fact]
    public async Task AnEditorAndAReadMember_CannotReplaceARecordThatExists_AndTheOwnerAndAManagerCan()
    {
        var a = await BuildKeyArena(_defs);
        var everyone = _everyoneKeys.Select(k => a[k]).ToArray();
        var file = (await UploadAs(a["ccAuthor"], a.Room)).Id;
        await Grant(Owner, file, everyone.Select(p => (p, Marker("orig", p.Id, file), Guid.Empty)));
        var target = a["ccOther"];
        var untouched = await RecordsSnapshot(everyone, file);

        foreach (var key in new[] { "editor", "reader" })
        {
            await _filesClient.Authenticate(a[key]);
            var status = await Overwrite(file, Entry(target, $"FORGED-{key}"));

            status.Should().BeInRange(400, 499, $"{key} replaces a record");

            if (key == "reader")
            {
                status.Should().Be(403, "a Read member");
            }

            (await RecordsSnapshot(everyone, file)).Should().Be(untouched, $"{key}: no record changed");
        }

        foreach (var key in new[] { "owner", "mgr" })
        {
            await Grant(a[key], file, [(target, Marker($"by-{key}", target.Id, file), Guid.Empty)]);
            (await RecordMarker(target, file)).Should().Be(Marker($"by-{key}", target.Id, file), $"{key} replaced it");
        }
    }

    [Fact]
    public async Task ASecondContentCreator_OnTheRecordsOfAnotherAuthorsFile_TheContractsInvariantsHold()
    {
        var a = await BuildKeyArena(_defs);
        var everyone = _everyoneKeys.Select(k => a[k]).ToArray();
        User author = a["ccAuthor"], other = a["ccOther"], reader = a["reader"], owner = a["owner"];

        async Task<int> Fresh()
        {
            var file = (await UploadAs(author, a.Room)).Id;
            await Grant(Owner, file, everyone.Select(p => (p, Marker("orig", p.Id, file), Guid.Empty)));

            return file;
        }

        // A key pair of the Editor with an id of its own, to name in somebody else's record.
        var editorKeyId = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444");
        await _filesClient.Authenticate(a["editor"]);
        await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(editorKeyId, "editor-second-pk", "editor-second-prv"), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        var cases = new (string Id, User Who, Func<AccessRequestKeyDto[]> Body)[]
        {
            ("a record for an existing member", other, () => [Entry(reader, "X-01")]),
            ("the room owner's record", other, () => [Entry(owner, "X-03")]),
            ("the author's record", other, () => [Entry(author, "X-04")]),
            ("the caller's own record", other, () => [Entry(other, "X-05")]),
            ("the whole set", other, () => [.. everyone.Select(p => Entry(p, $"X-06-{p.Id}"))]),
            ("an empty list", other, () => []),
            ("a subset (two people)", other, () => [Entry(reader, "X-08a"), Entry(a["editor"], "X-08b")]),
            ("another publicKeyId", other, () => [Entry(reader, "X-09", Guid.Parse("99999999-9999-9999-9999-999999999999"))]),
            ("a publicKeyId that belongs to somebody else", other, () => [Entry(reader, "X-10", editorKeyId)]),
            ("control: the author, their own key", author, () => [Entry(author, "X-AUTHOR")]),
            ("control: a room manager", a["mgr"], () => [Entry(reader, "X-MGR")]),
            ("control: the owner", owner, () => [Entry(reader, "X-OWNER")])
        };

        foreach (var (id, who, bodyOf) in cases)
        {
            var file = await Fresh();
            var body = bodyOf();
            var before = await RecordsSnapshot(everyone, file);
            await _filesClient.Authenticate(who);
            var status = await Overwrite(file, body);
            await _filesClient.Authenticate(Owner);
            var after = await RecordsSnapshot(everyone, file);
            var named = body.Select(b => b.UserId).ToHashSet();

            status.Should().BeLessThan(500, id);

            foreach (var p in everyone.Where(p => !named.Contains(p.Id)))
            {
                (await OwnRecords(p, file)).Should().BeEquivalentTo(JsonSerializer.Deserialize<Dictionary<string, List<KeyRecord>>>(before)![$"{p.Id}/{file}"], $"{id}: {p.Id} was not named, so the record stays");
            }

            if (status != 200 || body.Length == 0)
            {
                after.Should().Be(before, $"{id}: a refused request or an empty list stores nothing");
            }

            if (id.StartsWith("control", StringComparison.Ordinal))
            {
                status.Should().Be(200, id);
                (await RecordMarker(everyone.Single(p => p.Id == body[0].UserId), file)).Should().StartWith("X-", id);
            }
        }

        // A ContentCreator who is demoted is refused, and nothing is stored.
        foreach (var demoted in new[] { FileShare.Read, FileShare.Editing })
        {
            await InviteToRoom(a.Room, other, demoted);
            var file = await Fresh();
            var before = await RecordsSnapshot(everyone, file);
            await _filesClient.Authenticate(other);
            var status = await Overwrite(file, Entry(reader, $"X-DEMOTED-{demoted}"));
            await _filesClient.Authenticate(Owner);

            status.Should().BeInRange(400, 499, $"demoted to {demoted}");

            if (demoted == FileShare.Read)
            {
                status.Should().Be(403);
            }

            (await RecordsSnapshot(everyone, file)).Should().Be(before, $"demoted to {demoted}: nothing changed");
        }
    }

    [Fact]
    public async Task NobodyReceivesAnotherPersonsSealedKey_InAnAnswerOrInAnError_AndRightsChangesCutAccessAtOnce()
    {
        var a = await BuildKeyArena(_defs);
        var everyone = _everyoneKeys.Select(k => a[k]).ToArray();
        var file = (await UploadAs(a["ccAuthor"], a.Room)).Id;
        static string Secret(User p) => $"SEALED-{p.Id}";
        await Grant(Owner, file, everyone.Select(p => (p, Secret(p), Guid.Empty)));

        // A second private room, with a record of its own for the same people.
        var roomB = await OwnerRoom();

        foreach (var p in everyone.Where(x => x != Owner))
        {
            await InviteToRoom(roomB, p, FileShare.Read);
        }

        var fileB = (await UploadBytes(roomB)).Id;
        await Grant(Owner, fileB, everyone.Select(p => (p, $"ROOMB-{p.Id}", Guid.Empty)));

        static List<string> Leak(string text, params string[] allowed) =>
            [.. Regex.Matches(text, "SEALED-[0-9a-f-]{36}|ROOMB-[0-9a-f-]{36}").Select(m => m.Value).Where(v => !allowed.Contains(v))];

        foreach (var p in everyone)
        {
            await _filesClient.Authenticate(p);
            var info = await TextOf(() => _filesApi.GetEncryptionInfoWithHttpInfoAsync(file, TestContext.Current.CancellationToken));
            info.Status.Should().Be(200, $"{p.Id}: records");
            Leak(info.Text, Secret(p)).Should().BeEmpty($"{p.Id}: records");
            info.Text.Should().Contain(Secret(p));

            var keys = await TextOf(() => _sharingApi.GetEncryptionAccessWithHttpInfoAsync(file, TestContext.Current.CancellationToken));
            keys.Status.Should().Be(200, $"{p.Id}: public keys");
            keys.Text.Should().NotContain("SEALED-").And.NotContain("ROOMB-", "the list of keys never carries the file records");
        }

        // The other room's records are not in this file's answers, and a refusal says nothing about them.
        var reader = a["reader"];
        await _filesClient.Authenticate(reader);
        var forged = await TextOf(() => _filesApi.SetEncryptionInfoWithHttpInfoAsync(file, [Entry(a["ccOther"], "FORGED")], TestContext.Current.CancellationToken));
        forged.Status.Should().Be(403);
        Leak(forged.Text).Should().BeEmpty();
        var stranger = await TextOf(() => _filesApi.GetEncryptionInfoWithHttpInfoAsync(fileB, TestContext.Current.CancellationToken));
        stranger.Status.Should().Be(200);
        Leak(stranger.Text, $"ROOMB-{reader.Id}").Should().BeEmpty();

        // A removed member is refused at once with the token they already hold.
        var exc = a["exc"];
        await _filesClient.Authenticate(exc);
        (await EncryptionInfoStatus(file)).Should().Be(200, "before (control)");
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(a.Room, exc, FileShare.None);
        await _filesClient.Authenticate(exc);
        var after = await TextOf(() => _filesApi.GetEncryptionInfoWithHttpInfoAsync(file, TestContext.Current.CancellationToken));
        after.Status.Should().Be(403);
        Leak(after.Text).Should().BeEmpty();
        var removedKeys = await TextOf(() => _sharingApi.GetEncryptionAccessWithHttpInfoAsync(file, TestContext.Current.CancellationToken));
        removedKeys.Status.Should().Be(403);
        Leak(removedKeys.Text).Should().BeEmpty();

        // A ContentCreator demoted to Read loses the right to write, with the same token.
        var cc = a["ccOther"];
        await _filesClient.Authenticate(cc);
        (await Overwrite(file, Entry(cc, "OWN-AFTER"))).Should().Be(200, "as a ContentCreator (control)");
        (await Overwrite(file, Entry(reader, "FORGED-AFTER"))).Should().Be(200, "a ContentCreator is answered, and the key of another member is kept");
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(a.Room, cc, FileShare.Read);
        await _filesClient.Authenticate(cc);
        (await Overwrite(file, Entry(reader, "FORGED-AFTER-2"))).Should().Be(403, "the same token after the demotion");
        await _filesClient.Authenticate(Owner);
        (await RecordMarker(reader, file)).Should().Be(Secret(reader), "nobody but the reader, the owner and a manager replaces a current key");
        (await RecordMarker(cc, file)).Should().Be("OWN-AFTER");
    }
}
