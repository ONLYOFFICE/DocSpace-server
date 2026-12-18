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
/// <c>PUT /files/fileops/copy</c> and <c>/files/fileops/move</c> where a private room is the source or the destination. Every
/// copy or move that touches a private room (between two private rooms, between a private and an ordinary room or My
/// documents, and COPY within one private room) is refused with 403 before any job is queued, for files and folders alike and
/// for the room owner too. The one exception is a MOVE inside a single private room, which succeeds and keeps the file's id and
/// keys. The portal cannot re-encrypt content, so a client moves private content by downloading, decrypting and uploading it
/// again; these tests pin that the server-side shortcut stays closed and that a refusal changes nothing: the source is
/// intact, the destination is unchanged and the file keys that were issued stay as they were.
/// </summary>
[Trait("Category", "Operations")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomCopyMoveTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    private static readonly (string Item, string From, string To)[] _cases =
    [
        ("file", "privateA", "privateB"),
        ("file", "privateA", "plain"),
        ("file", "privateA", "myDocs"),
        ("file", "plain", "privateA"),
        ("file", "myDocs", "privateA"),
        ("file", "privateA", "subOfA"),
        ("folder", "privateA", "privateB"),
        ("folder", "privateA", "myDocs")
    ];

    public static TheoryData<string, string, string, string> Refused()
    {
        var data = new TheoryData<string, string, string, string>();

        foreach (var verb in new[] { "copy", "move" })
        {
            foreach (var (item, from, to) in _cases)
            {
                // Moving inside one private room is the one allowed case, tested below.
                if (verb == "move" && to == "subOfA")
                {
                    continue;
                }

                data.Add(verb, item, from, to);
            }
        }

        return data;
    }

    private async Task<string> Snapshot(int folderId)
    {
        var (files, folders) = await _06_Operations.FolderListing.ReadAsync(_foldersApi, folderId, TestContext.Current.CancellationToken);

        return $"files:{string.Join(',', files.Select(f => f.Id).Order())};folders:{string.Join(',', folders.Select(f => f.Id).Order())}";
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task ACopyOrMoveThatTouchesAPrivateRoom_IsRefusedWith403_AndChangesNothing(string verb, string item, string from, string to)
    {
        await _filesClient.Authenticate(Owner);
        var roomA = await OwnerRoom();
        var roomB = await OwnerRoom();
        var plainRoom = (await CreateCustomRoom("Autotest plain " + Guid.NewGuid().ToString("N")[..6])).Id;
        var myDocs = (await CreateFolderInMy("Autotest my docs", Owner)).Id;
        var sub = (await CreateSubfolder(roomA, "Autotest sub")).Id;
        var places = new Dictionary<string, int> { ["privateA"] = roomA, ["privateB"] = roomB, ["plain"] = plainRoom, ["myDocs"] = myDocs, ["subOfA"] = sub };

        // The item to move, with a file key issued for it when it is private.
        var keyed = from is "privateA" or "privateB";
        var fromPrivate = from is "privateA" or "privateB" or "subOfA";

        // A private room takes content only as an encrypted upload.
        async Task<int> AddFile(int parent) => fromPrivate ? (await UploadBytes(parent)).Id : (await CreateFile("Autotest item.docx", parent)).Id;

        var fileId = 0;
        var folderId = 0;

        if (item == "file")
        {
            fileId = await AddFile(places[from]);
        }
        else
        {
            folderId = (await CreateSubfolder(places[from], "Autotest dir")).Id;
            fileId = await AddFile(folderId);
        }

        if (keyed)
        {
            (await IssueFileKey(fileId, Owner.Id, "fk-issued")).Should().BeEmpty();
        }

        var sourceBefore = await Snapshot(places[from]);
        var destBefore = await Snapshot(places[to]);
        // The premise: the item is where the test says it is.
        sourceBefore.Split(';').Single(p => p.StartsWith(item == "file" ? "files:" : "folders:")).Split(':')[1].Split(',')
            .Should().Contain((item == "file" ? fileId : folderId).ToString());

        var request = new BatchRequestDto
        {
            FileIds = item == "file" ? [new(fileId)] : [],
            FolderIds = item == "folder" ? [new(folderId)] : [],
            DestFolderId = new BatchRequestDtoAllOfDestFolderId(places[to]),
            DeleteAfter = verb == "move",
            ConflictResolveType = FileConflictResolveType.Duplicate,
            ReturnSingleOperation = true
        };

        var status = verb == "copy"
            ? await StatusOf(() => _filesOperationsApi.CopyBatchItemsWithHttpInfoAsync(request, TestContext.Current.CancellationToken))
            : await StatusOf(() => _filesOperationsApi.MoveBatchItemsWithHttpInfoAsync(request, TestContext.Current.CancellationToken));

        status.Should().Be(403);
        (await Snapshot(places[from])).Should().Be(sourceBefore);
        (await Snapshot(places[to])).Should().Be(destBefore);

        if (keyed)
        {
            (await FileKeyValues(fileId)).Should().Equal("fk-issued");
        }

        // No job was queued behind the refusal.
        (await UnfinishedOperations()).Should().BeEmpty();
    }

    [Fact]
    public async Task MovingAFileIntoAFolderOfTheSamePrivateRoom_Succeeds_AndKeepsItsFileKey()
    {
        var roomId = await OwnerRoom();
        var sub = await CreateSubfolder(roomId, "Autotest sub");
        var file = await UploadBytes(roomId);
        (await IssueFileKey(file.Id, Owner.Id, "fk-issued")).Should().BeEmpty();

        var status = await StatusOf(() => _filesOperationsApi.MoveBatchItemsWithHttpInfoAsync(
            new BatchRequestDto
            {
                FileIds = [new(file.Id)],
                FolderIds = [],
                DestFolderId = new BatchRequestDtoAllOfDestFolderId(sub.Id),
                DeleteAfter = true,
                ConflictResolveType = FileConflictResolveType.Duplicate,
                ReturnSingleOperation = true
            },
            TestContext.Current.CancellationToken));

        status.Should().Be(200);

        // The job is asynchronous and its record may be gone before it is polled, so the end state itself is what is awaited.
        var moved = await PollUntil(async () => await FileIdsIn(sub.Id), ids => ids.Count > 0, TimeSpan.FromSeconds(30));

        // The same file id now lives in the sub-folder, no longer in the room root, and the key issued for it is untouched.
        moved.Should().Equal(file.Id);
        (await FileIdsIn(roomId)).Should().BeEmpty();
        (await FileKeyValues(file.Id)).Should().Equal("fk-issued");
    }
}
