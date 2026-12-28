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
/// The delete of websites marked deleted: a row goes only after its chunks, and stays for the sweep while a task holds the
/// heartbeat of the website or OpenSearch cannot be reached. What the log says of a delete that failed, and of one that did not.
/// </summary>
public class KnowledgeWebsiteVectorsDeletionTests
{
    private const int RoomId = 5;
    private static int _lastId = 2_000_000;

    private readonly int _first = Interlocked.Increment(ref _lastId);
    private readonly int _second = Interlocked.Increment(ref _lastId);

    [Fact]
    public async Task Delete_NobodyHoldsTheWebsite_ItsChunksGoAndThenItsRow()
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = Marked();
        var chunksDeletedBeforeTheRow = 0;
        websites.BeforeWrite = () => chunksDeletedBeforeTheRow = openSearch.Deletes;

        await ProcessAsync(websites, openSearch.Vectors, _first);

        chunksDeletedBeforeTheRow.Should().Be(1);
        Ids(websites).Should().Equal(_second);
        (await IsHeldAsync(_first)).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_ATaskHoldsOneOfTheWebsites_OnlyItsRowStays()
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = Marked();
        await using var run = await new InMemoryHeartBeatFactory().CreateAsync(KnowledgeWebsiteVectors.GetHeartBeatKey(_first), TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        await ProcessAsync(websites, openSearch.Vectors, _first, _second);

        openSearch.Deletes.Should().Be(1);
        Ids(websites).Should().Equal(_first);
        (await IsHeldAsync(_first)).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_OpenSearchIsConfiguredAndCannotBeReached_TheRowsStay()
    {
        var websites = Marked();

        await ProcessAsync(websites, WebsiteChunksStub.Unreachable(), _first, _second);

        Ids(websites).Should().Equal(_first, _second);
        (await IsHeldAsync(_first)).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_OpenSearchIsNotConfigured_TheRowsGo()
    {
        var websites = Marked();

        await ProcessAsync(websites, WebsiteChunksStub.NotConfigured(), _first, _second);

        Ids(websites).Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_WebsiteIsNotMarked_KeepsItsChunksAndItsRow()
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = new StoredKnowledgeWebsites(new StoredKnowledgeWebsite { Id = _first, RoomId = RoomId });

        await ProcessAsync(websites, openSearch.Vectors, _first);

        openSearch.Deletes.Should().Be(0);
        Ids(websites).Should().Equal(_first);
    }

    [Fact]
    public async Task Delete_OpenSearchCannotBeReached_SeveralWebsitesAreOneWarning()
    {
        var logger = new RecordingLogger<KnowledgeWebsiteVectorsDeletionProcessingService>();

        await ProcessAsync(Marked(), WebsiteChunksStub.Unreachable(), logger, new InMemoryHeartBeatFactory(), _first, _second);

        logger.Warnings.Should().ContainSingle().Which.Should().Contain($"website {_first} ").And.Contain("were not deleted");
    }

    [Fact]
    public async Task Delete_TheHeartBeatIsNotReleased_IsNotLoggedAsAFailedDelete()
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = Marked();
        var logger = new RecordingLogger<KnowledgeWebsiteVectorsDeletionProcessingService>();

        await ProcessAsync(websites, openSearch.Vectors, logger, HeartBeatsThatAreNotReleased(), _first);

        Ids(websites).Should().Equal(_second);
        logger.Warnings.Should().ContainSingle().Which.Should().Contain("heartbeat").And.Contain($"website {_first} ").And.NotContain("were not deleted");
    }

    private static IHeartBeatFactory HeartBeatsThatAreNotReleased()
    {
        var heartBeat = StubProxy<IHeartBeat>.Create(new Dictionary<string, Func<object?[]?, object?>>
        {
            [nameof(IHeartBeat.StopAsync)] = _ => ValueTask.FromException(new TimeoutException("redis"))
        });

        return StubProxy<IHeartBeatFactory>.Create(new Dictionary<string, Func<object?[]?, object?>>
        {
            [nameof(IHeartBeatFactory.CreateAsync)] = _ => ValueTask.FromResult(heartBeat)
        });
    }

    private StoredKnowledgeWebsites Marked()
    {
        return new StoredKnowledgeWebsites(
            new StoredKnowledgeWebsite { Id = _first, RoomId = RoomId, Deleted = true },
            new StoredKnowledgeWebsite { Id = _second, RoomId = RoomId, Deleted = true });
    }

    private static Task ProcessAsync(StoredKnowledgeWebsites websites, KnowledgeWebsiteVectors vectors, params int[] websiteIds)
    {
        return ProcessAsync(websites, vectors, NullLogger<KnowledgeWebsiteVectorsDeletionProcessingService>.Instance, new InMemoryHeartBeatFactory(), websiteIds);
    }

    private static async Task ProcessAsync(StoredKnowledgeWebsites websites, KnowledgeWebsiteVectors vectors,
        ILogger<KnowledgeWebsiteVectorsDeletionProcessingService> logger, IHeartBeatFactory heartBeats, params int[] websiteIds)
    {
        var channel = Channel.CreateUnbounded<KnowledgeWebsiteVectorsDeletionIntegrationEvent>();
        foreach (var websiteId in websiteIds)
        {
            channel.Writer.TryWrite(new KnowledgeWebsiteVectorsDeletionIntegrationEvent(Guid.Empty, StoredKnowledgeWebsites.TenantId) { WebsiteId = websiteId });
        }

        channel.Writer.Complete();

        using var service = new KnowledgeWebsiteVectorsDeletionProcessingService(
            logger, channel.Reader, websites, heartBeats, vectors);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await service.ExecuteTask!;
    }

    private static async Task<bool> IsHeldAsync(int websiteId)
    {
        return await new InMemoryHeartBeatMonitor().IsAliveAsync(KnowledgeWebsiteVectors.GetHeartBeatKey(websiteId));
    }

    private static List<int> Ids(StoredKnowledgeWebsites websites)
    {
        return [.. websites.Rows.Select(row => row.Id)];
    }
}
