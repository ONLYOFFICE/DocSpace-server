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
/// The end of a run that indexed a website or failed to: what is written, whether the heartbeat is held at that moment,
/// what happens to the chunks, and whether the clients are told. What the indexing itself does is replaced.
/// </summary>
public class KnowledgeWebsiteVectorizationTaskEndTests
{
    private const int RoomId = 5;
    private static int _lastId = 3_000_000;

    private readonly StoredKnowledgeWebsite _website = new() { Id = Interlocked.Increment(ref _lastId), RoomId = RoomId };
    private readonly StoredKnowledgeWebsites _websites;
    private readonly List<bool> _heldAtWrite = [];
    private int _notified;

    public KnowledgeWebsiteVectorizationTaskEndTests()
    {
        _websites = new StoredKnowledgeWebsites(_website) { BeforeWrite = () => _heldAtWrite.Add(IsHeld()) };
    }

    [Fact]
    public async Task Completed_IsWrittenWhileTheHeartBeatIsHeld()
    {
        using var openSearch = new WebsiteChunksStub();

        await RunAsync(openSearch, () => Ended.Completed);

        _website.Status.Should().Be(VectorizationStatus.Completed);
        _heldAtWrite.Should().Equal(true);
        IsHeld().Should().BeFalse();
        openSearch.Deletes.Should().Be(0);
        _notified.Should().Be(1);
    }

    [Fact]
    public async Task Completed_TheWebsiteBecameFailedMeanwhile_StaysFailedWithoutChunksOrAnEvent()
    {
        using var openSearch = new WebsiteChunksStub();

        await RunAsync(openSearch, () =>
        {
            _website.Status = VectorizationStatus.Failed;

            return Ended.Completed;
        });

        _website.Status.Should().Be(VectorizationStatus.Failed);
        openSearch.Deletes.Should().Be(1);
        IsHeld().Should().BeFalse();
        _notified.Should().Be(0);
    }

    [Fact]
    public async Task Completed_TheHeartBeatWasLostAndAnotherRunHoldsIt_LeavesTheWebsiteToIt()
    {
        using var openSearch = new WebsiteChunksStub();
        var heartBeats = new HeartBeats { Held = () => false, TakenAgain = () => throw new HeartBeatExistsException() };

        await RunAsync(openSearch, () => Ended.Completed, heartBeats);

        _website.Status.Should().Be(VectorizationStatus.InProgress);
        _websites.Writes.Should().BeEmpty();
        openSearch.Deletes.Should().Be(0);
        _notified.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Completed_TheHeartBeatIsNotHeldOrNotKnownToBe_IsWrittenFailedWithoutChunks(bool unknown)
    {
        using var openSearch = new WebsiteChunksStub();
        var heartBeats = new HeartBeats { Held = () => unknown ? throw new TimeoutException("Redis") : false, TakenAgain = () => { } };

        await RunAsync(openSearch, () => Ended.Completed, heartBeats);

        _website.Status.Should().Be(VectorizationStatus.Failed);
        openSearch.Deletes.Should().Be(1);
        _notified.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_LosesTheChunksAndIsWrittenAfterTheHeartBeatIsReleased(bool throws)
    {
        using var openSearch = new WebsiteChunksStub();

        await RunAsync(openSearch, () => throws ? throw new TimeoutException("provider") : Ended.Failed);

        _website.Status.Should().Be(VectorizationStatus.Failed);
        _heldAtWrite.Should().Equal(false);
        openSearch.Deletes.Should().Be(1);
        _notified.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_AnotherRunIndexedTheWebsiteMeanwhile_KeepsItsChunksAndStatus(bool throws)
    {
        using var openSearch = new WebsiteChunksStub();

        await RunAsync(openSearch, () =>
        {
            _website.Status = VectorizationStatus.Completed;

            return throws ? throw new TimeoutException("provider") : Ended.Failed;
        });

        _website.Status.Should().Be(VectorizationStatus.Completed);
        openSearch.Deletes.Should().Be(0);
        IsHeld().Should().BeFalse();
        _notified.Should().Be(0);
    }

    [Fact]
    public async Task Failed_AnotherRunHoldsTheHeartBeat_LeavesTheWebsiteToIt()
    {
        using var openSearch = new WebsiteChunksStub();
        var heartBeats = new HeartBeats { TakenAgain = () => throw new HeartBeatExistsException() };

        await RunAsync(openSearch, () => Ended.Failed, heartBeats);

        _website.Status.Should().Be(VectorizationStatus.InProgress);
        _websites.Writes.Should().BeEmpty();
        openSearch.Deletes.Should().Be(0);
        _notified.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_WhoHoldsTheHeartBeatIsNotKnown_IsWrittenAndKeepsTheChunks(bool releaseFails)
    {
        using var openSearch = new WebsiteChunksStub();
        var heartBeats = new HeartBeats
        {
            Released = () =>
            {
                if (releaseFails)
                {
                    throw new TimeoutException("Redis");
                }
            },
            TakenAgain = () => throw new TimeoutException("Redis")
        };

        await RunAsync(openSearch, () => Ended.Failed, heartBeats);

        _website.Status.Should().Be(VectorizationStatus.Failed);
        openSearch.Deletes.Should().Be(0);
        _notified.Should().Be(1);
    }

    [Theory]
    [InlineData(Ended.Completed)]
    [InlineData(Ended.Deleted)]
    public async Task DeletedMeanwhile_LosesTheChunksAndKeepsTheMarkedRow(Ended ended)
    {
        using var openSearch = new WebsiteChunksStub();

        await RunAsync(openSearch, () =>
        {
            _website.Deleted = true;

            return ended;
        });

        openSearch.Deletes.Should().Be(1);
        _websites.Rows.Should().ContainSingle().Which.Status.Should().Be(VectorizationStatus.InProgress);
        IsHeld().Should().BeFalse();
        _notified.Should().Be(0);
    }

    private bool IsHeld()
    {
        return new InMemoryHeartBeatMonitor().IsAliveAsync(KnowledgeWebsiteVectors.GetHeartBeatKey(_website.Id)).Result;
    }

    private async Task RunAsync(WebsiteChunksStub openSearch, Func<Ended> index, IHeartBeatFactory? heartBeats = null)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(heartBeats ?? new InMemoryHeartBeatFactory())
            .AddSingleton(openSearch.Vectors)
            .AddScoped(_ => new AiProjectRoomDao(_websites, null!))
            .AddScoped<SocketManager>(_ =>
            {
                _notified++;

                throw new NotifiedException();
            })
            .BuildServiceProvider();

        var task = new ReplacedIndexing(services.GetRequiredService<IServiceScopeFactory>(), index) { Publication = _ => Task.CompletedTask };
        task.Init(StoredKnowledgeWebsites.TenantId, Guid.NewGuid(), RoomId, _website.Id);

        try
        {
            await task.RunJob(TestContext.Current.CancellationToken);
        }
        catch (NotifiedException)
        {
            _notified.Should().Be(1);
        }
    }

    public enum Ended
    {
        Completed,
        Failed,
        Deleted
    }

    private sealed class HeartBeats : IHeartBeatFactory
    {
        private int _taken;

        public Action Released { get; init; } = () => { };

        public Func<bool> Held { get; init; } = () => true;

        public required Action TakenAgain { get; init; }

        public ValueTask<IHeartBeat> CreateAsync(string key, TimeSpan timeout, TimeSpan pulseInterval, CancellationToken cancellationToken = default)
        {
            if (_taken++ > 0)
            {
                TakenAgain();
            }

            return ValueTask.FromResult(StubProxy<IHeartBeat>.Create(new()
            {
                [nameof(IHeartBeat.StopAsync)] = _ =>
                {
                    Released();

                    return ValueTask.CompletedTask;
                },
                [nameof(IHeartBeat.IsHeldAsync)] = _ => new ValueTask<bool>(Held())
            }));
        }
    }

    /// <summary>Ends a run where it asks for the service that tells the clients.</summary>
    private sealed class NotifiedException : Exception;

    private sealed class ReplacedIndexing(IServiceScopeFactory scopes, Func<Ended> index) : KnowledgeWebsiteVectorizationTask(scopes)
    {
        protected override Task<Outcome> IndexAsync(KnowledgeWebsite website, IServiceProvider services, AiProjectRoomDao websiteDao,
            KnowledgeWebsiteVectors vectors, ILogger<KnowledgeWebsiteVectorizationTask> logger)
        {
            return Task.FromResult(Enum.Parse<Outcome>(index().ToString()));
        }
    }
}
