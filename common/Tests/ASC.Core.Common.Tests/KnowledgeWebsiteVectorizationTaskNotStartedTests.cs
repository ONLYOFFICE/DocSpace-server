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
/// A run of the indexing of a website that must not touch it: the website does not wait for the run, or the run does not
/// hold its heartbeat. The services an indexing needs are not registered, so a run that starts one ends as a failed
/// indexing, which deletes the chunks.
/// </summary>
public class KnowledgeWebsiteVectorizationTaskNotStartedTests
{
    private const int RoomId = 5;
    private static int _lastId = 1_000;

    private readonly int _websiteId = Interlocked.Increment(ref _lastId);

    private string HeartBeatKey => KnowledgeWebsiteVectors.GetHeartBeatKey(_websiteId);

    [Theory]
    [InlineData(VectorizationStatus.Completed)]
    [InlineData(VectorizationStatus.Failed)]
    public async Task RunJob_WebsiteIsNotInProgress_LeavesItAsItIs(VectorizationStatus status)
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = Stored(status);

        var run = await RunAsync(websites, openSearch, new InMemoryHeartBeatFactory());

        ShouldBeUntouched(websites, openSearch, status);
        run.Should().BeNull();
        (await new InMemoryHeartBeatMonitor().IsAliveAsync(HeartBeatKey, TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    [Fact]
    public async Task RunJob_HeartBeatIsNotTaken_LeavesTheWebsiteInProgress()
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = Stored(VectorizationStatus.InProgress);
        var heartBeats = StubProxy<IHeartBeatFactory>.Create(new() { [nameof(IHeartBeatFactory.CreateAsync)] = _ => throw new TimeoutException("Redis") });

        var run = await RunAsync(websites, openSearch, heartBeats);

        ShouldBeUntouched(websites, openSearch, VectorizationStatus.InProgress);
        run.Should().BeOfType<TimeoutException>();
    }

    [Fact]
    public async Task RunJob_AnotherRunHoldsTheHeartBeat_LeavesTheWebsiteToIt()
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = Stored(VectorizationStatus.InProgress);
        var heartBeats = new InMemoryHeartBeatFactory();
        await using var other = await heartBeats.CreateAsync(HeartBeatKey, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        var run = await RunAsync(websites, openSearch, heartBeats);

        ShouldBeUntouched(websites, openSearch, VectorizationStatus.InProgress);
        run.Should().BeOfType<HeartBeatExistsException>();
    }

    [Fact]
    public async Task RunJob_WebsiteIsNotRead_LeavesItAsItIsAndReleasesTheHeartBeat()
    {
        using var openSearch = new WebsiteChunksStub();
        var websites = Stored(VectorizationStatus.Completed);
        websites.ReadFailure = new TimeoutException("MySQL");

        var run = await RunAsync(websites, openSearch, new InMemoryHeartBeatFactory());

        ShouldBeUntouched(websites, openSearch, VectorizationStatus.Completed);
        run.Should().BeOfType<TimeoutException>();
        (await new InMemoryHeartBeatMonitor().IsAliveAsync(HeartBeatKey, TestContext.Current.CancellationToken)).Should().BeFalse();
    }

    private StoredKnowledgeWebsites Stored(VectorizationStatus status)
    {
        return new StoredKnowledgeWebsites(new StoredKnowledgeWebsite { Id = _websiteId, RoomId = RoomId, Status = status });
    }

    private async Task<Exception?> RunAsync(StoredKnowledgeWebsites websites, WebsiteChunksStub openSearch, IHeartBeatFactory heartBeats)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(heartBeats)
            .AddSingleton(openSearch.Vectors)
            .AddScoped(_ => new AiProjectRoomDao(websites, null!))
            .BuildServiceProvider();

        var task = new KnowledgeWebsiteVectorizationTask(services.GetRequiredService<IServiceScopeFactory>()) { Publication = _ => Task.CompletedTask };
        task.Init(StoredKnowledgeWebsites.TenantId, Guid.NewGuid(), RoomId, _websiteId);

        var run = await Record.ExceptionAsync(() => task.RunJob(TestContext.Current.CancellationToken));

        task.IsCompleted.Should().BeTrue();

        return run;
    }

    private static void ShouldBeUntouched(StoredKnowledgeWebsites websites, WebsiteChunksStub openSearch, VectorizationStatus status)
    {
        openSearch.Deletes.Should().Be(0);
        websites.Writes.Should().BeEmpty();
        websites.Rows.Single().Status.Should().Be(status);
    }
}
