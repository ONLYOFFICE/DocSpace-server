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

namespace ASC.Files.Tests.Tests._04_Security.PermissionCache;

/// <summary>
/// Shared helpers of the permission-cache suites. A file's rights are computed per user and per object; these suites change
/// the rights inside one test and read them again as the user who holds them, through the content of the files and not only
/// through their metadata: what the file's info says, the download address and the bytes it serves. Each person acts through a
/// Files client of their own (<see cref="Actor"/>), so the owner's client keeps its identity and a request of one person can
/// race a request of another.
/// </summary>
public abstract class PermissionCacheTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    /// <summary>A portal member with the Files clients of their own session.</summary>
    protected sealed record Actor(string Label, User User, HttpClient Client, FilesApi Files, SharingApi Sharing);

    /// <summary>What a file answers to a member who asks for it the way a client does: its info, then its bytes.</summary>
    protected sealed record ReadOutcome(int InfoStatus, int UriStatus, int? DownloadStatus, string? Content, bool? SecurityRead);

    protected async Task<Actor> ActorOf(string label, User user)
    {
        var session = CreateFilesSession();
        await session.Client.Authenticate(user);

        var config = new Configuration { BasePath = _filesApi.Configuration.BasePath };

        return new Actor(label, user, session.Client, session.Files, new SharingApi(session.Client, config));
    }

    /// <summary>A User and a RoomAdmin of this portal, each with a client of their own.</summary>
    protected async Task<(Actor User, Actor Admin)> EnrolActors()
    {
        var user = await InviteContact(EmployeeType.User);
        var admin = await InviteContact(EmployeeType.RoomAdmin);

        return (await ActorOf("User", user), await ActorOf("RoomAdmin", admin));
    }

    private static async Task<(int Status, T? Value)> Try<T>(Func<Task<T>> call)
    {
        try
        {
            return (200, await call());
        }
        catch (ApiException exception)
        {
            return (exception.ErrorCode, default);
        }
    }

    protected async Task<ReadOutcome> ReadAs(Actor actor, int fileId)
    {
        var ct = TestContext.Current.CancellationToken;
        var (infoStatus, info) = await Try(() => actor.Files.GetFileInfoAsync(fileId, cancellationToken: ct));
        var (uriStatus, uri) = await Try(() => actor.Files.GetPresignedUriAsync(fileId, ct));

        int? downloadStatus = null;
        string? content = null;

        if (uriStatus == 200)
        {
            using var response = await actor.Client.GetAsync(uri!.Response, ct);
            downloadStatus = (int)response.StatusCode;
            content = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(ct));
        }

        return new ReadOutcome(infoStatus, uriStatus, downloadStatus, content, info?.Response.Security?.Read);
    }

    protected async Task ExpectReads(Actor actor, int fileId, string content, string step)
    {
        var read = await ReadAs(actor, fileId);
        var what = $"{step}: {actor.Label} reads the file";

        read.InfoStatus.Should().Be(200, $"{what} (getFileInfo)");
        read.UriStatus.Should().Be(200, $"{what} (getPresignedUri)");
        read.DownloadStatus.Should().Be(200, $"{what} (download)");
        read.Content.Should().Be(content, $"{what} (the bytes are this file's)");
        read.SecurityRead.Should().BeTrue($"{what} (security.Read)");
    }

    protected async Task ExpectDenied(Actor actor, int fileId, string step)
    {
        var read = await ReadAs(actor, fileId);
        var what = $"{step}: {actor.Label} is refused the file";

        read.InfoStatus.Should().Be(403, $"{what} (getFileInfo)");
        read.UriStatus.Should().Be(403, $"{what} (getPresignedUri)");
        read.Content.Should().BeNull($"{what} (no bytes reached the caller)");
    }

    /// <summary>
    /// The edit-session probe: only the right to start a session meant to replace the file's content is asked, nothing is
    /// uploaded or finalized, so the file never changes.
    /// </summary>
    protected async Task<int> EditSessionStatus(Actor actor, int fileId)
    {
        return (await Try(() => actor.Files.CreateEditSessionAsync(fileId, 1024, TestContext.Current.CancellationToken))).Status;
    }

    protected async Task<int> HtmlInMyDocuments(string title, string content)
    {
        return (await _filesApi.CreateHtmlFileInMyDocumentsAsync(new CreateTextOrHtmlFileRequest(title: title, content: content), TestContext.Current.CancellationToken)).Response.Id;
    }

    /// <summary>A text file: unlike an HTML file it is an editable format, so the write levels can be given on it.</summary>
    protected async Task<int> TextInMyDocuments(string title, string content)
    {
        return (await _filesApi.CreateTextFileInMyDocumentsAsync(new CreateTextOrHtmlFileRequest(title: title, content: content), TestContext.Current.CancellationToken)).Response.Id;
    }

    protected async Task<int> HtmlInFolder(int folderId, string title, string content)
    {
        return (await _filesApi.CreateHtmlFileAsync(folderId, new CreateTextOrHtmlFileRequest(title: title, content: content), TestContext.Current.CancellationToken)).Response.Id;
    }

    /// <summary>The owner's view of a file: user id to access level of every entry that names a user.</summary>
    protected async Task<Dictionary<Guid, FileShare?>> SharedWith(int fileId)
    {
        var entries = (await _sharingApi.GetFileSecurityInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return entries.Where(e => e.SharedToUser != null).ToDictionary(e => e.SharedToUser.Id, e => e.Access);
    }

    protected async Task<HashSet<Guid>> RoomMembers(int roomId)
    {
        var entries = (await _roomsApi.GetRoomSecurityInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return [.. entries.Where(e => e.SharedToUser != null).Select(e => e.SharedToUser.Id)];
    }

    /// <summary>The owner changes the rights of a file; <paramref name="entries"/> go in one call.</summary>
    protected async Task Grant(int fileId, params (Actor To, FileShare Access)[] entries)
    {
        await _sharingApi.SetFileSecurityInfoAsync(
            fileId,
            new SecurityInfoSimpleRequestDto { Share = [.. entries.Select(e => new FileShareParams { ShareTo = e.To.User.Id, Access = e.Access })], Notify = false },
            TestContext.Current.CancellationToken);
    }

    protected async Task<int> CreateEditingRoom(string title)
    {
        return (await CreateCollaborationRoom(title)).Id;
    }

    protected async Task SetMember(int roomId, Actor member, FileShare access)
    {
        await InviteToRoom(roomId, member.User, access);
    }
}
