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

namespace ASC.Files.Tests.Tests._07_Settings.Quota;

/// <summary>
/// <c>PUT /api/2.0/files/rooms/roomquota</c>: the scenarios not already covered by
/// <see cref="QuotaTests"/> (which owns the exhaustion/lifecycle coverage) - the
/// <c>isCustomQuota</c> flag, empty and zero payloads, archived rooms, the feature toggle and
/// every room type the endpoint accepts a quota for.
/// </summary>
[Trait("Category", "Settings")]
[Trait("Feature", "Quota")]
public class RoomQuotaChangeTests(
    AspireAppFixture fixture)
    : QuotaTestBase(fixture)
{
    [Fact]
    public async Task UpdateRoomsQuota_SingleRoom_SetsCustomQuotaFlag()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();

        var room = await CreateCustomRoom("Autotest Quota Room " + Guid.NewGuid().ToString()[..8]);

        var result = (await _quotaApi.UpdateRoomsQuotaAsync(
            new UpdateRoomsQuotaRequestDto([new(room.Id)], QuotaMinimalBytes),
            TestContext.Current.CancellationToken)).Response;

        result.Should().ContainSingle();
        result[0].Id.Should().Be(room.Id);
        result[0].QuotaLimit.Should().Be(QuotaMinimalBytes);
        result[0].IsCustomQuota.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateRoomsQuota_EmptyRoomIds_ReturnsEmptyArray()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();

        var result = (await _quotaApi.UpdateRoomsQuotaAsync(
            new UpdateRoomsQuotaRequestDto([], QuotaMinimalBytes),
            TestContext.Current.CancellationToken)).Response;

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateRoomsQuota_ArchivedRoom_ReturnsForbidden()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();

        var room = await CreateCustomRoom("Autotest Archived Quota Room " + Guid.NewGuid().ToString()[..8]);

        await _roomsApi.ArchiveRoomAsync(room.Id, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _quotaApi.UpdateRoomsQuotaAsync(
                new UpdateRoomsQuotaRequestDto([new(room.Id)], QuotaMinimalBytes),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
    }

    /// <summary>
    /// BUG 82293: the API answered 200 and applied the quota even though the room-quota feature was
    /// never enabled for this portal. Fixed by making <c>FolderQuotaChangeAsync</c> refuse when
    /// <c>TenantRoomQuotaSettings.EnableQuota</c> is off.
    /// </summary>
    [Trait("Bug", "82293")]
    [Fact]
    public async Task UpdateRoomsQuota_FeatureDisabled_ReturnsForbidden()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);

        var room = await CreateCustomRoom("Autotest Quota Feature Disabled Room " + Guid.NewGuid().ToString()[..8]);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _quotaApi.UpdateRoomsQuotaAsync(
                new UpdateRoomsQuotaRequestDto([new(room.Id)], QuotaMinimalBytes),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
    }

    public enum NotARoomTarget
    {
        FolderInMyDocuments,
        FolderInsideRoom,
        MyDocumentsRoot
    }

    /// <summary>
    /// While the user quota is off, the room-quota endpoint takes no folder that is not a room for one, whether the
    /// folder lies in My documents, inside a room, or is the My documents root itself. It answers 403 today, which
    /// comes from the user quota being off (see the test below, bug 86342); skipping the id is as good an answer.
    /// </summary>
    [Theory]
    [InlineData(NotARoomTarget.FolderInMyDocuments)]
    [InlineData(NotARoomTarget.FolderInsideRoom)]
    [InlineData(NotARoomTarget.MyDocumentsRoot)]
    public async Task UpdateRoomsQuota_FolderThatIsNotRoom_IsSkippedOrRefused(NotARoomTarget target)
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();

        var suffix = Guid.NewGuid().ToString()[..8];
        int folderId;
        switch (target)
        {
            case NotARoomTarget.FolderInMyDocuments:
                folderId = (await CreateFolderInMy("Autotest Quota Plain Folder " + suffix, Owner)).Id;
                break;
            case NotARoomTarget.FolderInsideRoom:
                var room = await CreateCustomRoom("Autotest Quota Folder Parent Room " + suffix);
                folderId = (await CreateFolder("Autotest Quota Room Subfolder " + suffix, room.Id)).Id;
                break;
            default:
                folderId = await GetUserFolderIdAsync(Owner);
                break;
        }

        List<FolderDto>? listed = null;
        int? refused = null;

        try
        {
            listed = (await _quotaApi.UpdateRoomsQuotaAsync(
                new UpdateRoomsQuotaRequestDto([new(folderId)], QuotaMinimalBytes),
                TestContext.Current.CancellationToken)).Response;
        }
        catch (ApiException exception)
        {
            refused = exception.ErrorCode;
        }

        AssertSkippedOrRefused(folderId, listed, refused);
    }

    /// <summary>
    /// The 403 of the test above comes from the user quota being off, not from a check that the id is a room.
    /// With the user quota on, the call for a folder of My documents answers 200 and returns the folder, stores
    /// no quota and leaves the audit event of a room quota with the folder's name; the reset call does the same.
    /// The id of a folder is to be skipped as an unknown room or refused, with no audit event either way.
    /// </summary>
    [Trait("Category", "Bug")]
    [Trait("Bug", "86342")]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateRoomsQuota_FolderThatIsNotRoomWithUserQuotaOn_IsSkippedOrRefusedWithoutAudit(bool reset)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();
        await EnableUserQuota(DefaultQuotaRoomBytes);

        var suffix = Guid.NewGuid().ToString()[..8];
        var folderTitle = "Autotest Quota Plain Folder " + suffix;
        var folderId = (await CreateFolderInMy(folderTitle, Owner)).Id;
        var markerRoom = await CreateCustomRoom("Autotest Quota Marker Room " + suffix);

        // Act
        List<FolderDto>? listed = null;
        int? refused = null;

        try
        {
            listed = reset
                ? (await _quotaApi.ResetRoomQuotaAsync(new UpdateRoomsRoomIdsRequestDto([new(folderId)]), TestContext.Current.CancellationToken)).Response
                : (await _quotaApi.UpdateRoomsQuotaAsync(new UpdateRoomsQuotaRequestDto([new(folderId)], QuotaMinimalBytes), TestContext.Current.CancellationToken)).Response;
        }
        catch (ApiException exception)
        {
            refused = exception.ErrorCode;
        }

        // the room quota of a real room as the marker, once for each writer of the audit
        await WriteAuditMarkersAsync(
            () => _quotaApi.UpdateRoomsQuotaAsync(new UpdateRoomsQuotaRequestDto([new(markerRoom.Id)], QuotaMinimalBytes), TestContext.Current.CancellationToken),
            e => IsRoomQuotaEventOf(e, markerRoom.Title));
        var events = await ReadAuditAsync();

        // Assert: refused or skipped as an unknown room, and no audit event either way
        using (new AssertionScope())
        {
            AssertSkippedOrRefused(folderId, listed, refused);
            events.Should().NotContain(e => IsRoomQuotaEventOf(e, folderTitle), "the folder is not a room");
        }
    }

    /// <summary>
    /// Enables the portal's default user quota. <c>POST settings/userquotasettings</c> is hidden from the SDK
    /// (<c>IgnoreApi</c>), so it goes over raw HTTP.
    /// </summary>
    private async Task EnableUserQuota(long defaultQuota)
    {
        var json = JsonSerializer.Serialize(new { enableQuota = true, defaultQuota });
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _webApiClient.PostAsync("api/2.0/settings/userquotasettings", content, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
    }

    [Theory]
    [InlineData(RoomType.PublicRoom)]
    [InlineData(RoomType.FillingFormsRoom)]
    [InlineData(RoomType.VirtualDataRoom)]
    public async Task UpdateRoomsQuota_RoomTypeVariants_SetsQuota(RoomType roomType)
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();

        var room = await CreateRoomOfType(roomType, "Autotest Quota Room Type " + Guid.NewGuid().ToString()[..8]);

        var result = (await _quotaApi.UpdateRoomsQuotaAsync(
            new UpdateRoomsQuotaRequestDto([new(room.Id)], QuotaMinimalBytes),
            TestContext.Current.CancellationToken)).Response;

        result.Should().ContainSingle();
        result[0].QuotaLimit.Should().Be(QuotaMinimalBytes);
        result[0].IsCustomQuota.Should().BeTrue();
    }

    /// <summary>
    /// Changing the quota rebuilt the room settings from the folder object, which did not carry the form
    /// settings, so setting, disabling or resetting the quota of a form filling room switched off
    /// <c>sendFormToExternalDB</c> and <c>saveFormAsXLSX</c>. Fixed by changing only the quota.
    /// </summary>
    [Theory]
    [InlineData((long)QuotaMinimalBytes)]
    [InlineData(-1L)]
    [InlineData(-2L)]
    public async Task UpdateRoomsQuota_FillingFormsRoom_KeepsFormSettings(long quota)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();

        var room = await CreateFillingFormsRoom("Autotest Quota Form Settings " + Guid.NewGuid().ToString()[..8]);

        if (quota == -2L)
        {
            // a new room already follows the default quota, so the reset would change nothing without a custom one
            await _quotaApi.UpdateRoomsQuotaAsync(
                new UpdateRoomsQuotaRequestDto([new(room.Id)], QuotaMinimalBytes),
                TestContext.Current.CancellationToken);
        }

        await _roomsApi.UpdateRoomAsync(
            room.Id,
            new UpdateRoomRequest(sendFormToExternalDB: true, saveFormAsXLSX: true),
            TestContext.Current.CancellationToken);

        // Act
        if (quota == -2L)
        {
            await _quotaApi.ResetRoomQuotaAsync(
                new UpdateRoomsRoomIdsRequestDto([new(room.Id)]),
                TestContext.Current.CancellationToken);
        }
        else
        {
            await _quotaApi.UpdateRoomsQuotaAsync(
                new UpdateRoomsQuotaRequestDto([new(room.Id)], quota),
                TestContext.Current.CancellationToken);
        }

        // Assert
        var info = (await _roomsApi.GetRoomInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response;
        info.SendFormToExternalDB.Should().BeTrue();
        info.SaveFormAsXLSX.Should().BeTrue();
    }

    /// <summary>A room quota above the portal's total storage is refused with 400, as it is for a user.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86106")]
    public async Task UpdateRoomsQuota_AboveTheTotalStorage_Returns400()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        await EnableRoomQuota();

        var room = await CreateCustomRoom("Autotest Quota Above Total Room " + Guid.NewGuid().ToString()[..8]);
        var total = (await _portalQuotaApi.GetPortalQuotaAsync(TestContext.Current.CancellationToken)).Response.MaxTotalSize;

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _quotaApi.UpdateRoomsQuotaAsync(
                new UpdateRoomsQuotaRequestDto([new(room.Id)], total + QuotaMinimalBytes),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("The entered value is greater than the total storage");
    }

    private static void AssertSkippedOrRefused(int folderId, List<FolderDto>? listed, int? refused)
    {
        if (refused is not null)
        {
            refused.Should().BeOneOf([400, 403], "a refusal is about the id");
        }
        else
        {
            (listed ?? []).Should().NotContain(folder => folder.Id == folderId, "a skipped id is not returned");
        }
    }

    private static bool IsRoomQuotaEventOf(AuditEventDto e, string title) =>
        e.ActionId is MessageAction.CustomQuotaPerRoomChanged or MessageAction.CustomQuotaPerRoomDisabled or MessageAction.CustomQuotaPerRoomDefault &&
        ((e.Action ?? "").Contains(title, StringComparison.Ordinal) || (e.Target ?? []).Any(t => t.Contains(title, StringComparison.Ordinal)));
}
