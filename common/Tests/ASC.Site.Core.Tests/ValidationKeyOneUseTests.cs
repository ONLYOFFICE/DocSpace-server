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

namespace ASC.Site.Core.Tests;

/// <summary>
/// <see cref="ValidationKeyProvider.ValidateKeyAsync"/>: a key of the site is accepted once. The mark of a used key is a
/// shared value of the default cache, so a key one process accepted is refused by another; before, each process kept
/// its own marks.
/// </summary>
public class ValidationKeyOneUseTests
{
    private const string Email = "user@example.com";

    [Fact]
    public async Task ValidateKeyAsync_KeyAcceptedByOneProcess_IsRefusedAsUsedByEveryProcess()
    {
        // Arrange
        var level = new SharedLevel();
        await using var first = BuildCache(level);
        await using var second = BuildCache(level);
        var one = CreateProvider(first);
        var other = CreateProvider(second);
        var key = one.GetKey(Email);

        // Act
        var accepted = await one.ValidateKeyAsync("page" + key, Email, key);
        var byAnotherProcess = await other.ValidateKeyAsync("page" + key, Email, key);
        var bySameProcess = await one.ValidateKeyAsync("page" + key, Email, key);

        // Assert
        accepted.Should().Be(KeyValidationResult.Ok);
        byAnotherProcess.Should().Be(KeyValidationResult.AlreadyUsed);
        bySameProcess.Should().Be(KeyValidationResult.AlreadyUsed);
    }

    [Fact]
    public async Task ValidateKeyAsync_SameKeyUnderAnotherCacheKey_IsAcceptedOnceMore()
    {
        // Arrange: the controller marks a key per page it was used on
        await using var services = BuildCache(new SharedLevel());
        var provider = CreateProvider(services);
        var key = provider.GetKey(Email);
        (await provider.ValidateKeyAsync("first" + key, Email, key)).Should().Be(KeyValidationResult.Ok);

        // Act
        var onAnotherPage = await provider.ValidateKeyAsync("second" + key, Email, key);
        var onAnotherPageAgain = await provider.ValidateKeyAsync("second" + key, Email, key);

        // Assert
        onAnotherPage.Should().Be(KeyValidationResult.Ok);
        onAnotherPageAgain.Should().Be(KeyValidationResult.AlreadyUsed);
    }

    [Fact]
    public async Task ValidateKeyAsync_KeyThatIsNotValid_LeavesNoMark()
    {
        // Arrange
        await using var services = BuildCache(new SharedLevel());
        var provider = CreateProvider(services);
        var key = provider.GetKey(Email);

        // Act: the key of another address under the cache key of the valid one, then the valid one
        var wrong = await provider.ValidateKeyAsync("page", "another@example.com", key);
        var valid = await provider.ValidateKeyAsync("page", Email, key);

        // Assert
        wrong.Should().Be(KeyValidationResult.Invalid);
        valid.Should().Be(KeyValidationResult.Ok);
    }

    [Fact]
    public async Task ValidateKeyAsync_ProcessWithoutRedis_KeepsTheMarkInItsOwnMemory()
    {
        // Arrange: Redis:Enabled=false, the default cache has no distributed level
        await using var services = BuildCache(null);
        var provider = CreateProvider(services);
        var key = provider.GetKey(Email);

        // Act
        var first = await provider.ValidateKeyAsync("page", Email, key);
        var second = await provider.ValidateKeyAsync("page", Email, key);

        // Assert
        first.Should().Be(KeyValidationResult.Ok);
        second.Should().Be(KeyValidationResult.AlreadyUsed);
    }

    // The default cache of one process as the hosts register it, over the level or with no distributed level.
    private static ServiceProvider BuildCache(SharedLevel? level)
    {
        var services = new ServiceCollection();
        services.AddLogging();

        if (level != null)
        {
            services.AddSingleton<IDistributedCache>(level);
        }

        services.AddHybridCache(null);

        return services.BuildServiceProvider();
    }

    private static ValidationKeyProvider CreateProvider(ServiceProvider services)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = "site-core-tests" })
            .Build();
        var machineKeys = new MachinePseudoKeys(configuration);

        // the keys of the site are made and checked for the default tenant, so no portal is asked for
        var emailKeys = new EmailValidationKeyProvider(machineKeys, null!, configuration, NullLogger<EmailValidationKeyProvider>.Instance);

        return new ValidationKeyProvider(services.GetRequiredService<IFusionCache>(), new InstanceCrypto(machineKeys), emailKeys);
    }

    /// <summary>
    /// A distributed level two caches share, as a Redis is. A class of its own: the registration takes the in-process
    /// <see cref="MemoryDistributedCache"/> itself for no distributed level.
    /// </summary>
    private sealed class SharedLevel : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        public byte[]? Get(string key)
        {
            return _inner.Get(key);
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            return _inner.GetAsync(key, token);
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _inner.Set(key, value, options);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            return _inner.SetAsync(key, value, options, token);
        }

        public void Refresh(string key)
        {
            _inner.Refresh(key);
        }

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            return _inner.RefreshAsync(key, token);
        }

        public void Remove(string key)
        {
            _inner.Remove(key);
        }

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            return _inner.RemoveAsync(key, token);
        }
    }
}
