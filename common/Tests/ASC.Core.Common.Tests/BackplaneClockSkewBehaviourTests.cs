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
/// What the default cache of one process does with the notification another process sends when it writes a key the
/// first one holds in memory: FusionCache compares the time of the notification, taken from the clock of the sender,
/// with the time of its own copy, taken from the clock of the process that wrote it, and ignores a notification that
/// is not newer. With the clocks of two hosts apart, a process keeps its own copy over a write of the other one.
/// </summary>
[Trait("Category", "Caching")]
public class BackplaneClockSkewBehaviourTests
{
    private static readonly TimeSpan _duration = TimeSpan.FromMinutes(15);

    [Fact]
    public async Task SetAsync_WriterClockBehindTheReaderCopy_ReaderKeepsItsOwnCopy()
    {
        // Arrange
        var cluster = new ServiceCacheCluster(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        var reader = cluster.CreateDefaultCache();
        var writer = cluster.CreateDefaultCache(TimeSpan.FromMinutes(-1));
        await reader.SetAsync("key", "old", _duration, token: TestContext.Current.CancellationToken);

        // Act
        await writer.SetAsync("key", "new", _duration, token: TestContext.Current.CancellationToken);

        // Assert
        (await reader.GetOrDefaultAsync<string>("key", token: TestContext.Current.CancellationToken)).Should().Be("old");
        (await reader.GetOrDefaultAsync<string>("key", setupAction: options => options.SetSkipMemoryCacheRead(true), token: TestContext.Current.CancellationToken)).Should().Be("new");
    }

    [Fact]
    public async Task SetAsync_ClocksInStep_ReaderGetsTheNewValue()
    {
        // Arrange
        var cluster = new ServiceCacheCluster(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        var reader = cluster.CreateDefaultCache();
        var writer = cluster.CreateDefaultCache();
        await reader.SetAsync("key", "old", _duration, token: TestContext.Current.CancellationToken);

        // Act
        await writer.SetAsync("key", "new", _duration, token: TestContext.Current.CancellationToken);

        // Assert
        (await reader.GetOrDefaultAsync<string>("key", token: TestContext.Current.CancellationToken)).Should().Be("new");
    }
}
