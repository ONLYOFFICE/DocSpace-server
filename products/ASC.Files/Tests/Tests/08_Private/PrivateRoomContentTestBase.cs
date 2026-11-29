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
/// Shared setup for the suites that put content into a private room and read it back: encrypted uploads with
/// marked bytes, downloads through the presigned address and the bulk archive, and the session calls with the
/// status of the answer instead of an exception. The portal never reads the bytes of an encrypted upload, so the
/// buffers here are random with a unique marker: they prove WHICH bytes are stored, for WHOM and WHERE, not that
/// anything is really encrypted (that is <c>PrivacyRoomTest.CRUD_UserPrivateKey</c> and the crypto package).
/// </summary>
public abstract class PrivateRoomContentTestBase(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    protected sealed record Uploaded(int Id, string ServerName, byte[] Bytes);

    protected sealed record Opened(int Status, string? Id, string Name);

    /// <summary>The answer to a part: its status and the id of the stored file (0 while the upload is not complete).</summary>
    protected sealed record Sent(int Status, int FileId);

    protected sealed record Download(int Issued, string? Url, int Fetched, byte[]? Bytes);

    protected sealed record Bulk(int Status, string? Error, int Fetched, byte[]? Bytes, List<(string Name, byte[] Bytes)>? Entries);

    protected sealed record Fetched(int Status, byte[] Bytes, string Disposition);

    /// <summary>Random bytes that begin with a unique printable marker, for leak checks.</summary>
    protected static byte[] MarkedBytes(string marker, int size = 600)
    {
        var head = Encoding.UTF8.GetBytes(marker + ":");
        var bytes = new byte[Math.Max(size, head.Length + 16)];

        RandomNumberGenerator.Fill(bytes);
        head.CopyTo(bytes, 0);

        return bytes;
    }

    protected static bool ContainsMarker(byte[] body, string marker) => body.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker)) >= 0;

    protected static FileParameter Part(byte[] bytes, string name = "part") => new(name, "application/octet-stream", new MemoryStream(bytes));

    /// <summary>The status of a call: its HTTP status on success, the error status when the SDK throws.</summary>
    protected static async Task<int> StatusOf<T>(Func<Task<ApiResponse<T>>> call)
    {
        try
        {
            return (int)(await call()).StatusCode;
        }
        catch (ApiException exception)
        {
            return exception.ErrorCode;
        }
    }

    /// <summary>A member of the given type holding an account key; the shared client is the portal owner again afterwards.</summary>
    protected async Task<User> KeyedMember(EmployeeType type)
    {
        var user = await InviteWithKeys(type);
        await _filesClient.Authenticate(Owner);

        return user;
    }

    /// <summary>Like <see cref="KeyedMember"/>, and the key the member stored (both halves as the member sees them).</summary>
    protected async Task<(User User, EncryptionKeyDto Key)> KeyedMemberWithKey(EmployeeType type)
    {
        var user = await InviteContact(type);
        await _filesClient.Authenticate(user);
        var key = await SetFakeKeys(publicKeyPrefix: "member");
        await _filesClient.Authenticate(Owner);

        return (user, key);
    }

    /// <summary>A member of the given type with no key (a guest cannot hold one); the shared client is not changed.</summary>
    protected async Task<User> KeylessMember(EmployeeType type) => await InviteMember(type);

    /// <summary>A private Custom room of the portal owner.</summary>
    protected async Task<int> OwnerRoom()
    {
        await _filesClient.Authenticate(Owner);

        return (await CreatePrivateRoom("Autotest Private " + Guid.NewGuid().ToString("N")[..6], RoomType.CustomRoom)).Id;
    }

    protected async Task<FolderDto> CreateSubfolder(int parentId, string title)
    {
        return (await _foldersApi.CreateFolderAsync(parentId, new CreateFolder(title), TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>Uploads as whoever the shared client is: a one-shot encrypted session under a generated name.</summary>
    protected async Task<Uploaded> UploadBytes(int folderId, byte[]? bytes = null, string ext = "docx")
    {
        bytes ??= RandomNumberGenerator.GetBytes(512);
        var name = $"{Guid.NewGuid()}.{ext}";

        var session = (await _filesOperationsApi.CreateUploadSessionInFolderAsync(
            folderId, new SessionRequest(name, bytes.Length, encrypted: true), TestContext.Current.CancellationToken)).Response;

        var stored = await _filesOperationsApi.UploadSessionWithHttpInfoAsync(folderId, session.Id, Part(bytes, name), TestContext.Current.CancellationToken);

        ((int)stored.StatusCode).Should().Be(201);

        return new Uploaded(stored.Data.Response.File.Id, name, bytes);
    }

    protected async Task<Opened> OpenSession(
        int folderId, long size, string ext = "docx", string? fileName = null, bool encrypted = true, bool createNewIfExist = false)
    {
        var name = fileName ?? $"{Guid.NewGuid()}.{ext}";

        try
        {
            var opened = await _filesOperationsApi.CreateUploadSessionInFolderWithHttpInfoAsync(
                folderId, new SessionRequest(name, size, encrypted: encrypted, createNewIfExist: createNewIfExist), TestContext.Current.CancellationToken);

            return new Opened((int)opened.StatusCode, opened.Data.Response.Id, name);
        }
        catch (ApiException exception)
        {
            return new Opened(exception.ErrorCode, null, name);
        }
    }

    /// <summary>The next part, appended by arrival (<c>POST /files/{folderId}/session/{sessionId}</c>).</summary>
    protected async Task<Sent> SendNext(int folderId, string sessionId, byte[] bytes, string partName = "part")
    {
        try
        {
            var sent = await _filesOperationsApi.UploadSessionWithHttpInfoAsync(folderId, sessionId, Part(bytes, partName), TestContext.Current.CancellationToken);

            return new Sent((int)sent.StatusCode, sent.StatusCode == HttpStatusCode.Created ? sent.Data.Response.File.Id : 0);
        }
        catch (ApiException exception)
        {
            return new Sent(exception.ErrorCode, 0);
        }
    }

    /// <summary>A part kept under its number (<c>POST /files/{folderId}/session/{sessionId}/upload</c>).</summary>
    protected Task<int> SendNumbered(int folderId, string sessionId, int number, byte[] bytes) =>
        StatusOf(() => _filesOperationsApi.UploadAsyncSessionWithHttpInfoAsync(folderId, sessionId, number, Part(bytes), TestContext.Current.CancellationToken));

    protected Task<int> FinalizeStatus(int folderId, string sessionId) =>
        StatusOf(() => _filesOperationsApi.FinalizeSessionWithHttpInfoAsync(folderId, sessionId, TestContext.Current.CancellationToken));

    protected Task<int> AbortStatus(int folderId, string sessionId) =>
        StatusOf(() => _filesOperationsApi.AbortUploadSessionWithHttpInfoAsync(sessionId, folderId, TestContext.Current.CancellationToken));

    protected async Task<int> ChunkSize()
    {
        var settings = (await _filesSettingsApi.GetFilesSettingsAsync(TestContext.Current.CancellationToken)).Response;
        settings.ChunkUploadSize.Should().BePositive();

        return (int)settings.ChunkUploadSize;
    }

    protected async Task<List<FileDto>> FilesIn(int folderId)
    {
        var (files, _) = await _06_Operations.FolderListing.ReadAsync(_foldersApi, folderId, TestContext.Current.CancellationToken);

        return files;
    }

    protected async Task<List<int>> FileIdsIn(int folderId) => [.. (await FilesIn(folderId)).Select(f => f.Id).Order()];

    /// <summary>The caller's file operations that have not finished yet.</summary>
    protected async Task<List<FileOperationDto>> UnfinishedOperations()
    {
        return (await _filesOperationsApi.GetOperationStatusesAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.FindAll(o => !o.Finished);
    }

    protected async Task<Fetched> Fetch(string url)
    {
        using var response = await _filesClient.GetAsync(url, TestContext.Current.CancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        return new Fetched((int)response.StatusCode, bytes, response.Content.Headers.ContentDisposition?.ToString() ?? "");
    }

    /// <summary>The presigned address as whoever the client is, then the bytes behind it. <c>Url</c> is set only when the address was issued.</summary>
    protected async Task<Download> DownloadVia(int fileId)
    {
        string url;

        try
        {
            url = (await _filesApi.GetPresignedUriAsync(fileId, TestContext.Current.CancellationToken)).Response;
        }
        catch (ApiException exception)
        {
            return new Download(exception.ErrorCode, null, 0, null);
        }

        var got = await Fetch(url);

        return new Download(200, url, got.Status, got.Bytes);
    }

    /// <summary>The positive control: the file is there and <paramref name="who"/> fetches exactly its bytes.</summary>
    protected async Task ExpectDownloads(User who, Uploaded file, string label)
    {
        await _filesClient.Authenticate(who);
        var got = await DownloadVia(file.Id);

        got.Issued.Should().Be(200, $"{label}: presigneduri");
        got.Fetched.Should().Be(200, $"{label}: fetching the address");
        got.Bytes.Should().Equal(file.Bytes, $"{label}: the bytes");
    }

    protected async Task<List<Guid>> RoomKeyHolders(int roomId)
    {
        return [.. (await _privacyRoomApi.GetUserKeysForRoomAsync(roomId, TestContext.Current.CancellationToken)).Response.Select(k => k.UserId)];
    }

    protected async Task<FileShare?> AccessOf(int roomId, User user) => (await MemberOfRoomAsync(roomId, user.Id))?.Access;

    protected async Task<int> OwnKeyCount()
    {
        return (await _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken)).Response?.Count ?? 0;
    }

    protected async Task<FileEncryptionInfoDto> EncryptionInfo(int fileId)
    {
        return (await _filesApi.GetEncryptionInfoAsync(fileId, TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>The file keys the caller holds for a file, as the stored strings.</summary>
    protected async Task<List<string>> FileKeyValues(int fileId)
    {
        return [.. (await EncryptionInfo(fileId)).FileKeys?.Select(k => k.PrivateKeyEnc) ?? []];
    }

    /// <summary>Issues one file key as whoever the client is; returns the recipients the call skipped.</summary>
    protected async Task<List<Guid>> IssueFileKey(int fileId, Guid userId, string value)
    {
        return (await _filesApi.SetEncryptionInfoAsync(
            fileId, [new AccessRequestKeyDto(userId, Guid.Empty, value)], TestContext.Current.CancellationToken)).Response.SkippedUserIds;
    }

    protected async Task<int> IssueFileKeyStatus(int fileId, Guid userId, string value)
    {
        return await StatusOf(() => _filesApi.SetEncryptionInfoWithHttpInfoAsync(
            fileId, [new AccessRequestKeyDto(userId, Guid.Empty, value)], TestContext.Current.CancellationToken));
    }

    protected async Task<int> EncryptionInfoStatus(int fileId)
    {
        return await StatusOf(() => _filesApi.GetEncryptionInfoWithHttpInfoAsync(fileId, TestContext.Current.CancellationToken));
    }

    /// <summary>Removes a member the way the room's manager does: access <c>None</c>.</summary>
    protected async Task RemoveFromRoom(int roomId, User user)
    {
        await InviteToRoom(roomId, user, FileShare.None);
    }

    /// <summary>
    /// <c>PUT /files/fileops/bulkdownload</c> as whoever the client is, the wait for the operation and the fetch of what its
    /// <c>url</c> points at. A single requested file comes back as the bare file, anything else as an archive.
    /// </summary>
    protected async Task<Bulk> BulkDownload(int[] fileIds, int[] folderIds)
    {
        List<FileOperationDto> results;

        try
        {
            results = (await _filesOperationsApi.BulkDownloadAsync(
                new DownloadRequestDto(
                    folderIds: [.. folderIds.Select(id => new DownloadRequestDtoAllOfFolderIds(id))],
                    fileIds: [.. fileIds.Select(id => new DownloadRequestDtoAllOfFileIds(id))],
                    fileConvertIds: [])
                { ReturnSingleOperation = true },
                cancellationToken: TestContext.Current.CancellationToken)).Response;
        }
        catch (ApiException exception)
        {
            return new Bulk(exception.ErrorCode, null, 0, null, null);
        }

        if (results.Count == 0 || results.Exists(r => !r.Finished))
        {
            results = await WaitLongOperation(results.FirstOrDefault()?.Id) ?? [];
        }

        var operation = results.Find(r => r.Operation == FileOperationType.Download) ?? results.FirstOrDefault();

        if (operation == null || string.IsNullOrEmpty(operation.Url))
        {
            return new Bulk(200, operation?.Error, 0, null, null);
        }

        var got = await Fetch(operation.Url);

        List<(string Name, byte[] Bytes)>? entries = null;

        if (got.Bytes.Length > 2 && got.Bytes[0] == 'P' && got.Bytes[1] == 'K')
        {
            using var archive = new ZipArchive(new MemoryStream(got.Bytes));
            entries = [];

            foreach (var entry in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
            {
                using var stream = entry.Open();
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
                entries.Add((entry.FullName, copy.ToArray()));
            }
        }

        return new Bulk(200, operation.Error, got.Status, got.Bytes, entries);
    }

    /// <summary>Waits until the file is gone for the caller (the delete runs as an operation); returns the last status seen.</summary>
    protected async Task<int> WaitUntilFileGone(int fileId)
    {
        return await PollUntil(
            async () => await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)),
            status => status == 404,
            TimeSpan.FromSeconds(30));
    }

    /// <summary>What a stored file must look like and carry, read back as the portal owner.</summary>
    protected async Task ExpectStored(int fileId, byte[] bytes, int folderId, string? title = null, string? ext = null, Guid? createdBy = null)
    {
        await _filesClient.Authenticate(Owner);

        var info = (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        info.FolderId.Should().Be(folderId);
        info.Encrypted.Should().BeTrue();
        info.PureContentLength.Should().Be(bytes.Length);
        info.Version.Should().Be(1);

        if (title != null)
        {
            info.Title.Should().Be(title);
        }

        if (ext != null)
        {
            info.FileExst.Should().Be($".{ext}");
        }

        if (createdBy != null)
        {
            info.CreatedBy.Id.Should().Be(createdBy.Value);
        }

        var got = await DownloadVia(fileId);

        got.Issued.Should().Be(200, "presigneduri");
        got.Fetched.Should().Be(200, "fetching the bytes");
        got.Bytes.Should().Equal(bytes, "stored bytes");
    }

    /// <summary>A refused upload leaves the room as it was and no operation hanging.</summary>
    protected async Task ExpectUntouched(int roomId, List<int> before)
    {
        (await FileIdsIn(roomId)).Should().Equal(before);
        (await UnfinishedOperations()).Should().BeEmpty();
    }

    /// <summary>Whatever a session answered, the answer and the room must agree: no server error, a file exactly when 201.</summary>
    protected async Task ExpectSessionOutcome(int roomId, Sent sent, string label)
    {
        sent.Status.Should().BeLessThan(500, $"{label}: a server error");

        var ids = await FileIdsIn(roomId);

        if (sent.Status == 201)
        {
            ids.Should().Equal(new[] { sent.FileId }, $"{label}: reported stored");
        }
        else
        {
            ids.Should().BeEmpty($"{label}: not stored, so nothing may be left");
        }

        (await UnfinishedOperations()).Should().BeEmpty($"{label}: operations");
    }
}
