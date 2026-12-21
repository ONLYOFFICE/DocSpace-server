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
namespace ASC.Core.Common.Tests;

/// <summary>
/// The cache of the entries of a connected storage (<see cref="ProviderInfoHelper"/>, the real "memory" cache): for a
/// WebDAV storage a folder of a listing and an entry a write returned answer the read of their id that follows, so
/// that read does not ask the storage again; a reset of the entry sends the next read back to the storage; a storage
/// that does not declare that its listings and writes return what a read returns keeps asking.
/// </summary>
[Trait("Category", "Caching")]
public class ProviderInfoEntryCacheTests
{
    private const string FolderId = "/Reports";
    private const string FileId = "/notes.txt";

    [Fact]
    public async Task GetFolderAsync_FolderOfAListingOfAWebDavStorage_DoesNotAskTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreateWebDav(services);

        var items = await providerInfo.GetItemsAsync("/", GetId, IsFile);
        var folder = await providerInfo.GetFolderAsync(FolderId);

        folder.Should().BeSameAs(items.Single(r => r.Id == FolderId));
        storage.FolderReads.Should().Be(0);
    }

    [Fact]
    public async Task GetFileAsync_FileOfAListingOfAWebDavStorage_AsksTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreateWebDav(services);

        await providerInfo.GetItemsAsync("/", GetId, IsFile);
        await providerInfo.GetFileAsync(FileId);

        storage.FileReads.Should().Be(1);
    }

    [Fact]
    public async Task GetFileAsync_FileCachedAfterAWriteToAWebDavStorage_DoesNotAskTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreateWebDav(services);
        var written = new WebDavEntry { Id = FileId, DisplayName = "notes.txt", ContentLength = 12 };

        await providerInfo.CacheFileAsync(written, FileId);
        var file = await providerInfo.GetFileAsync(FileId);

        file.Should().BeSameAs(written);
        storage.FileReads.Should().Be(0);
    }

    [Fact]
    public async Task GetFolderAsync_FolderCachedAfterAWriteToAWebDavStorage_DoesNotAskTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreateWebDav(services);
        var written = new WebDavEntry { Id = FolderId, DisplayName = "Reports", IsCollection = true };

        await providerInfo.CacheFolderAsync(written, FolderId);
        var folder = await providerInfo.GetFolderAsync(FolderId);

        folder.Should().BeSameAs(written);
        storage.FolderReads.Should().Be(0);
    }

    [Fact]
    public async Task GetFolderAsync_ListedFolderAfterItsReset_AsksTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreateWebDav(services);
        await providerInfo.GetItemsAsync("/", GetId, IsFile);

        await providerInfo.CacheResetAsync(FolderId, false);
        await providerInfo.GetFolderAsync(FolderId);
        await providerInfo.GetItemsAsync("/", GetId, IsFile);

        storage.FolderReads.Should().Be(1);
        storage.Listings.Should().Be(2);
    }

    [Fact]
    public async Task GetFolderAsync_FolderOfAListingDuringWhichTheFolderWasReset_AsksTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreateWebDav(services);
        storage.WhileListing = () => providerInfo.CacheResetAsync(FolderId, false);

        await providerInfo.GetItemsAsync("/", GetId, IsFile);
        await providerInfo.GetFolderAsync(FolderId);

        storage.FolderReads.Should().Be(1, "the listed folder may be the one the reset was about");
    }

    [Fact]
    public async Task GetFileAsync_FileCachedAfterAWriteThenReset_AsksTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreateWebDav(services);
        await providerInfo.CacheFileAsync(new WebDavEntry { Id = FileId, DisplayName = "notes.txt" }, FileId);

        await providerInfo.CacheResetAsync(FileId, true);
        await providerInfo.GetFileAsync(FileId);

        storage.FileReads.Should().Be(1);
    }

    [Fact]
    public async Task GetFolderAsync_FolderOfAListingOfAStorageThatDoesNotReturnReadEntries_AsksTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreatePlain(services);

        await providerInfo.GetItemsAsync("/", GetId, IsFile);
        await providerInfo.GetFolderAsync(FolderId);

        storage.FolderReads.Should().Be(1);
    }

    [Fact]
    public async Task GetFileAsync_FileOfferedAfterAWriteToAStorageThatDoesNotReturnReadEntries_AsksTheStorage()
    {
        await using var services = CreateServices();
        var storage = services.GetRequiredService<CountingStorage>();
        var providerInfo = CreatePlain(services);

        await providerInfo.CacheFileAsync(new WebDavEntry { Id = FileId, DisplayName = "notes.txt" }, FileId);
        await providerInfo.CacheFolderAsync(new WebDavEntry { Id = FolderId, IsCollection = true }, FolderId);
        await providerInfo.GetFileAsync(FileId);
        await providerInfo.GetFolderAsync(FolderId);

        storage.FileReads.Should().Be(1);
        storage.FolderReads.Should().Be(1);
    }

    [Fact]
    public async Task MemoryCache_EntryOptionsOfAFill_SkipTheDistributedLevelAndTheBackplane()
    {
        // what "an entry kept here stays in this process" rests on: the options an entry of the "memory" cache gets
        // when a duration or a setup action is given, as the fills of ProviderInfoHelper give them
        await using var services = CreateServices();
        var cache = services.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();

        foreach (var options in new[] { cache.CreateEntryOptions(duration: TimeSpan.FromMinutes(1)), cache.CreateEntryOptions(o => o.SetDuration(TimeSpan.FromMinutes(1)).SetFailSafe(true, TimeSpan.FromMinutes(5))) })
        {
            options.SkipDistributedCacheWrite.Should().BeTrue();
            options.SkipDistributedCacheRead.Should().BeTrue();
            options.SkipBackplaneNotifications.Should().BeTrue();
        }
    }

    private static string GetId(WebDavEntry entry)
    {
        return entry.Id;
    }

    private static bool IsFile(WebDavEntry entry)
    {
        return !entry.IsCollection;
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);
        services.AddSingleton<CountingStorage>();
        services.AddSingleton<IThirdPartyStorage<WebDavEntry, WebDavEntry, WebDavEntry>>(r => r.GetRequiredService<CountingStorage>());

        return services.BuildServiceProvider();
    }

    private static WebDavProviderInfo CreateWebDav(ServiceProvider services)
    {
        return new WebDavProviderInfo(new DisposableWrapper(services, null!), new ProviderInfoHelper(services.GetRequiredService<IFusionCacheProvider>()))
        {
            ProviderId = 7,
            AuthData = new AuthData()
        };
    }

    private static PlainProviderInfo CreatePlain(ServiceProvider services)
    {
        return new PlainProviderInfo(new DisposableWrapper(services, null!), new ProviderInfoHelper(services.GetRequiredService<IFusionCacheProvider>()))
        {
            ProviderId = 7,
            AuthData = new AuthData()
        };
    }

    // A storage that does not declare that its listings and writes return what a read returns.
    private sealed class PlainProviderInfo(DisposableWrapper wrapper, ProviderInfoHelper providerInfoHelper)
        : AbstractProviderInfo<WebDavEntry, WebDavEntry, WebDavEntry, MockLoginProvider>(wrapper, providerInfoHelper)
    {
        public override Selector Selector => Selectors.WebDav;
        public override ProviderFilter ProviderFilter => ProviderFilter.WebDav;
    }

    private sealed class CountingStorage : IThirdPartyStorage<WebDavEntry, WebDavEntry, WebDavEntry>
    {
        public int FileReads { get; private set; }
        public int FolderReads { get; private set; }
        public int Listings { get; private set; }
        public Func<Task>? WhileListing { get; set; }

        public bool IsOpened { get; private set; }
        public AuthScheme AuthScheme => AuthScheme.Basic;

        public void Open(AuthData authData)
        {
            IsOpened = true;
        }

        public void Close()
        {
            IsOpened = false;
        }

        public Task<WebDavEntry> GetFileAsync(string fileId)
        {
            FileReads++;

            return Task.FromResult(new WebDavEntry { Id = fileId });
        }

        public Task<WebDavEntry> GetFolderAsync(string folderId)
        {
            FolderReads++;

            return Task.FromResult(new WebDavEntry { Id = folderId, IsCollection = true });
        }

        public async Task<List<WebDavEntry>> GetItemsAsync(string folderId)
        {
            Listings++;

            if (WhileListing != null)
            {
                await WhileListing();
            }

            return
            [
                new WebDavEntry { Id = FolderId, DisplayName = "Reports", IsCollection = true },
                new WebDavEntry { Id = FileId, DisplayName = "notes.txt", ContentLength = 12 }
            ];
        }

        public IDataWriteOperator CreateDataWriteOperator(CommonChunkedUploadSession chunkedUploadSession, CommonChunkedUploadSessionHolder sessionHolder) => throw new NotSupportedException();
        public Task<long> GetMaxUploadSizeAsync() => throw new NotSupportedException();
        public Task<bool> CheckAccessAsync() => throw new NotSupportedException();
        public Task<Stream> GetThumbnailAsync(string fileId, uint width, uint height) => throw new NotSupportedException();
        public Task DeleteItemAsync(WebDavEntry item) => throw new NotSupportedException();
        public Task<WebDavEntry> CreateFileAsync(Stream fileStream, string title, string parentId) => throw new NotSupportedException();
        public Task<Stream> DownloadStreamAsync(WebDavEntry file, int offset = 0) => throw new NotSupportedException();
        public Task<WebDavEntry> MoveFileAsync(string fileId, string newFileName, string toFolderId) => throw new NotSupportedException();
        public Task<WebDavEntry> CopyFileAsync(string fileId, string newFileName, string toFolderId) => throw new NotSupportedException();
        public Task<WebDavEntry> RenameFileAsync(string fileId, string newName) => throw new NotSupportedException();
        public Task<WebDavEntry> SaveStreamAsync(string fileId, Stream fileStream) => throw new NotSupportedException();
        public Task<long> GetFileSizeAsync(WebDavEntry file) => throw new NotSupportedException();
        public Task<WebDavEntry> CreateFolderAsync(string title, string parentId) => throw new NotSupportedException();
        public Task<WebDavEntry> MoveFolderAsync(string folderId, string newFolderName, string toFolderId) => throw new NotSupportedException();
        public Task<WebDavEntry> CopyFolderAsync(string folderId, string newFolderName, string toFolderId) => throw new NotSupportedException();
        public Task<WebDavEntry> RenameFolderAsync(string folderId, string newName) => throw new NotSupportedException();
    }
}
