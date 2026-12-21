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
/// The mark that throttles the warning of a file event the bus did not take: the first failure of an interval is
/// logged with its exception, the others of the interval are not, and each portal and kind of event has its own mark.
/// The cache is a real FusionCache with the entry options the code sets.
/// </summary>
public class FileEventPublishFailureLogTests
{
    private static FusionCache CreateCache()
    {
        return new FusionCache(new FusionCacheOptions());
    }

    [Fact]
    public async Task IsFirstOfInterval_SecondFailureWithinTheInterval_IsNotLoggedAgain()
    {
        using var cache = CreateCache();
        var key = ASC.Files.Core.Data.FileDao.GetPublishFailureLogCacheKey(1, "FileIndexIntegrationEvent");

        (await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, key, TimeSpan.FromMinutes(5))).Should().BeTrue();
        (await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, key, TimeSpan.FromMinutes(5))).Should().BeFalse();
    }

    [Fact]
    public async Task IsFirstOfInterval_OtherPortalOrKindOfEvent_HasItsOwnMark()
    {
        using var cache = CreateCache();
        var interval = TimeSpan.FromMinutes(5);

        (await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, ASC.Files.Core.Data.FileDao.GetPublishFailureLogCacheKey(1, "FileIndexIntegrationEvent"), interval)).Should().BeTrue();
        (await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, ASC.Files.Core.Data.FileDao.GetPublishFailureLogCacheKey(2, "FileIndexIntegrationEvent"), interval)).Should().BeTrue();
        (await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, ASC.Files.Core.Data.FileDao.GetPublishFailureLogCacheKey(1, "VectorizationIntegrationEvent"), interval)).Should().BeTrue();
    }

    [Fact]
    public async Task IsFirstOfInterval_IntervalOver_IsLoggedAgain()
    {
        using var cache = CreateCache();
        var key = ASC.Files.Core.Data.FileDao.GetPublishFailureLogCacheKey(1, "FileIndexIntegrationEvent");
        var interval = TimeSpan.FromMilliseconds(200);

        (await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, key, interval)).Should().BeTrue();
        (await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, key, interval)).Should().BeFalse();

        var deadline = DateTime.UtcNow.AddSeconds(10);
        var first = false;

        while (!first && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            first = await ASC.Files.Core.Data.FileDao.IsFirstOfIntervalAsync(cache, key, interval);
        }

        first.Should().BeTrue();
    }

    [Fact]
    public void PublishFailureLogInterval_HasItsDocumentedValue()
    {
        ASC.Files.Core.Data.FileDao.PublishFailureLogInterval.Should().Be(TimeSpan.FromMinutes(5));
    }
}
