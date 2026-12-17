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

using Microsoft.Extensions.Caching.Distributed;

namespace ASC.Web.Api.Core;

[Scope]
public class CspSettingsHelper(
    SettingsManager settingsManager,
    FilesLinkUtility filesLinkUtility,
    TenantManager tenantManager,
    CoreSettings coreSettings,
    GlobalStore globalStore,
    CoreBaseSettings coreBaseSettings,
    IFusionCache hybridCache,
    IDistributedCache distributedCache,
    IHttpContextAccessor httpContextAccessor,
    IConfiguration configuration,
    CspConfigSettings cspConfigSettings,
    AuthContext authContext,
    IDistributedLockProvider distributedLockProvider,
    ILogger<CspSettingsHelper> logger)
{
    public static readonly TimeSpan PersonalHeaderDuration = TimeSpan.FromDays(1);
    public static readonly TimeSpan PersonalGenerationDuration = PersonalHeaderDuration * 2;
    private static readonly TimeSpan _logMarkDuration = TimeSpan.FromHours(1);
    private const int MaxPersonalHostKeys = 64;
    private const string BlobScheme = "blob:";

    public async Task<bool> TakeLogTurnAsync(string condition, bool perMember = true)
    {
        try
        {
            var key = GetLogMarkCacheKey(tenantManager.GetCurrentTenantId(), perMember ? authContext.CurrentAccount.ID : Guid.Empty, condition);

            if ((await hybridCache.TryGetAsync<bool>(key)).HasValue)
            {
                return false;
            }

            await hybridCache.SetAsync(key, true, _logMarkDuration);
        }
        catch (Exception e)
        {
            logger.WarningLogMarkNotUsed(e);

            return true;
        }

        return true;
    }

    private static string GetLogMarkCacheKey(int tenantId, Guid userId, string condition)
    {
        return $"csp:log:{tenantId}:{userId}:{condition}";
    }

    public async Task<string> SaveAsync(IEnumerable<string> domains, bool updateInDb = true, bool forNewTenant = false, bool newPersonalGeneration = false)
    {
        var tenant = tenantManager.GetCurrentTenant();
        var headerKeys = await GetHeaderKeysAsync(tenant);

        var headerValue = await CreateHeaderAsync(domains);
        var privateLinkHeaderValue = await CreateHeaderAsync(domains, privateLink: true);
        if (IsTooLarge(headerValue))
        {
            throw new CspHeaderTooLargeException(cspConfigSettings.MaxSize);
        }

        if (!string.IsNullOrEmpty(headerValue))
        {
            await Parallel.ForEachAsync(headerKeys, async (headerKey, cs) => await hybridCache.SetAsync(headerKey, headerValue, token: cs));
        }
        else
        {
            await Parallel.ForEachAsync(headerKeys, async (headerKey, cs) => await hybridCache.RemoveAsync(headerKey, token: cs));
        }

        // Beside every key of the full value, under the same host: the proxy sends it on the page of a link of a private item.
        if (!string.IsNullOrEmpty(privateLinkHeaderValue))
        {
            await Parallel.ForEachAsync(headerKeys, async (headerKey, cs) => await hybridCache.SetAsync(GetPrivateLinkKey(headerKey), privateLinkHeaderValue, PrivateLinkValueDuration, token: cs));
        }
        else
        {
            await Parallel.ForEachAsync(headerKeys, async (headerKey, cs) => await hybridCache.RemoveAsync(GetPrivateLinkKey(headerKey), token: cs));
        }

        if (updateInDb)
        {
            if (forNewTenant)
            {
                // a freshly registered tenant has no CSP settings row yet, so the
                // load-modify-save roundtrips of ManageAsync can be skipped
                var settings = settingsManager.GetDefault<CspSettings>();
                settings.Domains = domains;

                await settingsManager.SaveForNewTenantAsync(settings, tenant.Id);
            }
            else
            {
                await settingsManager.ManageAsync<CspSettings>(current =>
                {
                    current.Domains = domains;
                });
            }
        }

        if (updateInDb || newPersonalGeneration)
        {
            try
            {
                await SetPersonalGenerationAsync(await GetGenerationHostKeysAsync(tenant, headerKeys));
            }
            catch (Exception e)
            {
                logger.WarningPersonalGenerationNotStarted(e);
            }
        }

        return headerValue;
    }

    public async Task DemandHeaderFitsAsync(IEnumerable<string> domains)
    {
        if (IsTooLarge(await CreateHeaderAsync(domains)))
        {
            throw new CspHeaderTooLargeException(cspConfigSettings.MaxSize);
        }
    }

    private bool IsTooLarge(string headerValue)
    {
        return !string.IsNullOrEmpty(headerValue) && Encoding.UTF8.GetByteCount(headerValue) > cspConfigSettings.MaxSize;
    }

    public async Task<string> CreatePersonalHeaderAsync(IEnumerable<string> domains, IEnumerable<string> personalDomains)
    {
        var headerValue = await CreateHeaderAsync(domains, personalDomains: personalDomains);

        return Encoding.UTF8.GetByteCount(headerValue) > cspConfigSettings.MaxSize ? null : headerValue;
    }

    public async Task<string> CreateSessionHeaderAsync(IEnumerable<string> personalDomains)
    {
        var settings = await LoadAsync();

        return await CreatePersonalHeaderAsync(settings.Domains, personalDomains) ?? throw new CspHeaderTooLargeException(cspConfigSettings.MaxSize);
    }

    public async Task<string> GetSessionKeyAsync()
    {
        var request = httpContextAccessor.HttpContext?.Request;

        if (request == null || !request.Cookies.TryGetValue(CookiesManager.AuthCookiesName, out var authKey) ||
            !CanCacheSessionHeader(request.Headers.Authorization, request.Headers.Cookie, authKey))
        {
            return null;
        }

        if (!await IsPortalHostAsync(tenantManager.GetCurrentTenant(), request.Host.Host))
        {
            return null;
        }

        var hostKey = GetKey(request.Host.Host.ToLowerInvariant());
        var generation = (await hybridCache.TryGetAsync<string>(GetPersonalGenerationKey(hostKey), InProxyLevel)).GetValueOrDefault();

        return GetSessionKey(hostKey, generation, authKey);
    }

    private async Task<bool> IsPortalHostAsync(Tenant tenant, string host)
    {
        var domain = tenant.GetTenantDomain(coreSettings);

        if (domain == Tenant.LocalHost && tenant.Alias == Tenant.LocalHost)
        {
            return !string.IsNullOrEmpty(host);
        }

        List<string> portalHosts = [domain, tenant.GetTenantDomain(coreSettings, false), tenant.MappedDomain];

        var baseDomain = coreBaseSettings.Standalone ? await coreSettings.GetSettingAsync("BaseDomain") : null;

        if (!string.IsNullOrEmpty(baseDomain) && (await tenantManager.GetTenantAsync(baseDomain))?.Id == tenant.Id)
        {
            portalHosts.Add(baseDomain);
        }

        return IsPortalHost(host, portalHosts);
    }

    public static bool IsPortalHost(string host, IEnumerable<string> portalHosts)
    {
        return !string.IsNullOrEmpty(host) && portalHosts.Any(portalHost => string.Equals(portalHost, host, StringComparison.OrdinalIgnoreCase));
    }

    public async Task SaveSessionHeaderAsync(string sessionKey, string headerValue)
    {
        if (sessionKey == null)
        {
            return;
        }

        if ((await hybridCache.TryGetAsync<string>(sessionKey, InProxyLevel)).GetValueOrDefault() == headerValue)
        {
            return;
        }

        await hybridCache.SetAsync(sessionKey, headerValue, options => InProxyLevel(options.SetDuration(PersonalHeaderDuration)));

        await RememberPersonalHostKeyAsync(tenantManager.GetCurrentTenantId(), GetHostKeyOfSession(sessionKey));
    }

    public static string GetHostKeyOfSession(string sessionKey)
    {
        return sessionKey[..sessionKey.IndexOf(":personal:", StringComparison.Ordinal)];
    }

    public static bool PersonalDomainsChanged(IEnumerable<string> before, IEnumerable<string> after)
    {
        return before == null || after == null || !after.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(before);
    }

    public static bool PersonalDomainsAdded(IEnumerable<string> before, IEnumerable<string> after)
    {
        return before != null && after != null && after.Except(before, StringComparer.OrdinalIgnoreCase).Any();
    }

    public static bool CanCacheSessionHeader(string authorization, IEnumerable<string> cookieHeaders, string authKey)
    {
        return string.IsNullOrEmpty(authorization) && !string.IsNullOrEmpty(authKey) &&
            CountCookies(cookieHeaders, CookiesManager.AuthCookiesName) == 1;
    }

    public static int CountCookies(IEnumerable<string> cookieHeaders, string name)
    {
        return cookieHeaders
            .SelectMany(header => (header ?? string.Empty).Split(';', ','))
            .Count(cookie => cookie.TrimStart().StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
    }

    private void InProxyLevel(FusionCacheEntryOptions options)
    {
        InProxyLevel(options, hybridCache.HasDistributedCache);
    }

    public static void InProxyLevel(FusionCacheEntryOptions options, bool hasDistributedCache)
    {
        options.SetSkipMemoryCache(hasDistributedCache);
        options.SetSkipBackplaneNotifications(hasDistributedCache);
        options.ReThrowDistributedCacheExceptions = true;
    }

    public async Task ResetPersonalAsync()
    {
        var tenant = tenantManager.GetCurrentTenant();
        var headerKeys = await GetHeaderKeysAsync(tenant, false);

        await SetPersonalGenerationAsync(await GetGenerationHostKeysAsync(tenant, headerKeys));
    }

    private async Task<HashSet<string>> GetGenerationHostKeysAsync(Tenant tenant, IEnumerable<string> headerKeys)
    {
        var requestHost = httpContextAccessor.HttpContext?.Request.Host.Host;

        if (!await IsPortalHostAsync(tenant, requestHost))
        {
            requestHost = null;
        }

        var keys = GetGenerationHostKeys(headerKeys, tenant.GetTenantDomain(coreSettings, false), requestHost);

        keys.UnionWith(await GetPersonalHostKeysAsync(tenant.Id));

        return keys;
    }

    private async Task<HashSet<string>> GetPersonalHostKeysAsync(int tenantId)
    {
        return GetHostKeys((await hybridCache.TryGetAsync<string>(GetPersonalHostsCacheKey(tenantId), InProxyLevel)).GetValueOrDefault());
    }

    private async Task RememberPersonalHostKeyAsync(int tenantId, string hostKey)
    {
        await using (await distributedLockProvider.TryAcquireFairLockAsync(LockKeyHelper.GetPersonalCspHostsKey(tenantId)))
        {
            var key = GetPersonalHostsCacheKey(tenantId);
            var (value, evicted) = RememberHostKey((await hybridCache.TryGetAsync<string>(key, InProxyLevel)).GetValueOrDefault(), hostKey, DateTimeOffset.UtcNow);

            if (evicted != null && await TakeLogTurnAsync("personal-host-evicted", perMember: false))
            {
                logger.WarningPersonalHostKeyEvicted(evicted, MaxPersonalHostKeys);
            }

            await hybridCache.SetAsync(key, value, options => InProxyLevel(options.SetDuration(PersonalGenerationDuration)));
        }
    }

    public static (string Value, string Evicted) RememberHostKey(string stored, string hostKey, DateTimeOffset now)
    {
        var entries = (stored ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => ParseHostEntry(entry, now))
            .Where(entry => entry.HostKey != hostKey && now - entry.Written < PersonalHeaderDuration)
            .OrderBy(entry => entry.Written)
            .ToList();

        string evicted = null;

        if (entries.Count >= MaxPersonalHostKeys)
        {
            evicted = entries[0].HostKey;
            entries.RemoveRange(0, entries.Count - MaxPersonalHostKeys + 1);
        }

        entries.Add((hostKey, now));

        return (string.Join(';', entries.Select(entry => $"{entry.HostKey}|{entry.Written.ToUnixTimeSeconds()}")), evicted);
    }

    public static HashSet<string> GetHostKeys(string stored)
    {
        return string.IsNullOrEmpty(stored) ? [] : [.. stored.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(entry => entry.Split('|')[0])];
    }

    private static (string HostKey, DateTimeOffset Written) ParseHostEntry(string entry, DateTimeOffset now)
    {
        var parts = entry.Split('|');

        return parts.Length == 2 && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? (parts[0], DateTimeOffset.FromUnixTimeSeconds(seconds))
            : (parts[0], now);
    }

    public static string GetPersonalHostsCacheKey(int tenantId)
    {
        return $"csp:personal-hosts:{tenantId}";
    }

    public static HashSet<string> GetGenerationHostKeys(IEnumerable<string> headerKeys, string aliasDomain, string requestHost)
    {
        HashSet<string> keys = [.. headerKeys];

        foreach (var host in new[] { aliasDomain, requestHost })
        {
            if (!string.IsNullOrEmpty(host))
            {
                keys.Add(GetKey(host.ToLowerInvariant()));
            }
        }

        return keys;
    }

    private async Task SetPersonalGenerationAsync(IEnumerable<string> headerKeys)
    {
        var generation = Guid.NewGuid().ToString("N");

        await Parallel.ForEachAsync(headerKeys, async (headerKey, cs) =>
            await hybridCache.SetAsync(GetPersonalGenerationKey(headerKey), generation, options => InProxyLevel(options.SetDuration(PersonalGenerationDuration)), cs));
    }

    private async Task<HashSet<string>> GetHeaderKeysAsync(Tenant tenant, bool record = true)
    {
        var domain = tenant.GetTenantDomain(coreSettings);
        HashSet<string> headerKeys = [GetKey(domain)];

        var baseDomain = await coreSettings.GetSettingAsync("BaseDomain");
        if (coreBaseSettings.Standalone && !string.IsNullOrEmpty(baseDomain))
        {
            var tenantWithoutAlias = await tenantManager.GetTenantAsync(baseDomain);
            if (tenant.Id == tenantWithoutAlias.Id)
            {
                _ = headerKeys.Add(GetKey(baseDomain));
            }
        }

        if (domain == Tenant.LocalHost && tenant.Alias == Tenant.LocalHost)
        {
            var domainsKey = $"{GetKey(domain)}:keys";
            if (record && httpContextAccessor.HttpContext != null)
            {
                var keys = new HashSet<string> { GetKey(Tenant.HostName) };

                var ips = await Dns.GetHostAddressesAsync(Dns.GetHostName(), AddressFamily.InterNetwork);

                keys.UnionWith(ips.Select(ip => GetKey(ip.ToString())));

                if (httpContextAccessor.HttpContext.Connection.RemoteIpAddress != null)
                {
                    keys.Add(GetKey(httpContextAccessor.HttpContext.Connection.RemoteIpAddress.ToString()));
                }

                var host = httpContextAccessor.HttpContext.Request.Host.Host;
                if (!string.IsNullOrEmpty(host))
                {
                    keys.Add(GetKey(host.ToLowerInvariant()));
                }

                await hybridCache.SetAsync(domainsKey, string.Join(';', keys));
                headerKeys.UnionWith(keys);
            }
            else
            {
                string domainsValue;

                var oldScheme = false;
                try
                {
                    domainsValue = await hybridCache.GetOrDefaultAsync<string>(domainsKey);
                }
                catch (FusionCacheSerializationException)
                {
                    domainsValue = await distributedCache.GetStringAsync(domainsKey);
                    oldScheme = true;
                }

                if (oldScheme)
                {
                    await hybridCache.SetAsync(domainsKey, domainsValue);
                }

                if (!string.IsNullOrEmpty(domainsValue))
                {
                    headerKeys.UnionWith(domainsValue.Split(';'));
                }
            }
        }

        return headerKeys;
    }

    public async Task<CspSettings> LoadAsync(DateTime? lastModified = null)
    {
        return await settingsManager.LoadAsync<CspSettings>(lastModified);
    }

    public async Task RenameDomainAsync(string oldDomain, string newDomain)
    {
        var oldKey = GetKey(oldDomain);

        string val;

        try
        {
            val = await hybridCache.GetOrDefaultAsync<string>(oldKey);
        }
        catch (FusionCacheSerializationException)
        {
            val = await distributedCache.GetStringAsync(oldKey);
        }

        if (!string.IsNullOrEmpty(val))
        {
            await hybridCache.RemoveAsync(oldKey);
            await hybridCache.SetAsync(GetKey(newDomain), val);
        }

        var privateLinkValue = await hybridCache.GetOrDefaultAsync<string>(GetPrivateLinkKey(oldKey));
        if (!string.IsNullOrEmpty(privateLinkValue))
        {
            await hybridCache.RemoveAsync(GetPrivateLinkKey(oldKey));
            await hybridCache.SetAsync(GetPrivateLinkKey(GetKey(newDomain)), privateLinkValue, PrivateLinkValueDuration);
        }

        await TrySetPersonalGenerationAsync(oldKey);
    }

    private async Task TrySetPersonalGenerationAsync(string headerKey)
    {
        try
        {
            await SetPersonalGenerationAsync([headerKey]);
        }
        catch (Exception e)
        {
            logger.WarningPersonalGenerationNotStarted(e);
        }
    }

    public async Task UpdateBaseDomainAsync()
    {
        if (!coreBaseSettings.Standalone)
        {
            return;
        }

        var baseDomain = await coreSettings.GetSettingAsync("BaseDomain");
        if (string.IsNullOrEmpty(baseDomain))
        {
            return;
        }

        var tenantWithoutAlias = await tenantManager.GetTenantAsync(baseDomain);

        var domain = tenantWithoutAlias.GetTenantDomain(coreSettings);

        string val;

        try
        {
            val = await hybridCache.GetOrDefaultAsync<string>(GetKey(domain));
        }
        catch (FusionCacheSerializationException)
        {
            val = await distributedCache.GetStringAsync(GetKey(domain));
        }

        await hybridCache.SetAsync(GetKey(baseDomain), val);

        var privateLinkValue = await hybridCache.GetOrDefaultAsync<string>(GetPrivateLinkKey(GetKey(domain)));
        if (!string.IsNullOrEmpty(privateLinkValue))
        {
            await hybridCache.SetAsync(GetPrivateLinkKey(GetKey(baseDomain)), privateLinkValue, PrivateLinkValueDuration);
        }
    }

    /// <summary>
    /// Builds the Content-Security-Policy value of the portal. With <paramref name="privateLink"/>, the value of the page
    /// that opens a link of a private item: the defaults, the storage and the Document Server only, without the domains
    /// of the CSP settings, plugins and the integrations, whose scripts could read the secret in the address.
    /// </summary>
    public async Task<string> CreateHeaderAsync(IEnumerable<string> domains, bool currentTenant = true, IEnumerable<string> personalDomains = null, bool privateLink = false)
    {
        domains = privateLink ? [] : domains ?? [];

        var options = domains.Select(r => new CspOptions(r)).ToList();
        var personalOptions = (personalDomains ?? []).Select(r => new CspOptions(r)).ToList();

        var defaultOptions = cspConfigSettings.GetOptions("csp:default");
        if (!coreBaseSettings.Standalone && !string.IsNullOrEmpty(coreBaseSettings.Basedomain))
        {
            defaultOptions.Def.Add($"*.{coreBaseSettings.Basedomain}");
        }

        if (await globalStore.GetStoreAsync(currentTenant) is S3Storage s3Storage)
        {
            var internalUrl = s3Storage.GetUriInternal(null).ToString();

            if (!string.IsNullOrEmpty(internalUrl))
            {
                defaultOptions.Img.Add(internalUrl);
                defaultOptions.Media.Add(internalUrl);
                defaultOptions.Connect.Add(internalUrl);
            }

            if (!string.IsNullOrEmpty(s3Storage.CdnDistributionDomain))
            {
                defaultOptions.Img.Add(s3Storage.CdnDistributionDomain);
                defaultOptions.Media.Add(s3Storage.CdnDistributionDomain);
                defaultOptions.Connect.Add(s3Storage.CdnDistributionDomain);
            }
        }

        options.Add(defaultOptions);
        var tenant = tenantManager.GetCurrentTenant(false);
        var docServiceUrl = filesLinkUtility.GetDocServiceUrl(tenant == null);

        if (Uri.IsWellFormedUriString(docServiceUrl, UriKind.Absolute))
        {
            options.Add(new CspOptions { Script = [docServiceUrl], Frame = [docServiceUrl], Connect = [docServiceUrl] });
        }

        if (privateLink)
        {
            return Build(options, []);
        }

        var firebaseDomain = configuration["firebase:authDomain"];
        if (!string.IsNullOrEmpty(firebaseDomain))
        {
            var firebaseOptions = cspConfigSettings.GetOptions("csp:firebase");
            if (firebaseOptions != null)
            {
                options.Add(firebaseOptions);
            }
        }

        if (!string.IsNullOrEmpty(configuration["web:zendesk-key"]))
        {
            var zenDeskOptions = cspConfigSettings.GetOptions("csp:zendesk");
            if (zenDeskOptions != null)
            {
                options.Add(zenDeskOptions);
            }
        }

        if (!string.IsNullOrEmpty(configuration["files:oform:domain"]))
        {
            var oformOptions = cspConfigSettings.GetOptions("csp:oform");
            if (oformOptions != null)
            {
                options.Add(oformOptions);
            }
        }

        var webSearch = cspConfigSettings.GetOptions("csp:websearch");
        if (webSearch != null)
        {
            options.Add(webSearch);
        }

        if (!string.IsNullOrEmpty(configuration["web:tagmanager-id"]))
        {
            var analytics = cspConfigSettings.GetOptions("csp:analytics");
            if (analytics != null)
            {
                options.Add(analytics);
            }
        }

        if (!string.IsNullOrEmpty(configuration["web:recaptcha:public-key"]) || !string.IsNullOrEmpty(configuration["web:hcaptcha:public-key"]))
        {
            var oformOptions = cspConfigSettings.GetOptions("csp:captcha");
            if (oformOptions != null)
            {
                options.Add(oformOptions);
            }
        }

        return Build(options, personalOptions);
    }

    private static string Build(List<CspOptions> options, List<CspOptions> personalOptions)
    {
        var csp = new CspBuilder();

        var allOptions = options.Concat(personalOptions).ToList();

        foreach (var domain in allOptions.SelectMany(r => r.Def).Distinct())
        {
            csp.ByDefaultAllow.From(domain);
        }

        foreach (var domain in allOptions.SelectMany(r => r.Script).Distinct())
        {
            csp.AllowScripts.From(domain);
        }

        foreach (var domain in allOptions.SelectMany(r => r.Style).Distinct())
        {
            csp.AllowStyles.From(domain);
        }

        foreach (var domain in allOptions.SelectMany(r => r.Img).Distinct())
        {
            csp.AllowImages.From(domain);
        }

        var frames = allOptions.SelectMany(r => r.Frame).Distinct().ToList();
        foreach (var domain in frames)
        {
            csp.AllowFrames.From(domain);
        }

        foreach (var domain in options.SelectMany(r => r.Frame).Distinct())
        {
            csp.AllowFraming.From(domain);
        }

        // The editor saves a download ("Download as") by opening a blob: URL inside its own frame, and
        // Firefox checks that URL against frame-src of the page around the editor (bug 82674, seen in
        // Firefox, not tested here). The header is one per host, so every page's frame-src gets blob:,
        // whatever csp:default holds; frame-ancestors is left as configured.
        if (!frames.Contains(BlobScheme))
        {
            csp.AllowFrames.From(BlobScheme);
        }

        foreach (var domain in allOptions.SelectMany(r => r.Fonts).Distinct())
        {
            csp.AllowFonts.From(domain);
        }

        foreach (var domain in allOptions.SelectMany(r => r.Connect).Distinct())
        {
            csp.AllowConnections.To(domain);
        }

        foreach (var domain in allOptions.SelectMany(r => r.Media).Distinct())
        {
            csp.AllowAudioAndVideo.From(domain);
        }

        var (_, headerValue) = csp.BuildCspOptions().ToString(null);
        return headerValue;
    }

    public async Task RemoveFromCacheAsync(string domain)
    {
        var headerKey = GetKey(domain);
        await hybridCache.RemoveAsync(headerKey);
        await hybridCache.RemoveAsync(GetPrivateLinkKey(headerKey));

        await TrySetPersonalGenerationAsync(headerKey);
    }

    public async Task<bool> ExistsInCacheAsync()
    {
        var tenant = tenantManager.GetCurrentTenant();
        var domain = tenant.GetTenantDomain(coreSettings);
        var key = GetKey(domain);

        try
        {
            // A portal whose values were cached before the value for links of private items existed is saved again.
            var val = await hybridCache.GetOrDefaultAsync<string>(key);
            return !string.IsNullOrEmpty(val) && !string.IsNullOrEmpty(await hybridCache.GetOrDefaultAsync<string>(GetPrivateLinkKey(key)));
        }
        catch (FusionCacheSerializationException)
        {
            var val = await distributedCache.GetStringAsync(key);
            return !string.IsNullOrEmpty(val);
        }
    }

    private static string GetKey(string domain)
    {
        return $"csp:{domain}";
    }

    private static string GetPersonalGenerationKey(string headerKey)
    {
        return $"{headerKey}:personal";
    }

    public static string GetSessionKey(string headerKey, string generation, string authKey)
    {
        var sessionHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(authKey)));

        return $"{GetPersonalGenerationKey(headerKey)}:{generation ?? "0"}:{sessionHash}";
    }

    /// <summary>
    /// How long the value for the page of a link of a private item is cached: for good, as the full value is. The proxy
    /// reads it on every such page, and every path that rebuilds the full value rebuilds this one.
    /// </summary>
    public static readonly TimeSpan PrivateLinkValueDuration = TimeSpan.MaxValue;

    /// <summary>The key of the value for the page of a link of a private item, beside the full one: <c>csp:{host}:private</c>.</summary>
    public static string GetPrivateLinkKey(string headerKey)
    {
        return $"{headerKey}:private";
    }
}

public class CspOptions
{
    public List<string> Def { get; set; } = [];
    public List<string> Script { get; set; } = [];
    public List<string> Style { get; set; } = [];
    public List<string> Img { get; set; } = [];
    public List<string> Frame { get; set; } = [];
    public List<string> Fonts { get; set; } = [];
    public List<string> Connect { get; set; } = [];
    public List<string> Media { get; set; } = [];

    public CspOptions()
    {
    }

    public CspOptions Copy()
    {
        return new CspOptions
        {
            Def = Copy(Def),
            Script = Copy(Script),
            Style = Copy(Style),
            Img = Copy(Img),
            Frame = Copy(Frame),
            Fonts = Copy(Fonts),
            Connect = Copy(Connect),
            Media = Copy(Media)
        };
    }

    private static List<string> Copy(List<string> list)
    {
        return list == null ? null : [.. list];
    }

    public CspOptions(string domain)
    {
        Def = [];
        Script = [domain];
        Style = [domain];
        Img = [domain];
        Frame = [domain];
        Fonts = [domain];
        Connect = [domain];
        Media = [domain];
    }
}
