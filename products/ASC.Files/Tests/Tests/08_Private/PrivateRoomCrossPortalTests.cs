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
/// Isolation between two portals. A second portal is registered with its own owner, a private room, a nested folder, an
/// encrypted file and an open upload session; the owner of the first portal tries each of these real objects of the second
/// portal on the first one, and with the first portal's token on the second portal's host. The second portal's own owner is
/// the positive control for every refusal, and the second portal is read back to prove nothing changed there.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomCrossPortalTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    private sealed record PortalB(PortalClients Clients, int RoomId, int InnerId, int FileId, byte[] FileBytes, string SessionId) : IDisposable
    {
        public void Dispose() => Clients.Dispose();
    }

    private async Task<PortalB> CreatePortalB()
    {
        var ct = TestContext.Current.CancellationToken;
        var clients = await Fixture.CreatePortalAsync(ct);
        await clients.FilesHttpClient.Authenticate(clients.Owner);
        await clients.PrivacyroomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.Empty, $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"), ct);

        var room = (await clients.RoomsApi.CreateRoomAsync(new CreateRoomRequestDto("P3PORTALB " + Guid.NewGuid().ToString("N")[..6], roomType: RoomType.CustomRoom, @private: true), ct)).Response;
        var inner = (await clients.FoldersApi.CreateFolderAsync(room.Id, new CreateFolder("inner"), ct)).Response;

        var bytes = MarkedBytes("P3-B-FILE");
        var name = $"{Guid.NewGuid()}.docx";
        var opened = (await clients.OperationsApi.CreateUploadSessionInFolderAsync(inner.Id, new SessionRequest(name, bytes.Length, encrypted: true), ct)).Response;
        var stored = (await clients.OperationsApi.UploadSessionAsync(inner.Id, opened.Id, Part(bytes, name), ct)).Response.File;

        var session = (await clients.OperationsApi.CreateUploadSessionInFolderAsync(room.Id, new SessionRequest($"{Guid.NewGuid()}.docx", 20, encrypted: true), ct)).Response;

        return new PortalB(clients, room.Id, inner.Id, stored.Id, bytes, session.Id);
    }

    private static async Task<int> SendToB(PortalB b, string sessionId)
    {
        try
        {
            return (int)(await b.Clients.OperationsApi.UploadSessionWithHttpInfoAsync(b.RoomId, sessionId, Part(new byte[20]), TestContext.Current.CancellationToken)).StatusCode;
        }
        catch (ApiException exception)
        {
            return exception.ErrorCode;
        }
    }

    [Fact]
    public async Task TheOwnerOfOnePortal_ReachesNothingOfAPrivateRoomOfAnotherPortal()
    {
        using var b = await CreatePortalB();
        await _filesClient.Authenticate(Owner);
        var roomA = await OwnerRoom();
        (await _roomsApi.GetRoomInfoAsync(roomA, TestContext.Current.CancellationToken)).Response.Id.Should().Be(roomA);

        // Controls: the second portal's owner reads every object.
        var ct = TestContext.Current.CancellationToken;
        (await b.Clients.RoomsApi.GetRoomInfoAsync(b.RoomId, ct)).Response.Id.Should().Be(b.RoomId);
        (await b.Clients.FoldersApi.GetFolderInfoAsync(b.InnerId, ct)).Response.Id.Should().Be(b.InnerId);
        (await b.Clients.FilesApi.GetFileInfoAsync(b.FileId, cancellationToken: ct)).Response.Id.Should().Be(b.FileId);
        (await b.Clients.FilesApi.GetPresignedUriAsync(b.FileId, ct)).Response.Should().NotBeNullOrEmpty();

        // The first portal's owner, on the first portal, with the second portal's ids: unknown objects.
        (await StatusOf(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(b.RoomId, ct))).Should().Be(404, "room");
        (await StatusOf(() => _foldersApi.GetFolderInfoWithHttpInfoAsync(b.InnerId, ct))).Should().Be(404, "folder");
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(b.FileId, cancellationToken: ct))).Should().Be(404, "file");
        (await StatusOf(() => _filesApi.GetPresignedUriWithHttpInfoAsync(b.FileId, ct))).Should().Be(404, "download address");
        (await StatusOf(() => _sharingApi.GetEncryptionAccessWithHttpInfoAsync(b.FileId, ct))).Should().Be(404, "file keys");
        (await StatusOf(() => _filesApi.GetEncryptionInfoWithHttpInfoAsync(b.FileId, ct))).Should().Be(403, "getEncryptionInfo answers 403 for an unknown file everywhere");

        // The first portal's credentials on the second portal's host.
        var raw = new RawApiClient(b.Clients.FilesHttpClient);
        var ownToken = b.Clients.FilesHttpClient.DefaultRequestHeaders.Authorization;

        foreach (var path in new[] { $"rooms/{b.RoomId}", $"file/{b.FileId}" })
        {
            (await raw.GetAsync($"api/2.0/files/{path}", ct)).StatusCode.Should().Be(HttpStatusCode.OK, $"control: {path} with the second portal's own token");
        }

        b.Clients.FilesHttpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Owner.Token);

        foreach (var (name, path, expected) in new[]
        {
            ("room", $"rooms/{b.RoomId}", HttpStatusCode.Unauthorized),
            ("folder", $"folder/{b.InnerId}", HttpStatusCode.Unauthorized),
            ("file", $"file/{b.FileId}", HttpStatusCode.Unauthorized),
            ("file keys", $"file/{b.FileId}/publickeys", HttpStatusCode.Forbidden),
            ("download address", $"file/{b.FileId}/presigneduri", HttpStatusCode.Unauthorized)
        })
        {
            using var response = await raw.GetAsync($"api/2.0/files/{path}", ct);
            response.StatusCode.Should().Be(expected, $"{name} with the first portal's token on the second portal");
        }

        b.Clients.FilesHttpClient.DefaultRequestHeaders.Authorization = ownToken;

        // Nothing changed over there: the bytes and the session still usable by its owner.
        var got = await FetchAs(b);
        got.Should().Equal(b.FileBytes);
        (await SendToB(b, b.SessionId)).Should().Be(201);
    }

    private static async Task<byte[]> FetchAs(PortalB b)
    {
        var url = (await b.Clients.FilesApi.GetPresignedUriAsync(b.FileId, TestContext.Current.CancellationToken)).Response;
        using var response = await b.Clients.FilesHttpClient.GetAsync(url, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, "download of the second portal's file");

        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TheOwnerOfOnePortal_CannotUseAnUploadSessionOfAnotherPortal()
    {
        using var b = await CreatePortalB();
        var roomA = await OwnerRoom();

        // An upload into the other portal's room and its folder.
        (await OpenSession(b.RoomId, 20)).Status.Should().Be(404);
        (await OpenSession(b.InnerId, 20)).Status.Should().Be(404);

        // A session is its opener's alone: knowing its id is not enough.
        (await SendNext(roomA, b.SessionId, new byte[20])).Status.Should().Be(403);
        (await SendNext(b.RoomId, b.SessionId, new byte[20])).Status.Should().Be(403);

        // Cancelling is the opener's alone: another portal's caller is refused like any non-opener.
        (await AbortStatus(b.RoomId, b.SessionId)).Should().Be(403);

        // The second portal's session is untouched and usable by its owner.
        (await SendToB(b, b.SessionId)).Should().Be(201);
    }

    /// <summary>A caller who cannot tell a foreign session from one that never existed learns nothing about the other portal.</summary>
    [Fact]
    [Trait("Bug", "85926")]
    public async Task AForeignUploadSession_IsIndistinguishableFromOneThatNeverExisted()
    {
        using var b = await CreatePortalB();
        var roomA = await OwnerRoom();
        var unknownId = Guid.NewGuid().ToString();

        // Control: an unissued id is not a session anywhere.
        (await SendToB(b, unknownId)).Should().Be(404, "an unissued id is unknown to the portal that owns the room");

        var foreignOnOwnRoom = await SendNext(roomA, b.SessionId, new byte[20]);
        var unknownOnOwnRoom = await SendNext(roomA, unknownId, new byte[20]);
        var foreignOnForeignRoom = await SendNext(b.RoomId, b.SessionId, new byte[20]);
        var unknownOnForeignRoom = await SendNext(b.RoomId, unknownId, new byte[20]);
        var foreignAbort = await AbortStatus(b.RoomId, b.SessionId);
        var unknownAbort = await AbortStatus(b.RoomId, unknownId);

        (await SendToB(b, b.SessionId)).Should().Be(201, "portal B's own session is still usable");

        foreignOnOwnRoom.Status.Should().Be(unknownOnOwnRoom.Status, "send into the caller's own room: foreign id answers as an unknown one");
        foreignOnForeignRoom.Status.Should().Be(unknownOnForeignRoom.Status, "send into the other portal's room: foreign id answers as an unknown one");
        foreignAbort.Should().Be(unknownAbort, "abort: foreign id answers as an unknown one");
    }
}
