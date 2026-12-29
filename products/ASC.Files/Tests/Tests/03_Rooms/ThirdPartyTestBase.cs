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

namespace ASC.Files.Tests.Tests._03_Rooms;

/// <summary>
/// Shared setup for the third-party (WebDAV/Nextcloud) suites.
/// </summary>
/// <remarks>
/// Nextcloud is the only provider we have real credentials for — the OAuth providers
/// (Box, GoogleDrive, OneDrive, Dropbox) need a token no test can mint. The credentials come
/// from the environment under the same names the TypeScript suite uses
/// (<c>NEXTCLOUD_URL</c> / <c>NEXTCLOUD_LOGIN</c> / <c>NEXTCLOUD_PASSWORD</c>). The
/// <c>integration-test</c> profile starts a Nextcloud container of its own and the fixture fills
/// those variables from it unless they are already set, so by default the tests run against a
/// fresh local account; set the variables to point them at a real Nextcloud instead. Without
/// either they skip rather than fail.
/// <para>
/// Everything a third-party room holds lives in the one real Nextcloud account, which every test
/// class of every run shares, and deleting the room (or the connection behind it) only detaches
/// the account — the remote files stay. The account root is therefore large, and the host answers
/// in about a second per request, so a test never works in the account root: it takes a room that
/// is a fresh subfolder of its own, and its own uniquely named folder inside that, from
/// <see cref="CreateWorkFolder"/>. The base class deletes the folder through the room after the
/// test, and the room's folder in Nextcloud itself, since the room's own connection cannot delete the
/// folder it is rooted in.
/// </para>
/// <para>
/// The classes run in parallel like any other: the stack's Nextcloud is a local container, and every
/// test keeps to folders of its own. Against a slow external host set by the variables above, run them
/// with <c>--max-threads 1</c>: the portal side gives a request 10 seconds, and several classes creating and
/// deleting folders at once can exceed that there.
/// </para>
/// </remarks>
public abstract class ThirdPartyTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    // Nextcloud is up later than the rest of the stack
    protected override bool NeedsLazyResources => true;

    /// <summary>
    /// A password that is never correct, used to assert that credentials are actually verified.
    /// </summary>
    protected const string WrongPassword = "definitely-wrong-password";

    /// <summary>
    /// The provider key the API reports a Nextcloud connection under: "Nextcloud" is a labelled
    /// preset over plain WebDAV.
    /// </summary>
    protected const string NextcloudProviderKey = "WebDav";

    protected static string NextcloudUrl => Environment.GetEnvironmentVariable("NEXTCLOUD_URL") ?? "";
    protected static string NextcloudLogin => Environment.GetEnvironmentVariable("NEXTCLOUD_LOGIN") ?? "";
    protected static string NextcloudPassword => Environment.GetEnvironmentVariable("NEXTCLOUD_PASSWORD") ?? "";

    /// <summary>
    /// The address Nextcloud is installed at: <see cref="NextcloudUrl"/> is the WebDAV root of the
    /// account, <c>{origin}/remote.php/dav/files/{user}/</c>.
    /// </summary>
    protected static string NextcloudOrigin
    {
        get
        {
            var index = NextcloudUrl.IndexOf("/remote.php/", StringComparison.Ordinal);

            return index < 0 ? NextcloudUrl.TrimEnd('/') : NextcloudUrl[..index];
        }
    }

    /// <summary>
    /// A client for Nextcloud's own API (provisioning, WebDAV) signed in as the given account, on the
    /// fixture's shared connection pool. For what DocSpace does not expose, such as creating a Nextcloud
    /// user or setting its quota.
    /// </summary>
    protected HttpClient CreateNextcloudClient(string login, string password)
    {
        var client = Fixture.CreateExternalClient(new Uri($"{NextcloudOrigin}/"));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login}:{password}")));
        client.DefaultRequestHeaders.Add("OCS-APIRequest", "true");

        return client;
    }

    /// <summary>
    /// Sends a request of the test's own preparation to Nextcloud again when it is refused for no reason of the request.
    /// </summary>
    /// <remarks>
    /// The Nextcloud of the stack keeps its data in SQLite, which refuses a write while another one runs: the
    /// provisioning API then answers 400 with "database is locked" in its log, seen for one to three of twelve users
    /// created at once (2026-12-18). A refusal of the account itself (401, 403, 404) is returned at once.
    /// </remarks>
    protected static async Task<HttpResponseMessage> SendToNextcloudAgainWhenBusy(Func<Task<HttpResponseMessage>> send)
    {
        const int attempts = 6;

        for (var attempt = 1; ; attempt++)
        {
            var response = await send();

            if (response.IsSuccessStatusCode
                || response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                || attempt == attempts)
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(150 * attempt, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Creates a Nextcloud user as the given admin, under a new login when Nextcloud refuses for no reason of the request.
    /// </summary>
    /// <remarks>
    /// A creation refused because the database was locked can leave the user behind: the same login then answers
    /// "User already exists" (seen 2026-12-18), so each attempt takes a new one. Every login tried is added to
    /// <paramref name="logins"/>, for the caller to delete afterwards.
    /// </remarks>
    protected static async Task<(HttpResponseMessage Response, string Login, string Password)> CreateNextcloudUserAgainWhenBusy(
        HttpClient admin, string loginPrefix, ICollection<string> logins)
    {
        var password = $"Qx!{Guid.NewGuid():N}";
        var login = "";

        var response = await SendToNextcloudAgainWhenBusy(() =>
        {
            login = $"{loginPrefix}{Guid.NewGuid():N}"[..20];
            logins.Add(login);

            return admin.PostAsync(
                "ocs/v2.php/cloud/users?format=json",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["userid"] = login, ["password"] = password }),
                TestContext.Current.CancellationToken);
        });

        return (response, login, password);
    }

    private readonly List<string> _foldersToDelete = [];
    private readonly List<string> _roomFolderTitlesToDelete = [];

    /// <summary>
    /// Skips the current test unless a reachable Nextcloud is configured in the environment.
    /// </summary>
    protected static void RequireNextcloud()
    {
        Assert.SkipWhen(
            string.IsNullOrEmpty(NextcloudUrl) || string.IsNullOrEmpty(NextcloudLogin) || string.IsNullOrEmpty(NextcloudPassword),
            "Nextcloud is not configured: set NEXTCLOUD_URL, NEXTCLOUD_LOGIN and NEXTCLOUD_PASSWORD.");
    }

    /// <summary>
    /// A title that no other test, run or portal can produce, for anything created in the shared
    /// Nextcloud account.
    /// </summary>
    protected static string UniqueTitle(string prefix)
    {
        return $"Autotest {prefix} {Guid.NewGuid():N}";
    }

    /// <summary>
    /// A Nextcloud account other than the configured one, such as a user a test creates through the
    /// provisioning API.
    /// </summary>
    /// <param name="DavUrl">The WebDAV root of the account, <c>{origin}/remote.php/dav/files/{user}/</c>.</param>
    /// <param name="Login">The account's login.</param>
    /// <param name="Password">The account's password.</param>
    protected sealed record NextcloudAccount(string DavUrl, string Login, string Password);

    /// <summary>
    /// Builds a connect request for a Nextcloud account, the configured one unless <paramref name="account"/> is given.
    /// </summary>
    /// <param name="customerTitle">The title the connection is saved under.</param>
    /// <param name="password">The password to authenticate with; defaults to the account's correct one.</param>
    /// <param name="account">The account to connect; defaults to the configured one.</param>
    protected static ThirdPartyRequestDto NextcloudRequest(string customerTitle, string? password = null, NextcloudAccount? account = null)
    {
        // The generated model validates its required properties inside the constructor, so
        // customerTitle and providerKey have to be passed as arguments — an object initializer
        // throws ArgumentNullException before it ever assigns them.
        return new ThirdPartyRequestDto(
            url: account?.DavUrl ?? NextcloudUrl,
            login: account?.Login ?? NextcloudLogin,
            password: password ?? account?.Password ?? NextcloudPassword,
            customerTitle: customerTitle,
            providerKey: "Nextcloud");
    }

    /// <summary>
    /// Connects a Nextcloud account, the configured one unless <paramref name="account"/> is given, and returns the
    /// third-party folder it created.
    /// </summary>
    protected async Task<ThirdPartyFolderDto> ConnectNextcloud(string customerTitle, NextcloudAccount? account = null)
    {
        var response = await _thirdPartyApi.SaveThirdPartyAsync(
            NextcloudRequest(customerTitle, account: account), TestContext.Current.CancellationToken);

        return response.Response;
    }

    /// <summary>
    /// Returns the titles of every currently connected third-party account.
    /// </summary>
    protected async Task<List<string>> ConnectedAccountTitles()
    {
        var accounts = await _thirdPartyApi.GetThirdPartyAccountsAsync(TestContext.Current.CancellationToken);

        return accounts.Response.Select(a => a.CustomerTitle).ToList();
    }

    /// <summary>
    /// Connects a fresh Nextcloud account and immediately turns it into a room. A single
    /// third-party connection can only ever back one room (a second attempt is rejected with
    /// "This provider is already connected to the room"), so every room needs its own connection —
    /// mirrors the TypeScript suite's <c>createNextcloudRoom</c> helper.
    /// </summary>
    /// <remarks>
    /// By default the room is the connected folder itself, so its id is that folder's string id
    /// (<c>sbox-N</c>): a third-party room never gets an integer id, and it is addressed through
    /// the string overloads of the SDK. With <paramref name="createAsNewFolder"/> the room is a new
    /// subfolder of the account named after <paramref name="title"/>; that keeps the room small, but
    /// the subfolder stays in the storage once the room is gone, so use it only where the room root
    /// itself is what the test acts on. With <paramref name="account"/> the room is on that account
    /// instead of the configured one; such a room cannot be a new subfolder, because the subfolder is
    /// removed after the test from the configured account.
    /// </remarks>
    protected async Task<(int ProviderId, string FolderId, string RoomId)> CreateNextcloudRoom(
        string title, RoomType roomType = RoomType.CustomRoom, bool createAsNewFolder = false, bool denyDownload = false,
        NextcloudAccount? account = null)
    {
        if (createAsNewFolder && account is not null)
        {
            throw new ArgumentException("A room on another account cannot be a new subfolder: nothing would remove it after the test.", nameof(account));
        }

        var connection = await ConnectNextcloud($"{title} (storage)", account);

        var room = await _roomsApi.CreateRoomThirdPartyAsync(
            connection.Id,
            new CreateThirdPartyRoomRequest(title: title, roomType: roomType, createAsNewFolder: createAsNewFolder, denyDownload: denyDownload),
            TestContext.Current.CancellationToken);

        if (createAsNewFolder)
        {
            _roomFolderTitlesToDelete.Add(title);
        }

        return (connection.ProviderId!.Value, connection.Id, room.Response.Id);
    }

    /// <summary>
    /// Creates a Nextcloud room that is a fresh subfolder of the account and, inside it, the folder
    /// the test works in. Both get unique titles and both are removed from the storage after the test.
    /// </summary>
    protected async Task<(string RoomId, ThirdPartyFolderDto Folder)> CreateWorkFolder(string prefix)
    {
        var (_, _, roomId) = await CreateNextcloudRoom(UniqueTitle($"{prefix} Room"), createAsNewFolder: true);
        var folder = await CreateThirdPartyFolder(roomId, UniqueTitle(prefix));

        return (roomId, folder);
    }

    /// <summary>
    /// Schedules a third-party folder the test created or renamed itself for deletion after the test.
    /// </summary>
    protected void DeleteAfterTest(string folderId)
    {
        _foldersToDelete.Add(folderId);
    }

    /// <summary>
    /// The id of a folder of a WebDAV connection, as the provider builds it: the connection's folder
    /// id followed by the base64url-encoded path. It lets a folder created through one connection be
    /// addressed through another connection to the same account.
    /// </summary>
    protected static string WebDavFolderId(string connectionId, string path)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(path))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return $"{connectionId}-{encoded}";
    }

    /// <summary>
    /// Creates a folder in a third-party folder and schedules it for deletion after the test.
    /// </summary>
    protected async Task<ThirdPartyFolderDto> CreateThirdPartyFolder(string parentId, string title)
    {
        var folder = (await _foldersApi.CreateFolderAsync(
            parentId, new CreateFolder(title), TestContext.Current.CancellationToken)).Response;

        _foldersToDelete.Add(folder.Id);

        return folder;
    }

    /// <summary>
    /// Creates a file in a third-party folder.
    /// </summary>
    protected async Task<ThirdPartyFileDto> CreateThirdPartyFile(string folderId, string title)
    {
        return (await _filesApi.CreateFileAsync(
            folderId, new CreateFileRequest(title), TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>
    /// The titles of the files and folders a third-party folder lists.
    /// </summary>
    protected async Task<(List<string> Files, List<string> Folders)> ListThirdPartyFolder(string folderId)
    {
        var content = (await _foldersApi.GetFolderByFolderIdAsync(
            folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return (content.Files.Select(f => f.Title).ToList(), content.Folders.Select(f => f.Title).ToList());
    }

    /// <summary>
    /// Deletes a file of a WebDAV room from the storage through a fresh connection to the same
    /// account, which leaves the tags made through the room's own connection in place: deleting
    /// through the room itself would take its Recent and Favorites marks with it. On return the
    /// room's own connection reports the file missing as well.
    /// </summary>
    protected async Task DeleteThroughAnotherConnection(string fileId)
    {
        // A WebDAV id is "sbox-<connection>-<base64url path>"; the path is the same for every
        // connection to the account.
        var encodedPath = fileId.Split('-', 3)[2].Replace('-', '+').Replace('_', '/');
        var path = Encoding.UTF8.GetString(Convert.FromBase64String(encodedPath.PadRight(encodedPath.Length + (4 - encodedPath.Length % 4) % 4, '=')));

        // A bare connection may not delete anything, so the second connection is turned into a room
        // rooted at the account, which addresses the file by the same path.
        var (_, _, removerRoomId) = await CreateNextcloudRoom(UniqueTitle("TP Remover"));

        var results = (await _filesApi.DeleteFileAsync(
            WebDavFolderId(removerRoomId, path), new DeleteFileRequest(false, true), cancellationToken: TestContext.Current.CancellationToken)).Response;
        var finished = await WaitLongOperation(StartedOperation(results)?.Id);

        finished.Should().NotBeNull();
        finished!.Should().OnlyContain(r => r.Finished && string.IsNullOrEmpty(r.Error));

        // Each connection keeps the storage's answers for a minute, so the room's connection would go
        // on serving the deleted file from its cache. Reading the file through the room drops that
        // cached answer and asks the storage again, which no longer has it.
        var missing = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken));

        missing.ErrorCode.Should().Be(404);
    }

    /// <summary>
    /// Polls the caller's Recent section on a deadline and returns the last titles it listed: adding
    /// to Recent and removing from it are both applied after the request returns.
    /// </summary>
    protected async Task<List<string>> PollRecentTitlesUntil(Func<List<string>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var titles = (await _foldersApi.GetRecentFolderAsync(cancellationToken: TestContext.Current.CancellationToken))
                .Response.Files.Select(f => f.Title).ToList();

            if (until(titles) || DateTime.UtcNow >= deadline)
            {
                return titles;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Deletes a third-party folder from the storage and, unless <paramref name="wait"/> is false, waits for the
    /// operation to finish. A folder that is already gone is not an error.
    /// </summary>
    protected async Task DeleteThirdPartyFolder(string folderId, bool wait = true)
    {
        try
        {
            var results = (await _foldersApi.DeleteFolderAsync(
                folderId, new DeleteFolderRequest(false, true), TestContext.Current.CancellationToken)).Response;

            if (wait)
            {
                await WaitLongOperation(StartedOperation(results)?.Id);
            }
        }
        catch (ApiException e) when (e.ErrorCode == 404)
        {
            // Deleted by the test itself.
        }
    }

    /// <summary>
    /// Polls a third-party folder until the API answers "not found" and returns the last status it
    /// saw: 200 while the folder is still served, otherwise the error code. A delete runs in the
    /// worker process and the API process learns of it through a cache notification, so a read
    /// straight after the operation has finished can still be answered from the cached folder.
    /// </summary>
    protected async Task<int> WaitForFolderGone(string folderId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            try
            {
                await _foldersApi.GetFolderInfoAsync(folderId, TestContext.Current.CancellationToken);
            }
            catch (ApiException e)
            {
                return e.ErrorCode;
            }

            if (DateTime.UtcNow >= deadline)
            {
                return 200;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        // The remote account outlives the portal, so the working folders are removed while the
        // clients are still bound to it. A failure here must not mask the test's own outcome. The deletions are
        // started and not waited for: the worker carries them out whatever becomes of the test, and the wait was
        // over a second of every test of these classes (measured in a full run of the suite, 2026-12-19).
        foreach (var folderId in _foldersToDelete)
        {
            try
            {
                await DeleteThirdPartyFolder(folderId, wait: false);
            }
            catch (ApiException)
            {
                // Cleanup is best effort: the connection may already be gone (a test deleted the room).
            }
        }

        if (_roomFolderTitlesToDelete.Count > 0)
        {
            try
            {
                // A room cannot delete the folder it is rooted in, and its connection may already be
                // gone, so the room folders are removed in Nextcloud itself: one request each, where one
                // more connection of the portal took two of its own before the deletion.
                using var nextcloud = CreateNextcloudClient(NextcloudLogin, NextcloudPassword);

                foreach (var title in _roomFolderTitlesToDelete)
                {
                    using var deleted = await SendToNextcloudAgainWhenBusy(() => nextcloud.DeleteAsync(
                        $"{NextcloudUrl.TrimEnd('/')}/{Uri.EscapeDataString(title)}", TestContext.Current.CancellationToken));
                }
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                // Best effort as above.
            }
        }

        await base.DisposeAsync();
    }
}
