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
/// Who may work with an open upload session of a private room, and what a session survives. The session id is documented as a
/// delegated capability ("anyone holding it can write into this upload", the session "is addressed by its id"); the one
/// operation tied to the opener is cancelling. So what is ASSERTED is what the SDK promises: only the opener cancels, an
/// anonymous caller is rejected, a session of a deleted room or folder or one that is finished or cancelled is gone, nothing is
/// written to a place other than the session's folder. What else a holder of the id can do (send into it, finalize it, keep
/// using it after the opener lost their place) has no defined status or policy, so only the invariants that hold either way
/// are asserted: no server error, at most one file per session, a file that appears is whole, encrypted and in the session's
/// folder, nothing is left unfinished.
/// </summary>
[Trait("Category", "Upload")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomUploadSessionTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    public static TheoryData<string> PlaceLosses => ["removed", "lowered to Read", "deleted their account key"];

    private sealed record SessionRoomSetup(User Admin, User Creator, User Reader, User Outsider, User OtherAdmin, int RoomId);

    /// <summary>A DocSpaceAdmin's private room with a ContentCreator (the opener), a reader and outsiders.</summary>
    private async Task<SessionRoomSetup> SessionRoom()
    {
        var admin = await KeyedMember(EmployeeType.DocSpaceAdmin);
        var creator = await KeyedMember(EmployeeType.User);
        var reader = await KeyedMember(EmployeeType.User);
        var outsider = await KeyedMember(EmployeeType.User);
        var otherAdmin = await KeyedMember(EmployeeType.DocSpaceAdmin);

        await _filesClient.Authenticate(admin);
        var room = await CreatePrivateRoom("Autotest Sessions " + Guid.NewGuid().ToString("N")[..6], RoomType.CustomRoom);
        await InviteToRoom(room.Id, creator, FileShare.ContentCreator);
        await InviteToRoom(room.Id, reader, FileShare.Read);

        // The premise of every "not a member" below.
        (await MemberOfRoomAsync(room.Id, creator.Id)).Should().NotBeNull();
        (await MemberOfRoomAsync(room.Id, outsider.Id)).Should().BeNull();
        (await MemberOfRoomAsync(room.Id, otherAdmin.Id)).Should().BeNull();

        return new SessionRoomSetup(admin, creator, reader, outsider, otherAdmin, room.Id);
    }

    private async Task<Sent> SendAs(User? who, int roomId, string sessionId, byte[] bytes)
    {
        await _filesClient.Authenticate(who);

        return await SendNext(roomId, sessionId, bytes);
    }

    private async Task<Opened> OpenAs(User who, int roomId, long size)
    {
        await _filesClient.Authenticate(who);

        return await OpenSession(roomId, size);
    }

    /// <summary>The files the room gained since <paramref name="before"/>, read as the room's creator.</summary>
    private async Task<List<FileDto>> Gained(User admin, int roomId, List<int> before)
    {
        await _filesClient.Authenticate(admin);

        return (await FilesIn(roomId)).FindAll(f => !before.Contains(f.Id));
    }

    /// <summary>Whatever the policy, a file that appeared is whole and where the session said.</summary>
    private async Task ExpectWhole(User admin, FileDto file, int roomId, byte[] expected, string label)
    {
        await _filesClient.Authenticate(admin);
        file.FolderId.Should().Be(roomId, label);
        file.Encrypted.Should().BeTrue(label);
        (await DownloadVia(file.Id)).Bytes.Should().Equal(expected, $"{label}: the file is whole");
    }

    [Fact]
    public async Task UploadCancelledAfterTheSessionOpened_StoresNothingAndCannotBeContinued()
    {
        var roomId = await OwnerRoom();
        var before = await FileIdsIn(roomId);
        var opened = await OpenSession(roomId, 20);
        opened.Status.Should().Be(200);

        (await AbortStatus(roomId, opened.Id!)).Should().Be(200);

        var late = await SendNext(roomId, opened.Id!, new byte[20]);
        late.Status.Should().BeInRange(400, 499, "sending into a cancelled session");
        late.FileId.Should().Be(0);
        await ExpectUntouched(roomId, before);

        // A second cancel is not safe to repeat: the record is gone.
        (await AbortStatus(roomId, opened.Id!)).Should().BeInRange(400, 499, "a second cancel");

        // Uploading again under the same name works and stores the new bytes only.
        var bytes = MarkedBytes("UP-AFTER-CANCEL");
        var retry = await OpenSession(roomId, bytes.Length, fileName: opened.Name);
        retry.Status.Should().Be(200);
        var sent = await SendNext(roomId, retry.Id!, bytes);
        sent.Status.Should().Be(201);
        await ExpectStored(sent.FileId, bytes, roomId, opened.Name);
        (await FilesIn(roomId)).Should().HaveCount(1);
    }

    [Fact]
    public async Task UploadCancelledAfterOnePart_AndAfterSeveralParts_StoresNothing()
    {
        var roomId = await OwnerRoom();
        var chunk = await ChunkSize();
        var bytes = MarkedBytes("UP-CANCEL", chunk + 1000);
        var before = await FileIdsIn(roomId);

        // After the first part.
        var first = await OpenSession(roomId, bytes.Length);
        (await SendNumbered(roomId, first.Id!, 1, bytes[..chunk])).Should().Be(200);
        (await AbortStatus(roomId, first.Id!)).Should().Be(200);
        await ExpectUntouched(roomId, before);

        // After all parts but before finalize.
        var second = await OpenSession(roomId, bytes.Length);
        (await SendNumbered(roomId, second.Id!, 1, bytes[..chunk])).Should().Be(200);
        (await SendNumbered(roomId, second.Id!, 2, bytes[chunk..])).Should().Be(200);
        (await AbortStatus(roomId, second.Id!)).Should().Be(200);
        await ExpectUntouched(roomId, before);

        // The session is gone: neither a part nor finalize can bring the file back.
        (await SendNumbered(roomId, second.Id!, 2, bytes[chunk..])).Should().BeInRange(400, 499, "a part of a cancelled session");
        (await FinalizeStatus(roomId, second.Id!)).Should().BeInRange(400, 499, "finalizing a cancelled session");
        await ExpectUntouched(roomId, before);
    }

    [Fact]
    public async Task OnlyTheMemberWhoOpenedASession_MayCancelIt()
    {
        var roomId = await OwnerRoom();
        var creator = await KeyedMember(EmployeeType.User);
        var manager = await KeyedMember(EmployeeType.RoomAdmin);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        await InviteToRoom(roomId, manager, FileShare.RoomManager);
        var opened = await OpenAs(creator, roomId, 20);
        opened.Status.Should().Be(200);

        // Even a room manager is refused; the session is still there for its opener.
        await _filesClient.Authenticate(manager);
        (await AbortStatus(roomId, opened.Id!)).Should().Be(403);

        (await SendAs(creator, roomId, opened.Id!, new byte[20])).Status.Should().Be(201);
    }

    [Fact]
    public async Task ASession_ReachesTheFolderItWasOpenedFor_WhateverFolderTheRouteNames()
    {
        var roomId = await OwnerRoom();
        var otherRoom = await OwnerRoom();
        var bytes = MarkedBytes("UP-ROUTE", 20);
        var opened = await OpenSession(roomId, bytes.Length);

        var sent = await SendNext(otherRoom, opened.Id!, bytes);

        // The SDK: the folder in the path is not matched against the session.
        sent.Status.Should().Be(201);
        await ExpectStored(sent.FileId, bytes, roomId, opened.Name);
        (await FilesIn(otherRoom)).Should().BeEmpty();
    }

    [Fact]
    public async Task ASessionId_IsACapability_WhoeverHoldsItCanSendIntoIt_Recorded()
    {
        var roomId = await OwnerRoom();
        var creator = await KeyedMember(EmployeeType.User);
        var outsider = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var opened = await OpenAs(creator, roomId, 20);
        opened.Status.Should().Be(200);
        // The premise: outside the room the user cannot open a session of their own.
        (await OpenAs(outsider, roomId, 20)).Status.Should().Be(403);

        var sent = await SendAs(outsider, roomId, opened.Id!, new byte[20]);

        // Whether a non-member may complete someone else's session is not defined; the answer and the room must still agree.
        await _filesClient.Authenticate(Owner);
        await ExpectSessionOutcome(roomId, sent, "outsider sends into a session");
    }

    [Fact]
    public async Task AMemberRemovedDuringAnUpload_CannotOpenAnother_TheOpenOneIsRecorded()
    {
        var roomId = await OwnerRoom();
        var creator = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var opened = await OpenAs(creator, roomId, 20);
        opened.Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        await RemoveFromRoom(roomId, creator);

        (await OpenAs(creator, roomId, 20)).Status.Should().Be(403);
        var sent = await SendAs(creator, roomId, opened.Id!, new byte[20]);
        await _filesClient.Authenticate(Owner);
        await ExpectSessionOutcome(roomId, sent, "removed member finishes");
    }

    [Fact]
    public async Task AMemberLoweredToReadDuringAnUpload_CannotOpenAnother_TheOpenOneIsRecorded()
    {
        var roomId = await OwnerRoom();
        var creator = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var opened = await OpenAs(creator, roomId, 20);
        opened.Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, creator, FileShare.Read);
        (await AccessOf(roomId, creator)).Should().Be(FileShare.Read);

        (await OpenAs(creator, roomId, 20)).Status.Should().Be(403);
        var sent = await SendAs(creator, roomId, opened.Id!, new byte[20]);
        await _filesClient.Authenticate(Owner);
        await ExpectSessionOutcome(roomId, sent, "lowered member finishes");
    }

    [Fact]
    public async Task AMemberWhoDeletesTheirAccountKeyDuringAnUpload_TheOpenSessionIsRecorded()
    {
        var roomId = await OwnerRoom();
        var creator = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var opened = await OpenAs(creator, roomId, 20);
        opened.Status.Should().Be(200);

        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
        (await AccessOf(roomId, creator)).Should().Be(FileShare.ContentCreator);

        var sent = await SendAs(creator, roomId, opened.Id!, new byte[20]);
        await _filesClient.Authenticate(Owner);
        await ExpectSessionOutcome(roomId, sent, "keyless member finishes");
    }

    [Fact]
    public async Task ARoomArchivedDuringAnUpload_RefusesNewSessions_TheOpenOneIsRecorded()
    {
        var roomId = await OwnerRoom();
        var opened = await OpenSession(roomId, 20);
        opened.Status.Should().Be(200);

        await ArchiveRoom(roomId);

        (await OpenSession(roomId, 20)).Status.Should().Be(403);
        var sent = await SendNext(roomId, opened.Id!, new byte[20]);
        await ExpectSessionOutcome(roomId, sent, "finishing in an archived room");
    }

    [Fact]
    public async Task OnlyTheOpenerCancelsASession_AndTheAttemptsOfEverybodyElseLeaveItIntact()
    {
        var s = await SessionRoom();
        var bytes = MarkedBytes("P3-OPENER", 60);
        var opened = await OpenAs(s.Creator, s.RoomId, bytes.Length);
        opened.Status.Should().Be(200);

        foreach (var (who, user) in new[]
        {
            ("a member with Read access", s.Reader),
            ("the owner of the room", s.Admin),
            ("a user who is not a member", s.Outsider),
            ("a DocSpaceAdmin who is not a member", s.OtherAdmin),
            ("the Portal Owner who is not a member", Owner)
        })
        {
            await _filesClient.Authenticate(user);
            (await AbortStatus(s.RoomId, opened.Id!)).Should().Be(403, $"cancel by {who}");
        }

        await _filesClient.Authenticate(null);
        (await AbortStatus(s.RoomId, opened.Id!)).Should().Be(401, "cancel by an anonymous caller");

        // The session is still there: its opener finishes it with their own bytes.
        var sent = await SendAs(s.Creator, s.RoomId, opened.Id!, bytes);
        sent.Status.Should().Be(201);
        await _filesClient.Authenticate(s.Admin);
        var stored = await FilesIn(s.RoomId);
        stored.Select(f => f.Id).Should().Equal(sent.FileId);
        stored[0].PureContentLength.Should().Be(bytes.Length);
        stored[0].Encrypted.Should().BeTrue();
    }

    [Fact]
    public async Task AnAnonymousCaller_CannotSendIntoASession_WhichStaysUsableByItsOpener()
    {
        var s = await SessionRoom();
        var opened = await OpenAs(s.Creator, s.RoomId, 20);
        opened.Status.Should().Be(200);

        (await SendAs(null, s.RoomId, opened.Id!, new byte[20])).Status.Should().Be(401);

        await _filesClient.Authenticate(s.Admin);
        (await FilesIn(s.RoomId)).Should().BeEmpty();
        var sent = await SendAs(s.Creator, s.RoomId, opened.Id!, new byte[20]);
        sent.Status.Should().Be(201);
        await _filesClient.Authenticate(s.Admin);
        (await FileIdsIn(s.RoomId)).Should().Equal(sent.FileId);
    }

    [Fact]
    public async Task AHolderOfTheIdOutsideTheOpenersRights_NeverProducesAServerErrorASecondFileOrABrokenOne()
    {
        var s = await SessionRoom();

        foreach (var (who, user) in new[]
        {
            ("a member with Read access", s.Reader),
            ("a user who is not a member", s.Outsider),
            ("a DocSpaceAdmin who is not a member", s.OtherAdmin),
            ("the Portal Owner who is not a member", Owner)
        })
        {
            var mine = new byte[20];
            Array.Fill(mine, (byte)1);
            var theirs = new byte[20];
            Array.Fill(theirs, (byte)2);
            await _filesClient.Authenticate(s.Admin);
            var before = await FileIdsIn(s.RoomId);
            var opened = await OpenAs(s.Creator, s.RoomId, 20);
            opened.Status.Should().Be(200);

            var sent = await SendAs(user, s.RoomId, opened.Id!, theirs);

            var gained = await Gained(s.Admin, s.RoomId, before);
            if (gained.Count == 1)
            {
                await ExpectWhole(s.Admin, gained[0], s.RoomId, theirs, who);
            }

            var late = await SendAs(s.Creator, s.RoomId, opened.Id!, mine);
            sent.Status.Should().BeLessThan(500, $"{who} sends: not a server error");
            late.Status.Should().BeLessThan(500, $"the opener sends after {who}");
            gained.Count.Should().BeLessThanOrEqualTo(1, $"{who}: files from one session");

            // One session never yields a second file, whoever completed it.
            var final = await Gained(s.Admin, s.RoomId, before);
            final.Count.Should().BeLessThanOrEqualTo(1, $"{who}: files after the opener's send");

            if (gained.Count == 1)
            {
                final.Select(f => f.Id).Should().Equal(gained[0].Id);
            }
        }

        await _filesClient.Authenticate(s.Admin);
        (await UnfinishedOperations()).Should().BeEmpty();
    }

    [Fact]
    public async Task PartsOfALargeUploadSentByTwoAccounts_NeverLeaveAServerErrorASecondFileOrABrokenOne()
    {
        var s = await SessionRoom();
        var chunk = await ChunkSize();
        var head = MarkedBytes("P3-HEAD", chunk);
        var tail = new byte[1000];
        Array.Fill(tail, (byte)9);
        byte[] full = [.. head, .. tail];

        // Another account sends the last part by arrival.
        var opened = await OpenAs(s.Creator, s.RoomId, full.Length);
        (await SendAs(s.Creator, s.RoomId, opened.Id!, head)).Status.Should().Be(200);
        await _filesClient.Authenticate(s.Admin);
        var before = await FileIdsIn(s.RoomId);
        var done = await SendAs(s.Outsider, s.RoomId, opened.Id!, tail);
        done.Status.Should().BeLessThan(500, "the last part by another account");
        var gained = await Gained(s.Admin, s.RoomId, before);
        gained.Count.Should().BeLessThanOrEqualTo(1, "files from one session");

        // An answer that carries a stored file means the file exists.
        if (done.FileId != 0)
        {
            gained.Select(f => f.Id).Should().Equal(done.FileId);
        }

        if (gained.Count == 1)
        {
            await ExpectWhole(s.Admin, gained[0], s.RoomId, full, "last part by another account");
        }

        // Another account finalizes a numbered upload.
        var numbered = await OpenAs(s.Creator, s.RoomId, full.Length);
        await _filesClient.Authenticate(s.Creator);
        (await SendNumbered(s.RoomId, numbered.Id!, 1, head)).Should().Be(200);
        (await SendNumbered(s.RoomId, numbered.Id!, 2, tail)).Should().Be(200);
        await _filesClient.Authenticate(s.Admin);
        var beforeFinalize = await FileIdsIn(s.RoomId);
        await _filesClient.Authenticate(s.Outsider);
        (await FinalizeStatus(s.RoomId, numbered.Id!)).Should().BeLessThan(500, "finalize by another account");
        var gainedByFinalize = await Gained(s.Admin, s.RoomId, beforeFinalize);
        gainedByFinalize.Count.Should().BeLessThanOrEqualTo(1, "files from one session");

        if (gainedByFinalize.Count == 1)
        {
            await ExpectWhole(s.Admin, gainedByFinalize[0], s.RoomId, full, "finalize by another account");
        }

        await _filesClient.Authenticate(s.Creator);
        (await FinalizeStatus(s.RoomId, numbered.Id!)).Should().BeLessThan(500, "the opener then finalizes");
        (await Gained(s.Admin, s.RoomId, beforeFinalize)).Count.Should().BeLessThanOrEqualTo(1, "files after the opener's finalize");
    }

    [Theory]
    [MemberData(nameof(PlaceLosses))]
    public async Task ASessionOpenWhileTheOpenerLosesTheirPlace_NeverEndsInAServerErrorASecondFileOrABrokenOne(string change)
    {
        var s = await SessionRoom();
        var chunk = await ChunkSize();
        var full = MarkedBytes("P3-LOSE", chunk + 1000);
        await _filesClient.Authenticate(s.Admin);
        var before = await FileIdsIn(s.RoomId);
        var opened = await OpenAs(s.Creator, s.RoomId, full.Length);
        opened.Status.Should().Be(200);
        (await SendNumbered(s.RoomId, opened.Id!, 1, full[..chunk])).Should().Be(200);

        if (change == "deleted their account key")
        {
            await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
            (await OwnKeyCount()).Should().Be(0);
        }
        else
        {
            await _filesClient.Authenticate(s.Admin);
            await InviteToRoom(s.RoomId, s.Creator, change == "removed" ? FileShare.None : FileShare.Read);
            (await AccessOf(s.RoomId, s.Creator)).Should().Be(change == "removed" ? null : FileShare.Read);
        }

        await _filesClient.Authenticate(s.Creator);
        var second = await SendNumbered(s.RoomId, opened.Id!, 2, full[chunk..]);
        var finalized = await FinalizeStatus(s.RoomId, opened.Id!);
        var gained = await Gained(s.Admin, s.RoomId, before);

        second.Should().BeLessThan(500, $"{change}: second part");
        finalized.Should().BeLessThan(500, $"{change}: finalize");
        gained.Count.Should().BeLessThanOrEqualTo(1, $"{change}: files from one session");

        if (gained.Count == 1)
        {
            await ExpectWhole(s.Admin, gained[0], s.RoomId, full, change);
        }
    }

    [Fact]
    public async Task ASessionOfADeletedFolderOrADeletedRoom_IsGoneAndStoresNothing()
    {
        var roomId = await OwnerRoom();
        var folder = await CreateSubfolder(roomId, "p3-gone");
        var inFolder = await OpenSession(folder.Id, 20);
        var inRoom = await OpenSession(roomId, 20);
        inFolder.Status.Should().Be(200);
        inRoom.Status.Should().Be(200);

        await _foldersApi.DeleteFolderAsync(folder.Id, new DeleteFolderRequest(deleteAfter: false, immediately: true), TestContext.Current.CancellationToken);
        (await WaitLongOperation())!.Should().OnlyContain(o => string.IsNullOrEmpty(o.Error));
        (await SendNext(folder.Id, inFolder.Id!, new byte[20])).Status.Should().Be(404);
        (await FilesIn(roomId)).Should().BeEmpty();

        // The room is archived and deleted for good.
        await ArchiveRoom(roomId);
        await _roomsApi.DeleteRoomAsync(roomId, new DeleteRoomRequest(false), TestContext.Current.CancellationToken);
        (await WaitLongOperation())!.Should().OnlyContain(o => string.IsNullOrEmpty(o.Error));
        (await StatusOf(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(roomId, TestContext.Current.CancellationToken))).Should().Be(404);
        (await SendNext(roomId, inRoom.Id!, new byte[20])).Status.Should().Be(404);
    }

    [Fact]
    public async Task AFinishedOrACancelledSession_CannotBeUsedAgain()
    {
        var roomId = await OwnerRoom();
        var finished = await OpenSession(roomId, 20);
        var sent = await SendNext(roomId, finished.Id!, new byte[20]);
        sent.Status.Should().Be(201);
        var cancelled = await OpenSession(roomId, 20);
        (await AbortStatus(roomId, cancelled.Id!)).Should().Be(200);
        var stored = await FileIdsIn(roomId);
        stored.Should().Equal(sent.FileId);

        foreach (var (name, id) in new[] { ("finished", finished.Id!), ("cancelled", cancelled.Id!) })
        {
            (await SendNext(roomId, id, new byte[20])).Status.Should().Be(404, $"{name}: send");
            (await FinalizeStatus(roomId, id)).Should().Be(404, $"{name}: finalize");
            (await AbortStatus(roomId, id)).Should().Be(404, $"{name}: cancel");
        }

        // Nothing was added or changed by the repeated calls.
        (await FileIdsIn(roomId)).Should().Equal(stored);
    }
}
