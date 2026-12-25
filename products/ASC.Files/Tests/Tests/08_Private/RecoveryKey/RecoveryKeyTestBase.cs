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


namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// Calls of the recovery key of the portal. The routes and the <c>recoveryKey</c> field go over raw HTTP: the pinned
/// DocSpace.API.SDK does not have them yet. shortcut: raw until the SDK is regenerated, then move to the SDK.
/// </summary>
public abstract class RecoveryKeyTestBase(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    /// <summary>A private room of the owner with one encrypted file, a content creator in it, and the portal's recovery key.</summary>
    protected sealed record Scene(int RoomId, int FileId, Guid KeyId, User Creator);

    protected async Task<Scene> SceneWithRecoveryKey()
    {
        var creator = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var fileId = await UploadEncryptedFile(roomId, "covered.docx");
        var key = await CreateRecoveryKeyAsOwner();

        return new Scene(roomId, fileId, key.GetProperty("id").GetGuid(), creator);
    }

    /// <summary>
    /// The scene with a wrap of its file, after which the key was replaced: a change that is not finished, and the id of the
    /// current key. The client is the portal owner afterwards.
    /// </summary>
    protected async Task<(Scene Former, Guid CurrentId)> SceneWithAnOpenChange()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        await _filesClient.Authenticate(Owner);
        var (status, current) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200, current.ToString());

        return (scene, current.GetProperty("id").GetGuid());
    }

    /// <summary>
    /// A private room of another user with <paramref name="files"/> files, ascending, that have a wrap for the key of the
    /// scene, which was replaced since: the former key. The client is the portal owner afterwards, who is no member.
    /// </summary>
    protected async Task<(RecoveryScene Scene, List<int> FileIds, Guid CurrentId)> RoomToCarryOver(int files)
    {
        var scene = await RecoveryRoomOfAnother();
        var fileIds = new List<int>();
        for (var i = 0; i < files; i++)
        {
            fileIds.Add(await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true));
        }

        await _filesClient.Authenticate(Owner);
        var (status, current) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200, current.ToString());

        return (scene, [.. fileIds.Order()], current.GetProperty("id").GetGuid());
    }

    /// <summary>
    /// A private room of another user with <paramref name="files"/> files, ascending, whose keys the member got from the
    /// key of the scene, which was replaced since: the former key. The files have a wrap for the current key too. The
    /// client is the portal owner afterwards, who is no member.
    /// </summary>
    protected async Task<(RecoveryScene Scene, List<int> FileIds, Guid CurrentId)> RoomIssuedWithTheFormerKey(int files)
    {
        var scene = await RecoveryRoomOfAnother();
        var fileIds = new List<int>();
        for (var i = 0; i < files; i++)
        {
            fileIds.Add(await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true));
        }

        fileIds.Sort();
        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, fileIds.Select(id => (id, scene.MemberKeyId, Wrap(scene.RecoveryKeyId))))).Items
            .Should().Equal(fileIds.Select(id => (id, (int?)null)));
        (await RecoveryRooms(scene.Member.Id)).Rooms.Should().BeEmpty("the key that issued the keys is the current one");

        var (status, current) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200, current.ToString());
        var currentId = current.GetProperty("id").GetGuid();
        (await StoreRoomWraps(scene.RoomId, currentId, fileIds.Select(id => (id, Wrap(Owner.Id))))).Items.Should().Equal(fileIds.Select(id => (id, (int?)null)));

        return (scene, fileIds, currentId);
    }

    /// <summary><c>setRecoveryKeyRoomWraps</c> as the current caller with the body as sent: the status and the error code of each item.</summary>
    protected async Task<(int Status, List<(int FileId, int? Error)> Items)> StoreRoomWraps(int roomId, string json)
    {
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Put, $"api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps", json);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, []);
        }

        var answer = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, [.. answer.EnumerateArray().Select(i => (i.GetProperty("fileId").GetInt32(), ErrorStatus(i)))]);
    }

    /// <summary><c>setRecoveryKeyRoomWraps</c> for these wraps of the key <paramref name="keyId"/>.</summary>
    protected Task<(int Status, List<(int FileId, int? Error)> Items)> StoreRoomWraps(int roomId, Guid keyId, params IEnumerable<(int FileId, string Wrap)> wraps) =>
        StoreRoomWraps(roomId, JsonSerializer.Serialize(new { id = keyId, wraps = wraps.Select(w => new { fileId = w.FileId, privateKeyEnc = w.Wrap }) }));

    /// <summary>
    /// A batch route as the current caller, over raw HTTP: the SDK does not have it yet, and a few cases send bodies a
    /// typed model cannot carry. Returns the status and, on success, the array of items.
    /// </summary>
    protected async Task<(int Status, JsonElement Items)> SendBatch(HttpMethod method, string path, string? json)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json != null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await _filesClient.SendAsync(request, TestContext.Current.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, default);
        }

        return ((int)response.StatusCode, await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken));
    }

    protected Task<(int Status, JsonElement Items)> WriteBatch(object items) =>
        SendBatch(HttpMethod.Put, "api/2.0/files/access", JsonSerializer.Serialize(items));

    protected Task<(int Status, JsonElement Items)> ReadBatch(params int[] fileIds) =>
        SendBatch(HttpMethod.Post, "api/2.0/files/access/own", JsonSerializer.Serialize(new { fileIds }));

    /// <summary>One item of a batch write: the file and its entries.</summary>
    protected static object Item(int fileId, params (Guid UserId, string Wrap)[] keys) =>
        new { fileId, keys = keys.Select(k => new { userId = k.UserId, publicKeyId = k.UserId, privateKeyEnc = k.Wrap }) };

    protected static List<Guid> Ids(JsonElement item, string name) =>
        [.. item.GetProperty(name).EnumerateArray().Select(e => e.GetGuid())];

    protected static int? ErrorStatus(JsonElement item) =>
        item.TryGetProperty("error", out var error) ? error.GetProperty("statusCode").GetInt32() : null;

    /// <summary>The stored file-key values of a file for one recipient, read in the database: no route returns another's rows.</summary>
    protected async Task<List<string>> StoredKeys(int fileId, Guid userId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT private_key_enc FROM files_file_keys WHERE tenant_id = @tenant AND file_id = @file AND user_id = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@file", fileId);
        command.Parameters.AddWithValue("@user", userId.ToString());

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    /// <summary><c>getFilesSettings</c> of the current caller, as JSON.</summary>
    protected async Task<JsonElement> FilesSettingsJson()
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync("api/2.0/files/settings", TestContext.Current.CancellationToken);

        return await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
    }

    /// <summary>The <c>recoveryKey</c> field of the current caller's file settings, or null when there is none.</summary>
    protected async Task<JsonElement?> RecoveryKeyInSettings()
    {
        return (await FilesSettingsJson()).TryGetProperty("recoveryKey", out var key) ? key : null;
    }

    /// <summary>One answer of <c>getRoomRecoveryKeyMissingFiles</c>: the status, and the page when it is 200.</summary>
    protected sealed record MissingPage(int Status, List<int> FileIds, bool HasMore);

    /// <summary><c>getRoomRecoveryKeyMissingFiles</c> as the current caller, with the query as sent.</summary>
    protected async Task<MissingPage> Missing(int roomId, string query = "")
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync($"api/2.0/privacyroom/{roomId}/recoveryKey/missing{query}", TestContext.Current.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new MissingPage((int)response.StatusCode, [], false);
        }

        var page = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return new MissingPage(200, [.. page.GetProperty("fileIds").EnumerateArray().Select(e => e.GetInt32())], page.GetProperty("hasMore").GetBoolean());
    }

    /// <summary>
    /// A private room of the owner with a content creator who holds a key for each of <paramref name="files"/> new
    /// encrypted files, and the portal's recovery key; the client is the creator afterwards.
    /// </summary>
    protected async Task<(int RoomId, List<int> FileIds, Guid KeyId, User Creator)> RoomWithKeyedFiles(int files, bool withRecoveryKey = true)
    {
        var creator = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var fileIds = new List<int>();
        for (var i = 0; i < files; i++)
        {
            fileIds.Add(await UploadEncryptedFile(roomId, $"file-{i}.docx"));
        }

        var keyId = withRecoveryKey ? (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid() : Guid.Empty;
        await _filesClient.Authenticate(creator);
        foreach (var fileId in fileIds)
        {
            (await WriteFileKeys(fileId, (creator.Id, "creator-key"))).Status.Should().Be(200);
        }

        return (roomId, fileIds, keyId, creator);
    }

    /// <summary><c>getRecoveryKeyCoverage</c> as the current caller: the status and, on 200, the answer.</summary>
    protected async Task<(int Status, JsonElement Coverage)> Coverage(string query = "")
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync($"api/2.0/privacyroom/recoveryKey/coverage{query}", TestContext.Current.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, default);
        }

        return (200, await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken));
    }

    /// <summary>A private room of the owner with <paramref name="files"/> encrypted files, <paramref name="covered"/> of them wrapped for the key.</summary>
    protected async Task<(int RoomId, string Title, List<int> FileIds)> OwnerRoomWithFiles(Guid keyId, int files, int covered)
    {
        await _filesClient.Authenticate(Owner);
        var title = "Autotest Coverage " + Guid.NewGuid().ToString("N")[..6];
        var roomId = (await CreatePrivateRoom(title, RoomType.CustomRoom)).Id;
        var fileIds = new List<int>();
        for (var i = 0; i < files; i++)
        {
            var fileId = await UploadEncryptedFile(roomId, $"file-{i}.docx");
            if (i < covered)
            {
                (await WriteFileKeys(fileId, (keyId, Wrap(Owner.Id)))).Status.Should().Be(200);
            }

            fileIds.Add(fileId);
        }

        return (roomId, title, fileIds);
    }

    protected const string AdminsPath = "api/2.0/privacyroom/recoveryKey/admins";

    /// <summary>The answer of a route of the list: the status, and on success the owner and the listed ids.</summary>
    protected sealed record Admins(int Status, Guid? OwnerId, List<Guid> UserIds);

    /// <summary><c>setRecoveryKeyAdmins</c> as the current caller with these ids and the password of the recovery caller, the owner when unset.</summary>
    protected Task<Admins> SetAdmins(params Guid[] userIds) =>
        SendAdmins(JsonSerializer.Serialize(new { userIds, passwordHash = Initializer.GetClientPassword((RecoveryCaller ?? Owner).Password) }));

    /// <summary><c>setRecoveryKeyAdmins</c> as the current caller with the body as sent.</summary>
    protected async Task<Admins> SendAdmins(string json)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.PutRawAsync(AdminsPath, json, TestContext.Current.CancellationToken);

        return await Answer(raw, response);
    }

    /// <summary><c>getRecoveryKeyAdmins</c> as the current caller.</summary>
    protected async Task<Admins> ReadAdmins()
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync(AdminsPath, TestContext.Current.CancellationToken);

        return await Answer(raw, response);
    }

    private static async Task<Admins> Answer(RawApiClient raw, HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            return new Admins((int)response.StatusCode, null, []);
        }

        var json = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return new Admins(200, json.GetProperty("ownerId").GetGuid(), [.. json.GetProperty("userIds").EnumerateArray().Select(e => e.GetGuid())]);
    }

    /// <summary>The ids of the stored record of the list, read from the database; none when the portal has no record.</summary>
    protected async Task<List<Guid>> StoredAdmins()
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Data FROM webstudio_settings WHERE TenantID = @tenant AND ID = 'f2374c64-6b8c-48d8-b8ca-13936f959d13' AND UserID = '00000000-0000-0000-0000-000000000000';";
        command.Parameters.AddWithValue("@tenant", TenantId);

        if (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) is not string data)
        {
            return [];
        }

        var json = JsonDocument.Parse(data).RootElement;
        var ids = json.EnumerateObject().FirstOrDefault(p => p.Name.Equals("UserIds", StringComparison.OrdinalIgnoreCase)).Value;

        return ids.ValueKind == JsonValueKind.Array ? [.. ids.EnumerateArray().Select(e => e.GetGuid())] : [];
    }

    protected const string PinPath = "api/2.0/privacyroom/recoveryKey/pin";

    /// <summary><c>getRecoveryKeyPin</c> as the current caller: the status and the stored value, null when there is none.</summary>
    protected async Task<(int Status, string? Value)> ReadPin()
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync(PinPath, TestContext.Current.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, null);
        }

        var pin = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return (200, pin.TryGetProperty("value", out var value) ? value.GetString() : null);
    }

    /// <summary><c>setRecoveryKeyPin</c> as the current caller with the body as sent: the status and the answered value.</summary>
    protected async Task<(int Status, string? Value)> StorePin(string json)
    {
        using var response = await new RawApiClient(_filesClient).PutRawAsync(PinPath, json, TestContext.Current.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, null);
        }

        var pin = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return (200, pin.TryGetProperty("value", out var value) ? value.GetString() : null);
    }

    protected Task<(int Status, string? Value)> StorePinValue(string value) => StorePin(JsonSerializer.Serialize(new { value }));

    /// <summary>The audit records of this portal with the action: who made it, its target and its description.</summary>
    protected async Task<List<(Guid UserId, string Target, string Description)>> AuditRows(int action)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT user_id, target, description FROM audit_events WHERE tenant_id = @tenant AND action = @action;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@action", action);

        var rows = new List<(Guid, string, string)>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add((Guid.Parse(reader.GetString(0)), reader.IsDBNull(1) ? "" : reader.GetString(1), reader.IsDBNull(2) ? "" : reader.GetString(2)));
        }

        return rows;
    }

    /// <summary>The audit records of this portal with the action, of the user when one is named.</summary>
    protected async Task<long> AuditRecordsOf(int action, Guid? userId = null)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM audit_events WHERE tenant_id = @tenant AND action = @action AND (@user IS NULL OR user_id = @user);";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@action", action);
        command.Parameters.AddWithValue("@user", userId?.ToString());

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    protected sealed record RecoveryScene(int RoomId, string Title, User RoomOwner, User Member, Guid MemberKeyId, Guid RecoveryKeyId);

    /// <summary>
    /// A private room of a room admin with a member who holds one key pair, and the portal's recovery key unless asked
    /// otherwise. The portal owner is no member of the room.
    /// </summary>
    protected async Task<RecoveryScene> RecoveryRoomOfAnother(bool withRecoveryKey = true)
    {
        var member = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(member);
        var memberKeyId = Guid.NewGuid();
        await SetFakeKeys(memberKeyId, "member");
        var roomOwner = await InviteWithKeys(EmployeeType.RoomAdmin);
        var title = "Autotest Recovery " + Guid.NewGuid().ToString("N")[..6];
        var roomId = (await CreatePrivateRoom(title, RoomType.CustomRoom)).Id;
        await InviteToRoom(roomId, member, FileShare.ContentCreator);
        var recoveryKeyId = withRecoveryKey ? (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid() : Guid.Empty;

        return new RecoveryScene(roomId, title, roomOwner, member, memberKeyId, recoveryKeyId);
    }

    /// <summary>
    /// An encrypted file the room admin uploads into <paramref name="folderId"/>, with a key of the member under
    /// <paramref name="memberKeyId"/> when one is named and a wrap for the recovery key when asked.
    /// </summary>
    protected async Task<int> FileToRecover(RecoveryScene scene, int folderId, Guid? memberKeyId, bool wrapped)
    {
        await _filesClient.Authenticate(scene.RoomOwner);
        var fileId = await UploadEncryptedFile(folderId, $"recover-{Guid.NewGuid():N}.docx");
        var entries = new List<(Guid UserId, Guid KeyId, string Wrap)>();
        if (memberKeyId is { } keyId)
        {
            entries.Add((scene.Member.Id, keyId, "member-key"));
        }

        if (wrapped)
        {
            entries.Add((scene.RecoveryKeyId, scene.RecoveryKeyId, Wrap(scene.RoomOwner.Id)));
        }

        if (entries.Count > 0)
        {
            (await WriteFileKeys(fileId, [.. entries])).Status.Should().Be(200);
        }

        return fileId;
    }

    /// <summary>The token of an external link and the cookies of the link session its proof opened.</summary>
    protected sealed record LinkSession(string Token, string Cookies);

    /// <summary>
    /// An external link of the room made by the room's owner, with its session opened by the portal owner. The client is left
    /// on the portal owner.
    /// </summary>
    protected async Task<LinkSession> OpenedRoomLink(RecoveryScene scene)
    {
        static string Bytes(int count) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(count));

        var proof = RandomNumberGenerator.GetBytes(32);
        await _filesClient.Authenticate(scene.RoomOwner);
        var token = (await _roomsApi.SetRoomLinkAsync(scene.RoomId, new RoomLinkRequest
        {
            Access = FileShare.Read,
            Title = "Private link",
            LinkType = LinkType.External,
            LinkPublicKey = Bytes(32),
            LinkPrivateKeyEnc = Bytes(96),
            LinkProofHash = Convert.ToBase64String(SHA256.HashData(proof)),
            PasswordRequired = true
        }, TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;

        await _filesClient.Authenticate(Owner);
        using var opened = await SendRawPrivacyRoomRequest(HttpMethod.Post, $"api/2.0/files/share/{Uri.EscapeDataString(token)}/password", JsonSerializer.Serialize(new { proof = Convert.ToBase64String(proof) }));
        ((int)opened.StatusCode).Should().Be(200);

        return new LinkSession(token, string.Join("; ", opened.Headers.GetValues("Set-Cookie").Select(v => v.Split(';')[0])));
    }

    /// <summary>Runs the call with the link and its session on every request, the way a browser on the link sends them.</summary>
    protected async Task OnLink(LinkSession link, Func<Task> call)
    {
        PutOnLink(link);
        try
        {
            await call();
        }
        finally
        {
            TakeOffLink();
        }
    }

    protected void PutOnLink(LinkSession link)
    {
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, link.Token);
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", link.Cookies);
    }

    protected void TakeOffLink()
    {
        _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        _filesClient.DefaultRequestHeaders.Remove("Cookie");
    }

    /// <summary>A recovery route as the current caller: the status and, on success, the answer.</summary>
    protected Task<(int Status, JsonElement Answer)> RecoveryRoute(string path) => RecoveryRouteOf($"api/2.0/privacyroom/recoveryKey/{path}");

    /// <summary>A GET of any route as the current caller: the status and, on success, the answer.</summary>
    protected async Task<(int Status, JsonElement Answer)> RecoveryRouteOf(string path)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync(path, TestContext.Current.CancellationToken);

        return response.IsSuccessStatusCode
            ? ((int)response.StatusCode, await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken))
            : ((int)response.StatusCode, default);
    }

    protected sealed record RecoveryRoomRow(int RoomId, string? Title, int FilesToRecover, int RecoverableFiles, bool Archived = false);

    /// <summary><c>getRecoveryRooms</c> as the current caller: the status and the rooms, empty when it refused.</summary>
    protected async Task<(int Status, List<RecoveryRoomRow> Rooms)> RecoveryRooms(Guid userId, string query = "")
    {
        var (status, answer) = await RecoveryRoute($"users/{userId}/rooms{query}");

        return status != 200
            ? (status, [])
            : (status, [.. answer.GetProperty("rooms").EnumerateArray().Select(r => new RecoveryRoomRow(
                r.GetProperty("roomId").GetInt32(), r.GetProperty("title").GetString(),
                r.GetProperty("filesToRecover").GetInt32(), r.GetProperty("recoverableFiles").GetInt32(),
                r.GetProperty("archived").GetBoolean()))]);
    }

    /// <summary><c>getRecoveryWraps</c> as the current caller with a raw body: the status and the wraps by file id.</summary>
    protected async Task<(int Status, List<(int FileId, string Wrap)> Wraps)> RecoveryWraps(Guid userId, int roomId, string json)
    {
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Post, $"api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/wraps", json);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, []);
        }

        var answer = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, [.. answer.EnumerateArray().Select(w => (w.GetProperty("fileId").GetInt32(), w.GetProperty("privateKeyEnc").GetString()!))]);
    }

    /// <summary><c>getRecoveryWraps</c> for these ids.</summary>
    protected Task<(int Status, List<(int FileId, string Wrap)> Wraps)> RecoveryWraps(Guid userId, int roomId, params IEnumerable<int> fileIds) =>
        RecoveryWraps(userId, roomId, JsonSerializer.Serialize(new { fileIds }));

    /// <summary><c>setRecoveryAccess</c> as the current caller with a raw body: the status and the error code of each item.</summary>
    protected async Task<(int Status, List<(int FileId, int? Error)> Items)> RecoveryWrite(Guid userId, int roomId, string json)
    {
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Put, $"api/2.0/privacyroom/recoveryKey/users/{userId}/rooms/{roomId}/access", json);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, []);
        }

        var answer = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, [.. answer.EnumerateArray().Select(i => (i.GetProperty("fileId").GetInt32(),
            i.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.Object ? e.GetProperty("statusCode").GetInt32() : (int?)null))]);
    }

    /// <summary><c>setRecoveryAccess</c> for these items.</summary>
    protected Task<(int Status, List<(int FileId, int? Error)> Items)> RecoveryWrite(Guid userId, int roomId, params IEnumerable<(int FileId, Guid PublicKeyId, string PrivateKeyEnc)> items) =>
        RecoveryWrite(userId, roomId, JsonSerializer.Serialize(items.Select(i => new { fileId = i.FileId, publicKeyId = i.PublicKeyId, privateKeyEnc = i.PrivateKeyEnc })));

    /// <summary>The file keys the current caller reads for the file: <c>publicKeyId</c> and <c>privateKeyEnc</c> of each.</summary>
    protected async Task<List<(Guid KeyId, string Key)>> OwnFileKeyPairs(int fileId)
    {
        var info = (await _filesApi.GetEncryptionInfoAsync(fileId, TestContext.Current.CancellationToken)).Response;

        return [.. info.FileKeys.Select(k => (k.PublicKeyId, k.PrivateKeyEnc))];
    }

    /// <summary>An encrypted file of the room to recover, with this wrap for the recovery key.</summary>
    protected async Task<int> FileWithWrap(RecoveryScene scene, int folderId, string wrap)
    {
        var fileId = await FileToRecover(scene, folderId, memberKeyId: null, wrapped: false);
        (await WriteFileKeys(fileId, (scene.RecoveryKeyId, scene.RecoveryKeyId, wrap))).Status.Should().Be(200);

        return fileId;
    }

    /// <summary>An encrypted file the room owner uploads into <paramref name="folderId"/> with these bytes, and a wrap of the owner for the recovery key.</summary>
    protected async Task<int> FileWithContent(RecoveryScene scene, int folderId, byte[] content)
    {
        await _filesClient.Authenticate(scene.RoomOwner);
        var fileId = await UploadEncryptedFile(folderId, $"header-{Guid.NewGuid():N}.docx", content);
        (await WriteFileKeys(fileId, (scene.RecoveryKeyId, scene.RecoveryKeyId, Wrap(scene.RoomOwner.Id)))).Status.Should().Be(200);

        return fileId;
    }

    /// <summary><c>getRecoveryKeyFileHeaders</c> as the portal owner with a raw body: the status and the bytes by file id.</summary>
    protected async Task<(int Status, List<(int FileId, byte[] Header)> Headers)> RoomHeaders(int roomId, string? json)
    {
        await _filesClient.Authenticate(Owner);
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Post, $"api/2.0/privacyroom/recoveryKey/rooms/{roomId}/headers", json);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, []);
        }

        var answer = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, [.. answer.EnumerateArray().Select(h => (h.GetProperty("fileId").GetInt32(), Convert.FromBase64String(h.GetProperty("header").GetString()!)))]);
    }

    /// <summary><c>getRecoveryKeyFileHeaders</c> for these ids.</summary>
    protected Task<(int Status, List<(int FileId, byte[] Header)> Headers)> RoomHeaders(int roomId, params IEnumerable<int> fileIds) =>
        RoomHeaders(roomId, JsonSerializer.Serialize(new { fileIds }));

    /// <summary><c>deleteRecoveryKeyWraps</c> as the current caller with the body as sent: the status and the answer, the refusal's body included.</summary>
    protected async Task<(int Status, JsonElement Answer)> DeleteRoomWraps(int roomId, string json)
    {
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Delete, $"api/2.0/privacyroom/recoveryKey/rooms/{roomId}/wraps", json);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    /// <summary><c>deleteRecoveryKeyWraps</c> for the wraps of the key <paramref name="keyId"/> of these files with this password hash.</summary>
    protected Task<(int Status, JsonElement Answer)> DeleteRoomWraps(int roomId, Guid keyId, string passwordHash, params IEnumerable<int> fileIds) =>
        DeleteRoomWraps(roomId, JsonSerializer.Serialize(new { id = keyId, fileIds, passwordHash }));

    /// <summary>Runs <paramref name="act"/> while the store refuses the audit events of the portal with the action: no route makes it fail.</summary>
    protected async Task WhileEventsCannotBeSaved(int action, Func<Task> act)
    {
        var trigger = $"test_fail_event_{action}_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON audit_events FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.action = {action} THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            await act();
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    /// <summary>The files a deletion of wraps names: <c>fileIds</c> of the answer, unwrapped from the envelope when there is one.</summary>
    protected static List<int> DeletedFiles(JsonElement answer)
    {
        var body = answer.TryGetProperty("response", out var inner) ? inner : answer;

        return [.. body.GetProperty("fileIds").EnumerateArray().Select(e => e.GetInt32())];
    }

    /// <summary><c>setRecoveryKeyVerified</c> as the current caller with the body as sent: the status and, on success, the answer.</summary>
    protected async Task<(int Status, JsonElement Answer)> Verified(string json)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.PutRawAsync("api/2.0/privacyroom/recoveryKey/verified", json, TestContext.Current.CancellationToken);

        return response.IsSuccessStatusCode
            ? ((int)response.StatusCode, await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken))
            : ((int)response.StatusCode, default);
    }

    /// <summary>
    /// <c>setRecoveryKeyVerified</c> for this key id and a verification that began at <paramref name="startedOn"/>; without
    /// one, with the time of the room list, which the current caller must be allowed to read.
    /// </summary>
    protected async Task<(int Status, JsonElement Answer)> Verified(Guid keyId, string? startedOn = null) =>
        await Verified(JsonSerializer.Serialize(new { id = keyId, startedOn = startedOn ?? await ReadOn() }));

    /// <summary><c>readOn</c> of the room list as sent.</summary>
    protected async Task<string> ReadOn() => (await RecoveryRoute("rooms")).Answer.GetProperty("readOn").GetString()!;

    /// <summary>A time a verification could have begun at, for a caller who may not read the room list.</summary>
    protected static string AMinuteAgo() => DateTime.UtcNow.AddMinutes(-1).ToString("O", CultureInfo.InvariantCulture);

    /// <summary><c>verifiedOn</c> of an answer as sent, or null when the answer has none.</summary>
    protected static string? VerifiedOn(JsonElement answer) =>
        answer.TryGetProperty("verifiedOn", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The ids of the actions of a file's history as the current caller reads it.</summary>
    protected async Task<List<int>> FileHistoryActions(int fileId)
    {
        // Raw JSON: the SDK's MessageAction enum has no value for the actions of the recovery key yet, so the generated
        // model cannot carry them until the next regeneration.
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync($"api/2.0/files/file/{fileId}/log", TestContext.Current.CancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue();
        var entries = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return [.. entries.EnumerateArray().Select(e => e.GetProperty("action").GetProperty("id").GetInt32())];
    }

    /// <summary><c>getRecoveryFiles</c> as the current caller: the status, the ids and <c>hasMore</c>.</summary>
    protected async Task<MissingPage> RecoveryFiles(Guid userId, int roomId, string query = "")
    {
        var (status, answer) = await RecoveryRoute($"users/{userId}/rooms/{roomId}/files{query}");

        return status != 200
            ? new MissingPage(status, [], false)
            : new MissingPage(status, [.. answer.GetProperty("fileIds").EnumerateArray().Select(e => e.GetInt32())], answer.GetProperty("hasMore").GetBoolean());
    }

    /// <summary>Turns the private rooms app (<c>e2e-rooms</c>) of the portal on or off, as the owner.</summary>
    protected async Task SetApp(bool enabled)
    {
        await _webApiClient.Authenticate(Owner);
        var apps = new DocSpace.API.SDK.Api.Apps.AppsApi(_webApiClient, new Configuration { BasePath = _webApiClient.BaseAddress!.ToString().TrimEnd('/') });
        await apps.SetEnabledAsync("e2e-rooms", new SetAppEnabledRequest(enabled), TestContext.Current.CancellationToken);
    }

    /// <summary>The wrong attempts the sign-in of the test portal tolerates, read from its settings.</summary>
    protected async Task<int> AttemptCount()
    {
        await _webApiClient.Authenticate(Owner);

        return (await _loginSettingsApi.GetLoginSettingsAsync(TestContext.Current.CancellationToken)).Response.AttemptCount;
    }

    /// <summary>
    /// Stores the list of recovery administrators straight in the database, for a portal without a key, where the route of
    /// the list does not take it. Call it before anything reads the list, which the settings cache would keep.
    /// </summary>
    protected Task StoreAdmins(params Guid[] userIds) => ExecuteSql(
        $"INSERT INTO webstudio_settings (TenantID, ID, UserID, Data) VALUES ({TenantId}, 'f2374c64-6b8c-48d8-b8ca-13936f959d13', " +
        $"'00000000-0000-0000-0000-000000000000', '{JsonSerializer.Serialize(new { UserIds = userIds })}') ON DUPLICATE KEY UPDATE Data = VALUES(Data);");

    /// <summary>
    /// <c>addRecoveryRoomMember</c> as the current caller with the body as sent: the status and the answer, the refusal's
    /// body included.
    /// </summary>
    protected async Task<(int Status, JsonElement Answer)> AddRecoveryMember(int roomId, string json)
    {
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Put, $"api/2.0/privacyroom/recoveryKey/rooms/{roomId}/members", json);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var root = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
        var answer = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("response", out var inner) ? inner : root;

        return ((int)response.StatusCode, answer);
    }

    protected Task<(int Status, JsonElement Answer)> AddRecoveryMember(int roomId, Guid userId, FileShare access) =>
        AddRecoveryMember(roomId, JsonSerializer.Serialize(new { userId, access = (int)access }));

    /// <summary>The members of the room with their roles, read by its owner; the client is left signed in as the owner.</summary>
    protected async Task<Dictionary<Guid, FileShare>> MembersOf(RecoveryScene scene)
    {
        await _filesClient.Authenticate(scene.RoomOwner);

        return await Accesses(scene.RoomId);
    }

    /// <summary>The <c>error.type</c> of a refusal the recovery key routes answered; empty when it has none.</summary>
    protected static string ErrorType(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("error", out var error) && error.TryGetProperty("type", out var type)
            ? type.GetString() ?? ""
            : "";

    protected sealed record HistoryEntry(int Action, Guid InitiatorId, Guid? UserId);

    /// <summary>
    /// The room's history as the current caller reads it. Raw: the generated <c>HistoryDataDto</c> keeps no user of an
    /// entry, and the SDK's <c>MessageAction</c> has no member for the new action.
    /// </summary>
    protected async Task<List<HistoryEntry>> RoomHistory(int roomId)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync($"api/2.0/files/folder/{roomId}/log", TestContext.Current.CancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue();
        var entries = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return [.. entries.EnumerateArray().Select(e => new HistoryEntry(
            e.GetProperty("action").GetProperty("id").GetInt32(),
            e.GetProperty("initiator").GetProperty("id").GetGuid(),
            e.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object && data.TryGetProperty("user", out var user)
                && user.ValueKind == JsonValueKind.Object && user.TryGetProperty("id", out var id) ? id.GetGuid() : null))];
    }

    /// <summary>A DocSpace admin the owner puts on the list, signed in and named as the caller of the key routes.</summary>
    protected async Task<User> ListedAdmin()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);
        await _filesClient.Authenticate(admin);
        RecoveryCaller = admin;

        return admin;
    }

    protected const string RecoveryKeySettingsId = "2ce5ddbb-26c8-455b-9af3-d63f26a8e02a";

    protected const string RecoveryKeyAdminsSettingsId = "f2374c64-6b8c-48d8-b8ca-13936f959d13";

    /// <summary><c>deleteRecoveryKey</c> as the current caller, with the password of <see cref="PrivacyRoomTestBase.RecoveryCaller"/>.</summary>
    protected async Task<int> DeleteKey(Guid id, string? password = null)
    {
        var json = JsonSerializer.Serialize(new { id, passwordHash = Initializer.GetClientPassword(password ?? (RecoveryCaller ?? Owner).Password) });
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Delete, CreatePath, json);

        return (int)response.StatusCode;
    }

    /// <summary>Moves the date of the deletion in the stored record: a disabled key waits 7 days for it.</summary>
    protected Task SetDeletesOn(DateTime utc) => ExecuteSql(
        $"UPDATE webstudio_settings SET Data = JSON_SET(Data, '$.DeletesOn', '{utc.ToString("O", CultureInfo.InvariantCulture)}') WHERE TenantID = {TenantId} AND ID = '{RecoveryKeySettingsId}';");

    private string DeletionTriedMarker => $"test_wraps_deletion_tried_{TenantId}";

    /// <summary>
    /// Runs <paramref name="act"/> while the store refuses to delete a wrap of the key: no route makes it fail. The trigger
    /// names one key, so parallel tests are not touched.
    /// </summary>
    protected async Task WhileWrapsCannotBeDeleted(Guid keyId, Func<Task> act)
    {
        var trigger = $"test_keep_wraps_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE DELETE ON files_file_keys FOR EACH ROW
            BEGIN
                IF OLD.user_id = '{keyId}' THEN
                    DO GET_LOCK('{DeletionTriedMarker}', 0);
                    DO SLEEP(1);
                    DO RELEASE_LOCK('{DeletionTriedMarker}');
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            await act();
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    /// <summary>
    /// Runs <paramref name="act"/> while each save of the portal's recovery key takes 4 seconds. The function it gets ends
    /// once such a save has started. The trigger names one portal, so parallel tests are not touched.
    /// </summary>
    protected Task WhileTheKeySaveIsHeld(Func<Func<Task>, Task> act) => WhileASaveIsHeld(RecoveryKeySettingsId, act);

    /// <summary>The same for the list of the recovery administrators.</summary>
    protected Task WhileTheAdminsSaveIsHeld(Func<Func<Task>, Task> act) => WhileASaveIsHeld(RecoveryKeyAdminsSettingsId, act);

    private async Task WhileASaveIsHeld(string settingsId, Func<Func<Task>, Task> act)
    {
        var trigger = $"test_hold_key_save_{TenantId}";
        var marker = $"test_key_save_started_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE UPDATE ON webstudio_settings FOR EACH ROW
            BEGIN
                IF NEW.TenantID = {TenantId} AND NEW.ID = '{settingsId}' AND NEW.UserID = '{Guid.Empty}' THEN
                    DO GET_LOCK('{marker}', 0);
                    DO SLEEP(4);
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            await act(() => SaveStarted(marker));
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    /// <summary>The stored record of the recovery key as JSON text.</summary>
    protected async Task<string?> StoredRecord()
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT Data FROM webstudio_settings WHERE TenantID = {TenantId} AND ID = '{RecoveryKeySettingsId}';";

        return (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Waits on a deadline until a trigger of the test holds the named lock: the held write has started.</summary>
    protected async Task SaveStarted(string marker)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT IS_USED_LOCK('{marker}') IS NOT NULL;";
            var started = Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture) > 0;

            if (started)
            {
                return;
            }

            DateTime.UtcNow.Should().BeBefore(deadline, "the held write starts");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Waits until a deletion that <see cref="WhileWrapsCannotBeDeleted"/> makes fail has reached the store.</summary>
    protected Task DeletionTried() => SaveStarted(DeletionTriedMarker);

    /// <summary>How many file keys of the portal are stored under this id.</summary>
    protected async Task<long> RowsUnder(Guid keyId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM files_file_keys WHERE tenant_id = @tenant AND user_id = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", keyId.ToString());

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    /// <summary>Runs <paramref name="sql"/> in the database of the stand: for triggers of the tests that make a store fail.</summary>
    protected async Task ExecuteSql(string sql)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
