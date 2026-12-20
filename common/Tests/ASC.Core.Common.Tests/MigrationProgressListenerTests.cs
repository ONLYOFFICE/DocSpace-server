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
/// <c>ServiceClientListener</c> keeps the progress of a storage migration that a process heard last, per portal, in
/// the "memory" cache; <c>getStorageProgress</c> answers with it.
/// </summary>
public class MigrationProgressListenerTests
{
    [Fact]
    public async Task GetProgress_AfterNotificationsOfAMigration_IsTheLastOneHeard()
    {
        // Arrange
        await using var provider = CreateServices();
        var notify = new MemoryCacheNotify<MigrationProgress>();
        var listener = new ServiceClientListener(notify, provider.GetRequiredService<IFusionCacheProvider>());

        // Act
        await notify.PublishAsync(new MigrationProgress { TenantId = 1, Progress = 40 }, CacheNotifyAction.Insert);
        await notify.PublishAsync(new MigrationProgress { TenantId = 1, Progress = 100, IsCompleted = true, Error = "none" }, CacheNotifyAction.Insert);
        await notify.PublishAsync(new MigrationProgress { TenantId = 2, Progress = 5 }, CacheNotifyAction.Insert);

        // Assert
        var first = listener.GetProgress(1);
        first.Progress.Should().Be(100);
        first.IsCompleted.Should().BeTrue();
        first.Error.Should().Be("none");
        first.TenantId.Should().Be(1);
        listener.GetProgress(2).Progress.Should().Be(5);
    }

    [Fact]
    public async Task GetProgress_OfAPortalNoMigrationWasHeardFor_IsNull()
    {
        // Arrange
        await using var provider = CreateServices();
        var notify = new MemoryCacheNotify<MigrationProgress>();
        var listener = new ServiceClientListener(notify, provider.GetRequiredService<IFusionCacheProvider>());
        await notify.PublishAsync(new MigrationProgress { TenantId = 1, Progress = 40 }, CacheNotifyAction.Insert);

        // Act, Assert
        listener.GetProgress(2).Should().BeNull();
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }
}
