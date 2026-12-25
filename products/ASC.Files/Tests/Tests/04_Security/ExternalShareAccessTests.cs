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


namespace ASC.Files.Tests.Tests._04_Security;

[Trait("Category", "Security")]
[Trait("Feature", "ExternalSharing")]
public class ExternalShareAccessTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private async Task SetExternalSharingAsync(
        bool externalShare,
        bool defaultLinkInternal = false,
        bool applyToDocuments = true,
        bool applyToRooms = true,
        bool blockExisting = true)
    {
        await _filesClient.Authenticate(Owner);
        await _filesSettingsApi.ChangeExternalSharingSettingsAsync(
            new ExternalSharingSettingsRequestDto(
                externalShare: externalShare,
                defaultShareLinkInternal: defaultLinkInternal,
                externalShareApplyToDocuments: applyToDocuments,
                externalShareApplyToRooms: applyToRooms,
                blockExistingLinksOnRestrict: blockExisting),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CreateFileLink_WhenRestrictedForDocuments_IsInternal()
    {
        // Arrange — restrict external sharing for My Documents
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: true, applyToRooms: false);

        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("file.docx", Owner);

        // Act — explicitly request a public (non-internal) link
        var linkParams = new FileLinkRequest(access: FileShare.Read, @internal: false);
        await _filesApi.CreateFilePrimaryExternalLinkAsync(file.Id, linkParams, TestContext.Current.CancellationToken);
        var result = (await _filesApi.GetFilePrimaryExternalLinkAsync(
            file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert — server enforcement overrides the requested flag
        result.SharedLink.Internal.Should().BeTrue();
    }

    [Fact]
    public async Task CreateRoomLink_WhenRestrictedForRooms_IsInternal()
    {
        // Arrange — restrict external sharing for Rooms only
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: false, applyToRooms: true);

        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("restricted-room");

        // Act — retrieve (or auto-create) the primary external link
        var result = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(
            room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert — enforcement applies to the room link
        result.SharedLink.Internal.Should().BeTrue();
    }

    [Fact]
    public async Task CreateFileLink_WhenRestrictedForRoomsOnly_IsPublic()
    {
        // Arrange — restrict only Rooms, leave My Documents unrestricted
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: false, applyToRooms: true);

        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("file.docx", Owner);

        // Act — request a public link for a file in My Documents
        var linkParams = new FileLinkRequest(access: FileShare.Read, @internal: false);
        await _filesApi.CreateFilePrimaryExternalLinkAsync(file.Id, linkParams, TestContext.Current.CancellationToken);
        var result = (await _filesApi.GetFilePrimaryExternalLinkAsync(
            file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert — no enforcement for My Documents when only Rooms are restricted
        result.SharedLink.Internal.Should().BeFalse();
    }

    [Fact]
    public async Task AccessExistingFileLink_WhenBlockEnabled_AsAnonymous_ReturnsExternalAccessDenied()
    {
        // Arrange — create a public link while sharing is still allowed
        await _filesClient.Authenticate(Owner);
        var (token, _) = await CreateFileAndShare(FileShare.Read, varInternal: false);

        // Apply restriction and block existing links
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: true, blockExisting: true);

        // Act — anonymous access attempt
        await _filesClient.Authenticate(null);
        var result = (await _sharingApi.GetExternalShareDataAsync(
            token, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert
        result.Status.Should().Be(ExternalShareStatus.ExternalAccessDenied);
    }

    [Fact]
    public async Task AccessExistingRoomLink_WhenBlockEnabled_AsAnonymous_ReturnsExternalAccessDenied()
    {
        // Arrange — create a public room link while sharing is allowed
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("public-room");
        var link = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(
            room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var token = link.SharedLink.RequestToken;

        // Apply restriction and block existing links for Rooms
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: false, applyToRooms: true, blockExisting: true);

        // Act — anonymous access attempt
        await _filesClient.Authenticate(null);
        var result = (await _sharingApi.GetExternalShareDataAsync(
            token, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert
        result.Status.Should().Be(ExternalShareStatus.ExternalAccessDenied);
    }

    [Fact]
    public async Task AccessExistingFileLink_WhenBlockDisabled_AsAnonymous_ReturnsOk()
    {
        // Arrange — create a public link while sharing is allowed
        await _filesClient.Authenticate(Owner);
        var (token, _) = await CreateFileAndShare(FileShare.Read, varInternal: false);

        // Apply restriction but allow existing links to continue working
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: true, blockExisting: false);

        // Act — anonymous access
        await _filesClient.Authenticate(null);
        var result = (await _sharingApi.GetExternalShareDataAsync(
            token, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert — existing link still works when block is disabled
        result.Status.Should().Be(ExternalShareStatus.Ok);
    }

    [Fact]
    public async Task AccessExistingFileLink_WhenBlockEnabled_AsAuthenticatedUser_ReturnsOk()
    {
        // Arrange — create a public link while sharing is allowed
        await _filesClient.Authenticate(Owner);
        var (token, _) = await CreateFileAndShare(FileShare.Read, varInternal: false);

        // Apply restriction and block existing links
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: true, blockExisting: true);

        // Act — authenticated user accesses the link
        await _filesClient.Authenticate(Owner);
        var result = (await _sharingApi.GetExternalShareDataAsync(
            token, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert — authenticated users bypass the global block
        result.Status.Should().Be(ExternalShareStatus.Ok);
    }

    /// <remarks>
    /// Archiving a room does not take its links out of the portal restriction: both checks of a link apply it, the resolution of the link and the read of the content on its token.
    /// </remarks>
    [Fact]
    public async Task AccessExistingLinksOfArchivedRoom_WhenBlockEnabled_AsAnonymous_AreDenied()
    {
        // Arrange — the links open while sharing is allowed, also with the room archived
        var (room, file, roomToken, fileToken) = await CreateArchivedRoomWithLinksAsync();
        await _filesClient.Authenticate(null);
        (await StatusOfAsync(roomToken)).Should().Be(ExternalShareStatus.Ok);
        (await StatusOfAsync(fileToken)).Should().Be(ExternalShareStatus.Ok);
        (await ReadRoomAsync(roomToken, room.Id)).Should().Be(HttpStatusCode.OK);
        (await ReadFileAsync(fileToken, file.Id)).Should().Be(HttpStatusCode.OK);

        // Act
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: false, applyToRooms: true, blockExisting: true);
        await _filesClient.Authenticate(null);

        // Assert
        (await StatusOfAsync(roomToken)).Should().Be(ExternalShareStatus.ExternalAccessDenied);
        (await StatusOfAsync(fileToken)).Should().Be(ExternalShareStatus.ExternalAccessDenied);
        (await ReadRoomAsync(roomToken, room.Id)).Should().Be(HttpStatusCode.Forbidden);
        (await ReadFileAsync(fileToken, file.Id)).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AccessExistingLinksOfArchivedRoom_WhenBlockEnabled_AsSignedInNonMember_ReturnsOk()
    {
        // Arrange
        var (room, _, roomToken, fileToken) = await CreateArchivedRoomWithLinksAsync();
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: false, applyToRooms: true, blockExisting: true);
        var member = await InviteContact(EmployeeType.User);

        // Act
        await _filesClient.Authenticate(member);

        // Assert — a signed-in account is not external, as for a link of an active room
        (await StatusOfAsync(roomToken)).Should().Be(ExternalShareStatus.Ok);
        (await StatusOfAsync(fileToken)).Should().Be(ExternalShareStatus.Ok);
        (await ReadRoomAsync(roomToken, room.Id)).Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public async Task AccessExistingLinkOfArchivedRoom_WhenRestrictionDoesNotReachIt_AsAnonymous_ReturnsOk(bool applyToDocuments, bool applyToRooms, bool blockExisting)
    {
        // Arrange
        var (_, _, roomToken, _) = await CreateArchivedRoomWithLinksAsync();

        // Act — the restriction covers My Documents only, or leaves the existing links alone
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: applyToDocuments, applyToRooms: applyToRooms, blockExisting: blockExisting);
        await _filesClient.Authenticate(null);

        // Assert
        (await StatusOfAsync(roomToken)).Should().Be(ExternalShareStatus.Ok);
    }

    private async Task<(FolderDto Room, FileDto File, string RoomToken, string FileToken)> CreateArchivedRoomWithLinksAsync()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreatePublicRoom("Autotest Archived Restricted Room");
        var file = await CreateFile("Autotest Archived Restricted File.docx", room.Id);
        var roomToken = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        var fileToken = (await _filesApi.SetFileExternalLinkAsync(
            file.Id, new FileLinkRequest(Guid.NewGuid(), FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink.RequestToken;
        await ArchiveRoom(room.Id);

        return (room, file, roomToken, fileToken);
    }

    private async Task<ExternalShareStatus> StatusOfAsync(string token)
    {
        return (await _sharingApi.GetExternalShareDataAsync(token, cancellationToken: TestContext.Current.CancellationToken)).Response.Status;
    }

    private Task<HttpStatusCode> ReadRoomAsync(string token, int roomId)
    {
        return StatusCodeWithTokenAsync(token, async () => (await _foldersApi.GetFolderByFolderIdWithHttpInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    private Task<HttpStatusCode> ReadFileAsync(string token, int fileId)
    {
        return StatusCodeWithTokenAsync(token, async () => (await _filesApi.GetFileInfoWithHttpInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    private async Task<HttpStatusCode> StatusCodeWithTokenAsync(string token, Func<Task<HttpStatusCode>> call)
    {
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, token);

        try
        {
            return await call();
        }
        catch (ApiException exception)
        {
            return (HttpStatusCode)exception.ErrorCode;
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "82051")]
    public async Task CreatePublicRoom_WhenRestrictedForRooms_ReturnsForbiddenAndCreatesNothing()
    {
        // Arrange — restrict external sharing for Rooms
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: false, applyToRooms: true);

        await _filesClient.Authenticate(Owner);

        // Act — a public room always carries a public primary link, so creation must be rejected
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await CreatePublicRoom("restricted-public-room"));

        // Assert — the room must not be persisted before the restriction is enforced
        var rooms = (await _roomsApi.GetRoomsFolderAsync(
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        exception.ErrorCode.Should().Be(403);
        rooms.Folders.Should().NotContain(f => f.Title == "restricted-public-room");
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "82051")]
    public async Task CreatePublicRoom_WhenRestrictedForDocumentsOnly_Succeeds()
    {
        // Arrange — restrict only My Documents, leave Rooms unrestricted
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: true, applyToRooms: false);

        await _filesClient.Authenticate(Owner);

        // Act — the restriction is out of scope for Rooms, so creation must go through
        var room = await CreatePublicRoom("allowed-public-room");

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert
        room.Should().NotBeNull();
        room.RoomType.Should().Be(RoomType.PublicRoom);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "82051")]
    public async Task CreateCustomRoom_WhenRestrictedForRooms_Succeeds()
    {
        // Arrange — restrict external sharing for Rooms
        await SetExternalSharingAsync(externalShare: false, applyToDocuments: false, applyToRooms: true);

        await _filesClient.Authenticate(Owner);

        // Act — only public rooms are blocked; other room types stay creatable
        var room = await CreateCustomRoom("restricted-custom-room");

        // Reset external sharing changes
        await SetExternalSharingAsync(externalShare: true);

        // Assert
        room.Should().NotBeNull();
        room.RoomType.Should().Be(RoomType.CustomRoom);
    }
}
