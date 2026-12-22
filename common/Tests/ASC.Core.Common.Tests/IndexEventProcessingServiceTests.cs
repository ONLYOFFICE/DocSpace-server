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
/// The lanes the index events are applied in: the events of one file or folder share a lane and wait for each other,
/// the events of other lanes do not wait for them. The service runs on a channel of its own; applying an event is
/// seen by the scope it opens first, and ends there, since the scope has no services.
/// </summary>
public class IndexEventProcessingServiceTests
{
    private const int Lanes = IndexEventProcessingService.Lanes;

    [Fact]
    public void Lanes_AreFour()
    {
        // a deletion of a tree becomes at most this many events, and what a stop drops is counted for this many
        Lanes.Should().Be(4);
    }

    [Fact]
    public void Route_EventsOfOneFile_ShareALane()
    {
        var lanes = Enum.GetValues<FileIndexAction>().Select(action => LaneOfFile(1, 17, action));

        lanes.Distinct().Should().ContainSingle();
    }

    [Fact]
    public void Route_EventsOfOneFolder_ShareALane_AlsoItsDeletionAmongOthers()
    {
        var index = SingleLane(FolderEvent(1, FolderIndexAction.Index, 17));
        var move = SingleLane(FolderEvent(1, FolderIndexAction.UpdateFolders, 17));
        var deletion = SingleLane(FolderDeletion(1, 17));
        var deletionAmongOthers = IndexEventProcessingService.Route(FolderDeletion(1, 16, 17, 18), Lanes)
            .Single(routed => ((FolderIndexIntegrationEvent)routed.Event).FolderIds.Contains(17)).Lane;

        new[] { move, deletion, deletionAmongOthers }.Should().AllBeEquivalentTo(index);
    }

    [Fact]
    public void Route_DeletionOfATree_IsOneDeletionPerLane_EachFolderInItsOwnLane()
    {
        var folderIds = Enumerable.Range(1, 1000).ToArray();

        var routed = IndexEventProcessingService.Route(FolderDeletion(5, folderIds), Lanes)
            .Select(r => (r.Lane, Event: (FolderIndexIntegrationEvent)r.Event))
            .ToList();

        routed.Should().HaveCount(Lanes);
        routed.Select(r => r.Lane).Should().OnlyHaveUniqueItems();
        routed.SelectMany(r => r.Event.FolderIds).Should().BeEquivalentTo(folderIds);
        routed.Should().OnlyContain(r => r.Event.TenantId == 5 && r.Event.Action == FolderIndexAction.Delete
            && r.Event.FolderIds.All(folderId => SingleLane(FolderDeletion(5, folderId)) == r.Lane));
    }

    [Fact]
    public void Route_FilesOfOnePortal_UseEveryLaneEvenly()
    {
        var perLane = Enumerable.Range(1, 400).GroupBy(id => LaneOfFile(1, id, FileIndexAction.Index)).ToDictionary(g => g.Key, g => g.Count());

        perLane.Should().BeEquivalentTo(Enumerable.Range(0, Lanes).ToDictionary(lane => lane, _ => 100));
    }

    [Theory]
    [InlineData(int.MaxValue, int.MaxValue)]
    [InlineData(-1, int.MinValue)]
    public void Route_IdsAtTheEndsOfTheRange_StayWithinTheLanes(int tenantId, int fileId)
    {
        LaneOfFile(tenantId, fileId, FileIndexAction.Index).Should().BeInRange(0, Lanes - 1);
    }

    [Fact]
    public async Task Execute_AnEventIsBeingApplied_TheNextOneOfTheSameFileWaits_AndOneOfAnotherLaneDoesNot()
    {
        using var scopes = new HeldScopes();
        var channel = Channel.CreateUnbounded<IntegrationEvent>();
        using var service = new IndexEventProcessingService(scopes, NullLogger<IndexEventProcessingService>.Instance, channel.Reader,
            new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance));
        await service.StartAsync(TestContext.Current.CancellationToken);

        channel.Writer.TryWrite(FileEvent(1, 10, FileIndexAction.Index));
        channel.Writer.TryWrite(FileEvent(1, 10, FileIndexAction.Delete));
        await scopes.WaitForOpened(1);

        // the second event of the file had its time to start as well
        await Task.Delay(300, TestContext.Current.CancellationToken);
        scopes.Opened.Should().Be(1);

        channel.Writer.TryWrite(FileEvent(1, 11, FileIndexAction.Index));
        await scopes.WaitForOpened(2);

        // each applied event ends with an exception here, so the third one also shows that a failure does not end a lane
        scopes.Release();
        await scopes.WaitForOpened(3);

        await service.StopAsync(TestContext.Current.CancellationToken);
        service.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue("the lanes end with the host");
    }

    [Fact]
    public async Task Stop_ALaneHoldsMoreEvents_AppliesThemBeforeItEnds()
    {
        using var scopes = new HeldScopes();
        var channel = Channel.CreateUnbounded<IntegrationEvent>();
        using var service = new IndexEventProcessingService(scopes, NullLogger<IndexEventProcessingService>.Instance, channel.Reader,
            new ASC.ElasticSearch.TooManyRequestsRetry(NullLogger<ASC.ElasticSearch.TooManyRequestsRetry>.Instance));
        await service.StartAsync(TestContext.Current.CancellationToken);

        for (var i = 0; i < 3; i++)
        {
            channel.Writer.TryWrite(FileEvent(1, 10, FileIndexAction.Index));
        }

        // raised last: once it is being applied, the three events of the other file are in their lane
        channel.Writer.TryWrite(FileEvent(1, 11, FileIndexAction.Index));
        await scopes.WaitForOpened(2);

        var stop = service.StopAsync(TestContext.Current.CancellationToken);
        scopes.Release();
        await stop;

        scopes.Opened.Should().Be(4);
    }

    private static FileIndexIntegrationEvent FileEvent(int tenantId, int fileId, FileIndexAction action) =>
        new(Guid.Empty, tenantId) { FileId = fileId, Action = action };

    private static FolderIndexIntegrationEvent FolderEvent(int tenantId, FolderIndexAction action, int folderId) =>
        new(Guid.Empty, tenantId) { FolderId = folderId, Action = action };

    private static FolderIndexIntegrationEvent FolderDeletion(int tenantId, params int[] folderIds) =>
        new(Guid.Empty, tenantId) { FolderIds = [.. folderIds], Action = FolderIndexAction.Delete };

    private static int LaneOfFile(int tenantId, int fileId, FileIndexAction action) => SingleLane(FileEvent(tenantId, fileId, action));

    private static int SingleLane(IntegrationEvent @event) => IndexEventProcessingService.Route(@event, Lanes).Single().Lane;

    /// <summary>Counts the scopes asked for and holds each one until <see cref="Release"/>.</summary>
    private sealed class HeldScopes : IServiceScopeFactory, IDisposable
    {
        private readonly ManualResetEventSlim _released = new();
        private readonly ServiceProvider _empty = new ServiceCollection().BuildServiceProvider();
        private int _opened;

        public int Opened => Volatile.Read(ref _opened);

        public IServiceScope CreateScope()
        {
            Interlocked.Increment(ref _opened);
            _released.Wait(TimeSpan.FromSeconds(30));

            return _empty.CreateScope();
        }

        public void Release() => _released.Set();

        public async Task WaitForOpened(int count)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);

            while (Opened < count && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }

            Opened.Should().Be(count);
        }

        public void Dispose()
        {
            _released.Set();
            _empty.Dispose();
        }
    }
}
