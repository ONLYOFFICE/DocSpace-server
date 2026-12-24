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

namespace ASC.Web.Core;

[Scope]
public class BruteForceLoginManager(
    IHttpContextAccessor httpContextAccessor,
    SettingsManager settingsManager,
    UserManager userManager,
    TenantManager tenantManager,
    IFusionCache hybridCache,
    SetupInfo setupInfo,
    Recaptcha recaptcha,
    IDistributedLockProvider distributedLockProvider)
{
    public async Task<(bool Result, bool ShowRecaptcha)> IncrementAsync(string key, string requestIp, bool throwException, string exceptionMessage = null)
    {
        var blockCacheKey = GetBlockCacheKey(key, requestIp);

        if (await GetFromCache<string>(blockCacheKey) != null)
        {
            if (throwException)
            {
                throw new BruteForceCredentialException(exceptionMessage);
            }

            return (false, true);
        }

        await using (await distributedLockProvider.TryAcquireFairLockAsync(GetLockKey(requestIp, key)))
        {
            if (await GetFromCache<string>(blockCacheKey) != null)
            {
                throw new BruteForceCredentialException(exceptionMessage);
            }

            var historyCacheKey = GetHistoryCacheKey(key, requestIp);
            var settings = new LoginSettingsWrapper(await settingsManager.LoadAsync<LoginSettings>());
            var history = await GetFromCache<List<DateTime>>(historyCacheKey) ?? [];

            var now = DateTime.UtcNow;
            var checkTime = now.Subtract(settings.CheckPeriod);

            history = history.Where(item => item > checkTime).ToList();
            history.Add(now);

            var showRecaptcha = history.Count > settings.AttemptCount - 1;

            if (history.Count > settings.AttemptCount)
            {
                await SetToCache(blockCacheKey, "block", settings.BlockTime);
                await hybridCache.RemoveSharedAsync(historyCacheKey);

                if (throwException)
                {
                    throw new BruteForceCredentialException(exceptionMessage);
                }

                return (false, showRecaptcha);
            }

            await SetToCache(historyCacheKey, history, settings.CheckPeriod);

            return (true, showRecaptcha);
        }
    }

    public async Task DecrementAsync(string key, string requestIp)
    {
        await using (await distributedLockProvider.TryAcquireFairLockAsync(GetLockKey(requestIp, key)))
        {
            var settings = new LoginSettingsWrapper(await settingsManager.LoadAsync<LoginSettings>());
            var historyCacheKey = GetHistoryCacheKey(key, requestIp);
            var history = await GetFromCache<List<DateTime>>(historyCacheKey) ?? [];

            if (history.Count > 0)
            {
                history.RemoveAt(history.Count - 1);
            }

            await SetToCache(historyCacheKey, history, settings.CheckPeriod);
        }
    }

    /// <summary>
    /// Counts an attempt of <paramref name="login"/> and refuses it when the attempts are blocked or <paramref name="user"/>
    /// is nobody. The attempts are counted per login and address, or with <paramref name="anyAddress"/> per login alone and
    /// with limits not weaker than the default ones.
    /// </summary>
    public async Task<UserInfo> AttemptAsync(string login, RecaptchaType recaptchaType, string recaptchaResponse, UserInfo user, bool anyAddress = false)
    {
        var requestIp = MessageSettings.GetIP(httpContextAccessor.HttpContext?.Request);
        var secretEmail = SetupInfo.IsSecretEmail(login);

        var recaptchaPassed = secretEmail || await CheckRecaptchaAsync(recaptchaType, recaptchaResponse, requestIp);

        var (blockCacheKey, historyCacheKey, lockKey) = GetCounterKeys(tenantManager.GetCurrentTenantId(), login, requestIp, anyAddress);

        if (!recaptchaPassed && await GetFromCache<string>(blockCacheKey) != null)
        {
            throw new BruteForceCredentialException();
        }

        await using (await distributedLockProvider.TryAcquireFairLockAsync(lockKey))
        {
            if (!recaptchaPassed && await GetFromCache<string>(blockCacheKey) != null)
            {
                throw new BruteForceCredentialException();
            }

            var now = DateTime.UtcNow;
            LoginSettingsWrapper settings = null;
            List<DateTime> history = null;

            if (!recaptchaPassed)
            {
                var stored = await settingsManager.LoadAsync<LoginSettings>();
                settings = new LoginSettingsWrapper(anyAddress ? stored.NotWeakerThanDefault() : stored);
                var checkTime = now.Subtract(settings.CheckPeriod);

                history = await GetFromCache<List<DateTime>>(historyCacheKey) ?? [];
                history = history.Where(item => item > checkTime).ToList();
                history.Add(now);

                if (history.Count > settings.AttemptCount)
                {
                    await SetToCache(blockCacheKey, "block", settings.BlockTime);
                    await hybridCache.RemoveSharedAsync(historyCacheKey);
                    throw new BruteForceCredentialException();
                }

                await SetToCache(historyCacheKey, history, settings.CheckPeriod);
            }

            if (user == null || !userManager.UserExists(user))
            {
                throw new AuthenticationException(Resource.UserAuthenticationFailed);
            }

            if (recaptchaPassed)
            {
                return user;
            }

            history.RemoveAt(history.Count - 1);

            await SetToCache(historyCacheKey, history, settings.CheckPeriod);
        }

        return user;
    }

    public async Task<bool> CheckRecaptchaAsync(RecaptchaType recaptchaType, string recaptchaResponse, string requestIp)
    {
        var recaptchaPassed = false;

        var validate = !string.IsNullOrEmpty(recaptchaResponse);

        validate = recaptchaType is RecaptchaType.hCaptcha
            ? validate && !string.IsNullOrEmpty(setupInfo.HcaptchaPublicKey) && !string.IsNullOrEmpty(setupInfo.HcaptchaPrivateKey)
            : validate && !string.IsNullOrEmpty(setupInfo.RecaptchaPublicKey) && !string.IsNullOrEmpty(setupInfo.RecaptchaPrivateKey);

        if (validate)
        {
            recaptchaPassed = await recaptcha.ValidateRecaptchaAsync(recaptchaType, recaptchaResponse, requestIp);

            if (!recaptchaPassed)
            {
                throw new RecaptchaException(Resource.RecaptchaInvalid);
            }
        }

        return recaptchaPassed;
    }

    private async Task<T> GetFromCache<T>(string key)
    {
        return (await hybridCache.TryGetSharedAsync<T>(key)).GetValueOrDefault();
    }

    private async Task SetToCache<T>(string key, T value, TimeSpan expirationPeriod)
    {
        await hybridCache.SetSharedAsync(key, value, expirationPeriod);
    }

    /// <summary>
    /// The cache keys of the counter of an attempt and its lock. The counter of a login alone is one per portal and has
    /// prefixes of its own, so it shares no key with the counter of a login and an address, whatever the address is.
    /// </summary>
    internal static (string Block, string History, string Lock) GetCounterKeys(int tenantId, string login, string requestIp, bool anyAddress) => anyAddress
        ? ($"accountblock/{tenantId}/{login.ToLowerInvariant()}", $"accountsec/{tenantId}/{login.ToLowerInvariant()}", $"account_attempts_{tenantId}_{login}")
        : (GetBlockCacheKey(login, requestIp), GetHistoryCacheKey(login, requestIp), GetLockKey(requestIp, login));

    private static string GetBlockCacheKey(string login, string requestIp) => $"loginblock/{login.ToLowerInvariant()}/{requestIp}";

    private static string GetHistoryCacheKey(string login, string requestIp) => $"loginsec/{login.ToLowerInvariant()}/{requestIp}";

    private static string GetLockKey(string ip, string key) => $"brut_force_{ip}_{key}";
}
