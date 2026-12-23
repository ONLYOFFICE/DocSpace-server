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
/// <c>GET /files/file/{fileId}/presigneduri</c> for files of a private room: the bytes that come back, and the files
/// that are not there. The refusals are in <see cref="PrivateRoomDownloadIsolationTests"/>, the archives in
/// <see cref="PrivateRoomBulkDownloadTests"/>. The portal stores and hands out what a client uploaded as encrypted, so the
/// bytes are random with a unique marker (<see cref="PrivateRoomContentTestBase"/>).
/// </summary>
[Trait("Category", "Download")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomDownloadTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    public static TheoryData<EmployeeType, FileShare> MemberRoles =>
    new()
    {
        { EmployeeType.RoomAdmin, FileShare.RoomManager },
        { EmployeeType.User, FileShare.Read },
        { EmployeeType.User, FileShare.ContentCreator }
    };

    public static TheoryData<string> Extensions => ["docx", "xlsx", "pptx", "pdf"];

    [Fact]
    public async Task Owner_DownloadsExactlyTheUploadedBytes()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-OWNER"));

        var got = await DownloadVia(file.Id);

        got.Issued.Should().Be(200);
        got.Fetched.Should().Be(200);
        got.Bytes.Should().Equal(file.Bytes);
        // The file is what the room says it is: an encrypted one under the server name.
        var info = (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        info.Encrypted.Should().BeTrue();
        info.Title.Should().Be(file.ServerName);
    }

    [Theory]
    [MemberData(nameof(MemberRoles))]
    public async Task Member_WithAnIssuedFileKey_DownloadsTheUploadedBytes(EmployeeType type, FileShare access)
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes($"DL-{access}"));
        var member = await KeyedMember(type);
        await InviteToRoom(roomId, member, access);
        (await IssueFileKey(file.Id, member.Id, "dl-fk")).Should().BeEmpty();

        // The member really holds the file key the portal stored for them.
        await _filesClient.Authenticate(member);
        (await FileKeyValues(file.Id)).Should().Equal("dl-fk");

        await ExpectDownloads(member, file, access.ToString());
    }

    [Fact]
    public async Task FileInANestedFolder_Downloads()
    {
        var roomId = await OwnerRoom();
        var outer = await CreateSubfolder(roomId, "outer");
        var inner = await CreateSubfolder(outer.Id, "inner");
        var file = await UploadBytes(inner.Id, MarkedBytes("DL-NESTED-FILE"));

        await ExpectDownloads(Owner, file, "nested file");
    }

    [Theory]
    [MemberData(nameof(Extensions))]
    public async Task FileOfEachKind_DownloadsUnchanged(string ext)
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes($"DL-{ext}", 900), ext);

        await ExpectDownloads(Owner, file, ext);

        file.ServerName.Should().EndWith($".{ext}");
        (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.Title.Should().Be(file.ServerName);
    }

    [Fact]
    public async Task RepeatedDownloads_AreIdenticalAndChangeNothing()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-REPEAT"));
        await IssueFileKey(file.Id, Owner.Id, "dl-fk-owner");

        async Task<string> Read()
        {
            var info = (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

            return JsonSerializer.Serialize(new
            {
                info.Version,
                info.VersionGroup,
                info.Encrypted,
                info.Title,
                info.ContentLength,
                info.Updated,
                FileKeys = await FileKeyValues(file.Id)
            });
        }

        var before = await Read();

        var first = await DownloadVia(file.Id);
        var second = await DownloadVia(file.Id);

        first.Bytes.Should().Equal(file.Bytes);
        second.Bytes.Should().Equal(first.Bytes);
        (await Read()).Should().Be(before);
        before.Should().Contain("\"Encrypted\":true").And.Contain("dl-fk-owner");
    }

    [Fact]
    public async Task AFile_NeverReturnsTheContentOfAnotherFile()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-ALPHA"));
        var other = await UploadBytes(roomId, MarkedBytes("DL-OMEGA"));

        var a = await DownloadVia(file.Id);
        var b = await DownloadVia(other.Id);

        a.Bytes.Should().Equal(file.Bytes);
        b.Bytes.Should().Equal(other.Bytes);
        ContainsMarker(a.Bytes!, "DL-OMEGA").Should().BeFalse();
        ContainsMarker(b.Bytes!, "DL-ALPHA").Should().BeFalse();
    }

    [Fact]
    public async Task TheDownload_CarriesTheServerNameNotAUserChosenOne()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-NAME-FILE"));
        var url = (await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;

        var got = await Fetch(url);

        got.Status.Should().Be(200);
        got.Disposition.Should().Contain(file.ServerName);
        // The listing names the file by its server name too.
        (await FilesIn(roomId)).Select(f => f.Title).Should().Contain(file.ServerName);
    }

    [Fact]
    public async Task Member_DownloadsFromAnArchivedPrivateRoom()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-ARCH"));
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await IssueFileKey(file.Id, member.Id, "dl-fk");
        await ExpectDownloads(member, file, "before archiving");

        await _filesClient.Authenticate(Owner);
        await ArchiveRoom(roomId);

        await ExpectDownloads(member, file, "archived room");
    }

    [Fact]
    public async Task AFileThatDoesNotExist_IsNotFound()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-MISSING"));
        await ExpectDownloads(Owner, file, "existing file (control)");

        (await DownloadVia(987654321)).Issued.Should().Be(404);
    }

    [Fact]
    public async Task APermanentlyDeletedFile_IsNoLongerServed()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-DELETED"));
        var knownUrl = (await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;
        await ExpectDownloads(Owner, file, "before deletion");

        await _filesApi.DeleteFileAsync(file.Id, new DeleteFileRequest(immediately: true), cancellationToken: TestContext.Current.CancellationToken);
        var operations = await WaitLongOperation();
        operations!.Should().OnlyContain(o => string.IsNullOrEmpty(o.Error));

        (await DownloadVia(file.Id)).Issued.Should().Be(404);
        var stale = await Fetch(knownUrl);
        // No contract fixes the refusal status of an address for a deleted file: a refusal (4xx), never a server error, no content.
        stale.Status.Should().BeInRange(400, 499);
        ContainsMarker(stale.Bytes, "DL-DELETED").Should().BeFalse();
    }

    [Fact]
    public async Task AMalformedId_NeverReturnsContent()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-MALFORMED"));
        await ExpectDownloads(Owner, file, "existing file (control)");

        // No contract fixes the status for a value that is no id; it must be a client refusal, never a 5xx.
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _filesApi.GetPresignedUriAsync("not-a-file-id", TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().BeInRange(400, 499);
        await ExpectDownloads(Owner, file, "existing file (after)");
    }
}
