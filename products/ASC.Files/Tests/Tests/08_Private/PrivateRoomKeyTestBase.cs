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
/// Shared setup for the suites that hand the per-file keys of a private room out and read them back. Membership of the
/// room, the key of the ACCOUNT and the key RECORD of one account for one file are three independent things; the markers
/// written as records prove who holds which record, not cryptography. Every helper that reads as somebody else puts the
/// shared client back to the portal owner.
/// </summary>
public abstract class PrivateRoomKeyTestBase(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    protected sealed record KeyRecord(Guid UserId, int FileId, Guid PublicKeyId, string PrivateKeyEnc);

    /// <summary>A private room of the portal owner with a three-level tree of files and keyed Read members, the owner holding no records yet.</summary>
    protected sealed record KeyScene(List<User> Members, int RoomId, int Sub, int Sub2, int F1, int F2, int F3)
    {
        public int[] All => [F1, F2, F3];
    }

    /// <summary>The first eight characters of the account id and the file id, so a mix-up of records is visible.</summary>
    protected static string Marker(string tag, Guid userId, int fileId) => $"{tag}-{userId.ToString()[..8]}-{fileId}";

    protected static Guid KidOf(int n) => Guid.Parse($"bbbbbbbb-0000-4000-8000-{n:D12}");

    protected async Task<KeyScene> BuildKeyScene(int count)
    {
        List<User> members = [];

        for (var i = 0; i < count; i++)
        {
            members.Add(await KeyedMember(EmployeeType.User));
        }

        var roomId = await OwnerRoom();

        foreach (var member in members)
        {
            await InviteToRoom(roomId, member, FileShare.Read);
        }

        var sub = (await CreateSubfolder(roomId, "sub")).Id;
        var sub2 = (await CreateSubfolder(sub, "sub2")).Id;
        var f1 = (await UploadBytes(roomId)).Id;
        var f2 = (await UploadBytes(sub)).Id;
        var f3 = (await UploadBytes(sub2)).Id;

        return new KeyScene(members, roomId, sub, sub2, f1, f2, f3);
    }

    /// <summary>A private room of the portal owner with a subfolder and keyed members of the given global and room roles, by key; the owner is under "owner".</summary>
    protected sealed record KeyArena(Dictionary<string, User> By, int Room, int Sub)
    {
        public User this[string key] => By[key];
    }

    protected async Task<KeyArena> BuildKeyArena(params (string Key, EmployeeType Type, FileShare Local)[] defs)
    {
        Dictionary<string, User> by = new() { ["owner"] = Owner };

        foreach (var (key, type, _) in defs)
        {
            by[key] = await KeyedMember(type);
        }

        var room = await OwnerRoom();

        foreach (var (key, _, local) in defs)
        {
            await InviteToRoom(room, by[key], local);
        }

        return new KeyArena(by, room, (await CreateSubfolder(room, "arena-sub")).Id);
    }

    /// <summary>The members of the arenas of the key suites: a manager, two ContentCreators, an Editor and a Read member.</summary>
    protected static readonly (string Key, EmployeeType Type, FileShare Local)[] _keyDefs =
    [
        ("mgr", EmployeeType.RoomAdmin, FileShare.RoomManager),
        ("ccAuthor", EmployeeType.User, FileShare.ContentCreator),
        ("ccOther", EmployeeType.User, FileShare.ContentCreator),
        ("editor", EmployeeType.User, FileShare.Editing),
        ("reader", EmployeeType.User, FileShare.Read)
    ];

    protected Task<Uploaded> UploadAs(User who, int folderId) => As(who, () => UploadBytes(folderId));

    protected async Task<T> As<T>(User? user, Func<Task<T>> call)
    {
        await _filesClient.Authenticate(user);

        try
        {
            return await call();
        }
        finally
        {
            await _filesClient.Authenticate(Owner);
        }
    }

    /// <summary>The missing-access answer as the current caller, as one object; fails on a user or a file listed twice.</summary>
    protected async Task<SortedDictionary<Guid, int[]>> MissingKeys(int roomId, params Guid[] userIds)
    {
        var entries = await GetMissing(roomId, userIds);

        entries.Select(e => e.UserId).Should().OnlyHaveUniqueItems("missing access lists a user once");

        var result = new SortedDictionary<Guid, int[]>();

        foreach (var entry in entries)
        {
            entry.FileIds.Should().NotBeNull($"missing access of {entry.UserId}: no file list");
            entry.FileIds.Should().OnlyHaveUniqueItems($"missing access of {entry.UserId}: a file is listed twice");
            result[entry.UserId] = [.. entry.FileIds.Order()];
        }

        return result;
    }

    /// <summary>The exact missing-access state of the room as the current caller; a person with nothing missing is simply absent.</summary>
    protected async Task ExpectMissing(int roomId, Dictionary<Guid, int[]> expected, string label, params Guid[] userIds)
    {
        var normalized = new SortedDictionary<Guid, int[]>();

        foreach (var (user, files) in expected.Where(e => e.Value.Length > 0))
        {
            normalized[user] = [.. files.Order()];
        }

        (await MissingKeys(roomId, userIds)).Should().BeEquivalentTo(normalized, label);
    }

    /// <summary>The key records of one file that <paramref name="who"/> can see: only their own.</summary>
    protected async Task<List<KeyRecord>> OwnRecords(User who, int fileId)
    {
        var info = await As(who, () => _filesApi.GetEncryptionInfoAsync(fileId, TestContext.Current.CancellationToken));

        info.Response.FileKeys.Should().NotBeNull($"getEncryptionInfo({fileId}) as {who.Id}: no fileKeys list");

        var records = info.Response.FileKeys.Select(k => new KeyRecord(k.UserId, k.FileId, k.PublicKeyId, k.PrivateKeyEnc)).ToList();

        // OnlyContain fails on an empty list, and having no record at all is a legal answer here.
        records.Should().NotContain(r => r.UserId != who.Id, "a record of another account came back");
        records.Should().NotContain(r => r.FileId != fileId, "a record of another file came back");

        return records;
    }

    /// <summary>Every record of every listed person for every listed file, keyed <c>person/file</c>.</summary>
    protected async Task<SortedDictionary<string, List<KeyRecord>>> RecordsMap(IEnumerable<User> people, params int[] files)
    {
        var all = new SortedDictionary<string, List<KeyRecord>>(StringComparer.Ordinal);

        foreach (var person in people)
        {
            foreach (var file in files)
            {
                all[$"{person.Id}/{file}"] = await OwnRecords(person, file);
            }
        }

        return all;
    }

    /// <summary>The same as one comparable text: two snapshots are equal exactly when no record was added, removed or altered.</summary>
    protected async Task<string> RecordsSnapshot(IEnumerable<User> people, params int[] files) => JsonSerializer.Serialize(await RecordsMap(people, files));

    /// <summary>The record of <paramref name="who"/> for the file as the marker it carries; fails if there is more than one.</summary>
    protected async Task<string?> RecordMarker(User who, int fileId)
    {
        var records = await OwnRecords(who, fileId);

        records.Count.Should().BeLessThanOrEqualTo(1, $"{who.Id} holds {records.Count} records for file {fileId}");

        return records.SingleOrDefault()?.PrivateKeyEnc;
    }

    /// <summary>PUT /files/{fileId}/access as <paramref name="by"/>, where it has to succeed: nobody is skipped unless named.</summary>
    protected async Task Grant(User by, int fileId, IEnumerable<(User Who, string Text, Guid KeyId)> entries, params Guid[] expectSkipped)
    {
        var response = await As(by, () => _filesApi.SetEncryptionInfoAsync(
            fileId,
            [.. entries.Select(e => new AccessRequestKeyDto(e.Who.Id, e.KeyId, e.Text))],
            TestContext.Current.CancellationToken));

        response.Response.SkippedUserIds.Should().NotBeNull($"setEncryptionInfo({fileId}): no skippedUserIds list");
        response.Response.SkippedUserIds.Should().BeEquivalentTo(expectSkipped, $"setEncryptionInfo({fileId}): skipped accounts");
    }

    protected Task GrantOne(User by, User who, int fileId, string tag = "k") =>
        Grant(by, fileId, [(who, Marker(tag, who.Id, fileId), Guid.Empty)]);

    /// <summary>The caller's own key pairs as a comparable list.</summary>
    protected async Task<List<string>> AccountKeys(User who)
    {
        var keys = (await As(who, () => _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken))).Response ?? [];

        return [.. keys.Select(k => $"{k.Id}|{k.PublicKey}|{k.PrivateKeyEnc}").Order()];
    }

    /// <summary>The members of the room with their access, as one comparable text (read as the portal owner).</summary>
    protected async Task<string> MembersText(int roomId) => string.Join(",", (await Accesses(roomId)).OrderBy(a => a.Key).Select(a => $"{a.Key}:{a.Value}"));

    protected async Task<Dictionary<Guid, FileShare>> Accesses(int roomId)
    {
        await _filesClient.Authenticate(Owner);
        var shares = (await _roomsApi.GetRoomSecurityInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return shares.Where(s => s.SharedToUser != null).ToDictionary(s => s.SharedToUser.Id, s => s.Access ?? FileShare.None);
    }

    /// <summary>What a file looks like apart from its keys, for "this operation did not touch the file".</summary>
    protected async Task<string> FileFingerprint(int fileId)
    {
        await _filesClient.Authenticate(Owner);
        var f = (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return JsonSerializer.Serialize(new { f.Title, f.Version, f.VersionGroup, f.ContentLength, f.FolderId, CreatedBy = f.CreatedBy?.Id, UpdatedBy = f.UpdatedBy?.Id, f.Created });
    }

    /// <summary>The invariant that ties the two reads together: a person is listed as missing a file exactly when they hold no record of it for a key pair of theirs.</summary>
    protected async Task ExpectMissingMatchesRecords(int roomId, IEnumerable<User> people, int[] files, string label)
    {
        await _filesClient.Authenticate(Owner);
        var missing = await MissingKeys(roomId);

        foreach (var person in people)
        {
            var pairs = (await As(person, () => _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken))).Response?.Select(k => k.Id).ToHashSet() ?? [];
            List<int> without = [];

            foreach (var file in files)
            {
                if (!(await OwnRecords(person, file)).Exists(r => pairs.Contains(r.PublicKeyId)))
                {
                    without.Add(file);
                }
            }

            (missing.TryGetValue(person.Id, out var listed) ? listed : []).Should().Equal(without.Order(), $"{label}: {person.Id}");
        }
    }

    protected async Task DeleteFileAndWait(int fileId)
    {
        await _filesClient.Authenticate(Owner);
        var started = await _filesApi.DeleteFileAsync(fileId, new DeleteFileRequest(immediately: true), cancellationToken: TestContext.Current.CancellationToken);
        await WaitLongOperation(started.Response.FirstOrDefault()?.Id);

        (await WaitUntilFileGone(fileId)).Should().Be(404, $"file {fileId} is still there after deleting it");
    }

    protected async Task DeleteFolderAndWait(int folderId)
    {
        await _filesClient.Authenticate(Owner);
        var started = await _foldersApi.DeleteFolderAsync(folderId, new DeleteFolderRequest(immediately: true), TestContext.Current.CancellationToken);
        await WaitLongOperation(started.Response.FirstOrDefault()?.Id);

        var status = await PollUntil(
            () => StatusOf(() => _foldersApi.GetFolderInfoWithHttpInfoAsync(folderId, TestContext.Current.CancellationToken)),
            s => s == 404,
            TimeSpan.FromSeconds(30));

        status.Should().Be(404, $"folder {folderId} is still there after deleting it");
    }

    protected async Task UnarchiveAndWait(int roomId)
    {
        await _filesClient.Authenticate(Owner);
        await _roomsApi.UnarchiveRoomAsync(roomId, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.RootFolderType
            .Should().NotBe(FolderType.Archive, "the room is still in the Archive");
    }

    protected async Task ArchiveAndWait(int roomId)
    {
        await _filesClient.Authenticate(Owner);
        await ArchiveRoom(roomId);

        (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.RootFolderType
            .Should().Be(FolderType.Archive, "the room is not in the Archive");
    }
}
