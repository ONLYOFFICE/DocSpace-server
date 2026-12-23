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

namespace ASC.Web.Studio.Core;

[Scope]
public class EncryptionLoginProvider(
    ILogger<EncryptionLoginProvider> logger,
    AuthContext authContext,
    TenantManager tenantManager,
    InstanceCrypto instanceCrypto,
    AccountLinker accountLinker,
    IFusionCacheProvider cacheProvider)
{
    /// <summary>A set that cannot be decrypted stays so until its owner stores another: one entry in the log per interval.</summary>
    private static readonly TimeSpan _failureLogInterval = TimeSpan.FromHours(1);

    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    /// <summary>
    /// The maximum length of the serialized profile, bound by the MySQL TEXT column it is stored in
    /// (<c>account_links.profile</c>). MySQL truncates a longer value instead of failing, which
    /// leaves an undecryptable blob behind and silently destroys the keys the user already had.
    /// </summary>
    private const int MaxProfileLength = 65535;

    public async Task SetKeysAsync(Guid userId, string keys)
    {
        if (string.IsNullOrEmpty(keys))
        {
            return;
        }

        var loginProfile = new LoginProfile
        {
            Id = userId.ToString(),
            Provider = ProviderConstants.Encryption,
            Name = await instanceCrypto.EncryptAsync(keys)
        };

        if (Encoding.UTF8.GetByteCount(loginProfile.ToString()) > MaxProfileLength)
        {
            throw new ArgumentException("The encryption keys are too large to be stored");
        }

        await accountLinker.RemoveProviderAsync(userId, ProviderConstants.Encryption);
        await accountLinker.AddLinkAsync(userId, loginProfile);
    }

    /// <summary>
    /// Deletes the whole key pair of an account, for the server's own cleanup (a user made a guest). The owner deletes a
    /// key of their own through the privacy room routes.
    /// </summary>
    public async Task DeleteAllKeysAsync(Guid userId)
    {
        await accountLinker.RemoveProviderAsync(userId, ProviderConstants.Encryption);
    }

    public async Task<string> GetKeysAsync()
    {
        return await GetKeysAsync(authContext.CurrentAccount.ID);
    }

    public async Task<string> GetKeysAsync(Guid userId)
    {
        var profile = (await accountLinker.GetLinkedProfilesAsync(userId.ToString(), ProviderConstants.Encryption)).FirstOrDefault();

        return profile == null ? null : await DecryptAsync(userId, profile);
    }

    /// <summary>
    /// The key sets of the users that have one, in one read: null for a set that cannot be decrypted, which is no empty
    /// set. A user without a set is not in the answer.
    /// </summary>
    public async Task<Dictionary<Guid, string>> GetKeysAsync(IReadOnlyCollection<Guid> userIds)
    {
        var result = new Dictionary<Guid, string>();
        foreach (var (userId, profile) in await accountLinker.GetLinkedProfilesAsync(userIds, ProviderConstants.Encryption))
        {
            result[userId] = await DecryptAsync(userId, profile);
        }

        return result;
    }

    private async Task<string> DecryptAsync(Guid userId, LoginProfile profile)
    {
        try
        {
            return await instanceCrypto.DecryptAsync(profile.Name);
        }
        catch (Exception ex)
        {
            // The mark lives in this process: each process logs the failure once per interval.
            var markKey = GetDecryptFailureCacheKey(tenantManager.GetCurrentTenantId(), userId);
            if (!(await _cache.TryGetAsync<bool>(markKey)).HasValue)
            {
                logger.ErrorDecrypt(ProviderConstants.Encryption, userId, ex);
                await _cache.SetAsync(markKey, true, _failureLogInterval);
            }

            return null;
        }
    }

    private static string GetDecryptFailureCacheKey(int tenantId, Guid userId) => $"encryption_keys_failure_{tenantId}_{userId}";

    public async Task ThrowIfKeysAreNotSetAsync(Guid userId)
    {
        if (!await HasKeysAsync(userId))
        {
            throw new EncryptionKeyNotSetException();
        }
    }

    public async Task<bool> HasKeysAsync(Guid userId)
    {
        // Deleting the last key leaves an empty list behind, which opens nothing either.
        var keys = await GetKeysAsync(userId);
        return keys != null && keys.Trim() != "[]";
    }
}

internal static partial class EncryptionLoginProviderLogger
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Can not decrypt {provider} keys for {userId}")]
    public static partial void ErrorDecrypt(this ILogger<EncryptionLoginProvider> logger, string provider, Guid userId, Exception exception);
}
