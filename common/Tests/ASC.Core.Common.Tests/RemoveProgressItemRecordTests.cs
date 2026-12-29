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
/// What another process reads from the record of a data removal: whether the job deletes the profile too. The cancel of
/// a removal decides on it, and the process that answers the cancel may not be the one that holds the job.
/// </summary>
public sealed class RemoveProgressItemRecordTests
{
    private const int Portal = 1;

    private readonly IDistributedCache _level = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly UserInfo _user = new() { Id = Guid.NewGuid() };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PeekTask_InAnotherProcess_TellsWhetherTheRemovalDeletesTheProfile(bool deleteProfile)
    {
        using var cache = ServiceHybridCache.Create(_level);
        using var cacheOfAnotherProcess = ServiceHybridCache.Create(_level);
        await CreateQueue(cache).EnqueueTask(CreateRemoval(deleteProfile));

        var record = await CreateQueue(cacheOfAnotherProcess).PeekTask(QueueWorkerRemove.GetProgressItemId(Portal, _user.Id));

        record.Should().NotBeNull();
        record.DeleteProfile.Should().Be(deleteProfile);
    }

    /// <summary>
    /// A record of the previous version does not tell who queued the removal, so it is not taken for one that can be
    /// cancelled.
    /// </summary>
    [Fact]
    public void Deserialize_RecordOfThePreviousVersion_DoesNotDeleteTheProfile()
    {
        var options = ServiceCollectionExtension.CreateHybridCacheJsonOptions();
        var record = JsonSerializer.SerializeToNode(CreateRemoval(deleteProfile: true), options)!.AsObject();
        record.Remove(nameof(RemoveProgressItem.DeleteProfile)).Should().BeTrue("premise: the record of this version has it");

        var removal = record.Deserialize<RemoveProgressItem>(options)!;

        removal.Id.Should().Be(QueueWorkerRemove.GetProgressItemId(Portal, _user.Id));
        removal.DeleteProfile.Should().BeFalse();
    }

    private RemoveProgressItem CreateRemoval(bool deleteProfile)
    {
        var removal = new RemoveProgressItem();
        removal.Init(httpHeaders: null, baseUri: null, Portal, _user, Guid.NewGuid(), notify: false, deleteProfile, isGuest: false);

        return removal;
    }

    private static ASC.Common.Threading.DistributedTaskQueue<RemoveProgressItem> CreateQueue(IFusionCache cache)
    {
        return new ASC.Common.Threading.DistributedTaskQueue<RemoveProgressItem>(
            Channel.CreateUnbounded<RemoveProgressItem>(),
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            cache,
            NullLogger<ASC.Common.Threading.DistributedTaskQueue<RemoveProgressItem>>.Instance,
            new InMemoryLockProvider())
        {
            Name = nameof(RemoveProgressItem)
        };
    }
}
