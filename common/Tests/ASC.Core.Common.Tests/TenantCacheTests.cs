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
/// <c>TenantCache</c>, the portals <c>CachedTenantService</c> keeps, on the "memory" cache that
/// <c>ServiceCollectionExtension.AddMemoryCache</c> registers: a portal read under one of its names is answered under
/// the others without a read, a portal that is not found is asked for again, and a reset drops the portal under every
/// name - in a standalone installation every portal.
/// </summary>
[Trait("Category", "Caching")]
public class TenantCacheTests
{
    [Fact]
    public async Task GetOrLoadAsync_PortalReadById_IsAnsweredFromTheCacheAsTheSameObject()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = CreateCache(provider);
        var portal = new Tenant(1, "first");
        var reads = 0;

        // Act
        var first = await cache.GetOrLoadAsync(1, () => Load(portal));
        var second = await cache.GetOrLoadAsync(1, () => Load(portal));

        // Assert
        reads.Should().Be(1);
        first.Should().BeSameAs(portal);
        second.Should().BeSameAs(portal);

        Task<Tenant> Load(Tenant tenant)
        {
            reads++;

            return Task.FromResult(tenant);
        }
    }

    [Fact]
    public async Task GetOrLoadAsync_PortalReadByAlias_IsAnsweredByIdAndByItsDomainWithoutARead()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = CreateCache(provider);
        var portal = new Tenant(1, "first") { MappedDomain = "docs.example.com" };

        // Act
        var byAlias = await cache.GetOrLoadAsync("first", () => Task.FromResult(portal));
        var byId = await cache.GetOrLoadAsync(1, NoRead);
        var byDomain = await cache.GetOrLoadAsync("docs.example.com", NoRead);
        var byDomainSync = cache.GetOrLoad("docs.example.com", () => throw new InvalidOperationException("read"));

        // Assert
        byAlias.Should().BeSameAs(portal);
        byId.Should().BeSameAs(portal);
        byDomain.Should().BeSameAs(portal);
        byDomainSync.Should().BeSameAs(portal);
    }

    [Fact]
    public async Task GetOrLoad_PortalReadByAnAddress_IsKeptUnderTheAddressAndItsOwnNames()
    {
        // Arrange: a standalone installation answers an IP address with one of its portals
        await using var provider = CreateServices();
        var cache = CreateCache(provider, standalone: true);
        var portal = new Tenant(1, "first");

        // Act
        var byAddress = cache.GetOrLoad("192.168.0.1", () => portal);
        var again = cache.GetOrLoad("192.168.0.1", () => throw new InvalidOperationException("read"));
        var byAlias = await cache.GetOrLoadAsync("first", NoRead);
        var byId = await cache.GetOrLoadAsync(1, NoRead);

        // Assert
        byAddress.Should().BeSameAs(portal);
        again.Should().BeSameAs(portal);
        byAlias.Should().BeSameAs(portal);
        byId.Should().BeSameAs(portal);
    }

    [Fact]
    public async Task GetOrLoad_PortalNotFound_IsAskedForAgain()
    {
        // Arrange: a portal registered a moment after it was asked for must be found at once
        await using var provider = CreateServices();
        var cache = CreateCache(provider);
        var portal = new Tenant(1, "first");

        // Act
        var missingAsync = await cache.GetOrLoadAsync("first", () => Task.FromResult<Tenant>(null!));
        var missingSync = cache.GetOrLoad("first", () => null!);
        var missingById = await cache.GetOrLoadAsync(1, () => Task.FromResult<Tenant>(null!));
        var found = await cache.GetOrLoadAsync("first", () => Task.FromResult(portal));
        var foundById = await cache.GetOrLoadAsync(1, NoRead);

        // Assert
        missingAsync.Should().BeNull();
        missingSync.Should().BeNull();
        missingById.Should().BeNull();
        found.Should().BeSameAs(portal);
        foundById.Should().BeSameAs(portal);
    }

    [Fact]
    public async Task ResetAsync_PortalKeptUnderSeveralNames_IsReadAgainUnderEachOfThem()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = CreateCache(provider);
        var old = new Tenant(1, "first") { MappedDomain = "docs.example.com" };
        var saved = new Tenant(1, "renamed") { MappedDomain = "docs.example.com" };
        await cache.GetOrLoadAsync("first", () => Task.FromResult(old));

        // Act
        await cache.ResetAsync(1);
        var byId = await cache.GetOrLoadAsync(1, () => Task.FromResult(saved));
        var byDomain = await cache.GetOrLoadAsync("docs.example.com", NoRead);
        var byNewAlias = await cache.GetOrLoadAsync("renamed", NoRead);
        var byOldAlias = await cache.GetOrLoadAsync("first", () => Task.FromResult<Tenant>(null!));

        // Assert
        byId.Should().BeSameAs(saved);
        byDomain.Should().BeSameAs(saved);
        byNewAlias.Should().BeSameAs(saved);
        byOldAlias.Should().BeNull("the old alias no longer answers with the portal it named");
    }

    [Fact]
    public async Task ResetAsync_OfOnePortal_KeepsAnotherPortal()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = CreateCache(provider);
        var first = new Tenant(1, "first");
        var second = new Tenant(2, "second");
        await cache.GetOrLoadAsync(1, () => Task.FromResult(first));
        await cache.GetOrLoadAsync(2, () => Task.FromResult(second));

        // Act
        await cache.ResetAsync(1);

        // Assert
        (await cache.GetOrLoadAsync("second", NoRead)).Should().BeSameAs(second);
        (await cache.GetOrLoadAsync(2, NoRead)).Should().BeSameAs(second);
    }

    [Fact]
    public async Task ResetAsync_InAStandaloneInstallation_DropsEveryPortal()
    {
        // Arrange: there an address without a portal name is answered with a portal chosen among all of them
        await using var provider = CreateServices();
        var cache = CreateCache(provider, standalone: true);
        var first = new Tenant(1, "first");
        var second = new Tenant(2, "second");
        var other = new Tenant(2, "second");
        await cache.GetOrLoadAsync(1, () => Task.FromResult(first));
        cache.GetOrLoad("192.168.0.1", () => second);

        // Act
        await cache.ResetAsync(1);

        // Assert
        cache.GetOrLoad("192.168.0.1", () => other).Should().BeSameAs(other);
        (await cache.GetOrLoadAsync(2, NoRead)).Should().BeSameAs(other);
    }

    [Fact]
    public async Task GetOrLoadAsync_ReadThatThrows_ReachesTheCallerAndKeepsNothing()
    {
        // Arrange
        await using var provider = CreateServices();
        var cache = CreateCache(provider);
        var portal = new Tenant(1, "first");
        var failure = new InvalidOperationException("database");

        // Act
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await cache.GetOrLoadAsync(1, () => throw failure));
        var next = await cache.GetOrLoadAsync(1, () => Task.FromResult(portal));

        // Assert
        thrown.Should().BeSameAs(failure);
        next.Should().BeSameAs(portal);
    }

    [Fact]
    public void GetTenantCacheKey_OfAnIdAndOfAName_DoNotMeet()
    {
        // a portal whose alias is a number must not be answered for the portal with that id
        TenantCache.GetTenantCacheKey(12).Should().NotBe(TenantCache.GetTenantCacheKey("12"));
        TenantCache.GetTenantCacheKey("12tenant").Should().NotBe(TenantCache.GetTenantCacheKey(12));
    }

    private static Task<Tenant> NoRead()
    {
        throw new InvalidOperationException("the portal was to be answered from the cache");
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }

    private static TenantCache CreateCache(ServiceProvider provider, bool standalone = false)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:base-domain"] = standalone ? "localhost" : "example.com" })
            .Build();

        return new TenantCache(provider.GetRequiredService<IFusionCacheProvider>(), new CoreBaseSettings(configuration));
    }
}
