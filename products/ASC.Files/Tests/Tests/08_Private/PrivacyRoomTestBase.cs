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
/// Shared setup for the privacy-room suites. Deliberately does not inherit
/// <c>RoomsPermissionsTestBase</c> (namespace <c>ASC.Files.Tests.Tests._03_Rooms</c>): the two small
/// helpers this feature needs (<see cref="InviteMember"/>, <see cref="InviteToRoom"/>) are lifted here
/// instead, keeping this feature folder self-contained per the "one feature, one folder" rule.
/// </summary>
public abstract class PrivacyRoomTestBase(AspireAppFixture fixture) : RoomsPermissionsTestBase(fixture)
{
    /// <summary>
    /// Sets a fresh fake encryption key pair for the currently authenticated user, mirroring the
    /// TypeScript suite's fake <c>pk-...</c> / <c>prv-...</c> helper. Real cryptography for this
    /// feature lives only in <c>PrivacyRoomTest.CRUD_UserPrivateKey</c> and the encrypt-upload flow
    /// next to it; every other test only needs a key to exist and be shaped like one.
    /// </summary>
    protected async Task<EncryptionKeyDto> SetFakeKeys(Guid id = default, string publicKeyPrefix = "pk")
    {
        var publicKey = $"{publicKeyPrefix}-{Guid.NewGuid():N}";
        var privateKey = $"prv-{Guid.NewGuid():N}";

        var sw = Stopwatch.StartNew();
        var keys = (await _privacyRoomApi.SetKeysAsync(
            new EncryptionKeyRequestDto(id, publicKey, privateKey),
            TestContext.Current.CancellationToken)).Response;
        Timing.Write($"setKeys({id})", sw.ElapsedMilliseconds);

        return keys.Single(k => k.Id == id);
    }

    // The recovery key of the portal over raw HTTP: the pinned DocSpace.API.SDK has neither its route nor
    // alreadyWrittenUserIds yet. shortcut: raw until the SDK is regenerated, then move these calls to the SDK.

    protected const string CreatePath = "api/2.0/privacyroom/recoveryKey";
    protected const int RecoveryKeyCreatedAction = 5175;
    protected const int RecoveryKeyWrapsStoredAction = 5176;
    protected const int RecoveryKeyReplacedAction = 5177;

    /// <summary>What <c>setEncryptionInfo</c> answered: the status and both lists, empty when it refused.</summary>
    protected sealed record Written(int Status, List<Guid> Skipped, List<Guid> AlreadyWritten, List<Guid> Refused);

    protected static string NewPublicKey(int bytes = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>Sends <c>createRecoveryKey</c> as the current caller and returns the status and the response.</summary>
    protected Task<(int Status, JsonElement Response)> CreateRecoveryKey(object? body) => SendRecoveryKey(HttpMethod.Post, body);

    /// <summary>
    /// Sends <c>replaceRecoveryKey</c> as the current caller and returns the status and the response. A body that names no
    /// <c>id</c> gets the one of the stored key, so the tests of other refusals name the key they replace. A body that names
    /// it, null included, is sent as it is; a raw string is never changed.
    /// </summary>
    protected async Task<(int Status, JsonElement Response)> ReplaceRecoveryKey(object? body)
    {
        if (body is null or string)
        {
            return await SendRecoveryKey(HttpMethod.Put, body);
        }

        var json = JsonSerializer.SerializeToNode(body)!.AsObject();
        if (!json.ContainsKey("id"))
        {
            // a portal without a key gets an id no key has
            json["id"] = await StoredKeyId() ?? Guid.NewGuid();
        }

        return await SendRecoveryKey(HttpMethod.Put, json);
    }

    protected const string RecoveryKeySettingsId = "2ce5ddbb-26c8-455b-9af3-d63f26a8e02a";

    /// <summary>The id of the recovery key in the store, whoever the current caller is; null when the portal has none.</summary>
    protected async Task<Guid?> StoredKeyId()
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT JSON_UNQUOTE(JSON_EXTRACT(Data, '$.Id')) FROM webstudio_settings WHERE TenantID = {TenantId} AND ID = '{RecoveryKeySettingsId}';";

        return Guid.TryParse(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string, out var id) && id != Guid.Empty ? id : null;
    }

    /// <summary>
    /// A route that changes the state of the key, <c>disable</c> or <c>enable</c>, as the current caller, with the password
    /// of <see cref="RecoveryCaller"/>: the status and the response.
    /// </summary>
    protected Task<(int Status, JsonElement Response)> SetKeyState(string route, Guid keyId) => SetKeyState(route, new { id = keyId });

    protected Task<(int Status, JsonElement Response)> SetKeyState(string route, object body) => SendRecoveryKey(HttpMethod.Put, body, $"{CreatePath}/{route}");

    /// <summary><c>deleteFormerRecoveryKeyWraps</c> as the current caller: the status and the refusal's body.</summary>
    protected Task<(int Status, JsonElement Response)> DeleteFormerWraps(object body) => SendRecoveryKey(HttpMethod.Delete, body, $"{CreatePath}/former");

    protected Task<(int Status, JsonElement Response)> DeleteFormerWraps(Guid keyId) => DeleteFormerWraps(new { id = keyId });

    private async Task<(int Status, JsonElement Response)> SendRecoveryKey(HttpMethod method, object? body, string path = CreatePath)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body != null)
        {
            request.Content = body is string json ? new StringContent(json, Encoding.UTF8, "application/json") : JsonContent.Create(WithCallerPassword(body));
        }

        using var response = await _filesClient.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var root = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
        var answer = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("response", out var inner) ? inner : root;

        return ((int)response.StatusCode, answer);
    }

    /// <summary>The caller whose password the recovery key routes get when a body names none; the portal owner when unset.</summary>
    protected User? RecoveryCaller { get; set; }

    /// <summary>
    /// The body with the caller's password added when it names no <c>passwordHash</c>, so the tests of other refusals pass
    /// the password check. A body that names it, null included, is sent as it is; a raw string is never changed.
    /// </summary>
    private JsonObject WithCallerPassword(object body)
    {
        var json = JsonSerializer.SerializeToNode(body)!.AsObject();
        if (!json.ContainsKey("passwordHash"))
        {
            json["passwordHash"] = Initializer.GetClientPassword((RecoveryCaller ?? Owner).Password);
        }

        return json;
    }

    /// <summary>
    /// Archives the room as the current caller and waits until it is in the archive: a background operation that can
    /// outlast the wait of <c>ArchiveRoom</c> on a busy stand.
    /// </summary>
    protected async Task ArchiveRoomAndWait(int roomId)
    {
        await ArchiveRoom(roomId);
        (await PollUntil(
            async () => (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response.RootFolderType,
            type => type == FolderType.Archive,
            TimeSpan.FromSeconds(90))).Should().Be(FolderType.Archive);
    }

    /// <summary>The portal owner creates a key and the answer is returned.</summary>
    protected async Task<JsonElement> CreateRecoveryKeyAsOwner(string? publicKey = null)
    {
        await _filesClient.Authenticate(Owner);
        var (status, response) = await CreateRecoveryKey(new { publicKey = publicKey ?? NewPublicKey() });
        status.Should().Be(201, response.ToString());

        return response;
    }

    /// <summary>
    /// A wrap laid out as format version 3: <c>HPKE</c>, the version, the suite, then random bytes with the maker's id at
    /// bytes 38 to 53 in the byte order of the UUID's text form. The server cannot open it, so its content is not real.
    /// </summary>
    protected static string Wrap(Guid makerId, byte version = 3, int length = 102)
    {
        var bytes = RandomNumberGenerator.GetBytes(length);
        "HPKE"u8.CopyTo(bytes);
        bytes[4] = version;
        bytes[5] = 1;
        if (length >= 54)
        {
            makerId.TryWriteBytes(bytes.AsSpan(38, 16), bigEndian: true, out _);
        }

        return Convert.ToBase64String(bytes);
    }

    /// <summary>
    /// <c>setEncryptionInfo</c> as the current caller, over raw HTTP: the SDK's answer model has no
    /// <c>alreadyWrittenUserIds</c> yet.
    /// </summary>
    protected Task<Written> WriteFileKeys(int fileId, params (Guid UserId, string Wrap)[] entries) =>
        WriteFileKeys(fileId, [.. entries.Select(e => (e.UserId, e.UserId, e.Wrap))]);

    /// <summary>The same with the <c>publicKeyId</c> of each entry named.</summary>
    protected async Task<Written> WriteFileKeys(int fileId, params (Guid UserId, Guid KeyId, string Wrap)[] entries)
    {
        var raw = new RawApiClient(_filesClient);
        var body = entries.Select(e => new { userId = e.UserId, publicKeyId = e.KeyId, privateKeyEnc = e.Wrap }).ToList();
        using var response = await raw.PutAsync($"api/2.0/files/{fileId}/access", body, TestContext.Current.CancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return new Written((int)response.StatusCode, [], [], []);
        }

        var answer = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return new Written((int)response.StatusCode, IdsOf(answer, "skippedUserIds"), IdsOf(answer, "alreadyWrittenUserIds"), IdsOf(answer, "refusedUserIds"));
    }

    private static List<Guid> IdsOf(JsonElement answer, string name) =>
        [.. answer.GetProperty(name).EnumerateArray().Select(e => e.GetGuid())];

    /// <summary>The audit records of this portal with the action whose description names the id.</summary>
    protected async Task<long> AuditRecords(int action, Guid mentioned)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM audit_events WHERE tenant_id = @tenant AND action = @action AND description LIKE @mentioned;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@action", action);
        command.Parameters.AddWithValue("@mentioned", $"%{mentioned}%");

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Polls <paramref name="probe"/> on a deadline until <paramref name="until"/> is satisfied, for
    /// state that is written asynchronously (key deletion propagating to room-access checks). Never
    /// throws on timeout — it returns the last observed value so the caller's own assertion message
    /// stays readable.
    /// </summary>
    protected static async Task<T> PollUntil<T>(Func<Task<T>> probe, Func<T, bool> until, TimeSpan? timeout = null)
    {
        var sw = Stopwatch.StartNew();
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        var last = await probe();
        var satisfied = until(last);

        while (!satisfied && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            last = await probe();
            satisfied = until(last);
        }

        Timing.Write($"pollUntil(satisfied: {satisfied})", sw.ElapsedMilliseconds);

        return last;
    }

    protected async Task<User> InviteWithKeys(EmployeeType type)
    {
        var user = await InviteContact(type);
        await _filesClient.Authenticate(user);
        await SetFakeKeys(publicKeyPrefix: "user");

        return user;
    }

    protected async Task<List<Guid>> WriteKeys(int fileId, params Guid[] userIds)
    {
        List<AccessRequestKeyDto> keys = [.. userIds.Select(id => new AccessRequestKeyDto(id, Guid.Empty, "wrapped"))];

        return (await _filesApi.SetEncryptionInfoAsync(fileId, keys, TestContext.Current.CancellationToken)).Response.SkippedUserIds;
    }

    protected async Task<List<RoomMissingFileKeysDto>> GetMissing(int roomId, params Guid[] userIds)
    {
        return (await _privacyRoomApi.GetRoomMissingFileKeysAsync(roomId, [.. userIds], TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>Uploads a file the way a private-room client does: chunked, with the encrypted flag; 1024 zero bytes unless content is given.</summary>
    protected async Task<int> UploadEncryptedFile(int folderId, string title, byte[]? content = null)
    {
        content ??= new byte[1024];

        var session = (await _filesOperationsApi.CreateUploadSessionInFolderAsync(
            folderId,
            new SessionRequest(Guid.NewGuid() + Path.GetExtension(title), content.Length, encrypted: true),
            TestContext.Current.CancellationToken)).Response;

        await _filesOperationsApi.UploadAsyncSessionAsync(folderId, session.Id, 1, new FileParameter(new MemoryStream(content)), TestContext.Current.CancellationToken);

        var file = (await _filesOperationsApi.FinalizeSessionAsync(folderId, session.Id, TestContext.Current.CancellationToken)).Response;

        return file.Id;
    }

    protected async Task<FileDto> UploadEncryptedFileInfo(int folderId, string title)
    {
        var fileId = await UploadEncryptedFile(folderId, title);

        return (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>Turns a file into one stored before private rooms refused open content: nothing can create it through the API any more.</summary>
    protected async Task MakeFileOpen(int fileId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_file SET encrypted = 0 WHERE id = @id;";
        command.Parameters.AddWithValue("@id", fileId);

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Writes the user's <c>e2e</c> row exactly as the single-pair release did. Must run before
    /// anything reads that user's keys: the services keep linked profiles in a per-node memory cache
    /// for ten minutes, and a row written behind their back is not seen until it expires.
    /// </summary>
    protected async Task PlantLegacyKeys(Guid userId, string publicKey, string privateKeyEnc)
    {
        // Property order and casing as JsonSerializer.Serialize(EncryptionKeyPairDto) produced them.
        var legacyJson = JsonSerializer.Serialize(new { PrivateKeyEnc = privateKeyEnc, PublicKey = publicKey, UserId = userId });

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = Fixture.GetAppHostSetting("core:machinekey") })
            .Build();
        var encrypted = await new InstanceCrypto(new MachinePseudoKeys(configuration)).EncryptAsync(legacyJson);

        // LoginProfile.ToString(): Id, provider (APr) and name (N), joined by '→' and '·'.
        await PlantAccountLink(userId, "e2e", HashHelper.MD5($"e2e/{userId}"), $"Id→{userId}·APr→e2e·N→{encrypted}");
    }

    /// <summary>Runs <paramref name="sql"/> in the database of the stand: for triggers of the tests that make a store fail.</summary>
    protected async Task ExecuteSql(string sql)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Writes one row of <c>account_links</c>; the caching caveat of <see cref="PlantLegacyKeys"/> applies.</summary>
    protected async Task PlantAccountLink(Guid userId, string provider, string uid, string profile)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO account_links (id, uid, provider, profile, linked)
            VALUES (@id, @uid, @provider, @profile, UTC_TIMESTAMP());
            """;

        command.Parameters.AddWithValue("@id", userId.ToString());
        command.Parameters.AddWithValue("@uid", uid);
        command.Parameters.AddWithValue("@provider", provider);
        command.Parameters.AddWithValue("@profile", profile);

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Sends a raw request to a privacyroom endpoint with a body or path a typed DTO cannot express
    /// (a malformed, non-GUID key id; an empty id collapsing the route).
    /// </summary>
    protected async Task<HttpResponseMessage> SendRawPrivacyRoomRequest(HttpMethod method, string path, string? json = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (json != null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await _filesClient.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// <c>getPrivateRoomsFolder</c> over raw HTTP: the pinned SDK still calls it at its former route, <c>@private</c>.
    /// shortcut: raw until DocSpace.API.SDK is regenerated with <c>@encrypted</c>, then go back to <c>FoldersApi</c>.
    /// </summary>
    protected Task<HttpResponseMessage> GetEncryptedRoomsSection(string query = "") =>
        new RawApiClient(_filesClient).GetAsync("api/2.0/files/@encrypted" + query, TestContext.Current.CancellationToken);

    protected async Task<JsonElement> ReadEncryptedRoomsSection(string query = "") =>
        await new RawApiClient(_filesClient).ReadAsync<JsonElement>(await GetEncryptedRoomsSection(query), TestContext.Current.CancellationToken);
}
