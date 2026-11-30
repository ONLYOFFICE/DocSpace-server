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
/// Uploading files into a private room. The portal accepts content only as a chunked-upload session opened with
/// <c>encrypted: true</c> and never reads the bytes; the buffers are random with a unique marker, so they prove WHAT is stored
/// and WHERE. Who may upload is in <see cref="PrivateRoomUploadPermissionsTests"/>, the refused and invalid sessions in
/// <see cref="PrivateRoomUploadValidationTests"/>, the sessions themselves in <see cref="PrivateRoomUploadSessionTests"/>.
/// </summary>
[Trait("Category", "Upload")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomUploadTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    public static TheoryData<EmployeeType, FileShare> Uploaders =>
    new()
    {
        { EmployeeType.RoomAdmin, FileShare.RoomManager },
        { EmployeeType.User, FileShare.ContentCreator }
    };

    [Fact]
    public async Task Owner_UploadsFilesOfEveryKind_AndGetsTheBytesBack()
    {
        var roomId = await OwnerRoom();
        var stored = new List<int>();

        // Office formats, a PDF and attachments the editors do not open.
        foreach (var ext in new[] { "docx", "xlsx", "pptx", "pdf", "png", "mp3", "mp4", "zip" })
        {
            var bytes = MarkedBytes($"UP-{ext}", 700);
            var file = await UploadBytes(roomId, bytes, ext);
            stored.Add(file.Id);

            await ExpectStored(file.Id, bytes, roomId, file.ServerName, ext);
        }

        // Nothing else appeared next to them: no converted copy of any of the files.
        (await FileIdsIn(roomId)).Should().Equal([.. stored.Order()]);
    }

    [Theory]
    [MemberData(nameof(Uploaders))]
    public async Task Member_UploadsAFileIntoTheRoom(EmployeeType type, FileShare access)
    {
        var roomId = await OwnerRoom();
        var member = await KeyedMember(type);
        await InviteToRoom(roomId, member, access);
        (await AccessOf(roomId, member)).Should().Be(access);

        await _filesClient.Authenticate(member);
        (await OwnKeyCount()).Should().Be(1);
        var bytes = MarkedBytes($"UP-{access}");
        var file = await UploadBytes(roomId, bytes);

        await ExpectStored(file.Id, bytes, roomId, file.ServerName, createdBy: member.Id);
        (await FileIdsIn(roomId)).Should().Equal(file.Id);
    }

    [Fact]
    public async Task AFile_GoesIntoTheRoomRootAndIntoANestedFolder()
    {
        var roomId = await OwnerRoom();
        var outer = await CreateSubfolder(roomId, "outer");
        var inner = await CreateSubfolder(outer.Id, "inner");

        var rootBytes = MarkedBytes("UP-ROOT");
        var root = await UploadBytes(roomId, rootBytes);
        var deepBytes = MarkedBytes("UP-DEEP");
        var deep = await UploadBytes(inner.Id, deepBytes);

        await ExpectStored(root.Id, rootBytes, roomId);
        await ExpectStored(deep.Id, deepBytes, inner.Id);
        (await FileIdsIn(roomId)).Should().Equal(root.Id);
        (await FileIdsIn(inner.Id)).Should().Equal(deep.Id);
    }

    [Fact]
    public async Task FilesUploadedOneAfterAnother_KeepTheirOwnContent()
    {
        var roomId = await OwnerRoom();
        var uploaded = new List<(string Marker, Uploaded File)>();

        foreach (var marker in new[] { "UP-SEQ-A", "UP-SEQ-B", "UP-SEQ-C" })
        {
            uploaded.Add((marker, await UploadBytes(roomId, MarkedBytes(marker))));
        }

        uploaded.Select(u => u.File.Id).Distinct().Should().HaveCount(3);
        uploaded.Select(u => u.File.ServerName).Distinct().Should().HaveCount(3);

        foreach (var (marker, file) in uploaded)
        {
            await ExpectStored(file.Id, file.Bytes, roomId, file.ServerName);

            // The other files' markers are not in this one.
            var got = await DownloadVia(file.Id);
            foreach (var other in uploaded.Where(u => u.Marker != marker))
            {
                ContainsMarker(got.Bytes!, other.Marker).Should().BeFalse();
            }
        }

        (await FileIdsIn(roomId)).Should().Equal([.. uploaded.Select(u => u.File.Id).Order()]);
    }

    [Fact]
    public async Task ConcurrentUploads_AllLandWithTheirOwnBytes()
    {
        var roomId = await OwnerRoom();
        var manager = await KeyedMember(EmployeeType.RoomAdmin);
        var creator = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, manager, FileShare.RoomManager);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);

        // The shared client carries one identity at a time, so the sessions that run side by side are the owner's;
        // the members upload into the same room before them.
        await _filesClient.Authenticate(manager);
        var byManager = await UploadBytes(roomId, MarkedBytes("UP-PAR-M"));
        await _filesClient.Authenticate(creator);
        var byCreator = await UploadBytes(roomId, MarkedBytes("UP-PAR-C"));
        await _filesClient.Authenticate(Owner);

        var parallel = await Task.WhenAll(new[] { "UP-PAR-O1", "UP-PAR-O2", "UP-PAR-O3", "UP-PAR-O4" }.Select(marker => UploadBytes(roomId, MarkedBytes(marker))));

        Uploaded[] files = [byManager, byCreator, .. parallel];

        foreach (var file in files)
        {
            await ExpectStored(file.Id, file.Bytes, roomId, file.ServerName);
        }

        (await FileIdsIn(roomId)).Should().Equal([.. files.Select(f => f.Id).Order()]);
    }

    [Fact]
    public async Task TheNameOfTheMultipartPart_IsNotKept_OnlyTheSessions()
    {
        var roomId = await OwnerRoom();
        var bytes = MarkedBytes("UP-PARTNAME");
        var opened = await OpenSession(roomId, bytes.Length);
        opened.Status.Should().Be(200);

        var sent = await SendNext(roomId, opened.Id!, bytes, "Quarterly-Report-Original-Name.docx");
        sent.Status.Should().Be(201);

        var info = (await _filesApi.GetFileInfoAsync(sent.FileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        info.Title.Should().Be(opened.Name);
        JsonSerializer.Serialize(info).Should().NotContain("Quarterly");
        JsonSerializer.Serialize(await FilesIn(roomId)).Should().NotContain("Quarterly");
    }

    [Fact]
    public async Task AFileLargerThanOnePart_IsUploadedInPartsAndComesBackIntact()
    {
        var roomId = await OwnerRoom();
        var chunk = await ChunkSize();
        // Two parts: one full part and a short tail.
        var bytes = MarkedBytes("UP-MULTI", chunk + 1000);

        // Parts sent in reverse order and one of them twice, then finalize.
        var opened = await OpenSession(roomId, bytes.Length);
        opened.Status.Should().Be(200);
        (await SendNumbered(roomId, opened.Id!, 2, bytes[chunk..])).Should().Be(200);
        (await SendNumbered(roomId, opened.Id!, 1, bytes[..chunk])).Should().Be(200);
        (await SendNumbered(roomId, opened.Id!, 1, bytes[..chunk])).Should().Be(200);
        var finalized = await _filesOperationsApi.FinalizeSessionWithHttpInfoAsync(roomId, opened.Id!, TestContext.Current.CancellationToken);
        ((int)finalized.StatusCode).Should().Be(201);
        await ExpectStored(finalized.Data.Response.File.Id, bytes, roomId, opened.Name);

        // Parts appended by arrival complete the upload by themselves.
        var arrival = await OpenSession(roomId, bytes.Length);
        var first = await SendNext(roomId, arrival.Id!, bytes[..chunk]);
        first.Status.Should().Be(200);
        first.FileId.Should().Be(0);
        var last = await SendNext(roomId, arrival.Id!, bytes[chunk..]);
        last.Status.Should().Be(201);
        await ExpectStored(last.FileId, bytes, roomId, arrival.Name);
    }

    [Fact]
    public async Task FinalizeBeforeEveryPartArrived_StoresNoFile()
    {
        var roomId = await OwnerRoom();
        var chunk = await ChunkSize();
        var bytes = MarkedBytes("UP-INCOMPLETE", chunk + 1000);
        var opened = await OpenSession(roomId, bytes.Length);
        (await SendNumbered(roomId, opened.Id!, 1, bytes[..chunk])).Should().Be(200);

        // The SDK says finalize "assembles whatever is there"; the portal refuses. That is the safer outcome, so the
        // end state is asserted and a server error is not accepted.
        (await FinalizeStatus(roomId, opened.Id!)).Should().BeLessThan(500);

        (await FilesIn(roomId)).Should().BeEmpty();
        (await UnfinishedOperations()).Should().BeEmpty();
    }
}
