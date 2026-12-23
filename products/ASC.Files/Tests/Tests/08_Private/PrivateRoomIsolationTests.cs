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
/// Isolation of a private room through the GENERAL Rooms, Folders, Files and Sharing endpoints: every read that takes a
/// room, folder or file id, tried by every kind of caller that is not a member. Each refusal is paired with a positive
/// control (the same call by a room manager answers 200) and the answers are searched for every piece of the protected
/// objects (room title, folder names, server file names, the marker of an issued file key).
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomIsolationTests(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    private const string KeyMarker = "ISOLATION-FILEKEY-";

    public static TheoryData<string> OutsiderKinds =>
    [
        "user",
        "roomAdmin",
        "docSpaceAdmin",
        "guest",
        "removed",
        "otherRoom"
    ];

    private sealed record Scene(int RoomId, string Title, int OuterId, string OuterTitle, int InnerId, string InnerTitle, Uploaded RootFile, Uploaded DeepFile)
    {
        public string[] Secrets => [Title, OuterTitle, InnerTitle, RootFile.ServerName, DeepFile.ServerName, KeyMarker];
    }

    private async Task<Scene> BuildScene(string? title = null)
    {
        await _filesClient.Authenticate(Owner);
        await EnsureEncryptionKeys();
        title ??= "P3ROOM" + Guid.NewGuid().ToString("N")[..6];
        var room = await CreateRoom(new CreateRoomRequestDto(title, roomType: RoomType.CustomRoom, @private: true));
        var outerTitle = "P3OUTER" + Guid.NewGuid().ToString("N")[..6];
        var innerTitle = "P3INNER" + Guid.NewGuid().ToString("N")[..6];
        var outer = await CreateSubfolder(room.Id, outerTitle);
        var inner = await CreateSubfolder(outer.Id, innerTitle);
        var files = await Task.WhenAll(UploadBytes(room.Id, MarkedBytes("ISO-ROOT")), UploadBytes(inner.Id, MarkedBytes("ISO-DEEP")));
        var (rootFile, deepFile) = (files[0], files[1]);

        return new Scene(room.Id, title, outer.Id, outerTitle, inner.Id, innerTitle, rootFile, deepFile);
    }

    private static async Task<(int Status, string Text)> Attempt<T>(Func<Task<ApiResponse<T>>> call)
    {
        try
        {
            var response = await call();

            return ((int)response.StatusCode, response.RawContent ?? "");
        }
        catch (ApiException exception)
        {
            return (exception.ErrorCode, exception.ErrorContent?.ToString() ?? "");
        }
    }

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Every read that takes an id of the scene.</summary>
    private List<(string Name, Func<Task<(int Status, string Text)>> Call)> Readers(Scene s) =>
    [
        ("rooms.getRoomInfo", () => Attempt(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(s.RoomId, Ct))),
        ("folders.getFolderByFolderId(room)", () => Attempt(() => _foldersApi.GetFolderByFolderIdWithHttpInfoAsync(s.RoomId, cancellationToken: Ct))),
        ("folders.getFolderByFolderId(room, filterValue)", () => Attempt(() => _foldersApi.GetFolderByFolderIdWithHttpInfoAsync(s.RoomId, filterValue: s.RootFile.ServerName[..8], cancellationToken: Ct))),
        ("folders.getFolderInfo(room)", () => Attempt(() => _foldersApi.GetFolderInfoWithHttpInfoAsync(s.RoomId, Ct))),
        ("folders.getFolders(room)", () => Attempt(() => _foldersApi.GetFoldersWithHttpInfoAsync(s.RoomId, Ct))),
        ("folders.getFolderPath(room)", () => Attempt(() => _foldersApi.GetFolderPathWithHttpInfoAsync(s.RoomId, Ct))),
        ("folders.getFolderHistory(room)", () => Attempt(() => _foldersApi.GetFolderHistoryWithHttpInfoAsync(s.RoomId, cancellationToken: Ct))),
        ("folders.getFolderLinks(room)", () => Attempt(() => _foldersApi.GetFolderLinksWithHttpInfoAsync(s.RoomId, Ct))),
        ("rooms.getRoomSecurityInfo", () => Attempt(() => _roomsApi.GetRoomSecurityInfoWithHttpInfoAsync(s.RoomId, cancellationToken: Ct))),
        ("rooms.getRoomLinks", () => Attempt(() => _roomsApi.GetRoomLinksWithHttpInfoAsync(s.RoomId, cancellationToken: Ct))),
        ("rooms.getNewRoomItems", () => Attempt(() => _roomsApi.GetNewRoomItemsWithHttpInfoAsync(s.RoomId, Ct))),
        ("sharing.getFolderSecurityInfo(room)", () => Attempt(() => _sharingApi.GetFolderSecurityInfoWithHttpInfoAsync(s.RoomId, cancellationToken: Ct))),
        ("folders.getFolderInfo(inner)", () => Attempt(() => _foldersApi.GetFolderInfoWithHttpInfoAsync(s.InnerId, Ct))),
        ("folders.getFolderByFolderId(inner)", () => Attempt(() => _foldersApi.GetFolderByFolderIdWithHttpInfoAsync(s.InnerId, cancellationToken: Ct))),
        ("folders.getFolders(outer)", () => Attempt(() => _foldersApi.GetFoldersWithHttpInfoAsync(s.OuterId, Ct))),
        ("folders.getFolderPath(inner)", () => Attempt(() => _foldersApi.GetFolderPathWithHttpInfoAsync(s.InnerId, Ct))),
        ("sharing.getFolderSecurityInfo(inner)", () => Attempt(() => _sharingApi.GetFolderSecurityInfoWithHttpInfoAsync(s.InnerId, cancellationToken: Ct))),
        ("files.getFileInfo(root file)", () => Attempt(() => _filesApi.GetFileInfoWithHttpInfoAsync(s.RootFile.Id, cancellationToken: Ct))),
        ("files.getFileInfo(nested file)", () => Attempt(() => _filesApi.GetFileInfoWithHttpInfoAsync(s.DeepFile.Id, cancellationToken: Ct))),
        ("files.getEncryptionInfo", () => Attempt(() => _filesApi.GetEncryptionInfoWithHttpInfoAsync(s.RootFile.Id, Ct))),
        ("sharing.getEncryptionAccess", () => Attempt(() => _sharingApi.GetEncryptionAccessWithHttpInfoAsync(s.RootFile.Id, Ct))),
        ("files.getPresignedUri", () => Attempt(() => _filesApi.GetPresignedUriWithHttpInfoAsync(s.RootFile.Id, Ct))),
        ("sharing.getFileSecurityInfo", () => Attempt(() => _sharingApi.GetFileSecurityInfoWithHttpInfoAsync(s.RootFile.Id, cancellationToken: Ct)))
    ];

    /// <summary>
    /// Every read of the scene answers the member with 200 and the outsider with 403 that names nothing of the scene.
    /// The reads of one caller run at once: the client carries one caller at a time, so the two sets follow each other,
    /// and it stays signed in as the outsider.
    /// </summary>
    private async Task AssertReadByTheMemberOnly(Scene scene, User member, User outsider)
    {
        var readers = Readers(scene);

        await _filesClient.Authenticate(member);
        var controls = await Task.WhenAll(readers.Select(reader => reader.Call()));

        await _filesClient.Authenticate(outsider);
        var refusals = await Task.WhenAll(readers.Select(reader => reader.Call()));

        for (var i = 0; i < readers.Count; i++)
        {
            var name = readers[i].Name;
            controls[i].Status.Should().Be(200, $"{name}: control");
            refusals[i].Status.Should().Be(403, $"{name}: refused caller");
            foreach (var secret in scene.Secrets)
            {
                refusals[i].Text.Should().NotContain(secret, $"{name}: protected data in the refusal");
            }
        }
    }

    private async Task<User> Outsider(string kind, Scene scene)
    {
        switch (kind)
        {
            case "roomAdmin":
                return await KeyedMember(EmployeeType.RoomAdmin);
            case "docSpaceAdmin":
                return await KeyedMember(EmployeeType.DocSpaceAdmin);
            case "guest":
                return await InviteGuest();
            case "removed":
                var removed = await KeyedMember(EmployeeType.User);
                await InviteToRoom(scene.RoomId, removed, FileShare.Read);
                (await AsUser(removed, () => FileInfoStatus(scene.RootFile.Id))).Should().Be(200, "they really could read before: the refusal is the removal's doing");
                await InviteToRoom(scene.RoomId, removed, FileShare.None);

                return removed;
            case "otherRoom":
                var neighbour = await KeyedMember(EmployeeType.User);
                var other = await OwnerRoom();
                var otherFile = await UploadBytes(other, MarkedBytes("ISO-OTHER"));
                await InviteToRoom(other, neighbour, FileShare.ContentCreator);
                (await AsUser(neighbour, () => RoomInfoStatus(other))).Should().Be(200);
                (await AsUser(neighbour, () => FileInfoStatus(otherFile.Id))).Should().Be(200, "their own private room and file: the refusal is about THIS room");

                return neighbour;
            default:
                return await KeyedMember(EmployeeType.User);
        }
    }

    private async Task<T> AsUser<T>(User user, Func<Task<T>> read)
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

    [Theory]
    [MemberData(nameof(OutsiderKinds))]
    public async Task ANonMember_ReadsNothingAboutTheRoomItsFoldersAndFiles(string kind)
    {
        var scene = await BuildScene();
        var manager = await KeyedMember(EmployeeType.RoomAdmin);
        await InviteToRoom(scene.RoomId, manager, FileShare.RoomManager);
        var subject = await Outsider(kind, scene);
        (await Accesses(scene.RoomId)).Should().NotContainKey(subject.Id, "the premise: the caller is not a member");
        await IssueFileKey(scene.RootFile.Id, manager.Id, KeyMarker + "manager");
        var filesBefore = await FileIdsIn(scene.RoomId);

        await AssertReadByTheMemberOnly(scene, manager, subject);

        foreach (var folderId in new[] { scene.RoomId, scene.InnerId })
        {
            (await StatusOf(() => _foldersApi.CreateFolderWithHttpInfoAsync(folderId, new CreateFolder("p3-planted"), Ct))).Should().Be(403, $"createFolder in {folderId}");
        }

        await _filesClient.Authenticate(Owner);
        (await FileIdsIn(scene.RoomId)).Should().Equal(filesBefore);
        (await FolderTitlesIn(scene.RoomId)).Should().BeEquivalentTo([scene.OuterTitle], "the room was changed by refused calls");
        (await AsUser(manager, () => FileInfoStatus(scene.DeepFile.Id))).Should().Be(200, "the legitimate members still work with the objects");
    }

    private async Task<List<string>> FolderTitlesIn(int folderId)
    {
        var content = (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: Ct)).Response;

        return [.. content.Folders.OfType<FolderDto>().Select(f => f.Title)];
    }

    [Fact]
    public async Task ThePortalOwnerWhoIsNotAMemberOfADocSpaceAdminsPrivateRoom_ReadsNothingAboutIt()
    {
        var admin = await KeyedMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        var title = "P3ROOM" + Guid.NewGuid().ToString("N")[..6];
        var room = await CreateRoom(new CreateRoomRequestDto(title, roomType: RoomType.CustomRoom, @private: true));
        var outerTitle = "P3OUTER" + Guid.NewGuid().ToString("N")[..6];
        var innerTitle = "P3INNER" + Guid.NewGuid().ToString("N")[..6];
        var outer = await CreateSubfolder(room.Id, outerTitle);
        var inner = await CreateSubfolder(outer.Id, innerTitle);
        var scene = new Scene(room.Id, title, outer.Id, outerTitle, inner.Id, innerTitle, await UploadBytes(room.Id, MarkedBytes("ISO-ROOT")), await UploadBytes(inner.Id, MarkedBytes("ISO-DEEP")));
        (await Accesses(room.Id)).Should().NotContainKey(Owner.Id);

        await AssertReadByTheMemberOnly(scene, admin, Owner);

        foreach (var folderId in new[] { scene.RoomId, scene.InnerId })
        {
            (await StatusOf(() => _foldersApi.CreateFolderWithHttpInfoAsync(folderId, new CreateFolder("p3-planted"), Ct))).Should().Be(403, $"createFolder in {folderId}");
        }
    }

    [Fact]
    public async Task AnAnonymousCaller_ReadsNothingAboutTheRoomAFolderOrAFile()
    {
        var scene = await BuildScene();

        (await StatusOf(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(scene.RoomId, Ct))).Should().Be(200, "control: room");
        (await StatusOf(() => _foldersApi.GetFolderInfoWithHttpInfoAsync(scene.InnerId, Ct))).Should().Be(200, "control: folder");
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(scene.RootFile.Id, cancellationToken: Ct))).Should().Be(200, "control: file");
        (await StatusOf(() => _filesApi.GetPresignedUriWithHttpInfoAsync(scene.RootFile.Id, Ct))).Should().Be(200, "control: address");

        await _filesClient.Authenticate(null);

        // The folder content route answers 403 where the others answer 401, and so do the file keys: that call is open
        // without signing in for the visitors of a link, and a caller without a link session is refused with 403.
        var attempts = new (string Name, Func<Task<(int Status, string Text)>> Call, int Expected)[]
        {
            ("room info", () => Attempt(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(scene.RoomId, Ct)), 401),
            ("folder info", () => Attempt(() => _foldersApi.GetFolderInfoWithHttpInfoAsync(scene.InnerId, Ct)), 401),
            ("room content", () => Attempt(() => _foldersApi.GetFolderByFolderIdWithHttpInfoAsync(scene.RoomId, cancellationToken: Ct)), 403),
            ("subfolders", () => Attempt(() => _foldersApi.GetFoldersWithHttpInfoAsync(scene.OuterId, Ct)), 401),
            ("file info", () => Attempt(() => _filesApi.GetFileInfoWithHttpInfoAsync(scene.RootFile.Id, cancellationToken: Ct)), 401),
            ("file keys", () => Attempt(() => _sharingApi.GetEncryptionAccessWithHttpInfoAsync(scene.RootFile.Id, Ct)), 403),
            ("download address", () => Attempt(() => _filesApi.GetPresignedUriWithHttpInfoAsync(scene.RootFile.Id, Ct)), 401)
        };

        foreach (var (name, call, expected) in attempts)
        {
            var answer = await call();

            answer.Status.Should().Be(expected, name);
            foreach (var secret in scene.Secrets)
            {
                answer.Text.Should().NotContain(secret, $"{name}: protected data in the refusal");
            }
        }
    }

    [Fact]
    public async Task AnOutsider_GetsNoUserOfAPrivateFile_TheOwnerGetsTheMembers()
    {
        var scene = await BuildScene();
        var outsider = await KeyedMember(EmployeeType.User);
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(scene.RoomId, member, FileShare.Read);

        var own = await Attempt(() => _filesApi.GetProtectedFileUsersWithHttpInfoAsync(scene.RootFile.Id, Ct));
        await _filesClient.Authenticate(outsider);
        var theirs = await Attempt(() => _filesApi.GetProtectedFileUsersWithHttpInfoAsync(scene.RootFile.Id, Ct));
        var unknown = await Attempt(() => _filesApi.GetProtectedFileUsersWithHttpInfoAsync(2147480001, Ct));
        var fileInfo = await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(scene.RootFile.Id, cancellationToken: Ct));

        // The control: the list the outsider must not get names the room's member to the owner (access inherited from the room counts).
        own.Status.Should().Be(200);
        own.Text.Should().Contain(member.Id.ToString());
        theirs.Status.Should().BeLessThan(500);
        unknown.Status.Should().BeLessThan(500);
        theirs.Text.Should().NotContain(member.Id.ToString());
        foreach (var secret in scene.Secrets)
        {
            theirs.Text.Should().NotContain(secret);
        }

        fileInfo.Should().Be(403);
    }

    [Fact]
    public async Task ARefusal_CarriesNoTokenKeyOrProtectedName()
    {
        var scene = await BuildScene();
        var outsider = await KeyedMember(EmployeeType.User);
        (await RoomInfoStatus(scene.RoomId)).Should().Be(200);

        await _filesClient.Authenticate(outsider);
        var refused = await Attempt(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(scene.RoomId, Ct));

        refused.Status.Should().Be(403);
        foreach (var secret in scene.Secrets)
        {
            refused.Text.Should().NotContain(secret);
        }

        refused.Text.Should().NotMatchRegex(@"Bearer |stream_auth|privateKeyEnc|eyJ[A-Za-z0-9_-]{20,}");
    }

    private static bool MentionsRoom(string text, int roomId) => System.Text.RegularExpressions.Regex.IsMatch(text, $"\"id\"\\s*:\\s*{roomId}\\b");

    [Theory]
    [MemberData(nameof(OutsiderKinds))]
    public async Task ANonMember_FindsTheRoomAndItsContentInNoListOrSearch(string kind)
    {
        var scene = await BuildScene();
        var manager = await KeyedMember(EmployeeType.RoomAdmin);
        await InviteToRoom(scene.RoomId, manager, FileShare.RoomManager);
        var subject = await Outsider(kind, scene);
        (await Accesses(scene.RoomId)).Should().NotContainKey(subject.Id);

        // A second private room for each of them, so that the listing is not simply empty.
        foreach (var who in kind == "guest" ? [manager] : new[] { manager, subject })
        {
            var own = await OwnerRoom();
            await InviteToRoom(own, who, FileShare.ContentCreator);
        }

        async Task<string> RoomListing(SearchArea? area, string? filterValue) =>
            (await Attempt(() => _roomsApi.GetRoomsFolderWithHttpInfoAsync(searchArea: area, filterValue: filterValue, count: 100, cancellationToken: Ct))).Text;

        async Task<string> SectionText(string? filterValue)
        {
            using var response = await GetEncryptedRoomsSection(filterValue == null ? "?count=100" : $"?count=100&filterValue={Uri.EscapeDataString(filterValue)}");
            return await response.Content.ReadAsStringAsync(Ct);
        }

        // The controls: the manager finds the room in the private-rooms views, with and without a title search. A title
        // search goes through the search index, which takes the new room in asynchronously, so it is polled; once the
        // manager finds it, the outsider's searches below run against an index that has the room.
        await _filesClient.Authenticate(manager);
        foreach (var filterValue in new string?[] { null, scene.Title })
        {
            var listing = await PollUntil(() => RoomListing(SearchArea.PrivateRooms, filterValue), text => MentionsRoom(text, scene.RoomId), TimeSpan.FromSeconds(30));
            MentionsRoom(listing, scene.RoomId).Should().BeTrue($"the manager lists the room ({filterValue ?? "no filter"})");
        }

        MentionsRoom(await SectionText(null), scene.RoomId)
            .Should().BeTrue("the manager lists the room in the Private rooms folder");

        await _filesClient.Authenticate(subject);
        var seen = new List<(string Name, string Text, bool Searched)>();

        foreach (var area in new SearchArea?[] { null, SearchArea.Any, SearchArea.Active, SearchArea.PrivateRooms, SearchArea.Archive })
        {
            foreach (var filterValue in new string?[] { null, scene.Title })
            {
                seen.Add(($"getRoomsFolder({area}, {filterValue ?? "no filter"})", await RoomListing(area, filterValue), filterValue != null));
            }
        }

        foreach (var filterValue in new string?[] { null, scene.Title })
        {
            seen.Add(($"getPrivateRoomsFolder({filterValue ?? "no filter"})",
                await SectionText(filterValue), filterValue != null));
        }

        seen.Add(("getRootFolders", (await Attempt(() => _foldersApi.GetRootFoldersWithHttpInfoAsync(cancellationToken: Ct))).Text, false));
        seen.Add(("getRecentFolder", (await Attempt(() => _foldersApi.GetRecentFolderWithHttpInfoAsync(cancellationToken: Ct))).Text, false));
        seen.Add(("getFavoritesFolder", (await Attempt(() => _foldersApi.GetFavoritesFolderWithHttpInfoAsync(cancellationToken: Ct))).Text, false));
        seen.Add(("getTrashFolder", (await Attempt(() => _foldersApi.GetTrashFolderWithHttpInfoAsync(cancellationToken: Ct))).Text, false));

        if (kind != "guest")
        {
            seen.Add(("getMyFolder", (await Attempt(() => _foldersApi.GetMyFolderWithHttpInfoAsync(cancellationToken: Ct))).Text, false));
        }

        foreach (var (name, text, searched) in seen)
        {
            MentionsRoom(text, scene.RoomId).Should().BeFalse($"{name}: lists the room");

            // Without a search the response does not echo the title back, so the names can be looked for too.
            if (!searched)
            {
                foreach (var secret in scene.Secrets)
                {
                    text.Should().NotContain(secret, $"{name}: names of the protected objects");
                }
            }
        }
    }

    [Fact]
    public async Task APrivateFile_IsNeverListedAsAFavoriteOrARecentOne_EvenForAMember_AnOrdinaryFileIsTheControl()
    {
        var scene = await BuildScene();
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(scene.RoomId, member, FileShare.Read);

        // The control: the same calls on an ordinary file show it in both sections.
        var plainRoom = await CreateCustomRoom("P3 plain " + Guid.NewGuid().ToString("N")[..6]);
        var plain = await CreateFile("control.docx", plainRoom.Id);
        await _filesApi.ToggleFileFavoriteAsync(plain.Id, true, Ct);
        await _filesApi.AddFileToRecentAsync(plain.Id, Ct);
        (await PollUntil(async () => (await Attempt(() => _foldersApi.GetFavoritesFolderWithHttpInfoAsync(cancellationToken: Ct))).Text, text => MentionsFile(text, plain.Id)))
            .Should().Contain(plain.Title, "the control: favorites");
        (await PollUntil(async () => (await Attempt(() => _foldersApi.GetRecentFolderWithHttpInfoAsync(cancellationToken: Ct))).Text, text => MentionsFile(text, plain.Id)))
            .Should().Contain(plain.Title, "the control: recent");

        var added = await StatusOf(() => _filesApi.AddFileToRecentWithHttpInfoAsync(scene.RootFile.Id, Ct));
        await _filesClient.Authenticate(member);
        var toggled = await StatusOf(() => _filesApi.ToggleFileFavoriteWithHttpInfoAsync(scene.RootFile.Id, true, Ct));
        var favorites = await Attempt(() => _foldersApi.GetFavoritesFolderWithHttpInfoAsync(cancellationToken: Ct));
        await _filesClient.Authenticate(Owner);
        var recent = await Attempt(() => _foldersApi.GetRecentFolderWithHttpInfoAsync(cancellationToken: Ct));

        // An encrypted file of a private room is answered normally but never recorded as recent.
        added.Should().Be(200, "addFileToRecent");
        toggled.Should().BeLessThan(500, "toggleFileFavorite");
        favorites.Status.Should().Be(200);
        recent.Status.Should().Be(200);
        favorites.Text.Should().NotContain(scene.RootFile.ServerName);
        recent.Text.Should().NotContain(scene.RootFile.ServerName);
        MentionsFile(favorites.Text, scene.RootFile.Id).Should().BeFalse("favorites");
        MentionsFile(recent.Text, scene.RootFile.Id).Should().BeFalse("recent");
    }

    private static bool MentionsFile(string text, int fileId) => System.Text.RegularExpressions.Regex.IsMatch(text, $"\"id\"\\s*:\\s*{fileId}\\b");
}
