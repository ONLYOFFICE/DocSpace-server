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
/// <see cref="ASC.Files.Core.Core.AI.KnowledgeWebsiteManager.RetryVectorizationAsync"/>: the websites of a call are moved
/// by the commands of one website, and two calls that read a failed website before either of them moved it queue its
/// indexing once, since the second finds the row moved when it reads it under the lock. The integration suite cannot hold
/// both calls at that point: a call that reads the website after the other has moved it finds it <c>InProgress</c> with no
/// task holding it and queues it once more by design. The row locks themselves are the database's and are not run here.
/// The socket events have no hub here; their failures are logged and do not stop the call.
/// </summary>
public class KnowledgeWebsiteRetryOnceTests
{
    private const int RoomId = 5;
    private const int WebsiteId = 3_100_001;

    [Fact]
    public async Task Retry_TwoCallsReadTheWebsiteFailed_QueueItsIndexingOnce()
    {
        var website = new StoredKnowledgeWebsite { Id = WebsiteId, RoomId = RoomId, Status = VectorizationStatus.Failed };
        var websites = new StoredKnowledgeWebsites(website);
        var queued = new List<int>();
        var read = Read(website);

        var first = await Manager(websites, queued).RetryVectorizationAsync(Room(), [read]);
        var second = await Manager(websites, queued).RetryVectorizationAsync(Room(), [read]);

        queued.Should().Equal(WebsiteId);
        first.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((WebsiteId, VectorizationStatus.InProgress));
        second.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((WebsiteId, VectorizationStatus.InProgress));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public async Task Retry_FailedWebsites_AreMovedByTwoWritesWhateverTheirNumber(int count)
    {
        var rows = Enumerable.Range(WebsiteId, count)
            .Select(id => new StoredKnowledgeWebsite { Id = id, RoomId = RoomId, Status = VectorizationStatus.Failed })
            .ToArray();
        var websites = new StoredKnowledgeWebsites(rows);
        var queued = new List<int>();

        var answer = await Manager(websites, queued).RetryVectorizationAsync(Room(), [.. rows.Select(Read)]);

        websites.Writes.Should().HaveCount(2);
        rows.Should().OnlyContain(row => row.Status == VectorizationStatus.InProgress);
        queued.Should().Equal(rows.Select(row => row.Id));
        answer.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal(rows.Select(row => (row.Id, VectorizationStatus.InProgress)));
    }

    [Fact]
    public async Task Retry_OneOfTheWebsitesWasIndexedAndOneDeletedMeanwhile_MovesAndQueuesTheOthersOnly()
    {
        var failed = new StoredKnowledgeWebsite { Id = WebsiteId, RoomId = RoomId, Status = VectorizationStatus.Failed };
        var indexed = new StoredKnowledgeWebsite { Id = WebsiteId + 1, RoomId = RoomId, Status = VectorizationStatus.Failed };
        var deleted = new StoredKnowledgeWebsite { Id = WebsiteId + 2, RoomId = RoomId, Status = VectorizationStatus.Failed };
        var websites = new StoredKnowledgeWebsites(failed, indexed, deleted);
        var queued = new List<int>();
        List<KnowledgeWebsite> read = [Read(failed), Read(indexed), Read(deleted)];

        indexed.Status = VectorizationStatus.Completed;
        deleted.Deleted = true;

        var answer = await Manager(websites, queued).RetryVectorizationAsync(Room(), read);

        queued.Should().Equal(failed.Id);
        indexed.Status.Should().Be(VectorizationStatus.Completed);
        deleted.Status.Should().Be(VectorizationStatus.Failed);
        answer.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal(
            (failed.Id, VectorizationStatus.InProgress),
            (indexed.Id, VectorizationStatus.Completed));
    }

    private static KnowledgeWebsite Read(StoredKnowledgeWebsite website)
    {
        return new KnowledgeWebsite(website.Id, website.RoomId, website.Url, website.Title, website.CreateBy, website.CreateOn, website.Status);
    }

    private static Folder<int> Room()
    {
        return new Folder<int>(null) { Id = RoomId, FolderType = FolderType.KnowledgeRoom, RootFolderType = FolderType.AiHub };
    }

    private static ASC.Files.Core.Core.AI.KnowledgeWebsiteManager Manager(StoredKnowledgeWebsites websites, List<int> queued)
    {
        var eventBus = StubProxy<IEventBus>.Create(new()
        {
            [nameof(IEventBus.PublishAsync)] = args =>
            {
                queued.Add(((ASC.Files.Core.Vectorization.Events.KnowledgeWebsiteVectorizationIntegrationEvent)args![0]!).WebsiteId);

                return Task.CompletedTask;
            }
        });

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(StoredKnowledgeWebsites.TenantId, "portal"));

        return new ASC.Files.Core.Core.AI.KnowledgeWebsiteManager(null!, new AiProjectRoomDao(websites, null!), null!, TestAccount.SignIn(Guid.NewGuid()), tenantManager,
            null!, null!, new VectorizationHelper(new InMemoryHeartBeatMonitor()), eventBus, new RecordingLogger<ASC.Files.Core.Core.AI.KnowledgeWebsiteManager>());
    }
}
