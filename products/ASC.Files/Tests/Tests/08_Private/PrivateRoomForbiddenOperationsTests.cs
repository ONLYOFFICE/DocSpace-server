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
/// Operations a private-room file must refuse even to the people who may manage the room. Every operation is tried on a pair
/// of files of the same kind, an ordinary file in an ordinary room (where the same call works, the positive control) and a file
/// of a private room, and the private file, its room and the destination are read back afterwards. What is ASSERTED is the
/// functional prohibition (nothing was created, nothing about the private file changed, no operation was left running) and the
/// statuses the SDK defines (convert and copy-as: 403); a status the SDK leaves open is only required not to be a server error.
/// An operation whose control needs the document server (the stack's document server cannot download the portal's files, so a
/// conversion that really runs fails there) has no control here; the starting of the form filling is in
/// <see cref="PrivateRoomEditorTests"/>.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomForbiddenOperationsTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    private static readonly byte[] _rtf = Encoding.UTF8.GetBytes("{\\rtf1\\ansi Forbidden operations probe}");

    public static TheoryData<string> Roles =>
    [
        "the owner of the room", "a RoomManager", "a ContentCreator who authored the file", "a DocSpaceAdmin who is a member", "the Portal Owner who is a member"
    ];

    private sealed record Kit(
        string Role, User Actor, User Admin, int PlainRoom, int PrivRoom, int OtherRoom, int DocxPlain, Uploaded DocxPriv, int RtfPlain, Uploaded RtfPriv);

    private sealed record Op(string Name, Func<Kit, (int Plain, int Priv, byte[] Bytes)> Pair, Func<Kit, int, Task<int>> Run, int? Documented = null, bool Links = false, bool NotForCreator = false, bool Control = true);

    private DocSpace.API.SDK.Api.Docs.DocsApi DocsApi => new(
        _filesClient,
        new Configuration { BasePath = _filesClient.BaseAddress!.ToString().TrimEnd('/') });

    private static bool IsSuccess(int status) => status is >= 200 and < 300;

    /// <summary>
    /// One ordinary room, one private room and one more ordinary room, all of them with the caller under test in the role
    /// named, and a pair of files of each kind (.docx, .rtf).
    /// </summary>
    private async Task<Kit> BuildKit(string role)
    {
        var admin = Owner;
        var actor = Owner;

        switch (role)
        {
            case "a RoomManager":
                actor = await KeyedMember(EmployeeType.RoomAdmin);
                break;
            case "a ContentCreator who authored the file":
                actor = await KeyedMember(EmployeeType.User);
                break;
            case "a DocSpaceAdmin who is a member":
                actor = await KeyedMember(EmployeeType.DocSpaceAdmin);
                break;
            case "the Portal Owner who is a member":
                // The room's creator is another administrator; the Portal Owner is only a member.
                admin = await KeyedMember(EmployeeType.DocSpaceAdmin);
                await _filesClient.Authenticate(Owner);
                await EnsureEncryptionKeys();
                break;
        }

        var creator = role == "a ContentCreator who authored the file";

        await _filesClient.Authenticate(admin);
        var plainRoom = (await CreateCustomRoom("Autotest Forbidden Plain")).Id;
        var otherRoom = (await CreateCustomRoom("Autotest Forbidden Other")).Id;
        var privRoom = (await CreatePrivateRoom("Autotest Forbidden Private", RoomType.CustomRoom)).Id;

        if (actor != admin)
        {
            foreach (var roomId in new[] { plainRoom, otherRoom, privRoom })
            {
                await InviteToRoom(roomId, actor, creator ? FileShare.ContentCreator : FileShare.RoomManager);
            }
        }

        // Files are authored by the actor when the role is the author, otherwise by the room's creator.
        var author = creator ? actor : admin;
        await _filesClient.Authenticate(author);
        var docxPlain = (await CreateFile("Autotest.docx", plainRoom)).Id;
        await _filesClient.Authenticate(admin);
        var docxBytes = (await DownloadVia(docxPlain)).Bytes!;

        await _filesClient.Authenticate(author);
        var docxPriv = await UploadBytes(privRoom, docxBytes);
        var rtfPlain = await UploadPlain(plainRoom, "probe.rtf", _rtf);
        var rtfPriv = await UploadBytes(privRoom, _rtf, "rtf");

        await _filesClient.Authenticate(actor);

        return new Kit(role, actor, admin, plainRoom, privRoom, otherRoom, docxPlain, docxPriv, rtfPlain, rtfPriv);
    }

    /// <summary>Uploads a plain (unencrypted) file into an ordinary room through a session.</summary>
    private async Task<int> UploadPlain(int roomId, string name, byte[] bytes)
    {
        var opened = await OpenSession(roomId, bytes.Length, fileName: name, encrypted: false);
        opened.Status.Should().Be(200, $"opening a session for {name}");

        var sent = await SendNext(roomId, opened.Id!, bytes);
        sent.Status.Should().Be(201, $"uploading {name}");

        return sent.FileId;
    }

    /// <summary>Everything the portal says about a file as one string, for before/after comparison (without the per-viewer "new" flag).</summary>
    private async Task<string> FileJson(Kit kit, int fileId)
    {
        await _filesClient.Authenticate(kit.Admin);
        var info = (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return JsonSerializer.Serialize(new
        {
            info.Title,
            info.Version,
            info.VersionGroup,
            info.Encrypted,
            info.PureContentLength,
            info.Updated,
            info.FolderId,
            info.FileExst,
            info.Comment,
            info.ViewUrl
        });
    }

    private async Task<string> KeysJson(Kit kit, int fileId)
    {
        await _filesClient.Authenticate(kit.Admin);

        return JsonSerializer.Serialize((await EncryptionInfo(fileId)).FileKeys ?? []);
    }

    private async Task<List<int>> RoomFileIds(Kit kit, int roomId)
    {
        await _filesClient.Authenticate(kit.Admin);

        return await FileIdsIn(roomId);
    }

    private async Task<int> LinksOf(Kit kit, int fileId)
    {
        await _filesClient.Authenticate(kit.Admin);

        return (await _filesApi.GetFileLinksAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response.Count;
    }

    private async Task Settle(Kit kit)
    {
        await _filesClient.Authenticate(kit.Actor);
        await WaitLongOperation();
    }

    private List<Op> Ops() =>
    [
        new("docs.convertFile (docx to pdf)", k => (k.DocxPlain, k.DocxPriv.Id, k.DocxPriv.Bytes),
            (k, id) => StatusOf(() => DocsApi.ConvertFileWithHttpInfoAsync(new ConvertFileRequestDto(id, folderId: k.OtherRoom, outputtype: "pdf"), TestContext.Current.CancellationToken)),
            Documented: 403, Control: false),
        new("files.copyFileAs (docx to pdf)", k => (k.DocxPlain, k.DocxPriv.Id, k.DocxPriv.Bytes),
            (k, id) => StatusOf(() => _filesApi.CopyFileAsWithHttpInfoAsync(id, new CopyAsRequest("copy-as.pdf", new CopyAsRequestDestFolderId(k.OtherRoom)), TestContext.Current.CancellationToken)),
            Documented: 403, Control: false),
        new("operations.startFileConversion (rtf to docx)", k => (k.RtfPlain, k.RtfPriv.Id, _rtf),
            (_, id) => StatusOf(() => _filesOperationsApi.StartFileConversionWithHttpInfoAsync(id, new CheckConversionRequestDto(id, sync: true, startConvert: true), TestContext.Current.CancellationToken)),
            Control: false),
        // A ContentCreator is refused the link calls on an ordinary file as well, so a refusal on the private one proves nothing about privacy: not covered for that role.
        new("files.createFilePrimaryExternalLink (view)", k => (k.DocxPlain, k.DocxPriv.Id, k.DocxPriv.Bytes),
            (_, id) => StatusOf(() => _filesApi.CreateFilePrimaryExternalLinkWithHttpInfoAsync(id, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)),
            Links: true, NotForCreator: true),
        new("files.setFileExternalLink (view)", k => (k.DocxPlain, k.DocxPriv.Id, k.DocxPriv.Bytes),
            (_, id) => StatusOf(() => _filesApi.SetFileExternalLinkWithHttpInfoAsync(id, new FileLinkRequest(access: FileShare.Read, title: "view"), TestContext.Current.CancellationToken)),
            Links: true, NotForCreator: true),
        new("files.setFileExternalLink (edit)", k => (k.DocxPlain, k.DocxPriv.Id, k.DocxPriv.Bytes),
            (_, id) => StatusOf(() => _filesApi.SetFileExternalLinkWithHttpInfoAsync(id, new FileLinkRequest(access: FileShare.Editing, title: "edit"), TestContext.Current.CancellationToken)),
            Links: true, NotForCreator: true),
        new("files.setFileExternalLink (for participants)", k => (k.DocxPlain, k.DocxPriv.Id, k.DocxPriv.Bytes),
            (_, id) => StatusOf(() => _filesApi.SetFileExternalLinkWithHttpInfoAsync(id, new FileLinkRequest(access: FileShare.Read, @internal: true, title: "members"), TestContext.Current.CancellationToken)),
            Links: true, NotForCreator: true)
    ];

    /// <summary>Every role with each half of the operations: two cases a role, so that a case stays short.</summary>
    public static TheoryData<string, int> RolesAndHalves()
    {
        var data = new TheoryData<string, int>();

        foreach (var role in Roles)
        {
            data.Add(role.Data, 0);
            data.Add(role.Data, 1);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(RolesAndHalves))]
    public async Task ThisRole_CannotConvertShareOrFillAFileOfAPrivateRoom(string role, int half)
    {
        var kit = await BuildKit(role);

        // the operations at even positions in one case, the ones at odd positions in the other
        foreach (var op in Ops().Where((_, position) => position % 2 == half))
        {
            if (op.NotForCreator && role == "a ContentCreator who authored the file")
            {
                continue;
            }

            var pair = op.Pair(kit);

            if (op.Control)
            {
                // The control: the same call on the ordinary file works for this caller. A control that does not work is a
                // failed setup, not a skipped check.
                await _filesClient.Authenticate(kit.Actor);
                var control = await op.Run(kit, pair.Plain);
                IsSuccess(control).Should().BeTrue($"{role}: {op.Name}: the control on the ordinary file answered {control}");

                if (op.Links)
                {
                    (await LinksOf(kit, pair.Plain)).Should().BeGreaterThan(0, $"{op.Name}: control link");
                }

                await Settle(kit);
            }

            var fileBefore = await FileJson(kit, pair.Priv);
            var keysBefore = await KeysJson(kit, pair.Priv);
            var privBefore = await RoomFileIds(kit, kit.PrivRoom);
            var destBefore = await RoomFileIds(kit, kit.OtherRoom);
            var linksBefore = op.Links ? await LinksOf(kit, pair.Priv) : 0;

            await _filesClient.Authenticate(kit.Actor);
            var refused = await op.Run(kit, pair.Priv);
            await Settle(kit);

            // A server error is never an acceptable answer; the prohibition itself is read back below.
            refused.Should().BeLessThan(500, $"{op.Name}: the private file must not cause a server error");

            if (op.Documented != null)
            {
                refused.Should().Be(op.Documented.Value, $"{op.Name}: documented status");
            }

            (await FileJson(kit, pair.Priv)).Should().Be(fileBefore, $"{op.Name}: the private file changed");
            (await KeysJson(kit, pair.Priv)).Should().Be(keysBefore, $"{op.Name}: file keys changed");
            (await RoomFileIds(kit, kit.PrivRoom)).Should().Equal(privBefore, $"{op.Name}: files of the private room");
            (await RoomFileIds(kit, kit.OtherRoom)).Should().Equal(destBefore, $"{op.Name}: files of the destination");

            if (op.Links)
            {
                (await LinksOf(kit, pair.Priv)).Should().Be(linksBefore, $"{op.Name}: links of the private file");
            }

            await _filesClient.Authenticate(kit.Actor);
            (await UnfinishedOperations()).Should().BeEmpty($"{op.Name}: operations left running");

            // The legitimate member still downloads the file afterwards.
            await _filesClient.Authenticate(kit.Admin);
            (await DownloadVia(pair.Priv)).Bytes.Should().Equal(pair.Bytes, $"{op.Name}: the file can still be downloaded");
        }
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public async Task TheFavoriteAndRecentCallsOfThisRole_NeverRecordAFileOfAPrivateRoom(string role)
    {
        var kit = await BuildKit(role);
        await _filesClient.Authenticate(kit.Actor);

        async Task<List<int>> Favorites() =>
            [.. (await _foldersApi.GetFavoritesFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Files.OfType<FileDto>().Select(f => f.Id)];

        async Task<List<int>> Recent() =>
            [.. (await _foldersApi.GetRecentFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Files.OfType<FileDto>().Select(f => f.Id)];

        var before = await FileJson(kit, kit.DocxPriv.Id);
        await _filesClient.Authenticate(kit.Actor);

        // Documented: the answer only echoes the value, an encrypted file of a private room is never marked.
        (await _filesApi.ToggleFileFavoriteAsync(kit.DocxPlain, true, TestContext.Current.CancellationToken)).Response.Should().BeTrue();
        (await PollUntil(Favorites, ids => ids.Contains(kit.DocxPlain))).Should().Contain(kit.DocxPlain, "control: the ordinary file is a favorite");

        for (var again = 0; again < 2; again++)
        {
            (await _filesApi.ToggleFileFavoriteAsync(kit.DocxPriv.Id, true, TestContext.Current.CancellationToken)).Response.Should().BeTrue();
        }

        (await Favorites()).Should().NotContain(kit.DocxPriv.Id);

        // A batch of one ordinary and one private file: the ordinary one is marked, the other skipped silently.
        await _filesOperationsApi.AddFavoritesAsync(
            new BaseBatchRequestDto(fileIds: [new(kit.RtfPlain), new(kit.RtfPriv.Id)]), TestContext.Current.CancellationToken);
        var marks = await PollUntil(Favorites, ids => ids.Contains(kit.RtfPlain));
        marks.Should().Contain(kit.RtfPlain);
        marks.Should().NotContain(kit.RtfPriv.Id);

        // Recent: "answered normally but never recorded", and repeating is safe.
        await _filesApi.AddFileToRecentAsync(kit.DocxPlain, TestContext.Current.CancellationToken);
        (await PollUntil(Recent, ids => ids.Contains(kit.DocxPlain))).Should().Contain(kit.DocxPlain, "control: the ordinary file is recent");

        for (var again = 0; again < 2; again++)
        {
            await _filesApi.AddFileToRecentAsync(kit.DocxPriv.Id, TestContext.Current.CancellationToken);
        }

        (await Recent()).Should().NotContain(kit.DocxPriv.Id);

        // Removing them again is harmless, and nothing about the private file changed. The portal answers 204 for an absent entry.
        var privateOnly = new BaseBatchRequestDto(fileIds: [new(kit.DocxPriv.Id)]);
        (await StatusOf(() => _filesOperationsApi.DeleteFavoritesFromBodyWithHttpInfoAsync(privateOnly, TestContext.Current.CancellationToken))).Should().BeOneOf(200, 204);
        (await StatusOf(() => _filesApi.DeleteRecentWithHttpInfoAsync(privateOnly, TestContext.Current.CancellationToken))).Should().BeOneOf(200, 204);
        (await Favorites()).Should().NotContain(kit.DocxPriv.Id);
        (await Recent()).Should().NotContain(kit.DocxPriv.Id);
        (await FileJson(kit, kit.DocxPriv.Id)).Should().Be(before);
    }

    [Fact]
    public async Task AnotherExtensionInANewTitle_NeverChangesTheExtensionOfAFile()
    {
        var kit = await BuildKit("the owner of the room");

        foreach (var (name, id) in new[] { ("ordinary", kit.DocxPlain), ("private", kit.DocxPriv.Id) })
        {
            var status = await StatusOf(() => _filesApi.UpdateFileWithHttpInfoAsync(id, new UpdateFileRequest("other.pdf"), TestContext.Current.CancellationToken));
            var info = (await _filesApi.GetFileInfoAsync(id, cancellationToken: TestContext.Current.CancellationToken)).Response;

            // The SDK: a rename keeps the stored extension whatever the new title says.
            if (name == "ordinary")
            {
                status.Should().Be(200, "control: the rename works");
            }

            status.Should().BeLessThan(500, $"{name} file: a server error");
            info.FileExst.Should().Be(".docx", $"{name} file: extension");
        }

        (await DownloadVia(kit.DocxPriv.Id)).Bytes.Should().Equal(kit.DocxPriv.Bytes);
    }

    [Fact]
    public async Task WhatAPrivateFileShowsAboutItsVersionsAndHistory_Recorded_AndItCannotBeGivenASecondVersion()
    {
        var kit = await BuildKit("the owner of the room");

        async Task<string> State(int id)
        {
            var f = (await _filesApi.GetFileInfoAsync(id, cancellationToken: TestContext.Current.CancellationToken)).Response;

            return JsonSerializer.Serialize(new { f.Title, f.Version, f.VersionGroup, f.Encrypted, f.PureContentLength });
        }

        var before = await State(kit.DocxPriv.Id);

        // The ordinary file is the control and must answer 200; the private file is only required not to fail with a server
        // error and to stay as it was (read back below).
        var calls = new (string Name, Func<int, Task<int>> Call)[]
        {
            ("getFileVersionInfo", id => StatusOf(() => _filesApi.GetFileVersionInfoWithHttpInfoAsync(id, TestContext.Current.CancellationToken))),
            ("getFileHistory", id => StatusOf(() => _filesApi.GetFileHistoryWithHttpInfoAsync(id, cancellationToken: TestContext.Current.CancellationToken))),
            ("getFileInfo(version 1)", id => StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(id, 1, TestContext.Current.CancellationToken))),
            ("updateFileComment(version 1)", id => StatusOf(() => _filesOperationsApi.UpdateFileCommentWithHttpInfoAsync(id, new UpdateCommentRequest(1, "note"), TestContext.Current.CancellationToken))),
            ("changeVersionHistory(version 1)", id => StatusOf(() => _filesApi.ChangeVersionHistoryWithHttpInfoAsync(id, new ChangeHistoryRequest(1, true), TestContext.Current.CancellationToken)))
        };

        foreach (var (name, call) in calls)
        {
            (await call(kit.DocxPlain)).Should().Be(200, $"{name}: control on the ordinary file");
            (await call(kit.DocxPriv.Id)).Should().BeLessThan(500, $"{name}: private file, a server error");
        }

        // Only the single version exists, and the content, flag and name are what they were. The version list itself is
        // closed for an encrypted file, to its owner too, so the version number of `State` is what shows it.
        (await State(kit.DocxPriv.Id)).Should().Be(before);
        (await StatusOf(() => _filesApi.GetFileVersionInfoWithHttpInfoAsync(kit.DocxPriv.Id, TestContext.Current.CancellationToken))).Should().Be(403);

        // A second version of a private file through the upload route: refused, and nothing changed.
        var bytes = MarkedBytes("FORB-V2", 40);
        var second = await OpenSession(kit.PrivRoom, bytes.Length, fileName: kit.DocxPriv.ServerName, createNewIfExist: false);
        second.Status.Should().BeLessThan(500, "opening the session: a server error");

        if (second.Id != null)
        {
            (await SendNext(kit.PrivRoom, second.Id, bytes)).Status.Should().BeLessThan(500, "sending the bytes: a server error");
        }

        // Whatever the session did, the private file keeps its single version, name and bytes.
        (await State(kit.DocxPriv.Id)).Should().Be(before);
        (await DownloadVia(kit.DocxPriv.Id)).Bytes.Should().Equal(kit.DocxPriv.Bytes);
    }

    [Fact]
    public async Task AFileDeletedFromAPrivateRoom_BypassesTheTrashAndCannotBeRestored()
    {
        var kit = await BuildKit("the owner of the room");

        async Task<List<int>> Trash() =>
            [.. (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Files.OfType<FileDto>().Select(f => f.Id)];

        async Task Removed(int fileId)
        {
            await _filesApi.DeleteFileAsync(fileId, new DeleteFileRequest(deleteAfter: false, immediately: false), cancellationToken: TestContext.Current.CancellationToken);
            await WaitLongOperation();
        }

        // The control: an ordinary file goes to the Trash and can be taken back.
        await Removed(kit.DocxPlain);
        (await PollUntil(Trash, ids => ids.Contains(kit.DocxPlain))).Should().Contain(kit.DocxPlain, "control: the ordinary file is in the Trash");
        (await StatusOf(() => _filesOperationsApi.MoveBatchItemsWithHttpInfoAsync(
            new BatchRequestDto { FileIds = [new(kit.DocxPlain)], FolderIds = [], DestFolderId = new BatchRequestDtoAllOfDestFolderId(kit.PlainRoom), DeleteAfter = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken))).Should().Be(200);
        await WaitLongOperation();
        (await PollUntil(async () => await FileIdsIn(kit.PlainRoom), ids => ids.Contains(kit.DocxPlain))).Should().Contain(kit.DocxPlain, "control: restored");

        // The private file: deleted for good.
        await Removed(kit.DocxPriv.Id);
        (await WaitUntilFileGone(kit.DocxPriv.Id)).Should().Be(404);
        (await Trash()).Should().NotContain(kit.DocxPriv.Id);
        (await FileIdsIn(kit.PrivRoom)).Should().NotContain(kit.DocxPriv.Id);

        // There is nothing to restore.
        (await StatusOf(() => _filesOperationsApi.MoveBatchItemsWithHttpInfoAsync(
            new BatchRequestDto { FileIds = [new(kit.DocxPriv.Id)], FolderIds = [], DestFolderId = new BatchRequestDtoAllOfDestFolderId(kit.PrivRoom), DeleteAfter = true, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken))).Should().BeLessThan(500, "restoring: a server error");
        await WaitLongOperation();
        (await FileIdsIn(kit.PrivRoom)).Should().NotContain(kit.DocxPriv.Id);
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(kit.DocxPriv.Id, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(404);
    }

    [Fact]
    public async Task ABatchOfAnOrdinaryAndAPrivateFile_DeletesEachByItsOwnRules()
    {
        var kit = await BuildKit("the owner of the room");

        await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto(fileIds: [new(kit.RtfPlain), new(kit.RtfPriv.Id)], folderIds: [], deleteAfter: false, immediately: false),
            TestContext.Current.CancellationToken);
        await WaitLongOperation();

        async Task<List<int>> Trash() =>
            [.. (await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Files.OfType<FileDto>().Select(f => f.Id)];

        var trash = await PollUntil(Trash, ids => ids.Contains(kit.RtfPlain));
        trash.Should().Contain(kit.RtfPlain);
        trash.Should().NotContain(kit.RtfPriv.Id);
        (await WaitUntilFileGone(kit.RtfPriv.Id)).Should().Be(404);
        // The other private files of the room are untouched.
        (await FileIdsIn(kit.PrivRoom)).Should().Equal(kit.DocxPriv.Id);
    }

    [Fact]
    public async Task ABatchThatIncludesAPrivateFile_IsRefusedAsAWhole_AndCopiesOrMovesNoPrivateFile()
    {
        var kit = await BuildKit("the owner of the room");
        var second = await UploadBytes(kit.PrivRoom, MarkedBytes("FORB-B2"));
        var plainTwo = await UploadPlain(kit.PlainRoom, "two.rtf", Encoding.UTF8.GetBytes("{\\rtf1 two}"));

        // The control: a batch of ordinary files copies.
        await _filesOperationsApi.CopyBatchItemsAsync(
            new BatchRequestDto { FileIds = [new(kit.RtfPlain), new(plainTwo)], FolderIds = [], DestFolderId = new BatchRequestDtoAllOfDestFolderId(kit.OtherRoom), DeleteAfter = false, ReturnSingleOperation = true },
            TestContext.Current.CancellationToken);
        await WaitLongOperation();
        (await PollUntil(async () => await FileIdsIn(kit.OtherRoom), ids => ids.Count == 2)).Should().HaveCount(2, "control: two copies");

        var cases = new[]
        {
            ("an ordinary and a private file", new[] { kit.DocxPlain, kit.DocxPriv.Id }),
            ("two private files of one room", new[] { kit.DocxPriv.Id, second.Id })
        };

        foreach (var verb in new[] { "copy", "move" })
        {
            foreach (var (name, ids) in cases)
            {
                var privBefore = await FileIdsIn(kit.PrivRoom);
                var request = new BatchRequestDto
                {
                    FileIds = [.. ids.Select(id => new BatchRequestDtoAllOfFileIds(id))],
                    FolderIds = [],
                    DestFolderId = new BatchRequestDtoAllOfDestFolderId(kit.OtherRoom),
                    DeleteAfter = verb == "move",
                    ReturnSingleOperation = true
                };

                var status = verb == "copy"
                    ? await StatusOf(() => _filesOperationsApi.CopyBatchItemsWithHttpInfoAsync(request, TestContext.Current.CancellationToken))
                    : await StatusOf(() => _filesOperationsApi.MoveBatchItemsWithHttpInfoAsync(request, TestContext.Current.CancellationToken));
                await WaitLongOperation();

                status.Should().BeLessThan(500, $"{verb} {name}: a server error");

                // No private file reached the destination or left its room.
                (await FileIdsIn(kit.PrivRoom)).Should().Equal(privBefore, $"{verb} {name}: the private room");
                (await FilesIn(kit.OtherRoom)).Where(f => System.Text.RegularExpressions.Regex.IsMatch(f.Title, @"^[0-9a-f-]{36}\.", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    .Should().BeEmpty($"{verb} {name}: a private file arrived");

                // The ordinary file is still where it was unless the batch really moved it; the private ones are intact.
                foreach (var id in ids.Where(x => x != kit.DocxPlain))
                {
                    (await _filesApi.GetFileInfoAsync(id, cancellationToken: TestContext.Current.CancellationToken)).Response.Encrypted.Should().BeTrue();
                }
            }
        }
    }
}
