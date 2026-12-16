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
/// <see cref="ImageDimensionsReader"/> over a real FusionCache: the size of an image is read from the file once per
/// state of the file (tenant, id, version, modification date, length) and answered from the cache afterwards, by
/// another process too (a second cache instance over the same distributed level, values as System.Text.Json); a read
/// that failed keeps nothing, and a cache that does not answer sends the request to the file.
/// </summary>
[Trait("Category", "Caching")]
public class ImageDimensionsReaderTests : IDisposable
{
    private const int TenantId = 3;

    private static readonly DateTime _modifiedOn = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);

    private readonly MemoryDistributedCache _distributedCache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly List<FusionCache> _caches = [];
    private int _reads;

    public void Dispose()
    {
        foreach (var cache in _caches)
        {
            cache.Dispose();
        }
    }

    [Fact]
    public async Task GetAsync_SameStateOfTheFileAskedTwice_ReadsTheFileOnce()
    {
        var reader = CreateReader(CreateCache());

        var first = await reader.GetAsync(TenantId, CreateFile(), ReadAsync);
        var second = await reader.GetAsync(TenantId, CreateFile(), ReadAsync);

        _reads.Should().Be(1);
        first.Should().BeEquivalentTo(new ImageSizeDto { Height = 3, Width = 7 });
        second.Should().BeEquivalentTo(first);
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("id")]
    [InlineData("version")]
    [InlineData("modifiedOn")]
    [InlineData("contentLength")]
    public async Task GetAsync_AnotherStateOfTheFile_ReadsTheFileAgain(string changed)
    {
        var reader = CreateReader(CreateCache());
        var other = CreateFile();
        var otherTenantId = TenantId;
        switch (changed)
        {
            case "tenant":
                otherTenantId++;
                break;
            case "id":
                other.Id++;
                break;
            case "version":
                other.Version++;
                break;
            case "modifiedOn":
                other.ModifiedOn = other.ModifiedOn.AddTicks(1);
                break;
            default:
                other.ContentLength++;
                break;
        }

        await reader.GetAsync(TenantId, CreateFile(), ReadAsync);
        await reader.GetAsync(otherTenantId, other, ReadAsync);

        _reads.Should().Be(2);
    }

    [Fact]
    public async Task GetAsync_SizeReadByAnotherProcess_AnswersItWithoutReadingTheFile()
    {
        var first = CreateReader(CreateCache());
        var second = CreateReader(CreateCache());

        await first.GetAsync(TenantId, CreateFile(), ReadAsync);
        var size = await second.GetAsync(TenantId, CreateFile(), ReadAsync);

        _reads.Should().Be(1);
        size.Should().BeEquivalentTo(new ImageSizeDto { Height = 3, Width = 7 });
    }

    [Fact]
    public async Task GetAsync_ReadOfTheFileFails_ThrowsAndKeepsNothing()
    {
        var reader = CreateReader(CreateCache());

        var failed = async () => await reader.GetAsync<int>(TenantId, CreateFile(), _ => throw new InvalidDataException("not an image"));
        await failed.Should().ThrowAsync<InvalidDataException>();
        var size = await reader.GetAsync(TenantId, CreateFile(), ReadAsync);

        _reads.Should().Be(1);
        size.Should().BeEquivalentTo(new ImageSizeDto { Height = 3, Width = 7 });
    }

    [Fact]
    public async Task GetAsync_CacheThrows_ReadsTheFile()
    {
        var cache = CreateCache();
        var reader = CreateReader(cache);
        cache.Dispose();

        var size = await reader.GetAsync(TenantId, CreateFile(), ReadAsync);

        _reads.Should().Be(1);
        size.Should().BeEquivalentTo(new ImageSizeDto { Height = 3, Width = 7 });
    }

    [Fact]
    public async Task ReportReadFailureAsync_SameVersionOfTheFileFailsTwice_LogsItOnce()
    {
        var logger = new RecordingLogger<ImageDimensionsReader>();
        var reader = new ImageDimensionsReader(CreateCache(), null!, null!, logger);

        await reader.ReportReadFailureAsync(TenantId, CreateFile(), new InvalidDataException("not an image"));
        await reader.ReportReadFailureAsync(TenantId, CreateFile(), new InvalidDataException("not an image"));

        logger.Warnings.Should().ContainSingle().Which.Should().Contain("15");
    }

    [Fact]
    public async Task ReportReadFailureAsync_AnotherVersionOrAnotherPortal_LogsItAgain()
    {
        var logger = new RecordingLogger<ImageDimensionsReader>();
        var reader = new ImageDimensionsReader(CreateCache(), null!, null!, logger);
        var nextVersion = CreateFile();
        nextVersion.Version++;

        await reader.ReportReadFailureAsync(TenantId, CreateFile(), new InvalidDataException("not an image"));
        await reader.ReportReadFailureAsync(TenantId, nextVersion, new InvalidDataException("not an image"));
        await reader.ReportReadFailureAsync(TenantId + 1, CreateFile(), new InvalidDataException("not an image"));

        logger.Warnings.Should().HaveCount(3);
    }

    [Fact]
    public async Task ReportReadFailureAsync_CacheThrows_LogsEveryFailure()
    {
        var logger = new RecordingLogger<ImageDimensionsReader>();
        var cache = CreateCache();
        var reader = new ImageDimensionsReader(cache, null!, null!, logger);
        cache.Dispose();

        await reader.ReportReadFailureAsync(TenantId, CreateFile(), new InvalidDataException("not an image"));
        await reader.ReportReadFailureAsync(TenantId, CreateFile(), new InvalidDataException("not an image"));

        logger.Warnings.Should().HaveCount(2);
    }

    // A distributed level that is down is not a cache that throws: FusionCache does not rethrow the failures of that
    // level with its default options, the ones the services leave in place, and the memory level answers.
    [Fact]
    public async Task GetAsync_DistributedLevelDown_KeepsTheSizeInThisProcess()
    {
        var reader = CreateReader(CreateCache(new DownDistributedCache()));

        await reader.GetAsync(TenantId, CreateFile(), ReadAsync);
        await reader.GetAsync(TenantId, CreateFile(), ReadAsync);

        _reads.Should().Be(1);
    }

    [Fact]
    public async Task ReportReadFailureAsync_DistributedLevelDown_LogsItOnce()
    {
        var logger = new RecordingLogger<ImageDimensionsReader>();
        var reader = new ImageDimensionsReader(CreateCache(new DownDistributedCache()), null!, null!, logger);

        await reader.ReportReadFailureAsync(TenantId, CreateFile(), new InvalidDataException("not an image"));
        await reader.ReportReadFailureAsync(TenantId, CreateFile(), new InvalidDataException("not an image"));

        logger.Warnings.Should().ContainSingle();
    }

    private Task<ImageSizeDto> ReadAsync(File<int> file)
    {
        _reads++;

        return Task.FromResult(new ImageSizeDto { Height = 3, Width = 7 });
    }

    private static ImageDimensionsReader CreateReader(IFusionCache cache)
    {
        return new ImageDimensionsReader(cache, null!, null!, NullLogger<ImageDimensionsReader>.Instance);
    }

    private static File<int> CreateFile()
    {
        return new File<int>(null!) { Id = 15, Version = 2, ModifiedOn = _modifiedOn, ContentLength = 1024 };
    }

    // One instance per "process": its own memory level over the distributed level the instances share.
    private FusionCache CreateCache(IDistributedCache? distributedCache = null)
    {
        var cache = ServiceHybridCache.Create(distributedCache ?? _distributedCache);
        _caches.Add(cache);

        return cache;
    }

    private sealed class DownDistributedCache : IDistributedCache
    {
        private static InvalidOperationException Down => new("The distributed level is down.");

        public byte[]? Get(string key) => throw Down;

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw Down;

        public void Refresh(string key) => throw Down;

        public Task RefreshAsync(string key, CancellationToken token = default) => throw Down;

        public void Remove(string key) => throw Down;

        public Task RemoveAsync(string key, CancellationToken token = default) => throw Down;

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw Down;

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => throw Down;
    }
}
