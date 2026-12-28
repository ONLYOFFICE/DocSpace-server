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

namespace ASC.Files.Tests.Tests._03_Rooms.AiHub.KnowledgeWebsites;

/// <summary>
/// The chunks of a deleted website, and of the websites of a deleted room, leave the OpenSearch index the chat searches: the
/// call publishes the event, the AI worker receives it and deletes the chunks. The portal of a test cannot index a page, so
/// the test writes the chunks itself. After the delete the marks are moved into the future, where the sweep does not see
/// them, so the event of the call is what removes the chunks.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteChunksDeleteTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int Completed = 1;

    private static readonly Lazy<ElasticClient> _openSearch = new(ConnectToOpenSearch);

    private static bool _workerSubscribed;

    [Fact]
    public async Task DeleteWebsite_ItsChunksLeaveTheIndexAndThoseOfAnotherWebsiteStay()
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        await WaitForTheWorkerAsync(roomId);
        var deleted = await InsertWebsiteWithChunksAsync(roomId, "https://203.0.113.1/pricing");
        var kept = await InsertWebsiteWithChunksAsync(roomId, "https://203.0.113.1/kept");
        (await WebsitesWithChunksAsync()).Should().BeEquivalentTo([deleted, kept]);

        await DeleteWebsiteAsync(roomId, deleted);
        await HideMarksFromTheSweepAsync(roomId);

        (await PollWebsitesWithChunksAsync(ids => !ids.Contains(deleted))).Should().Equal(kept);
        (await PollStoredUrlsAsync(roomId, stored => stored.Count == 1)).Should().Equal("https://203.0.113.1/kept");
    }

    [Fact]
    public async Task DeleteRoom_TheChunksOfItsWebsitesLeaveTheIndexAndThoseOfAnotherRoomStay()
    {
        await SetUpWebsitesAsync();
        var deletedRoomId = await CreateKnowledgeRoomAsync();
        var keptRoomId = await CreateKnowledgeRoomAsync();
        await WaitForTheWorkerAsync(keptRoomId);
        var first = await InsertWebsiteWithChunksAsync(deletedRoomId, "https://203.0.113.1/pricing");
        var second = await InsertWebsiteWithChunksAsync(deletedRoomId, "https://203.0.113.1/help");
        var kept = await InsertWebsiteWithChunksAsync(keptRoomId, "https://203.0.113.1/pricing");
        (await WebsitesWithChunksAsync()).Should().BeEquivalentTo([first, second, kept]);

        await DeleteRoomAndWaitAsync(deletedRoomId);
        await HideMarksFromTheSweepAsync(deletedRoomId);

        (await PollWebsitesWithChunksAsync(ids => !ids.Contains(first) && !ids.Contains(second))).Should().Equal(kept);
        (await PollStoredUrlsAsync(deletedRoomId, stored => stored.Count == 0)).Should().BeEmpty();
    }

    private static ElasticClient ConnectToOpenSearch()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:0:name"] = "default",
                ["elastic:Scheme"] = "http",
                ["elastic:Host"] = IPAddress.Loopback.ToString(),
                ["elastic:Port"] = HostPorts.Of(AppHostConstants.OpensearchPort).ToString(CultureInfo.InvariantCulture)
            })
            .Build();

        return new ElasticClient(NullLogger<ElasticClient>.Instance, new ElasticSettings(new ConfigurationExtension(configuration)));
    }

    /// <summary>
    /// Waits until the AI worker receives the event of a delete: the suite does not wait for that worker to start, and an
    /// event published before it subscribes is lost. The sweep of the worker sends the event of an old mark until its row is gone.
    /// </summary>
    private async Task WaitForTheWorkerAsync(int roomId)
    {
        if (_workerSubscribed)
        {
            return;
        }

        var marked = await InsertWebsiteAsync(roomId, "https://203.0.113.1/marked", Owner.Id, Completed);
        await MarkDeletedAsync(marked, DateTime.UtcNow.AddHours(-1));

        (await PollStoredUrlsAsync(roomId, stored => stored.Count == 0)).Should().BeEmpty("the AI worker removes the row of a deleted website");
        _workerSubscribed = true;
    }

    /// <summary>Writes an indexed website of the room and two chunks of its page, as a completed indexing leaves them.</summary>
    private async Task<int> InsertWebsiteWithChunksAsync(int roomId, string url)
    {
        var websiteId = await InsertWebsiteAsync(roomId, url, Owner.Id, Completed);
        var collection = new KnowledgeWebsiteVectors(new VectorStore(_openSearch.Value)).GetCollection(new VectorCollectionOptions { Dimension = 4, ModelId = "test" });

        await collection.EnsureCollectionExistsAsync(TestContext.Current.CancellationToken);
        await collection.UpsertAsync([Chunk(1), Chunk(2)], TestContext.Current.CancellationToken);

        return websiteId;

        WebsiteChunk Chunk(int number)
        {
            return new WebsiteChunk
            {
                Id = Guid.CreateVersion7(),
                TenantId = TenantId,
                RoomId = roomId,
                WebsiteId = websiteId,
                Url = url,
                Title = "Page",
                TextEmbedding = $"Part {number} of the page",
                Embedding = [1, 0, 0, number]
            };
        }
    }

    /// <summary>Moves the marks of the deleted websites of the room a day ahead: the sweep takes only marks older than its period.</summary>
    private async Task HideMarksFromTheSweepAsync(int roomId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_knowledge_website SET deleted_on = @deletedOn WHERE tenant_id = @tenantId AND room_id = @roomId AND deleted_on IS NOT NULL;";
        command.Parameters.AddWithValue("@deletedOn", DateTime.UtcNow.AddDays(1));
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@roomId", roomId);

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The ids of the websites of the portal that have chunks in the index.</summary>
    private async Task<List<int>> WebsitesWithChunksAsync()
    {
        var client = _openSearch.Value.Instance;
        await client.Indices.RefreshAsync(KnowledgeWebsiteVectors.IndexName, ct: TestContext.Current.CancellationToken);

        var found = await client.SearchAsync<WebsiteChunk>(
            s => s.Index(KnowledgeWebsiteVectors.IndexName).Size(100).Query(q => q.Term(t => t.Field(c => c.TenantId).Value(TenantId))),
            TestContext.Current.CancellationToken);

        found.IsValid.Should().BeTrue(found.DebugInformation);

        return [.. found.Documents.Select(c => c.WebsiteId).Distinct().Order()];
    }

    /// <summary>
    /// Polls <see cref="WebsitesWithChunksAsync"/> until <paramref name="until"/> holds and returns the last ids read: the AI
    /// worker deletes the chunks after the answer.
    /// </summary>
    private async Task<List<int>> PollWebsitesWithChunksAsync(Func<List<int>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddMinutes(2);

        while (true)
        {
            var ids = await WebsitesWithChunksAsync();

            if (until(ids) || DateTime.UtcNow >= deadline)
            {
                return ids;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }
}
