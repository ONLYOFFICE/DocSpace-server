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

using ASC.Files.Core.Configuration;

namespace ASC.Web.Files.Classes;

[Singleton]
public class GlobalNotify
{
    private ILogger Logger { get; set; }
    private readonly ICacheNotify<AscCacheItem> _notify;
    private readonly ICacheNotify<ClearMyFolderItem> _notifyMyFolder;

    public GlobalNotify(ICacheNotify<AscCacheItem> notify, ICacheNotify<ClearMyFolderItem> notifyMyFolder, ILoggerFactory loggerFactory, CoreBaseSettings coreBaseSettings)
    {
        _notify = notify;
        _notifyMyFolder = notifyMyFolder;
        Logger = loggerFactory.CreateLogger("ASC.Files");
        if (coreBaseSettings.Standalone)
        {
            ClearCache();
        }
        ClearMyFolderCache();
    }

    private void ClearMyFolderCache()
    {
        try
        {
            _notifyMyFolder.Subscribe(r =>
            {
                try
                {
                    GlobalFolder.UserRootFolderCache.Remove(r.Key, out _);
                }
                catch (Exception e)
                {
                    Logger.CriticalClearCacheAction(e);
                }
            }, CacheNotifyAction.Remove);
        }
        catch (Exception e)
        {
            Logger.CriticalClearCacheSubscribe(e);
        }
    }

    private void ClearCache()
    {
        try
        {
            _notify.Subscribe(_ =>
            {
                try
                {
                    GlobalFolder.ProjectsRootFolderCache.Clear();
                    GlobalFolder.UserRootFolderCache.Clear();
                    GlobalFolder.CommonFolderCache.Clear();
                    GlobalFolder.ShareFolderCache.Clear();
                    GlobalFolder.RecentFolderCache.Clear();
                    GlobalFolder.FavoritesFolderCache.Clear();
                    GlobalFolder.TemplatesFolderCache.Clear();
                    GlobalFolder.PrivacyFolderCache.Clear();
                    GlobalFolder.TrashFolderCache.Clear();
                }
                catch (Exception e)
                {
                    Logger.CriticalClearCacheAction(e);
                }
            }, CacheNotifyAction.Any);
        }
        catch (Exception e)
        {
            Logger.CriticalClearCacheSubscribe(e);
        }
    }
}

[EnumExtensions]
public enum ThumbnailExtension
{
    bmp,
    gif,
    jpg,
    png,
    pbm,
    tiff,
    tga,
    webp
}

[EnumExtensions]
public enum DocThumbnailExtension
{
    bmp,
    gif,
    jpg,
    png
}

[Scope]
public partial class Global(
    IConfiguration configuration,
    AuthContext authContext,
    UserManager userManager,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    CustomNamingPeople customNamingPeople,
    FileSecurityCommon fileSecurityCommon,
    IDistributedLockProvider distributedLockProvider)
{
    private DocThumbnailExtension? _docThumbnailExtension;
    public DocThumbnailExtension DocThumbnailExtension
    {
        get
        {
            if (_docThumbnailExtension.HasValue)
            {
                return _docThumbnailExtension.Value;
            }

            if (!DocThumbnailExtensionExtensions.TryParse(configuration["files:thumbnail:docs-exts"] ?? "jpg", true, out var fromConfig))
            {
                fromConfig = DocThumbnailExtension.jpg;
            }

            _docThumbnailExtension = fromConfig;
            return fromConfig;
        }
    }

    private ThumbnailExtension? _thumbnailExtension;
    public ThumbnailExtension ThumbnailExtension
    {
        get
        {
            if (_thumbnailExtension.HasValue)
            {
                return _thumbnailExtension.Value;
            }

            if (!ThumbnailExtensionExtensions.TryParse(configuration["files:thumbnail:exts"] ?? "webp", true, out var fromConfig))
            {
                fromConfig = ThumbnailExtension.jpg;
            }

            _thumbnailExtension = fromConfig;
            return fromConfig;
        }
    }

    public List<string> ImageThumbnailExtension
    {
        get
        {
            if (field != null)
            {
                return field;
            }

            field = configuration.GetSection("files:thumbnail:img-exts").Get<List<string>>() ?? [".bmp", ".gif", ".jpeg", ".jpg", ".pbm", ".png", ".tiff", ".tif", ".tga", ".webp", ".heic", ".heif"];
            return field;
        }
    }

    public const int MaxTitle = 170;

    private static readonly Regex _invalidTitleChars = new("[\t*\\+:\"<>?|\\\\/\\p{Cs}]");

    public bool EnableUploadFilter => bool.TrueString.Equals(configuration["files:upload-filter"] ?? "false", StringComparison.InvariantCultureIgnoreCase);

    public TimeSpan StreamUrlExpire
    {
        get
        {
            int.TryParse(configuration["files:stream-url-minute"], out var validateTimespan);
            if (validateTimespan <= 0)
            {
                validateTimespan = 16;
            }

            return TimeSpan.FromMinutes(validateTimespan);
        }
    }

    public Task<bool> IsDocSpaceAdministratorAsync => fileSecurityCommon.IsDocSpaceAdministratorAsync(authContext.CurrentAccount.ID);


    public static string ReplaceInvalidCharsAndTruncate(string title)
    {
        if (string.IsNullOrEmpty(title))
        {
            return title;
        }

        title = title.Trim();
        if (MaxTitle < title.Length)
        {
            var pos = title.LastIndexOf('.');
            if (MaxTitle - 20 < pos)
            {
                title = title[..(MaxTitle - (title.Length - pos))] + title[pos..];
            }
            else
            {
                title = title[..MaxTitle];
            }
        }

        return _invalidTitleChars.Replace(title, "_");
    }

    public async Task<string> GetUserNameAsync(Guid userId, bool alive = false)
    {
        if (userId.Equals(authContext.CurrentAccount.ID))
        {
            return FilesCommonResource.Author_Me;
        }

        if (userId.Equals(ASC.Core.Configuration.Constants.Guest.ID))
        {
            return FilesCommonResource.Guest;
        }

        var userInfo = await userManager.GetUsersAsync(userId);
        if (userInfo.Equals(Constants.LostUser))
        {
            return alive ? FilesCommonResource.Guest : await customNamingPeople.Substitute<FilesCommonResource>("ProfileRemoved");
        }

        return userInfo.DisplayUserName(false, displayUserSettingsHelper);
    }

    /// <summary>
    /// The first free title for an entry of a folder: the requested one, or the requested one with " (N)". The title
    /// is free when it is chosen and is not kept for the caller: another request may write an entry with it before
    /// the caller writes its own. A caller that must not share the title writes its entry under
    /// <see cref="AcquireAvailableTitleLockAsync"/> and chooses the title there with <see cref="FindAvailableTitleAsync"/>.
    /// </summary>
    public async Task<string> GetAvailableTitleAsync<T>(string requestTitle, T parentFolderId, Func<string, T, Task<bool>> isExist, FileEntryType fileEntryType)
    {
        await using (await AcquireAvailableTitleLockAsync(parentFolderId))
        {
            return await FindAvailableTitleAsync(requestTitle, parentFolderId, isExist, fileEntryType);
        }
    }

    /// <summary>
    /// The lock <see cref="GetAvailableTitleAsync"/> makes its choice under. Held until the entry is written, it makes
    /// the choice and the write one step for the other holders.
    /// </summary>
    public Task<IDistributedLockHandle> AcquireAvailableTitleLockAsync<T>(T parentFolderId)
    {
        return distributedLockProvider.TryAcquireFairLockAsync($"{nameof(GetAvailableTitleAsync)}_{parentFolderId}");
    }

    /// <summary>
    /// The choice <see cref="GetAvailableTitleAsync"/> makes, without its lock: for a caller that holds
    /// <see cref="AcquireAvailableTitleLockAsync"/> itself.
    /// </summary>
    public static async Task<string> FindAvailableTitleAsync<T>(string requestTitle, T parentFolderId, Func<string, T, Task<bool>> isExist, FileEntryType fileEntryType)
    {
        if (!await isExist(requestTitle, parentFolderId))
        {
            return requestTitle;
        }

        var re = MyRegex();

        var insertIndex = requestTitle.Length;
        if (fileEntryType == FileEntryType.File && requestTitle.LastIndexOf('.') != -1)
        {
            insertIndex = requestTitle.LastIndexOf('.');
        }

        requestTitle = requestTitle.Insert(insertIndex, " (1)");

        while (await isExist(requestTitle, parentFolderId))
        {
            requestTitle = re.Replace(requestTitle, MatchEvaluator);
        }

        return requestTitle;
    }

    private static string MatchEvaluator(Match match)
    {
        var index = Convert.ToInt32(match.Groups[2].Value);
        var staticText = match.Value[$" ({index})".Length..];

        return $" ({index + 1}){staticText}";
    }

    [GeneratedRegex(@"( \(((?<index>[0-9])+)\)(\.[^\.]*)?)$")]
    private static partial Regex MyRegex();
}

[Scope]
public class GlobalStore(StorageFactory storageFactory, TenantManager tenantManager, CoreBaseSettings coreBaseSettings)
{
    public async Task<IDataStore> GetStoreAsync(bool currentTenant = true)
    {
        return await GetStoreAsync(currentTenant ? tenantManager.GetCurrentTenantId() : -1);
    }

    private readonly ConcurrentDictionary<int, IDataStore> _currentTenantStore = new();
    internal async Task<IDataStore> GetStoreAsync(int tenantId)
    {
        if (_currentTenantStore.TryGetValue(tenantId, out var result))
        {
            return result;
        }

        result = await storageFactory.GetStorageAsync(tenantId, FileConstant.StorageModule);
        _currentTenantStore.TryAdd(tenantId, result);

        return result;
    }

    public async Task<IDataStore> GetStoreTemplateAsync()
    {
        return await storageFactory.GetStorageAsync(-1, FileConstant.StorageTemplate);
    }

    public async Task<string> GetNewDocTemplatePath(IDataStore storeTemplate, CultureInfo culture = null)
    {
        var defaultPath = coreBaseSettings.CustomMode
                ? FileConstant.NewDocDefaultCustomModePath
                : FileConstant.NewDocDefaultPath;

        return await GetPathDependingOnCulture(storeTemplate, FileConstant.NewDocPath, defaultPath, culture);
    }

    public async Task<string> GetNewDocTemplatePath(IDataStore storeTemplate, string extension, CultureInfo culture = null)
    {
        return $"{await GetNewDocTemplatePath(storeTemplate, culture)}{FileConstant.NewDocFileName}{extension}";
    }

    public class DocTemplate
    {
        public string Title { get; init; }
        public string FileExtension { get; init; }
        public Func<Task<Stream>> GetStreamAsync { get; init; }
        public long FileSize { get; init; }
        public string ThumbnailPath { get; init; }
        public string FileName => Title + FileExtension;
    }

    public async Task<DocTemplate> GetNewDocTemplate(IServiceProvider serviceProvider, IDataStore storeTemplate, string extension, CultureInfo culture = null, bool ignoreTemplates = false)
    {
        if (!ignoreTemplates)
        {
            var templateSettingsHelper = serviceProvider.GetRequiredService<DefaultTemplateSettingsHelper>();
            var templateSettings = await templateSettingsHelper.GetSettingsAsync();

            var templateSetting = templateSettings.Items.FirstOrDefault(t => t.FileExtension == extension);
            if (templateSetting?.SelectedFile != null)
            {
                var fileDao = serviceProvider.GetRequiredService<IFileDao<int>>();
                var file = await fileDao.GetFileAsync(templateSetting.SelectedFile.Value);

                return new DocTemplate
                {
                    Title = file.Title,
                    FileExtension = extension,
                    FileSize = file.ContentLength,
                    GetStreamAsync = () => fileDao.GetFileStreamAsync(file)
                };
            }
        }

        var defaultPath = coreBaseSettings.CustomMode
            ? FileConstant.NewDocDefaultCustomModePath
            : FileConstant.NewDocDefaultPath;

        var path = await GetPathDependingOnCulture(storeTemplate, FileConstant.NewDocPath, defaultPath, culture);
        var filePath = $"{path}{FileConstant.NewDocFileName}{extension}";

        return await storeTemplate.IsFileAsync("", filePath)
            ? new DocTemplate
            {
                Title = Path.GetFileNameWithoutExtension(filePath),
                FileExtension = extension,
                GetStreamAsync = () => storeTemplate.GetReadStreamAsync(filePath),
                FileSize = await storeTemplate.GetFileSizeAsync(filePath),
                ThumbnailPath = filePath.Replace(Path.GetFileName(filePath), string.Empty)
            }
            : null;
    }

    public async Task<string> GetStartDocsPath(IDataStore storeTemplate, bool my, CultureInfo culture = null)
    {
        var path = await GetPathDependingOnCulture(storeTemplate, FileConstant.StartDocPath, FileConstant.StartDocDefaultPath, culture);

        return $"{path}{(my ? FileConstant.StartDocMyPath : FileConstant.StartDocCorporatePath)}";
    }

    private async Task<string> GetPathDependingOnCulture(IDataStore storeTemplate, string targetDir, string defaultSubDir, CultureInfo culture)
    {
        var path = $"{targetDir}{defaultSubDir}";

        if (culture != null)
        {
            var ciltureName = culture.ToString();

            await foreach (var dirName in storeTemplate.ListDirectoriesRelativeAsync(targetDir, false))
            {
                if (dirName.StartsWith(ciltureName))
                {
                    path = $"{targetDir}{dirName}/";
                    break;
                }
            }
        }

        return path;
    }
}

[Scope]
public class GlobalFolder(
    WebItemManager webItemManager,
    WebItemSecurity webItemSecurity,
    AuthContext authContext,
    TenantManager tenantManager,
    UserManager userManager,
    SettingsManager settingsManager,
    ILogger<GlobalFolder> logger,
    IServiceProvider serviceProvider)
{
    internal static readonly IDictionary<int, int> ProjectsRootFolderCache = new ConcurrentDictionary<int, int>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<int> GetFolderProjectsAsync(IDaoFactory daoFactory)
    {
        if (await webItemManager[WebItemManager.ProjectsProductID].IsDisabledAsync(webItemSecurity, authContext))
        {
            return 0;
        }

        var tenant = tenantManager.GetCurrentTenant();
        var folderDao = daoFactory.GetFolderDao<int>();
        if (!ProjectsRootFolderCache.TryGetValue(tenant.Id, out var result))
        {
            result = await folderDao.GetFolderIDProjectsAsync(true);

            ProjectsRootFolderCache[tenant.Id] = result;
        }

        return result;
    }

    public async ValueTask<T> GetFolderProjectsAsync<T>(IDaoFactory daoFactory)
    {
        return IdConverter.Convert<T>(await GetFolderProjectsAsync(daoFactory));
    }

    internal static readonly ConcurrentDictionary<string, int> DocSpaceFolderCache = new();

    public async ValueTask<int> GetFolderVirtualRoomsAsync(IDaoFactory daoFactory, bool createIfNotExist = true)
    {
        var key = $"vrooms/{tenantManager.GetCurrentTenantId()}";

        if (DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            return result;
        }

        result = await daoFactory.GetFolderDao<int>().GetFolderIDVirtualRooms(createIfNotExist);

        if (result != 0)
        {
            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    public async ValueTask<int> GetFolderRoomTemplatesAsync(IDaoFactory daoFactory, bool createIfNotExist = true)
    {
        var key = $"roomTemplates/{tenantManager.GetCurrentTenantId()}";

        if (DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            return result;
        }

        result = await daoFactory.GetFolderDao<int>().GetFolderIDRoomTemplatesAsync(createIfNotExist);

        if (result != default)
        {
            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    public async ValueTask<int> GetFolderDefaultTemplatesAsync(IDaoFactory daoFactory, bool createIfNotExist = true)
    {
        var key = $"defaultTemplates/{tenantManager.GetCurrentTenantId()}";

        if (DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            return result;
        }

        result = await daoFactory.GetFolderDao<int>().GetFolderIDDefaultTemplatesAsync(createIfNotExist);

        if (result != default)
        {
            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    public async ValueTask<int> GetFolderArchiveAsync(IDaoFactory daoFactory)
    {
        var key = $"archive/{tenantManager.GetCurrentTenantId()}";

        if (!DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            result = await daoFactory.GetFolderDao<int>().GetFolderIDArchive(true);

            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    public async ValueTask<int> GetFolderAiAgentsAsync(IDaoFactory daoFactory)
    {
        var key = $"aiagents/{tenantManager.GetCurrentTenantId()}";

        if (!DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            result = await daoFactory.GetFolderDao<int>().GetFolderIDAiAgentsAsync(true);

            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    public async ValueTask<int> GetFolderAiHubAsync(IDaoFactory daoFactory)
    {
        var key = $"aihub/{tenantManager.GetCurrentTenantId()}";

        if (!DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            result = await daoFactory.GetFolderDao<int>().GetFolderIDAiHubAsync(true);

            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    public async ValueTask<int> GetFolderFormsAsync(IDaoFactory daoFactory)
    {
        var key = $"forms/{tenantManager.GetCurrentTenantId()}";

        if (!DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            result = await daoFactory.GetFolderDao<int>().GetFolderIDFormsAsync(true);

            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    public async ValueTask<int> GetFolderPrivateRoomsAsync(IDaoFactory daoFactory)
    {
        var key = $"privaterooms/{tenantManager.GetCurrentTenantId()}";

        if (!DocSpaceFolderCache.TryGetValue(key, out var result))
        {
            result = await daoFactory.GetFolderDao<int>().GetFolderIDPrivateRoomsAsync(true);

            DocSpaceFolderCache[key] = result;
        }

        return result;
    }

    internal static readonly ConcurrentDictionary<string, Lazy<int>> UserRootFolderCache = new(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<int> GetFolderMyAsync(IDaoFactory daoFactory)
    {
        if (!authContext.IsAuthenticated)
        {
            return 0;
        }

        var cacheKey = $"my/{tenantManager.GetCurrentTenantId()}/{authContext.CurrentAccount.ID}";

        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            var myFolderId = UserRootFolderCache.GetOrAdd(cacheKey, _ => new Lazy<int>(() => GetFolderIdUserAsync(daoFactory).Result));
            return myFolderId.Value;
        }
        else
        {
            var myFolderId = UserRootFolderCache.GetOrAdd(cacheKey, _ => new Lazy<int>(() => GetFolderIdAndProcessFirstVisitAsync(daoFactory, true).Result));
            if (myFolderId.Value == 0)
            {
                UserRootFolderCache.Remove(cacheKey, out _);
                myFolderId = UserRootFolderCache.GetOrAdd(cacheKey, _ => new Lazy<int>(() => GetFolderIdAndProcessFirstVisitAsync(daoFactory, true).Result));
            }
            return myFolderId.Value;
        }
    }

    private static async Task<int> GetFolderIdUserAsync(IDaoFactory daoFactory)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        return await folderDao.GetFolderIDUserAsync(false);
    }

    internal static readonly IDictionary<int, int> CommonFolderCache =
            new ConcurrentDictionary<int, int>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<T> GetFolderCommonAsync<T>(IDaoFactory daoFactory)
    {
        return IdConverter.Convert<T>(await GetFolderCommonAsync(daoFactory));
    }

    public async ValueTask<int> GetFolderCommonAsync(IDaoFactory daoFactory)
    {
        var tenant = tenantManager.GetCurrentTenant();
        if (CommonFolderCache.TryGetValue(tenant.Id, out var commonFolderId))
        {
            return commonFolderId;
        }

        commonFolderId = await GetFolderIdAndProcessFirstVisitAsync(daoFactory, false);

        if (!Equals(commonFolderId, 0))
        {
            CommonFolderCache[tenant.Id] = commonFolderId;
        }

        return commonFolderId;
    }

    internal static readonly IDictionary<int, int> ShareFolderCache =
        new ConcurrentDictionary<int, int>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<int> GetFolderShareAsync(IDaoFactory daoFactory)
    {
        if (await IsOutsiderAsync)
        {
            return 0;
        }

        var tenant = tenantManager.GetCurrentTenant();
        if (!ShareFolderCache.TryGetValue(tenant.Id, out var sharedFolderId))
        {
            sharedFolderId = await daoFactory.GetFolderDao<int>().GetFolderIDShareAsync(true);

            if (!sharedFolderId.Equals(0))
            {
                ShareFolderCache[tenant.Id] = sharedFolderId;
            }
        }

        return sharedFolderId;
    }

    public async ValueTask<T> GetFolderShareAsync<T>(IDaoFactory daoFactory)
    {
        return IdConverter.Convert<T>(await GetFolderShareAsync(daoFactory));
    }

    internal static readonly IDictionary<int, int> RecentFolderCache =
        new ConcurrentDictionary<int, int>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<int> GetFolderRecentAsync(IDaoFactory daoFactory)
    {
        if (!authContext.IsAuthenticated)
        {
            return 0;
        }

        var tenant = tenantManager.GetCurrentTenant();
        if (!RecentFolderCache.TryGetValue(tenant.Id, out var recentFolderId))
        {
            var folderDao = daoFactory.GetFolderDao<int>();
            recentFolderId = await folderDao.GetFolderIDRecentAsync(true);

            if (!recentFolderId.Equals(0))
            {
                RecentFolderCache[tenant.Id] = recentFolderId;
            }
        }

        return recentFolderId;
    }

    internal static readonly IDictionary<int, int> FavoritesFolderCache =
        new ConcurrentDictionary<int, int>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<int> GetFolderFavoritesAsync(IDaoFactory daoFactory)
    {
        if (!authContext.IsAuthenticated)
        {
            return 0;
        }

        var tenant = tenantManager.GetCurrentTenant();
        if (!FavoritesFolderCache.TryGetValue(tenant.Id, out var favoriteFolderId))
        {
            var folderDao = daoFactory.GetFolderDao<int>();
            favoriteFolderId = await folderDao.GetFolderIDFavoritesAsync(true);

            if (!favoriteFolderId.Equals(0))
            {
                FavoritesFolderCache[tenant.Id] = favoriteFolderId;
            }
        }

        return favoriteFolderId;
    }

    internal static readonly IDictionary<int, int> TemplatesFolderCache =
        new ConcurrentDictionary<int, int>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<int> GetFolderTemplatesAsync(IDaoFactory daoFactory)
    {
        if (!authContext.IsAuthenticated)
        {
            return 0;
        }

        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            return 0;
        }
        var tenant = tenantManager.GetCurrentTenant();
        if (!TemplatesFolderCache.TryGetValue(tenant.Id, out var templatesFolderId))
        {
            var folderDao = daoFactory.GetFolderDao<int>();
            templatesFolderId = await folderDao.GetFolderIDTemplatesAsync(true);

            if (!templatesFolderId.Equals(0))
            {
                TemplatesFolderCache[tenant.Id] = templatesFolderId;
            }
        }

        return templatesFolderId;
    }

    internal static readonly IDictionary<string, int> PrivacyFolderCache =
        new ConcurrentDictionary<string, int>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<T> GetFolderPrivacyAsync<T>(IDaoFactory daoFactory)
    {
        return IdConverter.Convert<T>(await GetFolderPrivacyAsync(daoFactory));
    }

    public async ValueTask<int> GetFolderPrivacyAsync(IDaoFactory daoFactory)
    {
        if (!authContext.IsAuthenticated)
        {
            return 0;
        }

        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            return 0;
        }

        var cacheKey = $"privacy/{tenantManager.GetCurrentTenantId()}/{authContext.CurrentAccount.ID}";

        if (!PrivacyFolderCache.TryGetValue(cacheKey, out var privacyFolderId))
        {
            var folderDao = daoFactory.GetFolderDao<int>();
            privacyFolderId = await folderDao.GetFolderIDPrivacyAsync(true);

            if (!Equals(privacyFolderId, 0))
            {
                PrivacyFolderCache[cacheKey] = privacyFolderId;
            }
        }

        return privacyFolderId;
    }


    internal static readonly IDictionary<string, object> TrashFolderCache =
        new ConcurrentDictionary<string, object>(); /*Use SYNCHRONIZED for cross thread blocks*/

    public async ValueTask<int> GetFolderTrashAsync(IDaoFactory daoFactory)
    {
        return await GetFolderTrashAsync(daoFactory, authContext.CurrentAccount.ID);
    }

    public async ValueTask<int> GetFolderTrashAsync(IDaoFactory daoFactory, Guid userId)
    {
        var id = 0;
        if (await IsOutsiderAsync)
        {
            return id;
        }

        var cacheKey = $"trash/{tenantManager.GetCurrentTenant().Id}/{userId}";
        if (!TrashFolderCache.TryGetValue(cacheKey, out var trashFolderId))
        {
            id = authContext.IsAuthenticated ? await daoFactory.GetFolderDao<int>().GetFolderIDTrashAsync(true, userId) : 0;
            TrashFolderCache[cacheKey] = id;
        }
        else
        {
            id = (int)trashFolderId;
        }

        return id;
    }

    public void SetFolderTrashAsync(object value)
    {
        var cacheKey = $"trash/{tenantManager.GetCurrentTenantId()}/{value}";
        TrashFolderCache.Remove(cacheKey);
    }

    private async Task<int> GetFolderIdAndProcessFirstVisitAsync(IDaoFactory daoFactory, bool my)
    {
        var folderDao = (FolderDao)daoFactory.GetFolderDao<int>();

        var (id, created) = my ?
            await folderDao.GetFolderIdUserWithCreateInfoAsync(true) :
            await folderDao.GetFolderIdCommonWithCreateInfoAsync(true);

        if (!created || !(await settingsManager.LoadForDefaultTenantAsync<AdditionalWhiteLabelSettings>()).StartDocsEnabled)
        {
            return id;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = authContext.CurrentAccount.ID;

        _ = Task.Run(() => CreateSampleDocumentsAsync(serviceProvider, tenantId, userId, id, my));

        return id;
    }

    private async Task CreateSampleDocumentsAsync(IServiceProvider sProvider, int tenantId, Guid userId, int folderId, bool my)
    {
        try
        {
            await using var scope = sProvider.CreateAsyncScope();

            var tManager = scope.ServiceProvider.GetRequiredService<TenantManager>();
            var securityContext = scope.ServiceProvider.GetRequiredService<SecurityContext>();

            await tManager.SetCurrentTenantAsync(tenantId);
            await securityContext.AuthenticateMeWithoutCookieAsync(userId);

            var uManager = scope.ServiceProvider.GetRequiredService<UserManager>();
            var culture = my ? (await uManager.GetUsersAsync(userId)).GetCulture() : tManager.GetCurrentTenant().GetCulture();

            var globalStore = scope.ServiceProvider.GetRequiredService<GlobalStore>();
            var storeTemplate = await globalStore.GetStoreTemplateAsync();

            var path = await globalStore.GetStartDocsPath(storeTemplate, my, culture);

            var fileMarker = scope.ServiceProvider.GetRequiredService<FileMarker>();
            var fileDao = (FileDao)scope.ServiceProvider.GetRequiredService<IFileDao<int>>();
            var folderDao = (FolderDao)scope.ServiceProvider.GetRequiredService<IFolderDao<int>>();
            var socketManager = scope.ServiceProvider.GetRequiredService<SocketManager>();

            await SaveSampleDocumentsAsync(scope.ServiceProvider, fileMarker, folderDao, fileDao, socketManager, folderId, path, storeTemplate);
        }
        catch (Exception e)
        {
            logger.ErrorCreateSampleDocuments(e);
        }
    }

    private async Task SaveSampleDocumentsAsync(IServiceProvider sProvider, FileMarker fileMarker, FolderDao folderDao, FileDao fileDao, SocketManager socketManager,
        int folderId, string path, IDataStore storeTemplate)
    {
        var files = await storeTemplate.ListFilesRelativeAsync("", path, "*", false)
            .Where(f => FileUtility.GetFileTypeByFileName(f) is not (FileType.Audio or FileType.Video))
            .ToListAsync();

        logger.Debug($"Found {files.Count} sample documents. Path: {path}");

        foreach (var file in files)
        {
            await SaveFileAsync(sProvider, storeTemplate, fileMarker, fileDao, socketManager, path + file, folderId, files);
        }

        await foreach (var folderName in storeTemplate.ListDirectoriesRelativeAsync(path, false))
        {
            try
            {
                var folder = sProvider.GetRequiredService<Folder<int>>();
                folder.Title = folderName;
                folder.ParentId = folderId;

                var subFolderId = await folderDao.SaveFolderAsync(folder);

                var subFolder = await folderDao.GetFolderAsync(subFolderId);
                await socketManager.CreateFolderAsync(subFolder);

                await SaveSampleDocumentsAsync(sProvider, fileMarker, folderDao, fileDao, socketManager, subFolderId, path + folderName + "/", storeTemplate);
            }
            catch (Exception e)
            {
                logger.ErrorSaveSampleFolder(e);
            }
        }
    }

    private async Task SaveFileAsync(IServiceProvider sProvider, IDataStore storeTemplate, FileMarker fileMarker, FileDao fileDao, SocketManager socketManager,
        string filePath, int folderId, List<string> files)
    {
        try
        {
            var fileName = Path.GetFileName(filePath);

            foreach (var ext in Enum.GetValues<ThumbnailExtension>())
            {
                if (FileUtility.GetFileExtension(filePath) == "." + ext
                    && files.Contains(Regex.Replace(fileName, "\\." + ext + "$", "")))
                {
                    return;
                }
            }

            var newFile = sProvider.GetRequiredService<File<int>>();

            newFile.Title = fileName;
            newFile.ParentId = folderId;
            newFile.Comment = FilesCommonResource.CommentCreate;

            var fileType = FileUtility.GetFileTypeByFileName(fileName);
            if (fileType == FileType.Pdf)
            {
                newFile.Category = (int)FilterType.PdfForm;
            }

            await using (var stream = await storeTemplate.GetReadStreamAsync("", filePath))
            {
                newFile.ContentLength = stream.CanSeek ? stream.Length : await storeTemplate.GetFileSizeAsync("", filePath);
                newFile = await fileDao.SaveFileAsync(newFile, stream, false, true);
            }

            await fileMarker.MarkAsNewAsync(newFile);
            await socketManager.CreateFileAsync(newFile);
        }
        catch (Exception e)
        {
            logger.ErrorSaveSampleFile(e);
        }
    }

    private Task<bool> IsOutsiderAsync => userManager.IsOutsiderAsync(authContext.CurrentAccount.ID);
}

[Scope]
public class GlobalFolderHelper(IDaoFactory daoFactory, GlobalFolder globalFolder)
{
    public ValueTask<int> FolderProjectsAsync => globalFolder.GetFolderProjectsAsync(daoFactory);
    public ValueTask<int> FolderCommonAsync => globalFolder.GetFolderCommonAsync(daoFactory);
    public ValueTask<int> FolderMyAsync => globalFolder.GetFolderMyAsync(daoFactory);
    public ValueTask<int> FolderPrivacyAsync => globalFolder.GetFolderPrivacyAsync(daoFactory);
    public ValueTask<int> FolderRecentAsync => globalFolder.GetFolderRecentAsync(daoFactory);
    public ValueTask<int> FolderFavoritesAsync => globalFolder.GetFolderFavoritesAsync(daoFactory);
    public ValueTask<int> FolderTemplatesAsync => globalFolder.GetFolderTemplatesAsync(daoFactory);
    public ValueTask<int> FolderVirtualRoomsAsync => globalFolder.GetFolderVirtualRoomsAsync(daoFactory);
    public ValueTask<int> FolderRoomTemplatesAsync => globalFolder.GetFolderRoomTemplatesAsync(daoFactory);
    public ValueTask<int> FolderDefaultTemplatesAsync => globalFolder.GetFolderDefaultTemplatesAsync(daoFactory);
    public ValueTask<int> FolderArchiveAsync => globalFolder.GetFolderArchiveAsync(daoFactory);
    public ValueTask<int> FolderAiAgentsAsync => globalFolder.GetFolderAiAgentsAsync(daoFactory);
    public ValueTask<int> FolderAiHubAsync => globalFolder.GetFolderAiHubAsync(daoFactory);
    public ValueTask<int> FolderFormsAsync => globalFolder.GetFolderFormsAsync(daoFactory);
    public ValueTask<int> FolderPrivateRoomsAsync => globalFolder.GetFolderPrivateRoomsAsync(daoFactory);

    public async Task<T> GetFolderMyAsync<T>()
    {
        return IdConverter.Convert<T>(await FolderMyAsync);
    }

    public async ValueTask<T> GetFolderProjectsAsync<T>()
    {
        return IdConverter.Convert<T>(await FolderProjectsAsync);
    }

    public async ValueTask<T> GetFolderPrivacyAsync<T>()
    {
        return IdConverter.Convert<T>(await FolderPrivacyAsync);
    }

    public async ValueTask<int> GetFolderVirtualRooms()
    {
        return await FolderVirtualRoomsAsync;
    }

    public async ValueTask<int> GetFolderArchive()
    {
        return await FolderArchiveAsync;
    }

    public async ValueTask<int> GetFolderAiAgentsAsync()
    {
        return await FolderAiAgentsAsync;
    }

    public async ValueTask<int> GetFolderAiHubAsync()
    {
        return await FolderAiHubAsync;
    }

    public async ValueTask<int> GetFolderFormsAsync()
    {
        return await FolderFormsAsync;
    }

    public async ValueTask<int> GetFolderPrivateRoomsAsync()
    {
        return await FolderPrivateRoomsAsync;
    }

    public async ValueTask<int> GetFolderRoomTemplatesAsync()
    {
        return await FolderRoomTemplatesAsync;
    }

    public async ValueTask<int> GetFolderRoomTemplatesAsync(bool createIfNotExist)
    {
        return await globalFolder.GetFolderRoomTemplatesAsync(daoFactory, createIfNotExist);
    }

    public async ValueTask<int> GetFolderDefaultTemplatesAsync()
    {
        return await FolderDefaultTemplatesAsync;
    }

    public async ValueTask<T> GetFolderShareAsync<T>()
    {
        return IdConverter.Convert<T>(await FolderShareAsync);
    }

    public async ValueTask<T> GetFolderRecentAsync<T>()
    {
        return IdConverter.Convert<T>(await FolderRecentAsync);
    }

    public async ValueTask<T> GetFolderFavoritesAsync<T>()
    {
        return IdConverter.Convert<T>(await FolderFavoritesAsync);
    }

    public ValueTask<int> FolderShareAsync => globalFolder.GetFolderShareAsync(daoFactory);

    public void SetFolderTrashAsync(object value)
    {
        globalFolder.SetFolderTrashAsync(value);
    }
    public ValueTask<int> FolderTrashAsync => globalFolder.GetFolderTrashAsync(daoFactory);
}
