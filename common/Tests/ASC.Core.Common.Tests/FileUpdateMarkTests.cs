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
/// The mark <c>EntryManager.UpdateToVersionFileAsync</c> holds while it restores a version of a file, so that a second
/// restore of the same file is refused meanwhile: a mark one process took is seen by another, and it is gone for
/// every process once it is taken off. Before, each process kept its own marks.
/// </summary>
public class FileUpdateMarkTests
{
    [Fact]
    public async Task MarkUpdateAsync_MarkTakenByOneProcess_IsSeenByAnother()
    {
        // Arrange
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = first.GetRequiredService<IFusionCache>();
        var other = second.GetRequiredService<IFusionCache>();
        var key = EntryManager.GetUpdateMarkCacheKey(1, 5);
        (await EntryManager.IsUpdateMarkedAsync(other, key)).Should().BeFalse("control: nothing restores the file yet");

        // Act
        await EntryManager.MarkUpdateAsync(one, key);

        // Assert
        (await EntryManager.IsUpdateMarkedAsync(other, key)).Should().BeTrue();
        (await EntryManager.IsUpdateMarkedAsync(one, key)).Should().BeTrue();
    }

    [Fact]
    public async Task UnmarkUpdateAsync_MarkTakenOff_IsGoneForEveryProcess()
    {
        // Arrange
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = first.GetRequiredService<IFusionCache>();
        var other = second.GetRequiredService<IFusionCache>();
        var key = EntryManager.GetUpdateMarkCacheKey(1, 5);
        await EntryManager.MarkUpdateAsync(one, key);
        (await EntryManager.IsUpdateMarkedAsync(other, key)).Should().BeTrue("control: the mark is held");

        // Act
        await EntryManager.UnmarkUpdateAsync(one, key);

        // Assert
        (await EntryManager.IsUpdateMarkedAsync(other, key)).Should().BeFalse();
        (await EntryManager.IsUpdateMarkedAsync(one, key)).Should().BeFalse();
    }

    [Fact]
    public async Task MarkUpdateAsync_AnotherFileOrAnotherPortal_IsNotMarked()
    {
        // Arrange
        await using var provider = SharedCacheLevel.BuildCache(new SharedCacheLevel());
        var cache = provider.GetRequiredService<IFusionCache>();

        // Act
        await EntryManager.MarkUpdateAsync(cache, EntryManager.GetUpdateMarkCacheKey(1, 5));

        // Assert
        (await EntryManager.IsUpdateMarkedAsync(cache, EntryManager.GetUpdateMarkCacheKey(1, 5))).Should().BeTrue("control: the file is marked");
        (await EntryManager.IsUpdateMarkedAsync(cache, EntryManager.GetUpdateMarkCacheKey(1, 6))).Should().BeFalse();
        (await EntryManager.IsUpdateMarkedAsync(cache, EntryManager.GetUpdateMarkCacheKey(2, 5))).Should().BeFalse();
    }

    [Fact]
    public async Task MarkUpdateAsync_ProcessWithoutRedis_KeepsTheMarkInItsOwnMemory()
    {
        // Arrange: Redis:Enabled=false, the default cache has no distributed level
        await using var provider = SharedCacheLevel.BuildCache(null);
        var cache = provider.GetRequiredService<IFusionCache>();
        var key = EntryManager.GetUpdateMarkCacheKey(1, 5);

        // Act
        await EntryManager.MarkUpdateAsync(cache, key);
        var marked = await EntryManager.IsUpdateMarkedAsync(cache, key);
        await EntryManager.UnmarkUpdateAsync(cache, key);
        var afterwards = await EntryManager.IsUpdateMarkedAsync(cache, key);

        // Assert
        marked.Should().BeTrue();
        afterwards.Should().BeFalse();
    }
}
