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


namespace ASC.Web.Api.Billing.Tests.Tests.RecoveryKey;

/// <summary>
/// The recovery key of private rooms exists on a self-hosted installation only: on SaaS its routes answer 403 to the
/// portal owner and <c>getFilesSettings</c> never reports it. This stack is the only SaaS one, so the files service
/// runs here as a lazy resource. The routes and the field go over raw HTTP: the pinned DocSpace.API.SDK does not have
/// them yet. shortcut: raw until the SDK is regenerated, then move to the SDK.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeySaasTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private async Task<HttpClient> FilesAsOwner()
    {
        await Fixture.WaitForLazyResourcesAsync().WaitAsync(TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        return _filesClient;
    }

    [Fact]
    public async Task CreatingTheKey_Is403ForThePortalOwner_AndTheSettingsHaveNoField()
    {
        var files = await FilesAsOwner();
        var raw = new RawApiClient(files);
        var publicKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        using (var created = await raw.PostAsync("api/2.0/privacyroom/recoveryKey", new { publicKey }, TestContext.Current.CancellationToken))
        {
            ((int)created.StatusCode).Should().Be(403);
        }

        using var response = await raw.GetAsync("api/2.0/files/settings", TestContext.Current.CancellationToken);
        var settings = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
        settings.TryGetProperty("extsDocument", out _).Should().BeTrue("the owner reads the settings");
        settings.TryGetProperty("recoveryKey", out _).Should().BeFalse();
    }

    /// <summary>
    /// A record of the key in the portal's settings, put into the database before anything reads them: no route of this
    /// stack can store one, and on SaaS nothing of the key works even then.
    /// </summary>
    [Fact]
    public async Task AStoredKeyRecord_ChangesNothingOnSaas()
    {
        await StoreRecoveryKeyRecord(Guid.NewGuid());
        var files = await FilesAsOwner();
        var raw = new RawApiClient(files);

        using (var response = await raw.GetAsync("api/2.0/files/settings", TestContext.Current.CancellationToken))
        {
            var settings = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
            settings.TryGetProperty("extsDocument", out _).Should().BeTrue("the owner reads the settings");
            settings.TryGetProperty("recoveryKey", out _).Should().BeFalse();
        }

        using (var created = await raw.PostAsync("api/2.0/privacyroom/recoveryKey", new { publicKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }, TestContext.Current.CancellationToken))
        {
            ((int)created.StatusCode).Should().Be(403);
        }

        foreach (var (method, path, body) in new (string Method, string Path, string? Body)[] { ("PUT", "api/2.0/files/access", "[]"), ("POST", "api/2.0/files/access/own", "{\"fileIds\":[]}") }.Concat(_coverageStageRoutes).Concat(_restoreStageRoutes).Concat(_successionStageRoutes).Concat(_lifecycleStageRoutes).Concat(_rotationStageRoutes))
        {
            (await Send(files, method, path, body)).Should().Be(403, $"{method} {path}");
        }
    }

    /// <summary>The routes of the coverage stage, each with a body it would take; the room id names no room, the 403 comes first.</summary>
    private static readonly (string Method, string Path, string? Body)[] _coverageStageRoutes =
    [
        ("PUT", "api/2.0/privacyroom/recoveryKey", $$"""{"publicKey":"{{Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))}}"}"""),
        ("GET", "api/2.0/privacyroom/1/recoveryKey/missing", null),
        ("GET", "api/2.0/privacyroom/recoveryKey/coverage", null),
        ("GET", "api/2.0/privacyroom/recoveryKey/pin", null),
        ("PUT", "api/2.0/privacyroom/recoveryKey/pin", """{"value":"AQID"}""")
    ];

    /// <summary>
    /// The routes of the restore stage, each with a body it would take; the user and the room ids name nobody and no
    /// room, the 403 comes first.
    /// </summary>
    private static readonly (string Method, string Path, string? Body)[] _restoreStageRoutes =
    [
        ("GET", "api/2.0/privacyroom/recoveryKey/admins", null),
        ("PUT", "api/2.0/privacyroom/recoveryKey/admins", """{"userIds":[]}"""),
        ("GET", $"api/2.0/privacyroom/recoveryKey/users/{Guid.NewGuid()}/rooms", null),
        ("GET", $"api/2.0/privacyroom/recoveryKey/users/{Guid.NewGuid()}/rooms/1/files", null),
        ("POST", $"api/2.0/privacyroom/recoveryKey/users/{Guid.NewGuid()}/rooms/1/wraps", """{"fileIds":[]}"""),
        ("GET", $"api/2.0/privacyroom/recoveryKey/users/{Guid.NewGuid()}/keys", null),
        ("PUT", $"api/2.0/privacyroom/recoveryKey/users/{Guid.NewGuid()}/rooms/1/access", "[]")
    ];

    /// <summary>
    /// The routes of the succession stage, each with a body it would take; the file and room ids name no file and no
    /// room, the 403 comes first.
    /// </summary>
    private static readonly (string Method, string Path, string? Body)[] _successionStageRoutes =
    [
        ("DELETE", "api/2.0/files/1/access/own", null),
        ("GET", "api/2.0/privacyroom/recoveryKey/rooms", null),
        ("PUT", "api/2.0/privacyroom/recoveryKey/rooms/1/members", $$"""{"userId":"{{Guid.NewGuid()}}","access":9}"""),
        ("PUT", "api/2.0/privacyroom/recoveryKey/rooms/1/owner", $$"""{"userId":"{{Guid.NewGuid()}}"}"""),
        ("GET", "api/2.0/privacyroom/recoveryKey/rooms/1/wraps", null),
        ("POST", "api/2.0/privacyroom/recoveryKey/rooms/1/headers", """{"fileIds":[]}"""),
        ("DELETE", "api/2.0/privacyroom/recoveryKey/rooms/1/wraps", """{"fileIds":[],"passwordHash":"x"}"""),
        ("PUT", "api/2.0/privacyroom/recoveryKey/verified", $$"""{"id":"{{Guid.NewGuid()}}"}""")
    ];

    /// <summary>The routes of the lifecycle stage, each with a valid body and with an empty one.</summary>
    private static readonly (string Method, string Path, string? Body)[] _lifecycleStageRoutes =
    [
        ("PUT", "api/2.0/privacyroom/recoveryKey/disable", $$"""{"id":"{{Guid.NewGuid()}}","passwordHash":"x"}"""),
        ("PUT", "api/2.0/privacyroom/recoveryKey/disable", "{}"),
        ("PUT", "api/2.0/privacyroom/recoveryKey/enable", $$"""{"id":"{{Guid.NewGuid()}}","passwordHash":"x"}"""),
        ("PUT", "api/2.0/privacyroom/recoveryKey/enable", "{}"),
        ("DELETE", "api/2.0/privacyroom/recoveryKey", $$"""{"id":"{{Guid.NewGuid()}}","passwordHash":"x"}"""),
        ("DELETE", "api/2.0/privacyroom/recoveryKey", "{}"),
        ("PUT", "api/2.0/privacyroom/recoveryKey/phraseConfirmed", $$"""{"id":"{{Guid.NewGuid()}}"}"""),
        ("PUT", "api/2.0/privacyroom/recoveryKey/phraseConfirmed", "{}")
    ];

    /// <summary>The routes of the change of the key, each with a valid body and with an empty one.</summary>
    private static readonly (string Method, string Path, string? Body)[] _rotationStageRoutes =
    [
        ("PUT", "api/2.0/privacyroom/recoveryKey/rooms/1/wraps", $$"""{"id":"{{Guid.NewGuid()}}","wraps":[]}"""),
        ("PUT", "api/2.0/privacyroom/recoveryKey/rooms/1/wraps", "{}"),
        ("DELETE", "api/2.0/privacyroom/recoveryKey/former", $$"""{"id":"{{Guid.NewGuid()}}","passwordHash":"x"}"""),
        ("DELETE", "api/2.0/privacyroom/recoveryKey/former", "{}"),
        ("GET", "api/2.0/privacyroom/recoveryKey/former/users", null)
    ];

    private static async Task<int> Send(HttpClient files, string method, string path, string? body)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await files.SendAsync(request, TestContext.Current.CancellationToken);

        return (int)response.StatusCode;
    }

    [Fact]
    public async Task TheRoutesOfTheCoverageStage_Are403ForThePortalOwner()
    {
        var files = await FilesAsOwner();

        foreach (var (method, path, body) in _coverageStageRoutes)
        {
            (await Send(files, method, path, body)).Should().Be(403, $"{method} {path}");
        }
    }

    [Fact]
    public async Task TheRoutesOfTheRestoreStage_Are403ForThePortalOwner()
    {
        var files = await FilesAsOwner();

        foreach (var (method, path, body) in _restoreStageRoutes)
        {
            (await Send(files, method, path, body)).Should().Be(403, $"{method} {path}");
        }
    }

    [Fact]
    public async Task TheRoutesOfTheSuccessionStage_Are403ForThePortalOwner()
    {
        var files = await FilesAsOwner();

        foreach (var (method, path, body) in _successionStageRoutes)
        {
            (await Send(files, method, path, body)).Should().Be(403, $"{method} {path}");
        }
    }

    [Fact]
    public async Task TheRoutesOfTheLifecycleStage_Are403ForThePortalOwner()
    {
        var files = await FilesAsOwner();

        foreach (var (method, path, body) in _lifecycleStageRoutes)
        {
            (await Send(files, method, path, body)).Should().Be(403, $"{method} {path}");
        }
    }

    [Fact]
    public async Task TheRoutesOfTheRotationStage_Are403ForThePortalOwner()
    {
        var files = await FilesAsOwner();

        foreach (var (method, path, body) in _rotationStageRoutes)
        {
            (await Send(files, method, path, body)).Should().Be(403, $"{method} {path}");
        }
    }

    /// <summary>A query value out of range is refused by the validation of the request before the route runs.</summary>
    [Fact]
    public async Task AnOutOfRangeCount_Is400BeforeThe403()
    {
        var files = await FilesAsOwner();

        (await Send(files, "GET", "api/2.0/privacyroom/1/recoveryKey/missing?count=0", null)).Should().Be(400);
        (await Send(files, "GET", "api/2.0/privacyroom/recoveryKey/coverage?count=0", null)).Should().Be(400);
        (await Send(files, "GET", $"api/2.0/privacyroom/recoveryKey/users/{Guid.NewGuid()}/rooms?count=0", null)).Should().Be(400);
        (await Send(files, "GET", $"api/2.0/privacyroom/recoveryKey/users/{Guid.NewGuid()}/rooms/1/files?count=0", null)).Should().Be(400);
        (await Send(files, "GET", "api/2.0/privacyroom/recoveryKey/rooms?count=0", null)).Should().Be(400);
        (await Send(files, "GET", "api/2.0/privacyroom/recoveryKey/rooms/1/wraps?count=0", null)).Should().Be(400);
        (await Send(files, "GET", "api/2.0/privacyroom/recoveryKey/former/users?count=0", null)).Should().Be(400);
    }

    /// <summary>
    /// The removal of a user's data on SaaS leaves the pin record table alone: a row stored for the user beforehand
    /// is still there, unchanged, after the removal completed.
    /// </summary>
    [Fact]
    public async Task ADeletedUser_ReadsAndWritesNoPinRecord()
    {
        var user = await InviteMember(EmployeeType.User);
        var data = JsonSerializer.Serialize(new { Value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)) });
        await StorePinRecord(user.Id, data);

        await _peopleClient.Authenticate(Owner);
        await _userStatusApi.UpdateUserStatusAsync(EmployeeStatus.Terminated, new UpdateMembersRequestDto([user.Id], resendAll: false), TestContext.Current.CancellationToken);
        await _userDataApi.StartRemoveAsync(new TerminateRequestDto(user.Id), TestContext.Current.CancellationToken);
        var removal = await PollRemoval(user.Id);
        removal.IsCompleted.Should().BeTrue();
        removal.Error.Should().BeNullOrEmpty();

        (await PinRecords(user.Id)).Should().Equal(data);
    }

    private async Task<TaskProgressResponseDto> PollRemoval(Guid userId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            var progress = (await _userDataApi.GetRemoveProgressAsync(userId, TestContext.Current.CancellationToken)).Response;

            if (progress.IsCompleted || DateTime.UtcNow >= deadline)
            {
                return progress;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private const string PinSettingsId = "6f0b9c1e-3b6a-4e1d-9c57-2a8e4d7b1f30";

    private async Task StorePinRecord(Guid userId, string data)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = $"INSERT INTO webstudio_settings (TenantID, ID, UserID, Data, last_modified) VALUES (@tenant, '{PinSettingsId}', @user, @data, UTC_TIMESTAMP());";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", userId.ToString());
        command.Parameters.AddWithValue("@data", data);

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<List<string>> PinRecords(Guid userId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = $"SELECT Data FROM webstudio_settings WHERE TenantID = @tenant AND ID = '{PinSettingsId}' AND UserID = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", userId.ToString());

        var result = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    /// <summary>
    /// A file key write of one file of a private room that names the id of a key record in the settings: on SaaS the
    /// id is nobody who can read the file, so it is skipped like any such recipient and no row is stored under it. The
    /// document server of this stack cannot open encrypted files, so no route creates a private room here: the room is
    /// created as an ordinary one and marked private in the database.
    /// </summary>
    [Fact]
    public async Task ASingleFileWrite_WithAKeyRecordInTheSettings_HasNoRecoveryRecipient()
    {
        var keyId = Guid.NewGuid();
        await StoreRecoveryKeyRecord(keyId);
        var files = await FilesAsOwner();
        var config = new Configuration { BasePath = files.BaseAddress!.ToString().TrimEnd('/') };
        var cancellationToken = TestContext.Current.CancellationToken;
        await new DocSpace.API.SDK.Api.Rooms.PrivacyRoomApi(files, config).SetKeysAsync(
            new EncryptionKeyRequestDto(Guid.Empty, $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"), cancellationToken);
        var room = (await new DocSpace.API.SDK.Api.Rooms.RoomsApi(files, config).CreateRoomAsync(
            new CreateRoomRequestDto($"Autotest Private {Guid.NewGuid():N}", roomType: RoomType.CustomRoom), cancellationToken)).Response;
        await MarkRoomPrivate(room.Id);

        var operations = new DocSpace.API.SDK.Api.Files.OperationsApi(files, config);
        var content = new byte[1024];
        var session = (await operations.CreateUploadSessionInFolderAsync(room.Id, new SessionRequest($"{Guid.NewGuid()}.docx", content.Length, encrypted: true), cancellationToken)).Response;
        await operations.UploadAsyncSessionAsync(room.Id, session.Id, 1, new FileParameter(new MemoryStream(content)), cancellationToken);
        var fileId = (await operations.FinalizeSessionAsync(room.Id, session.Id, cancellationToken)).Response.Id;

        var written = (await new DocSpace.API.SDK.Api.Files.FilesApi(files, config).SetEncryptionInfoAsync(
            fileId, [new AccessRequestKeyDto(keyId, keyId, "wrap")], cancellationToken)).Response;

        written.SkippedUserIds.Should().Equal(keyId);
        (await FileKeyRowsUnder(keyId)).Should().Be(0);
    }

    /// <summary>
    /// The rule for replacing a stored file key takes no edition: on SaaS too a Content creator keeps the current key of
    /// another member, which is named in <c>refusedUserIds</c>, while the caller's own key is replaced. The room is made
    /// private in the database, as above.
    /// </summary>
    [Fact]
    public async Task AContentCreator_DoesNotReplaceACurrentKeyOfAnotherMember_OnSaas()
    {
        var creator = await KeyedMember();
        var member = await KeyedMember();
        var files = await FilesAsOwner();
        await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.Empty, $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"), TestContext.Current.CancellationToken);
        var roomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto($"Autotest Private {Guid.NewGuid():N}", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;
        await MarkRoomPrivate(roomId);
        await _roomsApi.SetRoomSecurityAsync(roomId, new RoomInvitationRequest
        {
            Invitations = [new RoomInvitation { Id = creator.Id, Access = FileShare.ContentCreator }, new RoomInvitation { Id = member.Id, Access = FileShare.Read }],
            Notify = false
        }, cancellationToken: TestContext.Current.CancellationToken);
        var content = new byte[1024];
        var session = (await _filesOperationsApi.CreateUploadSessionInFolderAsync(roomId, new SessionRequest($"{Guid.NewGuid()}.docx", content.Length, encrypted: true), TestContext.Current.CancellationToken)).Response;
        await _filesOperationsApi.UploadAsyncSessionAsync(roomId, session.Id, 1, new FileParameter(new MemoryStream(content)), TestContext.Current.CancellationToken);
        var fileId = (await _filesOperationsApi.FinalizeSessionAsync(roomId, session.Id, TestContext.Current.CancellationToken)).Response.Id;
        await files.Authenticate(creator);
        (await WriteFileKeys(files, fileId, (member.Id, "earlier"), (creator.Id, "own-earlier"))).Status.Should().Be(200);

        var (status, refused) = await WriteFileKeys(files, fileId, (member.Id, "later"), (creator.Id, "own-later"));

        status.Should().Be(200);
        refused.Should().Equal(member.Id);
        (await StoredKeys(fileId, member.Id)).Should().Equal("earlier");
        (await StoredKeys(fileId, creator.Id)).Should().Equal("own-later");
    }

    /// <summary>
    /// The report of missing file keys takes no edition: on SaaS too a member who replaced their key pair lacks the files
    /// issued for the former pair. The room is made private in the database, as above.
    /// </summary>
    [Fact]
    public async Task AKeyOfAFormerPair_IsReportedMissing_OnSaas()
    {
        var member = await KeyedMember();
        var files = await FilesAsOwner();
        await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.Empty, $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"), TestContext.Current.CancellationToken);
        var roomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto($"Autotest Private {Guid.NewGuid():N}", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;
        await MarkRoomPrivate(roomId);
        await _roomsApi.SetRoomSecurityAsync(roomId, new RoomInvitationRequest
        {
            Invitations = [new RoomInvitation { Id = member.Id, Access = FileShare.Read }],
            Notify = false
        }, cancellationToken: TestContext.Current.CancellationToken);
        var content = new byte[1024];
        var session = (await _filesOperationsApi.CreateUploadSessionInFolderAsync(roomId, new SessionRequest($"{Guid.NewGuid()}.docx", content.Length, encrypted: true), TestContext.Current.CancellationToken)).Response;
        await _filesOperationsApi.UploadAsyncSessionAsync(roomId, session.Id, 1, new FileParameter(new MemoryStream(content)), TestContext.Current.CancellationToken);
        var fileId = (await _filesOperationsApi.FinalizeSessionAsync(roomId, session.Id, TestContext.Current.CancellationToken)).Response.Id;
        (await WriteFileKeys(files, fileId, (member.Id, "wrap"))).Status.Should().Be(200);
        (await _privacyRoomApi.GetRoomMissingFileKeysAsync(roomId, [member.Id], TestContext.Current.CancellationToken)).Response.Should().BeEmpty();

        await files.Authenticate(member);
        await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.NewGuid(), $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"), TestContext.Current.CancellationToken);
        await _privacyRoomApi.DeleteKeysAsync(Guid.Empty, TestContext.Current.CancellationToken);
        await files.Authenticate(Owner);

        var missing = (await _privacyRoomApi.GetRoomMissingFileKeysAsync(roomId, [member.Id], TestContext.Current.CancellationToken)).Response;
        missing.Should().ContainSingle().Which.FileIds.Should().Equal(fileId);
    }

    /// <summary>A User holding one key pair with the all-zero id, so a key written for that id is a current one.</summary>
    private async Task<User> KeyedMember()
    {
        var user = await InviteMember(EmployeeType.User);
        await (await FilesAsOwner()).Authenticate(user);
        await _privacyRoomApi.SetKeysAsync(new EncryptionKeyRequestDto(Guid.Empty, $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"), TestContext.Current.CancellationToken);

        return user;
    }

    /// <summary><c>setEncryptionInfo</c> over raw HTTP: the SDK's answer model has no <c>refusedUserIds</c> yet.</summary>
    private static async Task<(int Status, List<Guid> Refused)> WriteFileKeys(HttpClient files, int fileId, params (Guid UserId, string Wrap)[] entries)
    {
        var raw = new RawApiClient(files);
        var body = entries.Select(e => new { userId = e.UserId, publicKeyId = Guid.Empty, privateKeyEnc = e.Wrap }).ToList();
        using var response = await raw.PutAsync($"api/2.0/files/{fileId}/access", body, TestContext.Current.CancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return ((int)response.StatusCode, []);
        }

        var answer = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, [.. answer.GetProperty("refusedUserIds").EnumerateArray().Select(e => e.GetGuid())]);
    }

    private async Task<List<string>> StoredKeys(int fileId, Guid userId)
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

    private async Task MarkRoomPrivate(int roomId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_room_settings SET private = 1 WHERE tenant_id = @tenant AND room_id = @room;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@room", roomId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    private async Task<long> FileKeyRowsUnder(Guid userId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM files_file_keys WHERE tenant_id = @tenant AND user_id = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", userId.ToString());

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    /// <summary>A stored list of recovery administrators that names a DocSpace admin gives them no role on SaaS.</summary>
    [Fact]
    public async Task AStoredList_ReportsNoRoleOnSaas()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await using (var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken))
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO webstudio_settings (TenantID, ID, UserID, Data, last_modified)
                VALUES (@tenant, 'f2374c64-6b8c-48d8-b8ca-13936f959d13', @user, @data, UTC_TIMESTAMP());
                """;
            command.Parameters.AddWithValue("@tenant", TenantId);
            command.Parameters.AddWithValue("@user", Guid.Empty.ToString());
            command.Parameters.AddWithValue("@data", JsonSerializer.Serialize(new { UserIds = new[] { admin.Id } }));
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await Fixture.WaitForLazyResourcesAsync().WaitAsync(TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(admin);
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync("api/2.0/files/settings", TestContext.Current.CancellationToken);
        var settings = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        settings.TryGetProperty("extsDocument", out _).Should().BeTrue("the admin reads the settings");
        settings.TryGetProperty("isRecoveryAdmin", out _).Should().BeFalse();
        settings.TryGetProperty("recoveryKey", out _).Should().BeFalse();
    }

    private async Task StoreRecoveryKeyRecord(Guid keyId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO webstudio_settings (TenantID, ID, UserID, Data, last_modified)
            VALUES (@tenant, '2ce5ddbb-26c8-455b-9af3-d63f26a8e02a', @user, @data, UTC_TIMESTAMP());
            """;
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", Guid.Empty.ToString());
        command.Parameters.AddWithValue("@data", JsonSerializer.Serialize(new { Id = keyId, PublicKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), State = "active" }));

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("PUT", "api/2.0/files/access", "[]")]
    [InlineData("POST", "api/2.0/files/access/own", "{\"fileIds\":[]}")]
    public async Task TheBatchRoutes_Are403ForThePortalOwner(string method, string path, string body)
    {
        var files = await FilesAsOwner();
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        using var response = await files.SendAsync(request, TestContext.Current.CancellationToken);

        ((int)response.StatusCode).Should().Be(403);
    }
}
