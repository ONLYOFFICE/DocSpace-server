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
/// <c>PUT /files/fileops/bulkdownload</c> over files of a private room: the archive holds the uploaded bytes under the
/// server names, with the folder structure of what was asked for. The refusals of the whole call are in
/// <see cref="PrivateRoomDownloadIsolationTests"/>.
/// </summary>
[Trait("Category", "Download")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomBulkDownloadTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    [Fact]
    public async Task SeveralFiles_ComeBackInOneArchiveWithTheirBytes()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-BULK-A"));
        var second = await UploadBytes(roomId, MarkedBytes("DL-BULK-B"), "pdf");

        var bulk = await BulkDownload([file.Id, second.Id], []);

        bulk.Status.Should().Be(200);
        bulk.Error.Should().BeNullOrEmpty();
        bulk.Fetched.Should().Be(200);
        var entries = bulk.Entries!;
        bulk.Entries.Should().NotBeNull("the answer is an archive");
        entries.Select(e => e.Name).Should().BeEquivalentTo([file.ServerName, second.ServerName]);
        entries.Single(e => e.Name == file.ServerName).Bytes.Should().Equal(file.Bytes);
        entries.Single(e => e.Name == second.ServerName).Bytes.Should().Equal(second.Bytes);
    }

    [Fact]
    public async Task AFolder_ComesBackAsAnArchiveOfItsFilesOnly()
    {
        var roomId = await OwnerRoom();
        await UploadBytes(roomId, MarkedBytes("DL-BULK-ROOTFILE"));
        var folder = await CreateSubfolder(roomId, "pack");
        var inFolder = await UploadBytes(folder.Id, MarkedBytes("DL-IN-FOLDER"));
        var outside = await UploadBytes(roomId, MarkedBytes("DL-OUTSIDE-FOLDER"));
        await ExpectDownloads(Owner, outside, "outside file (control)");

        var bulk = await BulkDownload([], [folder.Id]);

        bulk.Status.Should().Be(200);
        var entries = bulk.Entries!;
        bulk.Entries.Should().NotBeNull("the answer is an archive");
        entries.Select(e => e.Name).Should().Equal(inFolder.ServerName);
        entries[0].Bytes.Should().Equal(inFolder.Bytes);
        ContainsMarker(bulk.Bytes!, "DL-OUTSIDE-FOLDER").Should().BeFalse();
    }

    [Fact]
    public async Task AWholeRoom_ComesBackWithItsFolderStructure()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-BULK-ROOM"));
        var docs = await CreateSubfolder(roomId, "docs");
        var nested = await UploadBytes(docs.Id, MarkedBytes("DL-BULK-NESTED"), "xlsx");

        var bulk = await BulkDownload([], [roomId]);

        bulk.Status.Should().Be(200);
        var entries = bulk.Entries!;
        bulk.Entries.Should().NotBeNull("the answer is an archive");
        entries.Select(e => e.Name).Should().BeEquivalentTo([file.ServerName, $"docs/{nested.ServerName}"]);
        entries.Single(e => e.Name == file.ServerName).Bytes.Should().Equal(file.Bytes);
        entries.Single(e => e.Name == $"docs/{nested.ServerName}").Bytes.Should().Equal(nested.Bytes);
    }

    [Fact]
    public async Task AMembersArchiveOfTheRoom_HoldsTheSameFiles()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-BULK-MEMBER"));
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await IssueFileKey(file.Id, member.Id, "dl-fk");

        await _filesClient.Authenticate(member);
        var bulk = await BulkDownload([], [roomId]);

        bulk.Status.Should().Be(200);
        var entries = bulk.Entries!;
        bulk.Entries.Should().NotBeNull("the answer is an archive");
        entries.Select(e => e.Name).Should().Equal(file.ServerName);
        entries[0].Bytes.Should().Equal(file.Bytes);
    }

    [Fact]
    public async Task ARequestMixingReadableAndUnreadableFiles_NeverCarriesTheUnreadableOne()
    {
        var member = await KeyedMember(EmployeeType.User);
        var room = await OwnerRoom();
        var hiddenRoom = await OwnerRoom();
        var open = await UploadBytes(room, MarkedBytes("DL-MIX-READABLE"));
        var secret = await UploadBytes(hiddenRoom, MarkedBytes("DL-MIX-SECRET"));
        await InviteToRoom(room, member, FileShare.Read);
        await IssueFileKey(open.Id, member.Id, "dl-fk");
        await ExpectDownloads(Owner, secret, "unreadable file (control)");
        await ExpectDownloads(member, open, "readable file (control)");

        var mixed = await BulkDownload([open.Id, secret.Id], []);

        // The status is not asserted: the unreadable file must be absent whatever it is, and the call must not be a server error.
        mixed.Status.Should().BeLessThan(500, "bulkdownload of a mixed request");
        (mixed.Bytes != null && ContainsMarker(mixed.Bytes, "DL-MIX-SECRET")).Should().BeFalse("the unreadable file's bytes");
        (mixed.Entries?.Select(e => e.Name) ?? []).Should().NotContain(secret.ServerName);
    }

    [Fact]
    public async Task ASingleFile_ComesBackAsItself()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId, MarkedBytes("DL-BULK-ONE"));

        var bulk = await BulkDownload([file.Id], []);

        bulk.Status.Should().Be(200);
        bulk.Fetched.Should().Be(200);

        // Observed: a one-file request is not wrapped in a ZIP.
        if (bulk.Entries != null)
        {
            bulk.Entries.Should().ContainSingle();
        }

        (bulk.Entries is { Count: > 0 } archive ? archive[0].Bytes : bulk.Bytes).Should().Equal(file.Bytes);
    }

    /// <summary>The documentation says an item the caller may not read fails the whole call with 403; ordinary rooms answer 200 and pack only the readable file. No bug number is known yet.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    public async Task ARequestMixingAReadableAndAnUnreadableFile_FailsWith403()
    {
        var member = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var openRoom = (await CreateCustomRoom("Autotest Ordinary Mixed")).Id;
        var hiddenRoom = (await CreateCustomRoom("Autotest Ordinary Hidden")).Id;
        var readable = (await CreateFile("readable.docx", openRoom)).Id;
        var unreadable = (await CreateFile("unreadable.docx", hiddenRoom)).Id;
        await InviteToRoom(openRoom, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(readable, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(200, "the member reads the readable file");
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(unreadable, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(403, "the member is refused the unreadable file");
        (await BulkDownload([readable], [])).Status.Should().Be(200, "control: the readable file alone");

        var mixed = await BulkDownload([readable, unreadable], []);

        mixed.Status.Should().Be(403);
    }
}
