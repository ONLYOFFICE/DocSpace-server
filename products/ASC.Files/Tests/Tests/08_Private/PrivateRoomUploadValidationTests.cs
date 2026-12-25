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
/// <c>POST /files/{folderId}/session</c> into a private room when the session cannot or must not open: a folder that is not
/// there, an archived room, an invalid size or name, a session without the encrypted flag, the general upload routes, and an
/// upload over a file of the same server name. A refused upload leaves the room as it was and no operation hanging.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomUploadValidationTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    [Fact]
    public async Task UploadIntoAFolderThatDoesNotExist_IsAnsweredAsNotFound()
    {
        var roomId = await OwnerRoom();

        var opened = await OpenSession(2147480000, 20);

        opened.Status.Should().Be(404);
        await ExpectUntouched(roomId, []);
    }

    [Fact]
    public async Task UploadIntoAFolderDeletedFromTheRoom_IsAnsweredAsNotFound()
    {
        var roomId = await OwnerRoom();
        var folder = await CreateSubfolder(roomId, "short-lived");
        (await OpenSession(folder.Id, 20)).Status.Should().Be(200);
        await _foldersApi.DeleteFolderAsync(folder.Id, new DeleteFolderRequest(deleteAfter: false, immediately: true), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        var opened = await OpenSession(folder.Id, 20);

        opened.Status.Should().Be(404);
        await ExpectUntouched(roomId, []);
    }

    [Fact]
    public async Task UploadIntoAnArchivedPrivateRoom_IsRefused()
    {
        var roomId = await OwnerRoom();
        var control = await UploadBytes(roomId);
        await ArchiveRoom(roomId);

        var opened = await OpenSession(roomId, 20);

        // The SDK is silent about archived rooms; the refusal is the observed answer.
        opened.Status.Should().Be(403);
        await ExpectUntouched(roomId, [control.Id]);
    }

    [Fact]
    public async Task ANegativeSize_IsRejectedWhenTheSessionOpens()
    {
        var roomId = await OwnerRoom();

        var opened = await OpenSession(roomId, -1);

        opened.Status.Should().Be(400);
        opened.Id.Should().BeNull();
        await ExpectUntouched(roomId, []);
    }

    [Fact]
    public async Task ASessionWithoutAFileName_IsRejected()
    {
        var roomId = await OwnerRoom();

        var opened = await OpenSession(roomId, 20, fileName: "");

        opened.Status.Should().Be(400);
        opened.Id.Should().BeNull();
        await ExpectUntouched(roomId, []);
    }

    [Fact]
    public async Task AMalformedFolderId_OpensNoSession()
    {
        var roomId = await OwnerRoom();

        // The typed signature takes an int for a private room's folder; the string overload sends the malformed id.
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await _filesOperationsApi.CreateUploadSessionInFolderAsync(
            "not-a-folder-id", new SessionRequest($"{Guid.NewGuid()}.docx", 20, encrypted: true), TestContext.Current.CancellationToken));

        // A client error, never a server one; the exact status is left open.
        exception.ErrorCode.Should().BeInRange(400, 499);
        await ExpectUntouched(roomId, []);
    }

    [Fact]
    public async Task AnUploadWithEncryptedFalse_IsRefusedAndCreatesNoFile()
    {
        var roomId = await OwnerRoom();
        var control = await UploadBytes(roomId);

        var opened = await OpenSession(roomId, 20, encrypted: false);

        // The SDK says false stores the bytes as they arrive and does not mention a private room; the refusal is the observed answer.
        opened.Status.Should().Be(403);
        opened.Id.Should().BeNull();
        await ExpectUntouched(roomId, [control.Id]);
    }

    [Fact]
    public async Task AnUploadWithoutTheEncryptedFlag_IsRefusedAndCreatesNoFile()
    {
        var roomId = await OwnerRoom();
        var control = await UploadBytes(roomId);

        // raw: the typed request always writes the flag (EmitDefaultValue), so the field can only be left out by hand
        using var response = await _filesClient.PostAsJsonAsync(
            $"api/2.0/files/{roomId}/session",
            new { fileName = $"{Guid.NewGuid()}.docx", fileSize = 20 },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ExpectUntouched(roomId, [control.Id]);
    }

    [Fact]
    public async Task TheGeneralUploadRoutes_CannotPutAPlainFileIntoAPrivateRoom()
    {
        var roomId = await OwnerRoom();
        var control = await UploadBytes(roomId);
        var bytes = MarkedBytes("UP-PLAIN", 40);

        var simple = await StatusOf(() => _foldersApi.UploadFileWithHttpInfoAsync(roomId, file: Part(bytes, "plain.docx"), cancellationToken: TestContext.Current.CancellationToken));
        // Conversion-related switches change nothing about the refusal.
        var switched = await StatusOf(() => _foldersApi.UploadFileWithHttpInfoAsync(
            roomId, createNewIfExist: true, storeOriginalFile: false, keepConvertStatus: true, file: Part(bytes, "plain.docx"), cancellationToken: TestContext.Current.CancellationToken));
        var inserted = await StatusOf(() => _foldersApi.InsertFileWithHttpInfoAsync(roomId, insertFileFile: Part(bytes, "plain.docx"), cancellationToken: TestContext.Current.CancellationToken));

        simple.Should().Be(403);
        switched.Should().Be(403);
        // The status of insert is not defined; no plain file may arrive, and it must not be a server error.
        inserted.Should().BeLessThan(500, "insert: a server error");
        await ExpectUntouched(roomId, [control.Id]);
    }

    /// <summary>
    /// The room of a file is the folder itself or a folder above it, and the two are found by different reads.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoRouteThatStoresAPlainFile_WorksInThePrivateRoomOrInItsSubfolder(bool inSubfolder)
    {
        var roomId = await OwnerRoom();
        var folderId = inSubfolder ? (await CreateSubfolder((await CreateSubfolder(roomId, "outer")).Id, "inner")).Id : roomId;

        var created = await StatusOf(() => _filesApi.CreateFileWithHttpInfoAsync(folderId, new CreateFileRequest("plain.docx"), TestContext.Current.CancellationToken));
        var uploaded = await StatusOf(() => _foldersApi.UploadFileWithHttpInfoAsync(
            folderId, file: Part(MarkedBytes("UP-PLAIN-NESTED", 40), "plain.docx"), cancellationToken: TestContext.Current.CancellationToken));
        var opened = await OpenSession(folderId, 20, encrypted: false);

        created.Should().Be(403);
        uploaded.Should().Be(403);
        opened.Status.Should().Be(403);
        (await FileIdsIn(folderId)).Should().BeEmpty();
    }

    [Fact]
    public async Task UploadingOverAnExistingPrivateFileWithoutTheEncryptedFlag_IsRefusedAndChangesNothing()
    {
        var roomId = await OwnerRoom();
        var original = await UploadBytes(roomId, MarkedBytes("UP-ORIGINAL"));

        var opened = await OpenSession(roomId, 20, fileName: original.ServerName, encrypted: false, createNewIfExist: false);

        opened.Status.Should().Be(403);
        await ExpectUntouched(roomId, [original.Id]);
        await ExpectStored(original.Id, original.Bytes, roomId, original.ServerName);
    }

    [Fact]
    public async Task OneRefusedUploadAmongSeveral_DoesNotSpoilTheOthers_AndARetrySucceeds()
    {
        var roomId = await OwnerRoom();

        var goodFirst = UploadBytes(roomId, MarkedBytes("UP-BATCH-1"));
        var refusedOne = OpenSession(roomId, 20, encrypted: false);
        var goodSecond = UploadBytes(roomId, MarkedBytes("UP-BATCH-2"));
        await Task.WhenAll(goodFirst, refusedOne, goodSecond);

        (await refusedOne).Status.Should().Be(403);
        var first = await goodFirst;
        var second = await goodSecond;
        (await FileIdsIn(roomId)).Should().Equal([.. new[] { first.Id, second.Id }.Order()]);
        await ExpectStored(first.Id, first.Bytes, roomId);
        await ExpectStored(second.Id, second.Bytes, roomId);

        // The same upload sent properly afterwards goes through.
        var retry = await UploadBytes(roomId, MarkedBytes("UP-BATCH-RETRY"));
        await ExpectStored(retry.Id, retry.Bytes, roomId);
        (await FilesIn(roomId)).Should().HaveCount(3);
    }

    [Fact]
    public async Task UploadingUnderAnExistingServerName_StoresASecondFileAndKeepsTheFirst()
    {
        var roomId = await OwnerRoom();
        var first = await UploadBytes(roomId, MarkedBytes("UP-SAMENAME-1"));
        var secondBytes = MarkedBytes("UP-SAMENAME-2");

        var opened = await OpenSession(roomId, secondBytes.Length, fileName: first.ServerName);
        opened.Status.Should().Be(200);
        var sent = await SendNext(roomId, opened.Id!, secondBytes);

        sent.Status.Should().Be(201);
        sent.FileId.Should().NotBe(first.Id);
        // No overwrite and no new version: two files, each at version 1 with its own bytes.
        await ExpectStored(first.Id, first.Bytes, roomId);
        await ExpectStored(sent.FileId, secondBytes, roomId);
        (await FileIdsIn(roomId)).Should().Equal([.. new[] { first.Id, sent.FileId }.Order()]);
    }

    [Fact]
    public async Task AnEmptyFile_IsAccepted_AndStoredAsAnEmptyFile_Recorded()
    {
        var roomId = await OwnerRoom();

        var opened = await OpenSession(roomId, 0);
        opened.Status.Should().BeLessThan(500, "opening: a server error");

        if (opened.Id != null)
        {
            var sent = await SendNext(roomId, opened.Id, []);
            await ExpectSessionOutcome(roomId, sent, "an empty file");
        }
        else
        {
            await ExpectUntouched(roomId, []);
        }
    }

    /// <summary>The declared size is "compared with the parts as they arrive": either the upload is refused, or the file reports the bytes it really holds. No bug number is known yet.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    public async Task APayloadShorterThanTheDeclaredFileSize_IsRefusedOrStoredWithItsRealSize()
    {
        var roomId = await OwnerRoom();
        var payload = Enumerable.Repeat((byte)5, 50).ToArray();
        var opened = await OpenSession(roomId, 100);
        opened.Status.Should().Be(200);

        var sent = await SendNext(roomId, opened.Id!, payload);

        var listed = await FileIdsIn(roomId);

        if (sent.Status == 201)
        {
            var info = (await _filesApi.GetFileInfoAsync(sent.FileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
            var got = await DownloadVia(sent.FileId);
            got.Issued.Should().Be(200, "presigneduri");
            got.Fetched.Should().Be(200, "fetching the bytes");
            info.PureContentLength.Should().Be(got.Bytes!.Length, "the file is reported with the bytes it holds, not the declared size");
        }
        else
        {
            sent.Status.Should().Be(400);
            listed.Should().BeEmpty();
        }
    }
}
