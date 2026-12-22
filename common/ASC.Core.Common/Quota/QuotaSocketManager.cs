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

namespace ASC.Core.Common.Quota;
public class QuotaSocketManager(
    TenantManager tenantManager,
    ChannelWriter<SocketData> channelWriter)
    : SocketServiceClient(tenantManager, channelWriter)
{
    protected override string Hub => "files";

    public async Task ChangeQuotaUsedValueAsync<T>(string featureId, T value)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-quota-used-value", new { room, featureId, value });
    }

    public async Task ChangeCustomQuotaUsedValueAsync(int tenantId, string customQuotaFeature, bool enableQuota, long usedSpace, long quotaLimit, List<Guid> userIds)
    {
        var room = $"{tenantId}-QUOTA";

        await MakeRequest("change-user-quota-used-value", new { room, customQuotaFeature, enableQuota, usedSpace, quotaLimit, userIds });
    }

    public async Task ChangeQuotaFeatureValueAsync<T>(string featureId, T value)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-quota-feature-value", new { room, featureId, value });
    }

    /// <summary>
    /// Sends a quota value of a portal whose tariff was just written. The portal is passed explicitly: a background job
    /// that writes the tariff has no current tenant.
    /// </summary>
    /// <param name="tenantId">The portal whose clients are told.</param>
    /// <param name="featureId">The name of the quota feature.</param>
    /// <param name="value">Its new value.</param>
    public async Task ChangeQuotaFeatureValueAsync<T>(int tenantId, string featureId, T value)
    {
        await MakeRequest("change-quota-feature-value", new { room = GetQuotaRoom(tenantId), featureId, value });
    }

    public async Task ChangeInvitationLimitValue(int value)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-invitation-limit-value", new { room, value });
    }

    public async Task ChangeWebPlugin(string webPluginName, bool enabled)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-web-plugin", new { room, webPluginName, enabled });
    }

    public async Task ChangePersonalWebPluginAsync(Guid userId, string webPluginName, bool enabled)
    {
        var room = $"{_tenantManager.GetCurrentTenantId()}-private-{userId}";

        await MakeRequest("change-personal-web-plugin", new { room, webPluginName, enabled });
    }

    public async Task ChangeMembersWebPluginAsync(Guid userId, string webPluginName, bool enabled)
    {
        var room = $"{_tenantManager.GetCurrentTenantId()}-members-webplugins";

        await MakeRequest("change-members-web-plugin", new { room, userId, webPluginName, enabled });
    }

    /// <summary>
    /// Tells the clients of a portal that its tariff changed (its end, its quotas), so they read it again. The event
    /// carries no data. The tenant is passed explicitly, because a background job that writes the tariff has none.
    /// </summary>
    /// <param name="tenantId">The portal whose clients are told.</param>
    public async Task ChangeTariffAsync(int tenantId)
    {
        await MakeRequest("change-tariff", new { room = GetQuotaRoom(tenantId) });
    }

    // virtual so that a unit test of the wallet top-up can record the event
    public virtual async Task TopUpWallet(bool auto)
    {
        var room = GetQuotaRoom();

        await MakeRequest("top-up-wallet", new { room, auto });
    }

    public async Task WalletLowBalanceAsync()
    {
        var room = GetQuotaRoom();

        await MakeRequest("wallet-low-balance", new { room });
    }

    public async Task LogoutSession(Guid userId, int loginEventId = 0, string redirectUrl = null)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await MakeRequest("logout-session", new { room = $"{tenantId}-{userId}", loginEventId, redirectUrl });
    }

    /// <summary>
    /// The user changed how documents open in a mobile browser (<c>PUT api/2.0/files/deepLinkHandlingMode</c>). The
    /// setting is the user's own, so the event goes to all of that user's connections, the calling tab included, in
    /// the private room <c>{tenantId}-private-{userId}</c> that the socket hub alone puts a connection into. The
    /// event carries no mode: a client re-reads <c>GET api/2.0/files/settings</c>, so two changes whose events arrive
    /// out of order still leave it on the stored mode.
    /// </summary>
    public async Task ChangeDeepLinkHandlingModeAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await MakeRequest("change-deep-link-handling-mode", new { tenantId, userId });
    }

    public async Task ChangeAiConfigAsync()
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-ai-config", new { room });
    }

    public async Task ChangeAiAccessSettingsAsync(bool enabled)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-ai-access-settings", new { room, enabled });
    }

    /// <summary>
    /// Tells the clients of the portal that external links of items in private rooms were switched on or off.
    /// </summary>
    public async Task ChangePrivateRoomLinksSettingsAsync(bool enabled)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-private-room-links-settings", new { room, enabled });
    }

    /// <summary>
    /// Tells the clients of the portal that its recovery key was created or changed its state. The payload carries ids
    /// only: a client reads the key itself from the file settings.
    /// </summary>
    public async Task ChangeRecoveryKeyAsync(Guid id, string state)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-recovery-key", new { room, id, state });
    }

    /// <summary>
    /// The user stored their pin record of the recovery key (<c>PUT api/2.0/privacyroom/recoveryKey/pin</c>). The record
    /// is the user's own, so the event goes to all of that user's connections in the private room
    /// <c>{tenantId}-private-{userId}</c>. It carries no value: a client re-reads <c>GET api/2.0/privacyroom/recoveryKey/pin</c>.
    /// </summary>
    public async Task ChangeRecoveryKeyPinAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await MakeRequest("change-recovery-key-pin", new { tenantId, userId });
    }

    /// <summary>
    /// The stored list of recovery administrators changed: by <c>PUT api/2.0/privacyroom/recoveryKey/admins</c>, by a
    /// read of the list that takes out ids that are no recovery administrators now, and when a listed account is
    /// demoted, disabled or deleted. The event goes to all connections of each named user in their private room
    /// <c>{tenantId}-private-{userId}</c>. It carries no value: a client re-reads the list or the file settings.
    /// </summary>
    public async Task ChangeRecoveryKeyAdminsAsync(IEnumerable<Guid> userIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await MakeRequest("change-recovery-key-admins", new { tenantId, userIds });
    }

    /// <summary>
    /// Wraps for the recovery key were stored or deleted, so the coverage summary and the rooms of the key read
    /// otherwise. The event goes to all connections of each named user, the portal owner and the recovery
    /// administrators, in their private room <c>{tenantId}-private-{userId}</c>. It carries no value: a client re-reads
    /// <c>GET api/2.0/privacyroom/recoveryKey/coverage</c> or <c>GET api/2.0/privacyroom/recoveryKey/rooms</c>.
    /// </summary>
    public async Task ChangeRecoveryKeyCoverageAsync(IEnumerable<Guid> userIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await MakeRequest("change-recovery-key-coverage", new { tenantId, userIds });
    }

    public async Task ChangeExternalSharingSettingsAsync(
        bool externalShare,
        bool defaultShareLinkInternal,
        bool externalShareApplyToDocuments,
        bool externalShareApplyToRooms,
        bool blockExistingLinksOnRestrict)
    {
        var room = GetQuotaRoom();

        await MakeRequest("change-external-sharing-settings",
            new
            {
                room,
                externalShare,
                defaultShareLinkInternal,
                externalShareApplyToDocuments,
                externalShareApplyToRooms,
                blockExistingLinksOnRestrict
            });
    }

    /// <summary>
    /// Tells the clients that the spending limits of a wallet service changed, so they re-read them.
    /// </summary>
    /// <param name="serviceName">The wallet service whose limits changed.</param>
    /// <param name="id">The ID of the single limit that changed; null when the change covers many user limits.</param>
    /// <param name="userIds">
    /// The users to tell, each in their personal room <c>{tenantId}-{userId}</c>: those who may read the changed limit.
    /// Null when every user of the portal may - the limit for every user, or a change whose users are not known - and
    /// the event goes to the quota room.
    /// </param>
    public async Task ChangeServiceLimitsAsync(string serviceName, int? id = null, IEnumerable<Guid> userIds = null)
    {
        if (userIds == null)
        {
            await MakeRequest("change-service-limits", new { room = GetQuotaRoom(), serviceName, id });
            return;
        }

        // The socket hub appends each user ID to the room, so the tenant alone makes the personal room.
        var room = $"{_tenantManager.GetCurrentTenantId()}";

        foreach (var batch in userIds.Chunk(1000))
        {
            await MakeRequest("change-service-limits", new { room, serviceName, id, userIds = batch });
        }
    }

    public async Task EncryptionProgressAsync(int percentage, string error)
    {
        await MakeRequest("encryption-progress", new { room = "storage-encryption", percentage, error });
    }

    public async Task UserQuotaExceededAsync(Guid userId)
    {
        await QuotaExceededAsync(QuotaScope.User, userId);
    }

    public async Task RoomQuotaExceededAsync(int roomId)
    {
        await QuotaExceededAsync(QuotaScope.Room, roomId);
    }

    public async Task TenantQuotaExceededAsync()
    {
        await QuotaExceededAsync(QuotaScope.Tenant, _tenantManager.GetCurrentTenantId());
    }

    private async Task QuotaExceededAsync(QuotaScope scope, Guid entityId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var room = scope switch
        {
            QuotaScope.User => $"{tenantId}-user-{entityId}-quota",
            _ => throw new ArgumentException("Invalid scope for Guid entityId", nameof(scope))
        };

        await MakeRequest(
            "quota_exceeded",
            new
            {
                room,
                scope = scope.ToString().ToLower(),
                id = entityId
            });
    }

    private async Task QuotaExceededAsync(QuotaScope scope, int entityId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        var room = scope switch
        {
            QuotaScope.Room => $"{tenantId}-room-{entityId}-quota",
            QuotaScope.Tenant => $"{tenantId}-tenant-quota",
            _ => throw new ArgumentException("Invalid scope for int entityId", nameof(scope))
        };

        await MakeRequest(
            "quota_exceeded",
            new
            {
                room,
                scope = scope.ToString().ToLower(),
                id = entityId
            });
    }
    private string GetQuotaRoom() => GetQuotaRoom(_tenantManager.GetCurrentTenantId());

    private static string GetQuotaRoom(int tenantId) => string.Create(CultureInfo.InvariantCulture, $"{tenantId}-quota");

    private enum QuotaScope
    {
        [Description("User")]
        User,

        [Description("Room")]
        Room,

        [Description("Tenant")]
        Tenant
    }
}
