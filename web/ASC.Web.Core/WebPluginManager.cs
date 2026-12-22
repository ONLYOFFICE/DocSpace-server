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

using JsonSerializer = System.Text.Json.JsonSerializer;

namespace ASC.Web.Core;

public class WebPlugin
{
    public string Name { get; set; }
    public string Version { get; set; }
    public string MinDocSpaceVersion { get; set; }
    public string Description { get; set; }
    public string License { get; set; }
    public string Author { get; set; }
    public string HomePage { get; set; }
    public string PluginName { get; set; }
    public string Scopes { get; set; }
    public string Image { get; set; }
    public string CspDomains { get; set; }
    public Guid CreateBy { get; set; }
    public DateTime CreateOn { get; set; }
    public bool Enabled { get; set; }
    public bool System { get; set; }
    [JsonIgnore]
    public bool Personal { get; set; }
    public string Url { get; set; }
    public string CssUrl { get; set; }
    public string Settings { get; set; }
    public Dictionary<string,string> NameLocale { get; set; }
    public Dictionary<string,string> DescriptionLocale { get; set; }
    public string Runtime { get; set; }

    public WebPlugin Clone()
    {
        return (WebPlugin)MemberwiseClone();
    }
}

[Scope]
public class WebPluginManager(
    CoreBaseSettings coreBaseSettings,
    SettingsManager settingsManager,
    QuotaSocketManager quotaSocketManager,
    InstanceCrypto instanceCrypto,
    WebPluginConfigSettings webPluginConfigSettings,
    StorageFactory storageFactory,
    AuthContext authContext,
    UserManager userManager,
    TempPath tempPath,
    ILogger<WebPluginManager> log,
    IFusionCacheProvider cacheProvider,
    IDistributedLockProvider distributedLockProvider,
    TenantManager tenantManager)
{
    private const string StorageSystemModuleName = "systemwebplugins";
    private const string StorageModuleName = "webplugins";
    private const string StoragePersonalModuleName = WebPluginConfigSettings.PersonalStorageModule;

    public const string PersonalCspCookieName = "asc_personal_csp";
    private const string ConfigFileName = "config.json";
    private const int MaxPersonalCspDomainsLength = 15 * 1024;
    private const string PluginFileName = "plugin.js";
    private const string PluginCssFileName = "plugin.css";
    private const string AssetsFolderName = "assets";

    private static readonly JsonSerializerOptions _configJsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly AsyncLocal<string> _heldOwnerLock = new();

    private static readonly JsonSerializerOptions _uploadedConfigJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
    };

    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    private void DemandWebPlugins(bool upload = false, bool delete = false)
    {
        if (!webPluginConfigSettings.Enabled)
        {
            throw new SecurityException("Plugins disabled");
        }

        if ((upload && !webPluginConfigSettings.Upload) || (delete && !webPluginConfigSettings.Delete))
        {
            throw new SecurityException("Forbidden action");
        }
    }

    public async Task DemandPersonalWebPluginsAsync(bool upload = false)
    {
        DemandWebPlugins(upload: upload);

        if (!await IsPersonalWebPluginsAllowedAsync())
        {
            throw new SecurityException("Personal plugins disabled");
        }

        if (upload && await IsDevToolsLimitedForCurrentUserAsync())
        {
            throw new SecurityException("Developer tools are limited to administrators");
        }
    }

    private async Task<bool> IsDevToolsLimitedForCurrentUserAsync()
    {
        return !await userManager.IsDocSpaceAdminAsync(authContext.CurrentAccount.ID) &&
            (await settingsManager.LoadAsync<TenantDevToolsAccessSettings>()).LimitedAccessForUsers;
    }

    private async Task<bool> IsPersonalWebPluginsAllowedAsync()
    {
        return webPluginConfigSettings.Personal && !await userManager.IsGuestAsync(authContext.CurrentAccount.ID);
    }

    private async Task<IDataStore> GetPluginStorageAsync(int tenantId, bool personal = false)
    {
        var module = personal ? StoragePersonalModuleName : tenantId == Tenant.DefaultTenant ? StorageSystemModuleName : StorageModuleName;

        var storage = await storageFactory.GetStorageAsync(tenantId, module);

        return storage;
    }

    private static readonly TimeSpan _failureLogInterval = TimeSpan.FromHours(1);

    private static string GetDecryptFailureLoggedCacheKey(int tenantId, Guid? owner, string pluginName)
    {
        return $"{StorageModuleName}:{tenantId}:{owner}:decrypt-failure-logged:{pluginName}";
    }

    private static string GetPortalWebPluginsNotReadLoggedCacheKey(int tenantId)
    {
        return $"{StorageModuleName}:{tenantId}:portal-plugins-not-read-logged";
    }

    private static string GetCacheKey(int tenantId, Guid? owner = null)
    {
        return owner.HasValue ? $"{StorageModuleName}:{tenantId}:{owner}" : $"{StorageModuleName}:{tenantId}";
    }

    private static string GetOwnersCacheKey(int tenantId)
    {
        return $"{StorageModuleName}:{tenantId}:owners";
    }

    private static string GetBasePath(Guid? owner)
    {
        return owner?.ToString() ?? string.Empty;
    }

    public static void ClearManifestState(WebPlugin webPlugin, bool system)
    {
        if (system)
        {
            return;
        }

        webPlugin.Enabled = false;
        webPlugin.Settings = null;
        webPlugin.CssUrl = null;
    }

    public static void ClearUnsafeLinks(WebPlugin webPlugin)
    {
        if (!Uri.TryCreate(webPlugin.HomePage, UriKind.Absolute, out var homePage) || homePage.Scheme is not ("http" or "https"))
        {
            webPlugin.HomePage = null;
        }

        if (!IsPackagePath(webPlugin.Image))
        {
            webPlugin.Image = null;
        }
    }

    private static bool IsPackagePath(string path)
    {
        return !string.IsNullOrWhiteSpace(path) &&
            path[0] is not ('/' or '\\') &&
            !path.Any(c => c is ':' or '?' or '#' or '%' || char.IsControl(c)) &&
            !path.Split('/', '\\').Any(segment => segment is "" or "." or "..");
    }

    public static void PrepareStoredPlugin(WebPlugin webPlugin, bool system, Guid? owner)
    {
        webPlugin.System = system;
        webPlugin.Personal = owner.HasValue;

        if (owner.HasValue)
        {
            webPlugin.CreateBy = owner.Value;
        }

        ClearManifestState(webPlugin, system);
        ClearUnsafeLinks(webPlugin);
    }

    public static string GetUrlHash(WebPlugin webPlugin)
    {
        var uploadTime = webPlugin.CreateOn != default
            ? webPlugin.CreateOn.Ticks.ToString(CultureInfo.InvariantCulture)
            : null;

        var hash = string.Join('-', new[] { uploadTime, webPlugin.Version }.Where(part => !string.IsNullOrEmpty(part)));

        return string.IsNullOrEmpty(hash) ? string.Empty : $"?hash={Uri.EscapeDataString(hash)}";
    }

    private static bool IsPluginConfigPath(string path)
    {
        return path.Split('/', '\\').Length == 2;
    }

    private static bool ClashesWith(WebPlugin webPlugin, IEnumerable<WebPlugin> webPlugins)
    {
        return webPlugins.Any(x =>
            string.Equals(x.Name, webPlugin.Name, StringComparison.InvariantCultureIgnoreCase) ||
            string.Equals(x.PluginName, webPlugin.PluginName, StringComparison.InvariantCulture));
    }

    internal static bool KeepsInstalledNames(WebPlugin webPlugin, IEnumerable<WebPlugin> installedWebPlugins)
    {
        return installedWebPlugins.Any(x =>
            string.Equals(x.Name, webPlugin.Name, StringComparison.InvariantCultureIgnoreCase) &&
            string.Equals(x.PluginName, webPlugin.PluginName, StringComparison.InvariantCulture));
    }

    private async Task<bool> ClashesWithPortalPluginsAsync(WebPlugin webPlugin)
    {
        var statuses = Enum.GetValues<TenantStatus>().Where(s => s != TenantStatus.RemovePending).ToArray();
        var tenantIds = (await tenantManager.GetTenantIdsByStatusAsync(statuses)).Where(id => id != Tenant.DefaultTenant);

        return await ClashesWithAnyAsync(webPlugin, tenantIds, id => GetWebPluginsFromCacheAsync(id), LogPortalWebPluginsNotReadAsync);
    }

    private async Task LogPortalWebPluginsNotReadAsync(int tenantId, Exception exception)
    {
        // a portal whose storage stays unreadable is logged only while no mark of it is in this process's memory
        // cache (kept for _failureLogInterval), not on every installation-wide upload
        var markKey = GetPortalWebPluginsNotReadLoggedCacheKey(tenantId);

        if (!(await _cache.TryGetAsync<bool>(markKey)).HasValue)
        {
            log.WarningPortalWebPluginsNotRead(tenantId, exception);
            await _cache.SetAsync(markKey, true, _failureLogInterval);
        }
    }

    internal static async Task<bool> ClashesWithAnyAsync(WebPlugin webPlugin, IEnumerable<int> tenantIds,
        Func<int, Task<List<WebPlugin>>> getWebPlugins, Func<int, Exception, Task> onNotRead)
    {
        foreach (var tenantId in tenantIds)
        {
            List<WebPlugin> webPlugins;

            try
            {
                webPlugins = await getWebPlugins(tenantId);
            }
            catch (Exception e)
            {
                await onNotRead(tenantId, e);
                continue;
            }

            if (ClashesWith(webPlugin, webPlugins))
            {
                return true;
            }
        }

        return false;
    }

    private Task<WebPluginSettings> LoadWebPluginSettingsAsync(bool personal)
    {
        return personal ? settingsManager.LoadForCurrentUserAsync<WebPluginSettings>() : settingsManager.LoadAsync<WebPluginSettings>();
    }

    private async Task SaveWebPluginSettingsAsync(WebPluginSettings webPluginSettings, bool personal)
    {
        EnsureStateSaved(personal ? await settingsManager.SaveForCurrentUserAsync(webPluginSettings) : await settingsManager.SaveAsync(webPluginSettings));
    }

    public static WebPluginSettings CopyForChange(WebPluginSettings webPluginSettings)
    {
        return new WebPluginSettings
        {
            EnabledPlugins = webPluginSettings?.EnabledPlugins == null
                ? null
                : new Dictionary<string, WebPluginState>(webPluginSettings.EnabledPlugins, webPluginSettings.EnabledPlugins.Comparer),
            LastModified = webPluginSettings?.LastModified ?? default
        };
    }

    private async Task SaveMemberWebPluginSettingsAsync(WebPluginSettings webPluginSettings, Guid owner)
    {
        EnsureStateSaved(await settingsManager.SaveAsync(webPluginSettings, owner));
    }

    private static void EnsureStateSaved(bool saved)
    {
        if (!saved)
        {
            throw new Exception("The state of the web plugin was not saved");
        }
    }

    // The name is also the plugin folder in the storage, so it must never carry a path
    private static bool IsValidName(string name)
    {
        return !string.IsNullOrEmpty(name) && Regex.IsMatch(name, @"^[a-z0-9_.-]+$") && !name.StartsWith('.');
    }

    // The cache holds the plugin manifests read from the storage and the members holding personal plugins, not the
    // enabled state and the settings of a portal, so it is reset when the storage changes and otherwise expires after an hour
    private async ValueTask ResetWebPluginsCacheAsync(int tenantId, Guid? owner = null)
    {
        if (!owner.HasValue)
        {
            await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetWebPluginsTag(tenantId));
            return;
        }

        await _cache.RemoveAndNotifyAsync(GetCacheKey(tenantId, owner));
        await _cache.RemoveAndNotifyAsync(GetOwnersCacheKey(tenantId));
    }

    private static async Task<string> GetPluginUrlTemplateAsync(IDataStore storage, string basePath)
    {
        var uri = await storage.GetUriAsync(Path.Combine(basePath, "{0}", PluginFileName));

        return uri?.ToString() ?? string.Empty;
    }

    public async Task<WebPlugin> AddWebPluginFromFileAsync(int tenantId, IFormFile file, bool system, bool personal = false, Func<WebPlugin, Task> validateChange = null)
    {
        if (personal)
        {
            await DemandPersonalWebPluginsAsync(upload: true);

            if (system)
            {
                throw new ArgumentException(Resource.ErrorWebPluginForbiddenSystem);
            }
        }
        else
        {
            DemandWebPlugins(upload: true);
        }

        if (system && !coreBaseSettings.Standalone)
        {
            throw new InvalidOperationException(Resource.ErrorWebPluginForbiddenSystem);
        }

        if (!string.Equals(Path.GetExtension(file.FileName), webPluginConfigSettings.Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(Resource.ErrorWebPluginFileExtension);
        }

        if (file.Length <= 0)
        {
            throw new ArgumentException(Resource.ErrorWebPluginNoInputFile);
        }

        if (file.Length > webPluginConfigSettings.MaxSize)
        {
            throw new ArgumentException(Resource.ErrorWebPluginFileSize);
        }

        var owner = personal ? authContext.CurrentAccount.ID : (Guid?)null;

        return await RunForOwnerAsync(tenantId, owner, () => AddWebPluginAsync(tenantId, file, system, personal, owner, validateChange));
    }

    private async Task<T> RunForOwnerAsync<T>(int tenantId, Guid? owner, Func<Task<T>> action)
    {
        if (!owner.HasValue)
        {
            return await action();
        }

        var lockKey = LockKeyHelper.GetPersonalWebPluginsKey(tenantId, owner.Value);

        if (_heldOwnerLock.Value == lockKey)
        {
            return await action();
        }

        IDistributedLockHandle ownerLock;

        try
        {
            ownerLock = await distributedLockProvider.TryAcquireFairLockAsync(lockKey);
        }
        catch (DistributedLockException e)
        {
            log.WarningOwnerLockNotTaken(lockKey, e);

            throw new WebPluginOwnerBusyException();
        }

        await using (ownerLock)
        {
            _heldOwnerLock.Value = lockKey;

            try
            {
                return await action();
            }
            finally
            {
                _heldOwnerLock.Value = null;
            }
        }
    }

    private async Task<WebPlugin> AddWebPluginAsync(int tenantId, IFormFile file, bool system, bool personal, Guid? owner, Func<WebPlugin, Task> validateChange)
    {
        var existingWebPlugins = owner.HasValue
            ? await GetWebPluginsFromCacheAsync(tenantId, owner)
            : await GetWebPluginsForTenantAsync(tenantId);

        string tempDirToDelete = null;
        var storeTouched = false;
        var storageChanged = false;
        var validatingChange = false;

        try
        {
            using var zipFile = new ZipArchive(file.OpenReadStream(), ZipArchiveMode.Read);

            long maxEntriesCount = webPluginConfigSettings.AssetMaxCount + 3; // asset files, config file, plugin file, asset folder

            AnalyzeZip(zipFile, webPluginConfigSettings.MaxSize, maxEntriesCount, 100, 2); // 100:1 ratio, 2 depth levels

            var (webPlugin, tempPath) = await SafeExtractPluginToTemp(zipFile, tenantId, system, owner);

            tempDirToDelete = tempPath;

            var maxCount = owner.HasValue ? webPluginConfigSettings.PersonalMaxCount : webPluginConfigSettings.MaxCount;

            if (existingWebPlugins.Count + 1 > maxCount &&
                !existingWebPlugins.Exists(x => string.Equals(x.Name, webPlugin.Name, StringComparison.InvariantCultureIgnoreCase)))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginMaxCount);
            }

            if (validateChange != null)
            {
                validatingChange = true;
                await validateChange(webPlugin);
                validatingChange = false;
            }

            var storage = await GetPluginStorageAsync(system ? Tenant.DefaultTenant : tenantId, personal);

            var basePath = GetBasePath(owner);

            storeTouched = true;
            storageChanged = true;

            await CopyPluginFromTempToStore(webPlugin, tempPath, storage, basePath, owner.HasValue ? ACL.Private : ACL.Auto);

            storeTouched = false;

            await ResetWebPluginsCacheAsync(system ? Tenant.DefaultTenant : tenantId, owner);

            webPlugin.System = system;
            webPlugin.Personal = personal;

            var urlTemplate = await GetPluginUrlTemplateAsync(storage, basePath);

            webPlugin.Url = string.Format(urlTemplate, webPlugin.Name) + GetUrlHash(webPlugin);

            if (await storage.IsFileAsync(Path.Combine(basePath, webPlugin.Name, PluginCssFileName)))
            {
                webPlugin.CssUrl = webPlugin.Url.Replace(PluginFileName, PluginCssFileName);
            }

            var existingSettings = await GetWebPluginSettingsAsync(webPlugin.Name, personal);

            webPlugin = await UpdateWebPluginAsync(webPlugin, true, existingSettings);

            return webPlugin;
        }
        catch (Exception ex) when (ex is not WebPluginRefusedException && !validatingChange)
        {
            log.WarningWebPluginUploadFailed(file.FileName, ex);

            throw UploadFailure(ex, storageChanged);
        }
        finally
        {
            try
            {
                if (storeTouched)
                {
                    await ResetWebPluginsCacheAsync(system ? Tenant.DefaultTenant : tenantId, owner);
                }

                if (!string.IsNullOrEmpty(tempDirToDelete) && Directory.Exists(tempDirToDelete))
                {
                    Directory.Delete(tempDirToDelete, true);
                }
            }
            catch (Exception e)
            {
                log.WarningWebPluginUploadCleanupFailed(e);
            }
        }
    }

    public static Exception UploadFailure(Exception exception, bool storageChanged)
    {
        return storageChanged
            ? new WebPluginUploadIncompleteException(exception)
            : new ArgumentException($"{Resource.ErrorWebPluginArchive}. {exception.Message}", exception);
    }

    private async Task ValidatePlugin(WebPlugin webPlugin, int tenantId, bool system, Guid? owner)
    {
        if (!IsValidName(webPlugin.Name))
        {
            throw new Exception(Resource.ErrorWebPluginName);
        }

        var jsVariableRegex = new Regex(@"^[0-9a-zA-Z_$]+$");

        if (string.IsNullOrEmpty(webPlugin.PluginName) || !jsVariableRegex.IsMatch(webPlugin.PluginName))
        {
            throw new Exception(Resource.ErrorWebPluginName);
        }

        if (owner.HasValue)
        {
            if (ClashesWith(webPlugin, await GetWebPluginsForTenantAsync(tenantId)))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginInstalledForPortal);
            }

            var personalWebPlugins = await GetWebPluginsFromCacheAsync(tenantId, owner);

            if (personalWebPlugins.Any(x =>
                    x.PluginName.Equals(webPlugin.PluginName, StringComparison.InvariantCulture) &&
                    !x.Name.Equals(webPlugin.Name, StringComparison.InvariantCultureIgnoreCase)))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginExist);
            }

            if (!IsValidPersonalCspDomains(webPlugin.CspDomains))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginCspDomains);
            }

            return;
        }

        var systemWebPlugins = await GetWebPluginsFromCacheAsync(Tenant.DefaultTenant);

        if (system)
        {
            if (systemWebPlugins.Any(x =>
                    x.PluginName.Equals(webPlugin.PluginName, StringComparison.InvariantCulture) &&
                    !x.Name.Equals(webPlugin.Name, StringComparison.InvariantCultureIgnoreCase)))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginExist);
            }

            if (!KeepsInstalledNames(webPlugin, systemWebPlugins) && await ClashesWithPortalPluginsAsync(webPlugin))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginExist);
            }
        }
        else
        {
            if (systemWebPlugins.Any(x =>
                    x.PluginName.Equals(webPlugin.PluginName, StringComparison.InvariantCulture) ||
                    x.Name.Equals(webPlugin.Name, StringComparison.InvariantCultureIgnoreCase)))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginExist);
            }

            var tenantWebPlugins = await GetWebPluginsFromCacheAsync(tenantId);

            if (tenantWebPlugins.Any(x =>
                    x.PluginName.Equals(webPlugin.PluginName, StringComparison.InvariantCulture) &&
                    !x.Name.Equals(webPlugin.Name, StringComparison.InvariantCultureIgnoreCase)))
            {
                throw new WebPluginRefusedException(Resource.ErrorWebPluginExist);
            }
        }
    }

    public async Task<List<WebPlugin>> GetWebPluginsAsync(int tenantId)
    {
        DemandWebPlugins();

        var webPlugins = await GetWebPluginsForTenantAsync(tenantId);

        await ApplyWebPluginStatesAsync(tenantId, webPlugins, false);

        return webPlugins;
    }

    public async Task<List<WebPlugin>> GetPersonalWebPluginsAsync(int tenantId)
    {
        await DemandPersonalWebPluginsAsync();

        var webPlugins = (await GetWebPluginsFromCacheAsync(tenantId, authContext.CurrentAccount.ID))
            .Select(x => x.Clone())
            .ToList();

        webPlugins.ForEach(x => x.Personal = true);

        await ApplyWebPluginStatesAsync(tenantId, webPlugins, true);

        return webPlugins;
    }

    public async Task<List<WebPlugin>> GetAvailableWebPluginsAsync(int tenantId)
    {
        var webPlugins = await GetWebPluginsAsync(tenantId);

        if (!await IsPersonalWebPluginsAllowedAsync())
        {
            return webPlugins;
        }

        var personalWebPlugins = await GetPersonalWebPluginsAsync(tenantId);

        webPlugins.AddRange(personalWebPlugins.Where(x => !ClashesWith(x, webPlugins)).ToList());

        return webPlugins;
    }

    public async Task<List<string>> GetPersonalCspDomainsAsync(int tenantId, WebPlugin switchedOn = null)
    {
        if (!authContext.IsAuthenticated || !webPluginConfigSettings.Enabled || !await IsPersonalWebPluginsAllowedAsync())
        {
            return [];
        }

        var personalWebPlugins = (await GetWebPluginsFromCacheAsync(tenantId, authContext.CurrentAccount.ID))
            .Where(x => switchedOn == null || !x.Name.Equals(switchedOn.Name, StringComparison.InvariantCultureIgnoreCase))
            .Concat(switchedOn == null ? [] : [switchedOn])
            .Where(x => !string.IsNullOrWhiteSpace(x.CspDomains))
            .ToList();

        if (personalWebPlugins.Count == 0)
        {
            return [];
        }

        var webPluginStates = (await LoadWebPluginSettingsAsync(true))?.EnabledPlugins ?? [];
        var webPlugins = await GetWebPluginsForTenantAsync(tenantId);

        return personalWebPlugins
            .Where(x => (x == switchedOn || (webPluginStates.TryGetValue(x.Name, out var state) && state.Enabled)) && !ClashesWith(x, webPlugins))
            .SelectMany(x => SplitCspDomains(x.CspDomains))
            .Distinct()
            .ToList();
    }

    public static List<string> GetPersonalCspDomains(IEnumerable<WebPlugin> availableWebPlugins)
    {
        return availableWebPlugins
            .Where(x => x.Personal && x.Enabled && !string.IsNullOrWhiteSpace(x.CspDomains))
            .SelectMany(x => SplitCspDomains(x.CspDomains))
            .Distinct()
            .ToList();
    }

    private static string[] SplitCspDomains(string cspDomains)
    {
        return cspDomains.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static bool IsValidPersonalCspDomains(string cspDomains)
    {
        if (string.IsNullOrWhiteSpace(cspDomains))
        {
            return true;
        }

        return cspDomains.Length <= MaxPersonalCspDomainsLength && SplitCspDomains(cspDomains).All(IsValidPersonalCspDomain);
    }

    public static bool IsValidPersonalCspDomain(string domain)
    {
        if (domain.EndsWith(':') || domain.Any(c => char.IsWhiteSpace(c) || c is ';' or '\'' or '"' or ',') || !CspSettings.IsValidDomain(domain))
        {
            return false;
        }

        var schemeEnd = domain.IndexOf(Uri.SchemeDelimiter, StringComparison.Ordinal);
        var source = schemeEnd < 0 ? $"{Uri.UriSchemeHttps}{Uri.SchemeDelimiter}{domain}" : domain;

        if (schemeEnd >= 0 && domain[..schemeEnd].ToLowerInvariant() is not ("https" or "http" or "wss" or "ws"))
        {
            return false;
        }

        var wildcard = source.Contains($"{Uri.SchemeDelimiter}*.", StringComparison.Ordinal);

        if (!Uri.TryCreate(wildcard ? source.Replace($"{Uri.SchemeDelimiter}*.", Uri.SchemeDelimiter) : source, UriKind.Absolute, out var uri) ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
        {
            return false;
        }

        return !wildcard || uri.Host.Split('.').Length >= 2;
    }

    public async Task<(List<WebPlugin> WebPlugins, int Total)> GetMembersWebPluginsAsync(int tenantId, int startIndex, int count)
    {
        DemandWebPlugins();

        if (!webPluginConfigSettings.PersonalStorage)
        {
            return ([], 0);
        }

        var webPlugins = new List<WebPlugin>();

        foreach (var owner in await GetPersonalPluginOwnersFromCacheAsync(tenantId))
        {
            webPlugins.AddRange(await GetWebPluginsFromCacheAsync(tenantId, owner));
        }

        var page = PageMemberWebPlugins(webPlugins, startIndex, count);

        var settingsOfOwners = await settingsManager.LoadForUsersAsync<WebPluginSettings>(page.Select(x => x.CreateBy));

        return (page.Select(x => ToMemberWebPlugin(x, settingsOfOwners[x.CreateBy])).ToList(), webPlugins.Count);
    }

    public static List<WebPlugin> PageMemberWebPlugins(IEnumerable<WebPlugin> webPlugins, int startIndex, int count)
    {
        return webPlugins
            .OrderBy(x => x.Name, StringComparer.Ordinal)
            .ThenBy(x => x.CreateBy)
            .Skip(startIndex)
            .Take(count)
            .ToList();
    }

    private async Task<List<Guid>> GetPersonalPluginOwnersFromCacheAsync(int tenantId)
    {
        return await _cache.GetOrSetAsync<List<Guid>>(GetOwnersCacheKey(tenantId), async (ctx, token) =>
        {
            var storage = await GetPluginStorageAsync(tenantId, true);

            var configFiles = await storage.ListFilesRelativeAsync(string.Empty, string.Empty, ConfigFileName, true).ToArrayAsync(token);

            return ctx.Modified(GetPersonalPluginOwners(configFiles));

        }, opt => opt.Duration = TimeSpan.FromHours(1));
    }

    public static List<Guid> GetPersonalPluginOwners(IEnumerable<string> configFiles)
    {
        return configFiles
            .Select(path => path.Split('/', '\\'))
            .Where(segments => segments.Length == 3)
            .Select(segments => Guid.TryParse(segments[0], out var owner) ? owner : Guid.Empty)
            .Where(owner => owner != Guid.Empty)
            .Distinct()
            .ToList();
    }

    private async Task<List<WebPlugin>> GetMemberWebPluginsAsync(int tenantId, Guid owner)
    {
        if (!webPluginConfigSettings.PersonalStorage)
        {
            return [];
        }

        var webPlugins = await GetWebPluginsFromCacheAsync(tenantId, owner);

        if (webPlugins.Count == 0)
        {
            return [];
        }

        var ownerSettings = await settingsManager.LoadAsync<WebPluginSettings>(owner);

        return webPlugins.Select(x => ToMemberWebPlugin(x, ownerSettings)).ToList();
    }

    private static WebPlugin ToMemberWebPlugin(WebPlugin cachedWebPlugin, WebPluginSettings ownerSettings)
    {
        var webPlugin = cachedWebPlugin.Clone();

        webPlugin.Personal = true;
        webPlugin.Enabled = ownerSettings?.EnabledPlugins?.TryGetValue(webPlugin.Name, out var state) == true && state.Enabled;
        webPlugin.Settings = null;

        return webPlugin;
    }

    private async Task<WebPlugin> GetMemberWebPluginByNameAsync(int tenantId, Guid owner, string name)
    {
        return (await GetMemberWebPluginsAsync(tenantId, owner))
            .Find(x => x.Name.Equals(name, StringComparison.InvariantCultureIgnoreCase)) ?? throw new ItemNotFoundException(Resource.ErrorWebPluginNotFound);
    }

    public Task<(WebPlugin WebPlugin, bool Changed)> SetMemberWebPluginEnabledAsync(int tenantId, Guid owner, string name, bool enabled)
    {
        DemandWebPlugins();

        return RunForOwnerAsync(tenantId, owner, () => SetMemberWebPluginStateAsync(tenantId, owner, name, enabled));
    }

    private async Task<(WebPlugin WebPlugin, bool Changed)> SetMemberWebPluginStateAsync(int tenantId, Guid owner, string name, bool enabled)
    {
        var webPlugin = await GetMemberWebPluginByNameAsync(tenantId, owner, name);

        var webPluginSettings = CopyForChange(await settingsManager.LoadAsync<WebPluginSettings>(owner));

        var enabledPlugins = webPluginSettings.EnabledPlugins ?? [];

        enabledPlugins.TryGetValue(webPlugin.Name, out var state);

        webPlugin.Enabled = enabled;

        if ((state?.Enabled ?? false) == enabled)
        {
            return (webPlugin, false);
        }

        if (enabled || !string.IsNullOrEmpty(state?.Settings))
        {
            enabledPlugins[webPlugin.Name] = new WebPluginState(enabled, state?.Settings);
        }
        else
        {
            enabledPlugins.Remove(webPlugin.Name);
        }

        webPluginSettings.EnabledPlugins = enabledPlugins.Count != 0 ? enabledPlugins : null;

        await SaveMemberWebPluginSettingsAsync(webPluginSettings, owner);

        return (webPlugin, true);
    }

    public Task<WebPlugin> DeleteMemberWebPluginAsync(int tenantId, Guid owner, string name)
    {
        DemandWebPlugins();

        return RunForOwnerAsync(tenantId, owner, () => DeleteMemberWebPluginFilesAsync(tenantId, owner, name));
    }

    private async Task<WebPlugin> DeleteMemberWebPluginFilesAsync(int tenantId, Guid owner, string name)
    {
        var webPlugin = await GetMemberWebPluginByNameAsync(tenantId, owner, name);

        var storage = await GetPluginStorageAsync(tenantId, true);

        var pluginPath = Path.Combine(GetBasePath(owner), webPlugin.Name);

        if (!await storage.IsDirectoryAsync(pluginPath))
        {
            await ResetWebPluginsCacheAsync(tenantId, owner);

            throw new ItemNotFoundException(Resource.ErrorWebPluginNotFound);
        }

        var webPluginSettings = CopyForChange(await settingsManager.LoadAsync<WebPluginSettings>(owner));

        if (webPluginSettings.EnabledPlugins?.Remove(webPlugin.Name) == true)
        {
            webPluginSettings.EnabledPlugins = webPluginSettings.EnabledPlugins.Count != 0 ? webPluginSettings.EnabledPlugins : null;

            await SaveMemberWebPluginSettingsAsync(webPluginSettings, owner);
        }

        try
        {
            await storage.DeleteDirectoryAsync(pluginPath);
        }
        finally
        {
            await ResetWebPluginsCacheAsync(tenantId, owner);
        }

        webPlugin.Enabled = false;

        return webPlugin;
    }

    public async Task SendPersonalWebPluginChangeAsync(Guid owner, string name, bool enabled)
    {
        try
        {
            await quotaSocketManager.ChangePersonalWebPluginAsync(owner, name, enabled);
        }
        catch (Exception e)
        {
            log.WarningWebPluginChangeNotSent(name, e);
        }

        try
        {
            await quotaSocketManager.ChangeMembersWebPluginAsync(owner, name, enabled);
        }
        catch (Exception e)
        {
            log.WarningWebPluginChangeNotSent(name, e);
        }
    }

    public async Task<WebPlugin> GetPersonalWebPluginByNameAsync(int tenantId, string name)
    {
        var webPlugins = await GetPersonalWebPluginsAsync(tenantId);

        return webPlugins.Find(x => x.Name.Equals(name, StringComparison.InvariantCultureIgnoreCase)) ?? throw new ItemNotFoundException(Resource.ErrorWebPluginNotFound);
    }

    private async Task ApplyWebPluginStatesAsync(int tenantId, List<WebPlugin> webPlugins, bool personal)
    {
        if (webPlugins.Count == 0)
        {
            return;
        }

        var webPluginSettings = await LoadWebPluginSettingsAsync(personal);

        var enabledPlugins = webPluginSettings?.EnabledPlugins ?? [];

        if (enabledPlugins.Count == 0)
        {
            return;
        }

        var owner = personal ? authContext.CurrentAccount.ID : (Guid?)null;

        foreach (var webPlugin in webPlugins)
        {
            if (enabledPlugins.TryGetValue(webPlugin.Name, out var webPluginState))
            {
                try
                {
                    webPlugin.Enabled = webPluginState.Enabled;
                    webPlugin.Settings = string.IsNullOrEmpty(webPluginState.Settings) ? null : await instanceCrypto.DecryptAsync(webPluginState.Settings);
                }
                catch (CryptographicException e)
                {
                    // every page load of every member reads the plugins, so the failure is logged only while no
                    // mark of it is in this process's memory cache (kept for _failureLogInterval), not on
                    // every read
                    var markKey = GetDecryptFailureLoggedCacheKey(tenantId, owner, webPlugin.Name);

                    if (!(await _cache.TryGetAsync<bool>(markKey)).HasValue)
                    {
                        log.ErrorWithException(webPlugin.Name, e);
                        await _cache.SetAsync(markKey, true, _failureLogInterval);
                    }

                    // a read changes nothing: the plugin is shown as disabled in this answer only, and an admin (or
                    // the owner of a personal plugin) who enables it again stores new settings
                    webPlugin.Enabled = false;
                    webPlugin.Settings = null;
                }
            }
        }
    }

    private async Task<List<WebPlugin>> GetWebPluginsForTenantAsync(int tenantId)
    {
        var webPlugins = new List<WebPlugin>();

        webPlugins.AddRange((await GetWebPluginsFromCacheAsync(Tenant.DefaultTenant))
            .Select(x => x.Clone()));

        webPlugins.AddRange((await GetWebPluginsFromCacheAsync(tenantId))
            .Where(tenantPlugin => webPlugins.All(systemPlugin => systemPlugin.Name != tenantPlugin.Name))
            .Select(x => x.Clone()));

        if (webPlugins.Count > webPluginConfigSettings.MaxCount)
        {
            webPlugins = webPlugins.Take(webPluginConfigSettings.MaxCount).ToList();
        }

        return webPlugins;
    }

    private async Task<List<WebPlugin>> GetWebPluginsFromCacheAsync(int tenantId, Guid? owner = null)
    {
        var key = GetCacheKey(tenantId, owner);

        var webPlugins = await _cache.GetOrSetAsync<List<WebPlugin>>(key, async (ctx, token) =>
        {
            var webPlugins = await GetWebPluginsFromStorageAsync(tenantId, owner);

            if (!owner.HasValue)
            {
                ctx.Tags = [CacheExtention.GetWebPluginsTag(tenantId)];
            }

            return ctx.Modified(webPlugins);

        }, opt => opt.Duration = TimeSpan.FromHours(1));

        return webPlugins;
    }

    private async Task<List<WebPlugin>> GetWebPluginsFromStorageAsync(int tenantId, Guid? owner = null)
    {
        var webPlugins = new List<WebPlugin>();

        var system = tenantId == Tenant.DefaultTenant;

        var storage = await GetPluginStorageAsync(tenantId, owner.HasValue);

        var basePath = GetBasePath(owner);

        var urlTemplate = await GetPluginUrlTemplateAsync(storage, basePath);

        var configFiles = await storage.ListFilesRelativeAsync(string.Empty, basePath, ConfigFileName, true).ToArrayAsync();

        foreach (var path in configFiles.Where(IsPluginConfigPath))
        {
            try
            {
                var webPlugin = await ReadWebPluginConfigAsync(storage, Path.Combine(basePath, path));

                PrepareStoredPlugin(webPlugin, system, owner);

                webPlugin.Url = string.Format(urlTemplate, webPlugin.Name) + GetUrlHash(webPlugin);

                if (await storage.IsFileAsync(Path.Combine(basePath, webPlugin.Name, PluginCssFileName)))
                {
                    webPlugin.CssUrl = webPlugin.Url.Replace(PluginFileName, PluginCssFileName);
                }

                webPlugins.Add(webPlugin);
            }
            catch (Exception e)
            {
                log.ErrorWithException(e);
            }
        }

        return webPlugins;
    }

    private static async Task<WebPlugin> ReadWebPluginConfigAsync(IDataStore storage, string path)
    {
        await using var readStream = await storage.GetReadStreamAsync(path);

        using var reader = new StreamReader(readStream);

        var configContent = await reader.ReadToEndAsync();

        return JsonSerializer.Deserialize<WebPlugin>(configContent, _configJsonOptions);
    }

    // For plugin files replaced in the storage bypassing the upload: the cached list is reset only when the version
    // in the cache differs from the manifest in the storage, so the call cannot be used to flush the cache at will
    public async Task<(WebPlugin WebPlugin, bool Refreshed)> RefreshWebPluginAsync(int tenantId, string name)
    {
        DemandWebPlugins();

        name = name?.ToLowerInvariant();

        if (!IsValidName(name))
        {
            throw new ItemNotFoundException(Resource.ErrorWebPluginNotFound);
        }

        var refreshed = false;

        foreach (var pluginsTenantId in (int[])[Tenant.DefaultTenant, tenantId])
        {
            if (await IsCachedWebPluginOutdatedAsync(pluginsTenantId, name))
            {
                await ResetWebPluginsCacheAsync(pluginsTenantId);

                refreshed = true;
            }
        }

        var webPlugin = await GetWebPluginByNameAsync(tenantId, name);

        if (refreshed)
        {
            await SendWebPluginChangeAsync(webPlugin, webPlugin.Enabled);
        }

        return (webPlugin, refreshed);
    }

    private async Task<bool> IsCachedWebPluginOutdatedAsync(int tenantId, string name)
    {
        var cachedWebPlugin = (await GetWebPluginsFromCacheAsync(tenantId))
            .Find(x => x.Name.Equals(name, StringComparison.InvariantCultureIgnoreCase));

        var storage = await GetPluginStorageAsync(tenantId);

        var path = Path.Combine(name, ConfigFileName);

        WebPlugin storedWebPlugin = null;

        if (await storage.IsFileAsync(path))
        {
            try
            {
                storedWebPlugin = await ReadWebPluginConfigAsync(storage, path);
            }
            catch (Exception e)
            {
                // a broken manifest is skipped by the list as well
                log.ErrorWithException(e);
            }
        }

        if (cachedWebPlugin is null || storedWebPlugin is null)
        {
            return cachedWebPlugin is not null || storedWebPlugin is not null;
        }

        return !string.Equals(cachedWebPlugin.Version, storedWebPlugin.Version, StringComparison.Ordinal);
    }

    public async Task<WebPlugin> GetWebPluginByNameAsync(int tenantId, string name)
    {
        var webPlugins = await GetWebPluginsAsync(tenantId);

        var webPlugin = webPlugins.Find(x => x.Name.Equals(name, StringComparison.InvariantCultureIgnoreCase)) ?? throw new ItemNotFoundException(Resource.ErrorWebPluginNotFound);

        return webPlugin;
    }

    public Task<WebPlugin> UpdateWebPluginAsync(int tenantId, string name, bool enabled, string settings, bool personal = false, Func<WebPlugin, Task> validateChange = null)
    {
        return RunForOwnerAsync(tenantId, personal ? authContext.CurrentAccount.ID : null, () => UpdateWebPluginByNameAsync(tenantId, name, enabled, settings, personal, validateChange));
    }

    private async Task<WebPlugin> UpdateWebPluginByNameAsync(int tenantId, string name, bool enabled, string settings, bool personal, Func<WebPlugin, Task> validateChange)
    {
        var webPlugin = personal
            ? await GetPersonalWebPluginByNameAsync(tenantId, name)
            : await GetWebPluginByNameAsync(tenantId, name);

        if (personal && (enabled || (settings ?? "") != (await GetWebPluginSettingsAsync(webPlugin.Name, true) ?? "")) &&
            await IsDevToolsLimitedForCurrentUserAsync())
        {
            throw new SecurityException("Developer tools are limited to administrators");
        }

        if (validateChange != null)
        {
            await validateChange(webPlugin);
        }

        return await UpdateWebPluginAsync(webPlugin, enabled, settings);
    }

    private async Task<string> GetWebPluginSettingsAsync(string name, bool personal)
    {
        var webPluginSettings = await LoadWebPluginSettingsAsync(personal);

        var enabledPlugins = webPluginSettings?.EnabledPlugins ?? [];

        if (enabledPlugins.TryGetValue(name, out var webPluginState))
        {
            try
            {
                return string.IsNullOrEmpty(webPluginState.Settings) ? null : await instanceCrypto.DecryptAsync(webPluginState.Settings);
            }
            catch (Exception e)
            {
                log.ErrorWithException(e);
            }
        }

        return null;
    }

    private async Task<WebPlugin> UpdateWebPluginAsync(WebPlugin webPlugin, bool enabled, string settings)
    {
        var webPluginSettings = CopyForChange(await LoadWebPluginSettingsAsync(webPlugin.Personal));

        var enabledPlugins = webPluginSettings?.EnabledPlugins ?? [];

        var encryptedSettings = string.IsNullOrEmpty(settings) ? null : await instanceCrypto.EncryptAsync(settings);

        if (enabled || encryptedSettings != null || webPlugin.System)
        {
            var webPluginState = new WebPluginState(enabled, encryptedSettings);

            enabledPlugins[webPlugin.Name] = webPluginState;
        }
        else
        {
            settings = null;

            enabledPlugins.Remove(webPlugin.Name);
        }

        webPluginSettings.EnabledPlugins = enabledPlugins.Count != 0 ? enabledPlugins : null;

        await SaveWebPluginSettingsAsync(webPluginSettings, webPlugin.Personal);

        webPlugin.Enabled = enabled;
        webPlugin.Settings = settings;

        await SendWebPluginChangeAsync(webPlugin, enabled);

        return webPlugin;
    }

    private async Task RemoveWebPluginStateAsync(WebPlugin webPlugin)
    {
        var webPluginSettings = CopyForChange(await LoadWebPluginSettingsAsync(webPlugin.Personal));

        if (webPluginSettings.EnabledPlugins?.Remove(webPlugin.Name) == true)
        {
            webPluginSettings.EnabledPlugins = webPluginSettings.EnabledPlugins.Count != 0 ? webPluginSettings.EnabledPlugins : null;

            await SaveWebPluginSettingsAsync(webPluginSettings, webPlugin.Personal);
        }

        webPlugin.Enabled = false;
        webPlugin.Settings = null;
    }

    private async Task SendWebPluginChangeAsync(WebPlugin webPlugin, bool enabled)
    {
        if (webPlugin.Personal)
        {
            await SendPersonalWebPluginChangeAsync(authContext.CurrentAccount.ID, webPlugin.Name, enabled);

            return;
        }

        try
        {
            await quotaSocketManager.ChangeWebPlugin(webPlugin.Name, enabled);
        }
        catch (Exception e)
        {
            log.WarningWebPluginChangeNotSent(webPlugin.Name, e);
        }
    }

    public Task<WebPlugin> DeleteWebPluginAsync(int tenantId, string name, bool personal = false)
    {
        return RunForOwnerAsync(tenantId, personal ? authContext.CurrentAccount.ID : null, () => DeleteWebPluginByNameAsync(tenantId, name, personal));
    }

    private async Task<WebPlugin> DeleteWebPluginByNameAsync(int tenantId, string name, bool personal)
    {
        WebPlugin webPlugin;

        if (personal)
        {
            webPlugin = await GetPersonalWebPluginByNameAsync(tenantId, name);
        }
        else
        {
            DemandWebPlugins(delete: true);

            webPlugin = await GetWebPluginByNameAsync(tenantId, name);

            if (webPlugin.System && !coreBaseSettings.Standalone)
            {
                throw new InvalidOperationException(Resource.ErrorWebPluginForbiddenSystem);
            }
        }

        var owner = personal ? authContext.CurrentAccount.ID : (Guid?)null;

        var storageTenantId = webPlugin.System ? Tenant.DefaultTenant : tenantId;

        var storage = await GetPluginStorageAsync(storageTenantId, personal);

        var pluginPath = Path.Combine(GetBasePath(owner), webPlugin.Name);

        if (!await storage.IsDirectoryAsync(pluginPath))
        {
            throw new ItemNotFoundException(Resource.ErrorWebPluginNotFound);
        }

        await RemoveWebPluginStateAsync(webPlugin);

        try
        {
            await storage.DeleteDirectoryAsync(pluginPath);
        }
        finally
        {
            await ResetWebPluginsCacheAsync(storageTenantId, owner);
        }

        await SendWebPluginChangeAsync(webPlugin, false);

        return webPlugin;
    }


    internal static void AnalyzeZip(ZipArchive zip, long maxFileSize, long maxEntriesCount, long maxCompressionRatio, int maxDirectoryDepth)
    {
        if (zip.Entries.Count > maxEntriesCount)
        {
            throw new Exception("Too many entries in zip file.");
        }

        foreach (var entry in zip.Entries)
        {
            var entryName = GetEntryName(entry);

            if (string.IsNullOrWhiteSpace(entryName))
            {
                throw new Exception("Invalid entry name");
            }

            if (entryName.Contains("..") || entryName.StartsWith('/') || Path.IsPathRooted(entryName))
            {
                throw new Exception($"Unsafe path detected: {entryName}");
            }

            if (IsDirectory(entry))
            {
                continue;
            }

            if (entry.Length <= 0)
            {
                throw new Exception($"The entry {entryName} has unknown size");
            }

            if (entry.Length > maxFileSize)
            {
                throw new Exception($"The entry {entryName} exceeds the maximum size.");
            }

            if (entry.CompressedLength > 0)
            {
                var ratio = entry.Length / entry.CompressedLength;
                if (ratio > maxCompressionRatio)
                {
                    throw new Exception($"The entry {entryName} exceeds the maximum compression ratio.");
                }
            }

            var depth = entryName.Split('/').Length;
            if (depth > maxDirectoryDepth)
            {
                throw new Exception($"The entry {entryName} exceeds the maximum directory depth.");
            }
        }
    }

    /// <summary>
    /// The name of the entry as the checks, the lookup and the extraction read it, on every system: its folders are
    /// separated by a slash, also where the archive wrote a backslash, and a slash it begins with is dropped, so
    /// <c>/assets\a.png</c> is <c>assets/a.png</c>.
    /// </summary>
    internal static string GetEntryName(ZipArchiveEntry entry)
    {
        return entry.FullName.Replace('\\', '/').TrimStart('/');
    }

    /// <summary>
    /// Whether the entry is a folder: its name ends with a slash, or it carries the folder attribute of DOS, whichever
    /// system the archive names as its maker.
    /// </summary>
    internal static bool IsDirectory(ZipArchiveEntry entry)
    {
        const int directoryAttribute = 0x10;

        return entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\') || (entry.ExternalAttributes & directoryAttribute) != 0;
    }

    /// <summary>
    /// The entry of the archive with the given name, whatever the case of its letters, or null.
    /// </summary>
    internal static ZipArchiveEntry FindEntry(ZipArchive zipFile, string name)
    {
        return zipFile.Entries.FirstOrDefault(entry => string.Equals(GetEntryName(entry), name, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<(WebPlugin webPlugin, string tempPath)> SafeExtractPluginToTemp(ZipArchive zipFile, int tenantId, bool system, Guid? owner)
    {
        var rootTempDir = tempPath.GetTempPath();

        var tempDir = CrossPlatform.PathCombine(rootTempDir, Guid.NewGuid().ToString());

        while (Directory.Exists(tempDir))
        {
            tempDir = CrossPlatform.PathCombine(rootTempDir, Guid.NewGuid().ToString());
        }

        Directory.CreateDirectory(tempDir);

        try
        {
            // extract and change config file
            var configFile = FindEntry(zipFile, ConfigFileName);
            if (configFile == null)
            {
                throw new Exception($"The required entry {ConfigFileName} not found.");
            }

            var configFilePath = await ExtractEntry(configFile, tempDir);

            var configFileContent = await File.ReadAllTextAsync(configFilePath);

            var webPlugin = JsonSerializer.Deserialize<WebPlugin>(configFileContent, _uploadedConfigJsonOptions);

            if (webPlugin == null)
            {
                throw new Exception("Can't deserialize web plugin config file.");
            }

            await ValidatePlugin(webPlugin, tenantId, system, owner);

            webPlugin.CreateBy = authContext.CurrentAccount.ID;
            webPlugin.CreateOn = DateTime.UtcNow;

            ClearManifestState(webPlugin, system);
            ClearUnsafeLinks(webPlugin);

            configFileContent = JsonSerializer.Serialize(webPlugin, _uploadedConfigJsonOptions);

            await File.WriteAllTextAsync(configFilePath, configFileContent);


            // extract plugin file
            var pluginFile = FindEntry(zipFile, PluginFileName);
            if (pluginFile == null)
            {
                throw new Exception($"The required entry {PluginFileName} not found.");
            }

            await ExtractEntry(pluginFile, tempDir);


            // extract plugin css file
            var pluginCssFile = FindEntry(zipFile, PluginCssFileName);
            if (pluginCssFile != null)
            {
                await ExtractEntry(pluginCssFile, tempDir);
            }


            // extract assets
            var assetsCount = 0;
            foreach (var zipEntry in zipFile.Entries)
            {
                if (!IsDirectory(zipEntry) && GetEntryName(zipEntry).StartsWith(AssetsFolderName))
                {
                    var ext = Path.GetExtension(GetEntryName(zipEntry));

                    if (!webPluginConfigSettings.AssetExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (assetsCount++ >= webPluginConfigSettings.AssetMaxCount)
                    {
                        break;
                    }

                    await ExtractEntry(zipEntry, tempDir);
                }
            }

            return (webPlugin, tempDir);
        }
        catch (Exception)
        {
            Directory.Delete(tempDir, true);
            throw;
        }
    }

    private async Task<string> ExtractEntry(ZipArchiveEntry entry, string outputPath)
    {
        var entryPath = CrossPlatform.PathCombine(outputPath, GetEntryName(entry));

        if (IsDirectory(entry))
        {
            if (!Directory.Exists(entryPath))
            {
                Directory.CreateDirectory(entryPath);
            }

            return entryPath;
        }

        var directory = Path.GetDirectoryName(entryPath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var zipStream = await entry.OpenAsync();
        await using var outputStream = new FileStream(entryPath, FileMode.Create, FileAccess.Write);

        await ExtractWithSizeMonitoring(zipStream, outputStream, entry);

        return entryPath;
    }

    private async Task ExtractWithSizeMonitoring(Stream inputStream, Stream outputStream, ZipArchiveEntry entry)
    {
        var buffer = new byte[4096];
        long totalBytesRead = 0;
        int bytesRead;

        while ((bytesRead = await inputStream.ReadAsync(buffer)) > 0)
        {
            totalBytesRead += bytesRead;

            if (totalBytesRead > entry.Length)
            {
                throw new Exception($"The entry {entry.FullName} actual size exceeds declared size.");
            }

            if (totalBytesRead > webPluginConfigSettings.MaxSize)
            {
                throw new Exception($"The entry {entry.FullName} exceeds the maximum size.");
            }

            await outputStream.WriteAsync(buffer.AsMemory(0, bytesRead));
        }

        if (totalBytesRead != entry.Length)
        {
            throw new Exception($"The entry {entry.FullName} size mismatch: expected {entry.Length}, got {totalBytesRead}.");
        }
    }

    private async Task CopyPluginFromTempToStore(WebPlugin webPlugin, string tempPath, IDataStore storage, string basePath, ACL acl)
    {
        var pluginPath = Path.Combine(basePath, webPlugin.Name);

        if (await storage.IsDirectoryAsync(pluginPath))
        {
            await storage.DeleteDirectoryAsync(pluginPath);
        }

        var files = Directory.GetFiles(tempPath, "*", SearchOption.AllDirectories);

        foreach (var file in files)
        {
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read);
            var path = Path.Combine(pluginPath, file.Replace(tempPath, string.Empty).TrimStart('/').TrimStart('\\'));
            await storage.SaveAsync(string.Empty, path, stream, acl);
        }
    }

    private sealed class WebPluginRefusedException(string message) : ArgumentException(message);

    private sealed class WebPluginUploadIncompleteException(Exception inner)
        : Exception("The upload of the web plugin failed after it started to store the package, so the plugin may or may not be installed", inner);

    private sealed class WebPluginOwnerBusyException()
        : CustomHttpException(HttpStatusCode.Conflict, "Another change of these personal web plugins is in progress");
}
