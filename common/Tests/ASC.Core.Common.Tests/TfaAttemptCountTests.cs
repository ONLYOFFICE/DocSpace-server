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
/// The count of the checks of a two-factor code that <c>TfaManager.ValidateAuthCodeAsync</c> keeps for a user: the
/// checks the processes take add up to the limit, a check over the limit is refused and not counted, and a check that
/// accepted its code is taken off the count. Before, each process counted for itself.
/// </summary>
public class TfaAttemptCountTests
{
    private static readonly Guid _user = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _anotherUser = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task CountAttemptAsync_ChecksOfTwoProcesses_AddUpToTheLimitAndTheNextIsRefused()
    {
        // Arrange
        const int limit = 3;
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = first.GetRequiredService<IFusionCache>();
        var other = second.GetRequiredService<IFusionCache>();
        var key = TfaManager.GetAttemptsCacheKey(1, _user);

        // Act
        var counted = new List<int?>();
        for (var i = 0; i < limit; i++)
        {
            counted.Add(await TfaManager.CountAttemptAsync(i % 2 == 0 ? one : other, key, limit));
        }

        var overTheLimit = await TfaManager.CountAttemptAsync(other, key, limit);
        var overTheLimitAgain = await TfaManager.CountAttemptAsync(one, key, limit);

        // Assert
        counted.Should().Equal(1, 2, 3);
        overTheLimit.Should().BeNull();
        overTheLimitAgain.Should().BeNull();
    }

    [Fact]
    public async Task UncountAttemptAsync_CheckThatAcceptedItsCode_LeavesOnlyTheWrongOnesCounted()
    {
        // Arrange: two checks of a wrong code, then one that accepts its code
        const int limit = 3;
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = first.GetRequiredService<IFusionCache>();
        var other = second.GetRequiredService<IFusionCache>();
        var key = TfaManager.GetAttemptsCacheKey(1, _user);
        await TfaManager.CountAttemptAsync(one, key, limit);
        await TfaManager.CountAttemptAsync(other, key, limit);
        var accepted = await TfaManager.CountAttemptAsync(one, key, limit);
        accepted.Should().Be(3, "control: the third check is within the limit");

        // Act
        await TfaManager.UncountAttemptAsync(other, key, accepted!.Value);

        // Assert: one more check fits, the one after it does not
        (await TfaManager.CountAttemptAsync(one, key, limit)).Should().Be(3);
        (await TfaManager.CountAttemptAsync(other, key, limit)).Should().BeNull();
    }

    [Fact]
    public async Task CountAttemptAsync_AnotherUserOrAnotherPortal_HasACountOfItsOwn()
    {
        // Arrange: the user of portal 1 has used the only check allowed
        const int limit = 1;
        await using var provider = SharedCacheLevel.BuildCache(new SharedCacheLevel());
        var cache = provider.GetRequiredService<IFusionCache>();
        (await TfaManager.CountAttemptAsync(cache, TfaManager.GetAttemptsCacheKey(1, _user), limit)).Should().Be(1);
        (await TfaManager.CountAttemptAsync(cache, TfaManager.GetAttemptsCacheKey(1, _user), limit)).Should().BeNull();

        // Act
        var anotherUser = await TfaManager.CountAttemptAsync(cache, TfaManager.GetAttemptsCacheKey(1, _anotherUser), limit);
        var anotherPortal = await TfaManager.CountAttemptAsync(cache, TfaManager.GetAttemptsCacheKey(2, _user), limit);

        // Assert
        anotherUser.Should().Be(1);
        anotherPortal.Should().Be(1);
    }

    [Fact]
    public async Task CountAttemptAsync_ProcessWithoutRedis_CountsInItsOwnMemory()
    {
        // Arrange: Redis:Enabled=false, the default cache has no distributed level
        const int limit = 2;
        await using var provider = SharedCacheLevel.BuildCache(null);
        var cache = provider.GetRequiredService<IFusionCache>();
        var key = TfaManager.GetAttemptsCacheKey(1, _user);

        // Act
        var first = await TfaManager.CountAttemptAsync(cache, key, limit);
        var second = await TfaManager.CountAttemptAsync(cache, key, limit);
        var third = await TfaManager.CountAttemptAsync(cache, key, limit);

        // Assert
        first.Should().Be(1);
        second.Should().Be(2);
        third.Should().BeNull();
    }
}
