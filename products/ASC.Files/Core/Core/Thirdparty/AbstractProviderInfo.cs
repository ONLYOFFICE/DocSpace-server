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

namespace ASC.Files.Core.Core.Thirdparty;

internal abstract class AbstractProviderInfo<TFile, TFolder, TItem, TProvider>(DisposableWrapper wrapper,
        ProviderInfoHelper providerInfoHelper)
    : IProviderInfo<TFile, TFolder, TItem>
    where TFile : class, TItem
    where TFolder : class, TItem
    where TItem : class
    where TProvider : Consumer, IOAuthProvider, new()
{
    public abstract Selector Selector { get; }
    public abstract ProviderFilter ProviderFilter { get; }
    public virtual bool MutableEntityId => false;

    /// <summary>
    /// True for a storage whose listing and writes return, for an entry, what a read of that entry's id returns.
    /// The folders of a listing and the entry a write returns are then cached as that read's answer, so the read
    /// that follows does not ask the storage for the same entry again.
    /// </summary>
    protected virtual bool ReturnsReadEntries => false;

    internal readonly ProviderInfoHelper ProviderInfoHelper = providerInfoHelper;

    public DateTime CreateOn { get; set; }
    public DateTime ModifiedOn { get; set; }
    public string CustomerTitle { get; set; }
    public string FolderId { get; set; }
    public FolderType FolderType { get; set; }
    public bool HasLogo { get; set; }
    public int ProviderId { get; set; }
    public Guid Owner { get; set; }
    public bool Private { get; set; }
    public string ProviderKey { get; set; }
    public string RootFolderId => $"{Selector.Id}-" + ProviderId;
    public FolderType RootFolderType { get; set; }
    public AuthData AuthData { get; set; }
    public string Color { get; set; }
    public string Cover { get; set; }
    private bool StorageOpened => wrapper.TryGetStorage(ProviderId, out var storage) && storage.IsOpened;

    public Task<IThirdPartyStorage<TFile, TFolder, TItem>> StorageAsync
    {
        get
        {
            if (!wrapper.TryGetStorage<IThirdPartyStorage<TFile, TFolder, TItem>>(ProviderId, out var storage) || !storage.IsOpened)
            {
                return wrapper.CreateStorageAsync<IThirdPartyStorage<TFile, TFolder, TItem>, TProvider>(AuthData, ProviderId);
            }

            return Task.FromResult(storage);
        }
    }

    public async Task<bool> CheckAccessAsync()
    {
        var storage = await StorageAsync;

        return await storage.CheckAccessAsync();
    }

    public void Dispose()
    {
        if (StorageOpened)
        {
            StorageAsync.Result.Close();
        }
    }

    public Task InvalidateStorageAsync()
    {
        wrapper?.Dispose();

        return CacheResetAsync();
    }

    public void UpdateTitle(string newtitle)
    {
        CustomerTitle = newtitle;
    }

    public Task CacheResetAsync(string id = null, bool? isFile = null)
    {
        return ProviderInfoHelper.CacheResetAsync(Selector.Id, ProviderId, id, isFile);
    }

    public async Task<TFile> GetFileAsync(string fileId)
    {
        var storage = await StorageAsync;

        return await ProviderInfoHelper.GetFileAsync(storage, ProviderId, fileId, Selector.Id);
    }

    public async Task<TFolder> CreateFolderAsync(string title, string folderId, Func<TFolder, string> idSelector)
    {
        var storage = await StorageAsync;

        return await ProviderInfoHelper.CreateFolderAsync(storage, ProviderId, title, folderId, Selector.Id, idSelector);
    }

    public async Task<TFolder> GetFolderAsync(string folderId)
    {
        var storage = await StorageAsync;

        return await ProviderInfoHelper.GetFolderAsync(storage, ProviderId, folderId, Selector.Id);
    }

    public async Task<List<TItem>> GetItemsAsync(string folderId, Func<TItem, string> idSelector, Func<TItem, bool> isFile)
    {
        var storage = await StorageAsync;

        return await ProviderInfoHelper.GetItemsAsync(storage, ProviderId, folderId, Selector.Id, idSelector, isFile,
            onListed: ReturnsReadEntries ? items => CacheListedFoldersAsync(items, idSelector, isFile) : null);
    }

    public Task CacheFileAsync(TFile file, string fileId)
    {
        return ReturnsReadEntries && file != null
            ? ProviderInfoHelper.SetFileAsync(ProviderId, fileId, Selector.Id, file)
            : Task.CompletedTask;
    }

    public Task CacheFolderAsync(TFolder folder, string folderId)
    {
        return ReturnsReadEntries && folder != null
            ? ProviderInfoHelper.SetFolderAsync(ProviderId, folderId, Selector.Id, folder)
            : Task.CompletedTask;
    }

    // Building the answer of a listing reads each listed folder by its id (its parents are walked from the folder
    // itself), which was one request to the storage per subfolder; the listing already holds those entries.
    private async Task CacheListedFoldersAsync(List<TItem> items, Func<TItem, string> idSelector, Func<TItem, bool> isFile)
    {
        foreach (var item in items)
        {
            if (!isFile(item) && item is TFolder folder)
            {
                await ProviderInfoHelper.SetFolderAsync(ProviderId, idSelector(item), Selector.Id, folder);
            }
        }
    }
}

[Singleton]
public class ProviderInfoHelper(IFusionCacheProvider cacheProvider)
{
    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();
    private readonly TimeSpan _cacheExpiration = TimeSpan.FromMinutes(1);

    internal async Task CacheResetAsync(string selector, int thirdId, string id = null, bool? isFile = null)
    {
        // First, so that a listing that is waiting for the storage finds its mark gone before it could keep the
        // folders it was answered: those may be the ones this reset is about.
        await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetProviderListingTag(selector, thirdId));

        if (id == null)
        {
            await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetProviderTag(selector, thirdId));
        }
        else
        {
            if (isFile.HasValue)
            {
                if (isFile.Value)
                {
                    await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetProviderFileTag(selector, thirdId, id));
                }
                else
                {
                    await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetProviderFolderTag(selector, thirdId, id));
                }
            }
            else
            {
                await _cache.RemoveByTagAndNotifyAsync(CacheExtention.GetProviderFolderItemsTag(selector, thirdId, id));
            }
        }
    }

    internal async ValueTask<TFile> GetFileAsync<TFile>(IThirdPartyFileStorage<TFile> storage, int id, string fileId, string selector) where TFile : class
    {
        var file = await _cache.GetOrSetAsync<TFile>(GetFileCacheKey(selector, id, fileId), async (ctx, token) =>
        {
            var file = await storage.GetFileAsync(fileId);

            return ctx.Modified(file);
        }, SetupOptions,
        [CacheExtention.GetProviderTag(selector, id), CacheExtention.GetProviderFileTag(selector, id, fileId)]);

        return file;
    }

    internal async Task<TFolder> CreateFolderAsync<TFolder>(IThirdPartyFolderStorage<TFolder> storage, int id, string title, string folderId, string selector,
        Func<TFolder, string> idSelector) where TFolder : class
    {
        var folder = await storage.CreateFolderAsync(title, folderId);
        if (folder == null)
        {
            return null;
        }

        await _cache.SetAsync(GetFolderCacheKey(selector, id, idSelector(folder)), folder, _cacheExpiration,
            [CacheExtention.GetProviderTag(selector, id), CacheExtention.GetProviderFolderTag(selector, id, idSelector(folder))]);

        return folder;
    }

    internal async Task<TFolder> GetFolderAsync<TFolder>(IThirdPartyFolderStorage<TFolder> storage, int id, string folderId, string selector) where TFolder : class
    {
        var folder = await _cache.GetOrSetAsync<TFolder>(GetFolderCacheKey(selector, id, folderId), async (ctx, token) =>
        {
            var folder = await storage.GetFolderAsync(folderId);

            return ctx.Modified(folder);
        }, SetupOptions,
        [CacheExtention.GetProviderTag(selector, id), CacheExtention.GetProviderFolderTag(selector, id, folderId)]);

        return folder;
    }

    internal async Task<List<TItem>> GetItemsAsync<TItem>(IThirdPartyItemStorage<TItem> storage, int id, string folderId, string selector,
        Func<TItem, string> idSelector, Func<TItem, bool> isFile, bool? folder = null, Func<List<TItem>, Task> onListed = null) where TItem : class
    {
        var key = $"{selector}-" + id + "-" + folderId;

        if (folder.HasValue)
        {
            key += folder.Value ? "-d" : "-f";
        }

        var items = await _cache.GetOrSetAsync<List<TItem>>(key, async (ctx, token) =>
        {
            List<TItem> items;

            // The folders of the answer are kept as the answers of reads of their ids (onListed). A reset of an entry
            // of this storage that comes while the storage is asked may be about one of them (it was deleted or
            // renamed meanwhile), and the entry kept after it would answer until it expires. The mark is set before
            // the request and every reset of the storage removes it: without it the folders are not kept.
            var listingMark = onListed != null ? GetListingMarkKey(selector, id) : null;
            if (listingMark != null)
            {
                await _cache.SetAsync(listingMark, true, _cacheExpiration, [CacheExtention.GetProviderListingTag(selector, id)]);
            }
            if (folder != null && storage is IGoogleDriveItemStorage<TItem> googleStorage)
            {
                items = await googleStorage.GetItemsAsync(folderId, folder);
            }
            else
            {
                items = await storage.GetItemsAsync(folderId);
            }

            var tags = new List<string>
            {
                CacheExtention.GetProviderTag(selector, id),
                CacheExtention.GetProviderFolderTag(selector, id, folderId),
                CacheExtention.GetProviderFolderItemsTag(selector, id, folderId)
            };

            foreach (var item in items)
            {
                if (isFile(item))
                {
                    tags.Add(CacheExtention.GetProviderFileTag(selector, id, idSelector(item)));
                }
                else
                {
                    tags.Add(CacheExtention.GetProviderFolderTag(selector, id, idSelector(item)));
                }
            }

            ctx.Tags = tags.ToArray();

            if (listingMark != null)
            {
                var noResetMeanwhile = (await _cache.TryGetAsync<bool>(listingMark)).HasValue;
                await _cache.RemoveAsync(listingMark);

                if (noResetMeanwhile)
                {
                    await onListed(items);
                }
            }
            return ctx.Modified(items);
        }, SetupOptions);

        return items;
    }

    /// <summary>
    /// Keeps a file entry the storage has just returned as the cached answer of a read of its id, with the options
    /// and the tags that read gives it. Like a factory fill, it stays in this process: the entry options of the
    /// "memory" cache skip the distributed level and the backplane notifications
    /// (`ProviderInfoEntryCacheTests::MemoryCache_EntryOptionsOfAFill_SkipTheDistributedLevelAndTheBackplane`).
    /// </summary>
    internal async Task SetFileAsync<TFile>(int id, string fileId, string selector, TFile file) where TFile : class
    {
        await _cache.SetAsync(GetFileCacheKey(selector, id, fileId), file, SetupOptions,
            [CacheExtention.GetProviderTag(selector, id), CacheExtention.GetProviderFileTag(selector, id, fileId)]);
    }

    /// <summary>
    /// Keeps a folder entry the storage has just returned as the cached answer of a read of its id, with the
    /// options and the tags that read gives it. Like a factory fill, it stays in this process (see
    /// <see cref="SetFileAsync"/>).
    /// </summary>
    internal async Task SetFolderAsync<TFolder>(int id, string folderId, string selector, TFolder folder) where TFolder : class
    {
        await _cache.SetAsync(GetFolderCacheKey(selector, id, folderId), folder, SetupOptions,
            [CacheExtention.GetProviderTag(selector, id), CacheExtention.GetProviderFolderTag(selector, id, folderId)]);
    }

    private static string GetFileCacheKey(string selector, int id, string fileId)
    {
        return $"{selector}f-" + id + "-" + fileId;
    }

    private static string GetListingMarkKey(string selector, int id)
    {
        return $"{selector}listing-" + id + "-" + Guid.NewGuid().ToString("N");
    }

    private static string GetFolderCacheKey(string selector, int id, string folderId)
    {
        return $"{selector}d-" + id + "-" + folderId;
    }

    private void SetupOptions(FusionCacheEntryOptions options)
    {
        _ = options
            .SetDuration(_cacheExpiration)
            .SetFailSafe(true, TimeSpan.FromMinutes(5))
            .SetFactoryTimeouts(softTimeout: TimeSpan.FromSeconds(5));
    }
}

[Transient]
public class DisposableWrapper(IServiceProvider serviceProvider, OAuth20TokenHelper oAuth20TokenHelper)
    : IDisposable
{
    private readonly ConcurrentDictionary<int, IThirdPartyStorage> _storages = new();

    public void Dispose()
    {
        foreach (var (key, storage) in _storages)
        {
            storage.Close();
            _storages.Remove(key, out _);
        }
    }

    internal Task<T> CreateStorageAsync<T, T1>(AuthData authData, int id)
        where T : IThirdPartyStorage
        where T1 : Consumer, IOAuthProvider, new()
    {
        if (TryGetStorage<T>(id, out var storage) && storage.IsOpened)
        {
            return Task.FromResult(storage);
        }

        return InternalCreateStorageAsync<T, T1>(authData, id);
    }

    internal bool TryGetStorage<T>(int providerId, out T storage)
    {
        var result = _storages.TryGetValue(providerId, out var s);
        storage = (T)s;
        return result;
    }

    internal bool TryGetStorage(int providerId, out IThirdPartyStorage storage)
    {
        return _storages.TryGetValue(providerId, out storage);
    }

    private async ValueTask<OAuth20Token> CheckTokenAsync<T>(OAuth20Token token, int id) where T : Consumer, IOAuthProvider, new()
    {
        if (token == null)
        {
            throw new UnauthorizedAccessException("Cannot create third party session with given token");
        }

        if (!token.IsExpired)
        {
            return token;
        }

        token = oAuth20TokenHelper.RefreshToken<T>(token);

        var dbDao = serviceProvider.GetService<ProviderAccountDao>();
        await dbDao.UpdateProviderInfoAsync(id, new AuthData(token: token.ToJson()));

        return token;
    }

    private async Task<T> InternalCreateStorageAsync<T, T1>(AuthData authData, int id)
        where T : IThirdPartyStorage
        where T1 : Consumer, IOAuthProvider, new()
    {
        var storage = serviceProvider.GetService<T>();

        if (storage.AuthScheme == AuthScheme.OAuth)
        {
            authData.Token = await CheckTokenAsync<T1>(authData.Token, id);
        }

        storage.Open(authData);

        _storages.TryAdd(id, storage);

        return storage;
    }
}