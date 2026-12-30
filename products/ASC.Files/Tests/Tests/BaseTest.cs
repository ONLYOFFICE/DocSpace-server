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

using DocSpace.API.SDK.Api.Group;

using QuotaApi = DocSpace.API.SDK.Api.Files.QuotaApi;
using RoomsApi = DocSpace.API.SDK.Api.Rooms.RoomsApi;
using SettingsApi = DocSpace.API.SDK.Api.Files.SettingsApi;

namespace ASC.Files.Tests.Tests;

public class BaseTest(
    AspireAppFixture fixture
) : IAsyncLifetime
{
    private PortalClients _clients = null!;

    // The portal and its owner created for this test. Both live on the per-portal client bundle,
    // so the owner Id is always the one belonging to this test's own portal — never shared.
    protected User Owner => _clients.Owner;

    /// <summary>The id of this test's own portal.</summary>
    protected int TenantId => _clients.TenantId;

    /// <summary>The name this test's portal was registered under: its alias on a server installation.</summary>
    protected string PortalName => _clients.PortalName;

    /// <summary>The assembly's Aspire host, for the rare test that has to reach past the API.</summary>
    protected AspireAppFixture Fixture => fixture;

    /// <summary>A client of this portal that returns a redirect with its <c>Location</c> instead of following it.</summary>
    protected HttpClient CreateClientWithoutRedirects(string resourceName) => _clients.CreateClientWithoutRedirects(resourceName);

    /// <summary>A Files client of its own on this portal, for a request of one identity racing a request of another.</summary>
    protected FilesSession CreateFilesSession() => _clients.CreateFilesSession();

    protected HttpClient _filesClient = null!;
    protected HttpClient _peopleClient = null!;
    protected HttpClient _webApiClient = null!;
    protected HttpClient _studioClient = null!;

    protected FoldersApi _foldersApi = null!;
    protected FilesApi _filesApi = null!;
    protected OperationsApi _filesOperationsApi = null!;
    protected RoomsApi _roomsApi = null!;
    protected DocSpace.API.SDK.Api.Rooms.AIApi _roomsAiApi = null!;
    protected DocSpace.API.SDK.Api.Security.AuditTrailDataApi _auditTrailDataApi = null!;
    protected DocSpace.API.SDK.Api.Security.CSPApi _cspApi = null!;
    protected DocSpace.API.SDK.Api.Settings.WebhooksApi _webhooksApi = null!;
    protected DocSpace.API.SDK.Api.Settings.NotificationsApi _notificationsApi = null!;
    protected GroupsApi _roomGroupsApi = null!;
    protected SettingsApi _filesSettingsApi = null!;
    protected QuotaApi _quotaApi = null!;
    protected PaymentApi _paymentApi = null!;
    protected SharingApi _sharingApi = null!;
    protected PrivacyRoomApi _privacyRoomApi = null!;
    protected ThirdPartyIntegrationApi _thirdPartyApi = null!;
    protected MetadataApi _metadataApi = null!;

    protected GroupApi _groupApi = null!;
    protected UserStatusApi _userStatusApi = null!;
    protected UserDataApi _userDataApi = null!;
    protected PhotosApi _photosApi = null!;
    protected UserTypeApi _userTypeApi = null!;
    protected ProfilesApi _profilesApi = null!;

    protected CommonSettingsApi _commonSettingsApi = null!;
    protected DocSpace.API.SDK.Api.Settings.QuotaApi _settingsQuotaApi = null!;
    protected DocSpace.API.SDK.Api.Portal.QuotaApi _portalQuotaApi = null!;
    protected AuthenticationApi _authenticationApi = null!;

    //   FileShare.None
    public static TheoryData<FileShare> ValidFileShare =>
    [
        FileShare.Editing, FileShare.Review, FileShare.Comment, FileShare.Read
    ];

    public static TheoryData<FileShare> InvalidFileShare =>
    [
        FileShare.ReadWrite, FileShare.Varies, FileShare.RoomManager, FileShare.ContentCreator
    ];

    public static TheoryData<FileShare> InvalidFileShareFillingForms =>
    [
        FileShare.ReadWrite, FileShare.Varies, FileShare.RoomManager, FileShare.ContentCreator, FileShare.Editing, FileShare.Review, FileShare.Comment //, FileShare.Read
    ];

    public static TheoryData<RoomType> ValidRoomTypesForShare =>
    [
        RoomType.CustomRoom, RoomType.PublicRoom
    ];

    public static TheoryData<RoomType> InValidRoomTypesForShare =>
    [
        RoomType.EditingRoom, RoomType.VirtualDataRoom
    ];

    public async ValueTask InitializeAsync()
    {
        var setupSw = Stopwatch.StartNew();

        if (NeedsLazyResources)
        {
            await WaitForLazyResourcesAsync();
        }

        // Register a brand-new portal for this test and bind a fresh set of clients to it, unless the class shares one.
        _clients = Shared?.Clients ?? await fixture.CreatePortalAsync(TestContext.Current.CancellationToken);
        Shared?.ResetClients();

        _filesClient = _clients.FilesHttpClient;
        _peopleClient = _clients.PeopleHttpClient;
        _webApiClient = _clients.WebApiHttpClient;
        _studioClient = _clients.StudioHttpClient;

        _foldersApi = _clients.FoldersApi;
        _filesApi = _clients.FilesApi;
        _filesOperationsApi = _clients.OperationsApi;
        _roomsApi = _clients.RoomsApi;
        _roomsAiApi = _clients.RoomsAiApi;
        _auditTrailDataApi = _clients.AuditTrailDataApi;
        _cspApi = _clients.CspApi;
        _webhooksApi = _clients.WebhooksApi;
        _notificationsApi = _clients.NotificationsApi;
        _roomGroupsApi = _clients.RoomGroupsApi;
        _filesSettingsApi = _clients.SettingsApi;
        _quotaApi = _clients.QuotaApi;
        _paymentApi = _clients.PaymentApi;
        _sharingApi = _clients.SharingApi;
        _privacyRoomApi = _clients.PrivacyroomApi;
        _thirdPartyApi = _clients.ThirdPartyIntegrationApi;
        _metadataApi = _clients.MetadataApi;

        _groupApi = _clients.GroupApi;
        _userStatusApi = _clients.UserStatusApi;
        _userDataApi = _clients.UserDataApi;
        _photosApi = _clients.PhotosApi;
        _userTypeApi = _clients.UserTypeApi;
        _profilesApi = _clients.ProfilesApi;

        _commonSettingsApi = _clients.CommonSettingsApi;
        _settingsQuotaApi = _clients.SettingsQuotaApi;
        _portalQuotaApi = _clients.PortalQuotaApi;
        _authenticationApi = _clients.AuthenticationApi;

        await _filesClient.Authenticate(Owner);

        if (PlantsAiProfile)
        {
            PlantedAiProfileId = await fixture.PlantAiProfileAsync(TenantId, TestContext.Current.CancellationToken);
        }

        // NOTE: the owner's root folder tree is provisioned lazily on first access. We intentionally
        // do NOT warm it up here — tests that never touch the owner's folders should not pay for it.
        Timing.Write("setup.total", setupSw.ElapsedMilliseconds);
    }

    /// <summary>
    /// True for a test class that needs the services of <see cref="AspireAppFixture"/> the run does not wait for.
    /// </summary>
    protected virtual bool NeedsLazyResources => false;

    /// <summary>
    /// Waits for the services the run does not wait for, for a single test of a class the others do not need them in. The
    /// wait is shared by every test that needs them, so it is not cancelled itself: this test just stops waiting.
    /// </summary>
    protected Task WaitForLazyResourcesAsync()
    {
        return fixture.WaitForLazyResourcesAsync().WaitAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Whether the portal gets an AI model profile before the test runs. The integration-test stack has neither an AI
    /// gateway nor the AI service, and without a profile the portal refuses to create an AI project.
    /// </summary>
    protected virtual bool PlantsAiProfile => false;

    /// <summary>
    /// ID of the AI model profile <see cref="PlantsAiProfile"/> writes; <see cref="Guid.Empty"/> when none is written.
    /// </summary>
    protected Guid PlantedAiProfileId { get; private set; }

    public virtual ValueTask DisposeAsync()
    {
        // A test owns its portal and clients and disposes them; the portal of a class is disposed by its fixture.
        if (Shared == null)
        {
            _clients.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The portal the tests of this class share, or null when every test registers its own, which is the default.
    /// See <see cref="SharedPortal"/> for the tests that may share one.
    /// </summary>
    protected virtual SharedPortal? Shared => null;

    /// <summary>
    /// A member of the given type that the test only acts as: one for the class when it shares its portal, a new one
    /// otherwise. A test that changes the member itself (type, status, profile) invites its own.
    /// </summary>
    protected Task<User> SharedMember(EmployeeType employeeType)
    {
        return Shared == null
            ? InviteMember(employeeType)
            : Shared.OnceAsync($"member:{employeeType}", () => InviteMember(employeeType));
    }

    /// <summary>
    /// Moves the expiration date of an external link of this portal into the past, so a test of an expired link does not
    /// wait for one to expire. Written to the database, since the API takes no past date. MySQL only. That a link does
    /// expire by the server's clock is <c>FileShareTests.PrimaryExternalLink_WithDateExpired_ReturnsFileData</c>.
    /// </summary>
    protected async Task ExpireLinkAsync(Guid linkId)
    {
        await using var connection = await fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_security SET options = JSON_SET(options, '$.ExpirationDate', @date) WHERE tenant_id = @tenant AND subject = @link";
        command.Parameters.AddWithValue("@date", DateTime.UtcNow.AddMinutes(-1).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@link", linkId.ToString());

        (await ExecuteWithDeadlockRetryAsync(command)).Should().Be(1, "the link has one record");
    }

    private const int DeadlockAttempts = 5;

    /// <summary>
    /// Runs one statement outside a transaction and returns the rows it changed. The classes that run in parallel write to the same tables, and a statement that loses a deadlock to one of them is rolled back whole, so it is run again, up to <see cref="DeadlockAttempts"/> times in all.
    /// </summary>
    protected static async Task<int> ExecuteWithDeadlockRetryAsync(MySqlConnector.MySqlCommand command)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
            catch (MySqlConnector.MySqlException exception) when (exception.ErrorCode == MySqlConnector.MySqlErrorCode.LockDeadlock && attempt < DeadlockAttempts)
            {
                await Task.Delay(100 * attempt, TestContext.Current.CancellationToken);
            }
        }
    }

    /// <summary>
    /// The token a document server wraps its callback in. The default secret is the one the stack gives the editors
    /// and the services; another one makes a token the services refuse.
    /// </summary>
    protected static string SignAsDocumentServer(string payload, string secret = "secret")
    {
        static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        var content = $"{Encode(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""))}.{Encode(Encoding.UTF8.GetBytes(payload))}";

        return $"{content}.{Encode(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(content)))}";
    }

    /// <summary>
    /// Invites and registers a new member of the given type into the current test's portal.
    /// </summary>
    protected Task<User> InviteContact(EmployeeType employeeType, User? user = null)
    {
        return Invitations.InviteContactAsync(_clients.ProfilesApi, _peopleClient, employeeType, user ?? Owner, TestContext.Current.CancellationToken);
    }

    /// <summary>Connects a Socket.IO client to this test's portal as the given user. The test disposes it.</summary>
    protected async Task<PortalSocket> ConnectSocket(User user)
    {
        await fixture.WaitForSocketHubAsync().WaitAsync(TestContext.Current.CancellationToken);

        return await _clients.ConnectSocketAsync(user, TestContext.Current.CancellationToken);
    }

    /// <summary>Connects with the given auth cookie, or with none: for what the service does with a bad one.</summary>
    protected async Task<PortalSocket> ConnectSocket(string? token)
    {
        await fixture.WaitForSocketHubAsync().WaitAsync(TestContext.Current.CancellationToken);

        return await PortalSocket.ConnectAsync(_clients.PortalName, token, TestContext.Current.CancellationToken);
    }

    protected Task<User> InviteGuest(User? user = null)
    {
        return Invitations.InviteGuestAsync(_peopleClient, user ?? Owner, TestContext.Current.CancellationToken);
    }

    protected async Task<FileDto> GetFile(int fileId)
    {
        return (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>
    /// Reads a file that lives in a connected third-party storage, whose identifier is a string such as <c>sbox-42</c>.
    /// </summary>
    protected async Task<ThirdPartyFileDto> GetFile(string fileId)
    {
        return (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    protected async Task<int> GetShareFolderIdAsync(User user)
    {
        return await GetFolderIdAsync(FolderType.SHARE, user);
    }

    protected async Task<int> GetTrashFolderIdAsync(User user)
    {
        return await GetFolderIdAsync(FolderType.TRASH, user);
    }

    protected async Task<int> GetUserFolderIdAsync(User user)
    {
        return await GetFolderIdAsync(FolderType.USER, user);
    }

    protected async Task<FileDto> CreateFile(string fileName, FolderType folderType, User user)
    {
        await _filesClient.Authenticate(user);

        var folderId = await GetFolderIdAsync(folderType, user);

        return await CreateFile(fileName, folderId);
    }

    protected async Task<FileDto> CreateFileInMy(string fileName, User user)
    {
        var folderId = await GetUserFolderIdAsync(user);

        return await CreateFile(fileName, folderId);
    }

    protected async Task<FileDto> CreateFile(string fileName, int folderId)
    {
        var sw = Stopwatch.StartNew();
        var result = (await _filesApi.CreateFileAsync(folderId, new CreateFileRequest(fileName))).Response;
        Timing.Write($"createFile({fileName})", sw.ElapsedMilliseconds);
        return result;
    }
    protected async Task<ThirdPartyFileDto> CreateFile(string fileName, string folderId)
    {
        var sw = Stopwatch.StartNew();
        var result = (await _filesApi.CreateFileAsync(folderId, new CreateFileRequest(fileName))).Response;
        Timing.Write($"createFile({fileName})", sw.ElapsedMilliseconds);
        return result;
    }

    protected async Task<FolderDto> CreateFolder(string folderName, FolderType folderType, User user)
    {
        var folderId = await GetFolderIdAsync(folderType, user);

        return await CreateFolder(folderName, folderId);
    }

    protected async Task<FolderDto> CreateFolderInMy(string folderName, User user)
    {
        var folderId = await GetUserFolderIdAsync(user);

        return await CreateFolder(folderName, folderId);
    }

    protected async Task<FolderDto> CreateFolder(string folderName, int folderId)
    {
        var sw = Stopwatch.StartNew();
        var result = (await _foldersApi.CreateFolderAsync(folderId, new CreateFolder(folderName), TestContext.Current.CancellationToken)).Response;
        Timing.Write($"createFolder({folderName})", sw.ElapsedMilliseconds);
        return result;
    }

    protected async Task<FolderDto> CreateVirtualRoom(string roomTitle, bool indexing = true)
    {
        return await CreateRoom(new CreateRoomRequestDto(roomTitle, indexing: indexing, roomType: RoomType.VirtualDataRoom));
    }

    protected async Task<FolderDto> CreateCustomRoom(string roomTitle)
    {
        return await CreateRoom(new CreateRoomRequestDto(roomTitle, roomType: RoomType.CustomRoom));
    }

    protected async Task<FolderDto> CreateCollaborationRoom(string roomTitle)
    {
        return await CreateRoom(new CreateRoomRequestDto(roomTitle, roomType: RoomType.EditingRoom));
    }

    protected async Task<FolderDto> CreateFillingFormsRoom(string roomTitle)
    {
        return await CreateRoom(new CreateRoomRequestDto(roomTitle, roomType: RoomType.FillingFormsRoom));
    }

    protected async Task<FolderDto> CreatePublicRoom(string roomTitle)
    {
        return await CreateRoom(new CreateRoomRequestDto(roomTitle, roomType: RoomType.PublicRoom));
    }

    protected async Task<FolderDto> CreateAiRoom(string roomTitle)
    {
        return await CreateRoom(new CreateRoomRequestDto(roomTitle, roomType: RoomType.AiRoom));
    }

    /// <summary>
    /// The id of the AI room's knowledge folder, found among its subfolders by <c>FolderType.Knowledge</c>.
    /// </summary>
    protected async Task<int> GetKnowledgeFolderIdAsync(int aiRoomId)
    {
        var folders = (await _foldersApi.GetFoldersAsync(aiRoomId, TestContext.Current.CancellationToken)).Response;

        return folders.OfType<FolderDto>().First(f => f.Type == FolderType.Knowledge).Id;
    }

    /// <summary>
    /// The single place every room is created through, so that room creation - one of the slowest
    /// calls in the suite - is measured the same way whatever type the caller asked for.
    /// </summary>
    protected async Task<FolderDto> CreateRoom(CreateRoomRequestDto request)
    {
        var sw = Stopwatch.StartNew();
        var result = (await _roomsApi.CreateRoomAsync(request, TestContext.Current.CancellationToken)).Response;
        Timing.Write($"createRoom({request.RoomType})", sw.ElapsedMilliseconds);
        return result;
    }

    /// <summary>
    /// Returns the id of the first cover from the built-in cover gallery. The gallery is the same
    /// for every portal, so any test that needs a valid cover can take the first one.
    /// </summary>
    protected async Task<string> GetFirstCoverId()
    {
        var covers = (await _roomsApi.GetRoomCoversAsync(TestContext.Current.CancellationToken)).Response;

        return covers[0].Id;
    }

    protected async Task<FolderDto> CreateVDRRoom(string roomTitle)
    {
        return await CreateRoom(new CreateRoomRequestDto(roomTitle, roomType: RoomType.VirtualDataRoom));
    }

    /// <summary>
    /// Ensures the currently authenticated user has an encryption key pair, which is a prerequisite
    /// for creating private rooms. Idempotent: keys are only set when none exist.
    /// </summary>
    protected async Task EnsureEncryptionKeys()
    {
        var sw = Stopwatch.StartNew();

        var keys = (await _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken)).Response;

        if (keys == null)
        {
            await _privacyRoomApi.SetKeysAsync(
                new EncryptionKeyRequestDto(Guid.Empty, $"pk-{Guid.NewGuid():N}", $"prv-{Guid.NewGuid():N}"),
                TestContext.Current.CancellationToken);
        }

        Timing.Write("ensureEncryptionKeys", sw.ElapsedMilliseconds);
    }

    /// <summary>
    /// Creates a private (encrypted) room, setting up the caller's encryption keys first.
    /// </summary>
    protected async Task<FolderDto> CreatePrivateRoom(string title, RoomType roomType)
    {
        await EnsureEncryptionKeys();

        return await CreateRoom(new CreateRoomRequestDto(title, roomType: roomType, @private: true));
    }

    /// <summary>
    /// Polls the room-template creation status until it completes, then returns the new template id.
    /// </summary>
    protected async Task<int> WaitForRoomTemplate()
    {
        var sw = Stopwatch.StartNew();
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var status = (await _roomsApi.GetRoomTemplateCreatingStatusAsync(TestContext.Current.CancellationToken)).Response;

            if (status is { IsCompleted: true })
            {
                Timing.Write("waitRoomTemplate", sw.ElapsedMilliseconds);
                return status.TemplateId;
            }

            if (DateTime.UtcNow >= deadline)
            {
                // The deadline ends the loop with an assertion carrying the last status. Cancelling
                // the call itself would kill the test with TaskCanceledException instead.
                status.Should().NotBeNull("the room template creation status must be reported within 30 seconds");
                status.IsCompleted.Should().BeTrue(
                    "the room template must be created within 30 seconds (progress {0}, error '{1}')", status.Progress, status.Error);
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// The operation a start call has just queued, taken from the answer to that call.
    /// </summary>
    /// <remarks>
    /// The answer lists the caller's operations in the order they were queued, so the new one is the last. An
    /// operation that finished earlier can come before it: the operation marks itself finished before the queue
    /// writes its final status, and a status read by id that falls between the two leaves the record in the queue
    /// until the next read of the whole list, which is this answer. Waiting for the first operation of the answer
    /// then ends at once while the new one still runs.
    /// </remarks>
    protected static FileOperationDto? StartedOperation(IEnumerable<FileOperationDto>? answer) => answer?.LastOrDefault();

    /// <remarks>
    /// Publishing registers the operation before the triggering HTTP call returns. Reading statuses
    /// removes finished operations. When the operation holds its result, that read also returns its
    /// final status. The triggering HTTP response may already contain it. An empty list ends the
    /// wait and gives the caller no information about whether the operation succeeded.
    /// </remarks>
    protected async Task<List<FileOperationDto>?> WaitLongOperation(string? operationId = null, TimeSpan? timeout = null)
    {
        List<FileOperationDto>? statuses;

        var sw = Stopwatch.StartNew();
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));

        while (true)
        {
            statuses = (await _filesOperationsApi.GetOperationStatusesAsync(id: operationId, cancellationToken: TestContext.Current.CancellationToken)).Response;

            // On the deadline the last observed statuses are returned as they are, so the caller's
            // own assertion reports what the operation was actually doing.
            if (statuses.TrueForAll(r => r.Finished) || DateTime.UtcNow >= deadline)
            {
                break;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Timing.Write($"waitOperation({operationId ?? "all"})", sw.ElapsedMilliseconds);

        return statuses;
    }


    protected async Task<(string, int)> CreateFileAndShare(FileShare fileShare, bool primary = true, bool varInternal = false, DateTime? expirationDate = null)
    {
        await _filesClient.Authenticate(Owner);

        var file = await CreateFileInMy("file_update_link.docx", Owner);

        // Create initial external link
        var initialLinkParams = new FileLinkRequest(
            access: fileShare,
            primary: primary,
            @internal: varInternal
        );

        if (expirationDate != null)
        {
            initialLinkParams.ExpirationDate = new ApiDateTime { UtcTime = expirationDate.Value };
        }

        var linkSw = Stopwatch.StartNew();
        var initialLink = (await _filesApi.CreateFilePrimaryExternalLinkAsync(file.Id, initialLinkParams, TestContext.Current.CancellationToken)).Response;
        Timing.Write($"createExternalLink({file.Id})", linkSw.ElapsedMilliseconds);

        return (initialLink.SharedLink.RequestToken, file.Id);
    }

    protected async Task<FileDto> TryOpenEditAsync(string share, int fileId, User? user = null, bool throwException = false)
    {
        if (user != null)
        {
            await _filesClient.Authenticate(user);
        }
        else
        {
            _filesClient.DefaultRequestHeaders.Authorization = null;
        }

        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, share);

        if (throwException)
        {
            await Assert.ThrowsAsync<ApiException>(async () => await _filesApi.OpenEditFileAsync(fileId, cancellationToken: TestContext.Current.CancellationToken));
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
            return null!;
        }

        var openSw = Stopwatch.StartNew();
        var openEditResult = (await _filesApi.OpenEditFileAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        Timing.Write($"openEdit({fileId})", openSw.ElapsedMilliseconds);

        _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        return openEditResult.File;
    }

    protected async Task<int> GetFolderIdAsync(FolderType folderType, User user)
    {
        await _filesClient.Authenticate(user);

        var rootSw = Stopwatch.StartNew();

        switch (folderType)
        {
            case FolderType.USER:
                {
                    var myFolder = await _foldersApi.GetMyFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
                    Timing.Write($"getMy({user.Email})", rootSw.ElapsedMilliseconds);
                    return myFolder.Response.Current.Id;
                }
            case FolderType.Favorites:
                {
                    var favoritesFolder = await _foldersApi.GetFavoritesFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
                    Timing.Write($"getFavorites({user.Email})", rootSw.ElapsedMilliseconds);
                    return favoritesFolder.Response.Current.Id;
                }
            case FolderType.Recent:
                {
                    var recentFolder = await _foldersApi.GetRecentFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
                    Timing.Write($"getRecent({user.Email})", rootSw.ElapsedMilliseconds);
                    return recentFolder.Response.Current.Id;
                }
            case FolderType.TRASH:
                {
                    var recentFolder = await _foldersApi.GetTrashFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
                    Timing.Write($"getTrash({user.Email})", rootSw.ElapsedMilliseconds);
                    return recentFolder.Response.Current.Id;
                }
            case FolderType.Forms:
                {
                    var recentFolder = await _foldersApi.GetFormsFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
                    Timing.Write($"getForms({user.Email})", rootSw.ElapsedMilliseconds);
                    return recentFolder.Response.Current.Id;
                }
            case FolderType.SHARE:
                {
                    var shareFolderId = await GetSectionRootIdAsync("api/2.0/files/@share");
                    Timing.Write($"getShare({user.Email})", rootSw.ElapsedMilliseconds);
                    return shareFolderId;
                }
            case FolderType.VirtualRooms:
                {
                    var rooms = await _roomsApi.GetRoomsFolderAsync(count: 1, cancellationToken: TestContext.Current.CancellationToken);
                    Timing.Write($"getRooms({user.Email})", rootSw.ElapsedMilliseconds);
                    return rooms.Response.Current.Id;
                }
            case FolderType.Archive:
                {
                    var archive = await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.Archive, count: 1, cancellationToken: TestContext.Current.CancellationToken);
                    Timing.Write($"getArchive({user.Email})", rootSw.ElapsedMilliseconds);
                    return archive.Response.Current.Id;
                }
        }

        // The fallback is by far the most expensive call in the suite: @root builds the full content of
        // every section just to hand back one folder id. Every type that has a cheaper way to its root
        // is handled above; anything landing here has none.
        var rootFolder = (await _foldersApi.GetRootFoldersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        Timing.Write($"getRoot({user.Email})", rootSw.ElapsedMilliseconds);

        var folderId = rootFolder.FirstOrDefault(r => r.Current.RootFolderType.HasValue && r.Current.RootFolderType.Value == folderType)!.Current.Id;

        return folderId;
    }

    /// <summary>
    /// Reads the id of a section's root folder straight from its endpoint, for sections the generated
    /// SDK has no method for. <c>@share</c>, <c>@common</c>, <c>@projects</c> and <c>@templates</c> are
    /// all marked <c>[ApiExplorerSettings(IgnoreApi = true)]</c>, so they never made it into Swagger and
    /// therefore not into the client either.
    /// </summary>
    protected async Task<int> GetSectionRootIdAsync(string path)
    {
        using var response = await _filesClient.GetAsync(path, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Unable to read {path} ({(int)response.StatusCode}): {body}");
        }

        using var json = JsonDocument.Parse(body);

        return json.RootElement.GetProperty("response").GetProperty("current").GetProperty("id").GetInt32();
    }
    /// <summary>
    /// Adds a member of the given type to the portal. Guests cannot be created through
    /// <see cref="InviteContact"/> — they only come into existence by being invited into a room by
    /// e-mail, which is what <see cref="InviteGuest"/> does. This dispatcher keeps the
    /// role-parameterised theories working with a single call site.
    /// </summary>
    protected async Task<User> InviteMember(EmployeeType employeeType)
    {
        return employeeType == EmployeeType.Guest
            ? await InviteGuest()
            : await InviteContact(employeeType);
    }

    /// <summary>Invites an existing portal member into a room with the given access level.</summary>
    protected async Task InviteToRoom(int roomId, User user, FileShare access)
    {
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = user.Id, Access = access }],
                Notify = false
            },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>Archives a room and waits for the asynchronous operation to finish.</summary>
    protected async Task ArchiveRoom(int roomId)
    {
        await _roomsApi.ArchiveRoomAsync(roomId, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();
    }

    /// <summary>Terminates a portal member, acting as the portal owner.</summary>
    protected async Task TerminateUser(User user)
    {
        await _peopleClient.Authenticate(Owner);

        await _userStatusApi.UpdateUserStatusAsync(
            EmployeeStatus.Terminated,
            new UpdateMembersRequestDto([user.Id], resendAll: false),
            TestContext.Current.CancellationToken);
    }

    /// <summary>The <c>error.message</c> of an error body, or an empty string when it has none.</summary>
    protected static string ErrorMessageOf(string? body)
    {
        using var json = JsonDocument.Parse(string.IsNullOrEmpty(body) ? "{}" : body);

        return json.RootElement.TryGetProperty("error", out var error)
            && error.ValueKind == JsonValueKind.Object
            && error.TryGetProperty("message", out var message)
            && message.ValueKind == JsonValueKind.String
                ? message.GetString() ?? ""
                : "";
    }

    /// <summary>What a GET of an address answered: the status, the body and the Content-Disposition header.</summary>
    protected sealed record Fetched(int Status, byte[] Bytes, string Disposition)
    {
        /// <summary>The file name the Content-Disposition header gives, or null when it gives none.</summary>
        public string? FileName => ContentDispositionHeaderValue.TryParse(Disposition, out var value)
            ? value.FileNameStar ?? value.FileName?.Trim('"')
            : null;
    }

    /// <summary>Fetches an address with the Files client as it is authenticated now, following redirects.</summary>
    protected async Task<Fetched> Fetch(string url)
    {
        using var response = await _filesClient.GetAsync(url, TestContext.Current.CancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        return new Fetched((int)response.StatusCode, bytes, response.Content.Headers.ContentDisposition?.ToString() ?? "");
    }

    /// <summary>The file entries of a zip archive with their bytes, or null when the bytes are not a zip archive.</summary>
    protected static async Task<List<(string Name, byte[] Bytes)>?> ReadZipEntries(byte[] bytes)
    {
        if (bytes.Length <= 2 || bytes[0] != 'P' || bytes[1] != 'K')
        {
            return null;
        }

        using var archive = new ZipArchive(new MemoryStream(bytes));
        var entries = new List<(string Name, byte[] Bytes)>();

        foreach (var entry in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
        {
            await using var stream = entry.Open();
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
            entries.Add((entry.FullName, copy.ToArray()));
        }

        return entries;
    }

    /// <summary>
    /// Polls the report of <paramref name="folderId"/> until the task has stopped (finished, cancelled or
    /// failed) and returns the last observed state, <c>null</c> when the server reported no task. The loop
    /// ends on a deadline instead of throwing so a timed-out assertion shows what was actually there.
    /// </summary>
    protected async Task<DocumentBuilderTaskDto?> WaitForReportAsync(int folderId, int timeoutSeconds = 60)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        DocumentBuilderTaskDto? report;

        while (true)
        {
            report = (await _foldersApi.GetReportFolderHistoryAsync(folderId, TestContext.Current.CancellationToken)).Response;

            var stopped = report is not null
                && (report.Status == DistributedTaskStatus.Failted
                    || (report.IsCompleted
                        && report.Status is not DistributedTaskStatus.Created and not DistributedTaskStatus.Running));

            if (stopped || DateTime.UtcNow >= deadline)
            {
                return report;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Starts a CSV report of <paramref name="folderId"/> and waits until it has stopped.</summary>
    protected async Task<DocumentBuilderTaskDto?> RunCsvReportAsync(int folderId)
    {
        await _foldersApi.CreateReportFolderHistoryAsync(folderId, AuditReportFormat.Csv, cancellationToken: TestContext.Current.CancellationToken);

        return await WaitForReportAsync(folderId);
    }

    /// <summary>The result file id of a report; the model types it as a bare object holding a JSON number.</summary>
    protected static int ResultFileIdOf(DocumentBuilderTaskDto report)
    {
        return int.Parse(report.ResultFileId.ToString()!, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Reads a saved file through the file handler: the SDK exposes no operation that returns a file's content.
    /// </summary>
    protected async Task<byte[]> DownloadFileAsync(int fileId)
    {
        using var response = await _filesClient.GetAsync($"filehandler.ashx?action=download&fileid={fileId}", TestContext.Current.CancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.Should().BeTrue($"the file {fileId} should be downloadable");

        return bytes;
    }

    /// <summary>The file entries of a .tar.gz archive with their bytes; its folder entries are left out.</summary>
    protected static async Task<List<(string Name, byte[] Bytes)>> ReadTarGzEntries(byte[] bytes)
    {
        var entries = new List<(string Name, byte[] Bytes)>();

        await using var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        await using var reader = new TarReader(gzip);
        while (await reader.GetNextEntryAsync(cancellationToken: TestContext.Current.CancellationToken) is { } entry)
        {
            if (entry.EntryType == TarEntryType.Directory)
            {
                continue;
            }

            using var copy = new MemoryStream();
            if (entry.DataStream is not null)
            {
                await entry.DataStream.CopyToAsync(copy, TestContext.Current.CancellationToken);
            }

            entries.Add((entry.Name, copy.ToArray()));
        }

        return entries;
    }

    /// <summary>
    /// The writers of the audit: the readers <c>MessageSenderService</c> hands events to in turn, 7 for a paid portal and
    /// 3 for the others at the default <c>messaging:maxDegreeOfParallelism</c> of 10. Each writes its share in order.
    /// </summary>
    protected const int AuditWriters = 7;

    /// <summary>
    /// Sends <see cref="AuditWriters"/> marked actions in a row and waits for all of them in the audit. Markers in a row
    /// reach every writer unless events of other portals come between them; once all are written, so is every event
    /// handed to the writers before them. The event of the call under test is sent without waiting
    /// (<c>MessageService</c>), so one that reaches the bus after the first marker is not covered.
    /// </summary>
    protected async Task WriteAuditMarkersAsync(Func<Task> send, Func<AuditEventDto, bool> isMarker)
    {
        var before = (await ReadAuditAsync()).Count(isMarker);

        for (var i = 0; i < AuditWriters; i++)
        {
            await send();
        }

        var deadline = DateTime.UtcNow.AddSeconds(30);
        int written;

        while ((written = (await ReadAuditAsync()).Count(isMarker) - before) < AuditWriters && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        written.Should().BeGreaterThanOrEqualTo(AuditWriters, "every marker has to be written before the audit is read");
    }

    /// <summary>The latest 100 audit events of the portal.</summary>
    protected async Task<List<AuditEventDto>> ReadAuditAsync() =>
        (await _auditTrailDataApi.GetAuditEventsByFilterAsync(count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response ?? [];
}
