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

namespace ASC.AI.Tests.Tests.KnowledgeWebsitesTests;

/// <summary>
/// Helpers for the websites of the Knowledge rooms in a chat round. The round's tools are read where the chat service
/// reads them, from the AI service's internal <c>tools/list</c> and <c>tools/call</c>, with the tool context the chat
/// service would send: the connected Knowledge rooms and whether the round has the web crawling tool. The website
/// routes of the Files service are called over raw HTTP, since the pinned <c>sdk/docspace-api-sdk-csharp</c> predates
/// them (the rebuilt DocSpace.API.SDK 4.1.0 package has them under an unchanged version). A Knowledge room needs
/// vectorization, which the stand cannot set up through the API, so <see cref="BaseTest.SetUpVectorizationAsync"/> writes
/// its settings before the first request.
/// </summary>
public abstract class KnowledgeWebsitesTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    protected const string ToolsListPath = "/internal/ai/tools/list";
    protected const string ToolsCallPath = "/internal/ai/tools/call";

    protected const string WebsitesTool = "onlyoffice_knowledge_websites";
    protected const string KnowledgeSearchTool = "onlyoffice_knowledge_search";
    protected const string WebsitesBlock = "<knowledge_websites>";

    private const int KnowledgeRoomFolderType = 39;

    protected RawApiClient Files => new(FilesHttpClient);

    /// <summary>A Knowledge room of the owner holding <paramref name="count"/> websites, added one after another.</summary>
    protected async Task<KnowledgeRoom> CreateKnowledgeRoomAsync(int count, string? prefix = null)
    {
        await FilesHttpClient.Authenticate(Owner);

        var room = await RoomsApi.CreateRoomAsync(
            new CreateRoomRequestDto($"Knowledge {Guid.NewGuid():N}", roomType: RoomType.KnowledgeRoom),
            TestContext.Current.CancellationToken);

        var roomId = room.Response.Id;
        prefix ??= $"https://203.0.113.1/{roomId}/page-";
        List<string> urls = [];

        for (var i = 0; i < count; i++)
        {
            var url = prefix + i.ToString(CultureInfo.InvariantCulture);
            await AddWebsiteAsync(roomId, url);
            urls.Add(url);
        }

        return new KnowledgeRoom(roomId, room.Response.Title, urls);
    }

    protected async Task AddWebsiteAsync(int roomId, string url)
    {
        using var response = await Files.PostAsync($"api/2.0/files/rooms/{roomId}/websites", new { url }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    protected async Task ShareRoomAsync(int roomId, Guid userId, FileShare access)
    {
        await FilesHttpClient.Authenticate(Owner);

        await RoomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest([new RoomInvitation(userId, access)], notify: false),
            TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// A Knowledge room on a portal where vectorization is not set up, holding these addresses: the state of a room made
    /// while vectorization was on, after it was switched off. The stand cannot switch it off through the API (the settings
    /// are written to the database and cached), so the room is an Instructions room turned into a Knowledge room, and its
    /// websites are written to the table as the server writes them.
    /// </summary>
    protected async Task<KnowledgeRoom> CreateKnowledgeRoomWithoutVectorizationAsync(params string[] urls)
    {
        await FilesHttpClient.Authenticate(Owner);

        var room = await RoomsApi.CreateRoomAsync(
            new CreateRoomRequestDto($"Knowledge {Guid.NewGuid():N}", roomType: RoomType.InstructionsRoom),
            TestContext.Current.CancellationToken);

        var roomId = room.Response.Id;

        await using var connection = await OpenDatabaseAsync();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "UPDATE files_folder SET folder_type = @type WHERE tenant_id = @tenantId AND id = @id;";
            command.Parameters.AddWithValue("@type", KnowledgeRoomFolderType);
            command.Parameters.AddWithValue("@tenantId", TenantId);
            command.Parameters.AddWithValue("@id", roomId);

            (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
        }

        foreach (var url in urls)
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                INSERT INTO files_knowledge_website (tenant_id, room_id, url, url_hash, create_by, create_on)
                VALUES (@tenantId, @roomId, @url, @urlHash, @createBy, UTC_TIMESTAMP());
                """;
            command.Parameters.AddWithValue("@tenantId", TenantId);
            command.Parameters.AddWithValue("@roomId", roomId);
            command.Parameters.AddWithValue("@url", url);
            command.Parameters.AddWithValue("@urlHash", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url))));
            command.Parameters.AddWithValue("@createBy", Owner.Id.ToString());

            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        return new KnowledgeRoom(roomId, room.Response.Title, [.. urls]);
    }

    /// <summary>
    /// Marks the website of the room with this address deleted, as a delete whose removal of the chunks failed leaves it;
    /// the mark is a day ahead, so the sweep of the AI worker leaves the row during the test.
    /// </summary>
    protected async Task MarkDeletedAsync(int roomId, string url)
    {
        await using var connection = await OpenDatabaseAsync();
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_knowledge_website SET deleted_on = @deletedOn WHERE tenant_id = @tenantId AND room_id = @roomId AND url = @url;";
        command.Parameters.AddWithValue("@deletedOn", DateTime.UtcNow.AddDays(1));
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@roomId", roomId);
        command.Parameters.AddWithValue("@url", url);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    /// <summary>The prompt and the tools of a round, as the AI service answers the chat service.</summary>
    protected async Task<ToolList> ListToolsAsync(object context)
    {
        using var response = await _ai.PostAsync(ToolsListPath, context, TestContext.Current.CancellationToken);

        return await _ai.ReadAsync<ToolList>(response, TestContext.Current.CancellationToken);
    }

    /// <summary>Calls the websites tool in a round connected to <paramref name="knowledgeRoomIds"/>, with the web crawling tool.</summary>
    protected async Task<ToolCallOutcome> CallWebsitesToolAsync(int[] knowledgeRoomIds, object arguments)
    {
        var body = new
        {
            knowledgeRoomIds,
            webCrawlingAvailable = true,
            calls = new[] { new { id = Guid.NewGuid().ToString("N"), name = WebsitesTool, arguments } }
        };

        using var response = await _ai.PostAsync(ToolsCallPath, body, TestContext.Current.CancellationToken);
        var results = await _ai.ReadAsync<List<ToolCallOutcome>>(response, TestContext.Current.CancellationToken);

        return results.Should().ContainSingle().Subject;
    }

    /// <summary>The addresses the prompt lists, in the order it lists them.</summary>
    protected static List<string> AddressLines(string prompt)
    {
        return [.. prompt.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.StartsWith("- http", StringComparison.Ordinal)).Select(line => line[2..])];
    }

    protected static object Round(bool? webCrawlingAvailable, params int[] knowledgeRoomIds)
    {
        return webCrawlingAvailable is { } available
            ? new { knowledgeRoomIds, webCrawlingAvailable = available }
            : new { knowledgeRoomIds };
    }

    protected sealed record KnowledgeRoom(int Id, string Title, List<string> Urls)
    {
        /// <summary>The addresses newest first, the order the prompt and the tool give them in.</summary>
        public List<string> NewestFirst => [.. Enumerable.Reverse(Urls)];
    }

    protected sealed record ToolList(string Prompt, List<ToolEntry> Tools)
    {
        public List<string> Names => [.. Tools.Select(tool => tool.Name)];
    }

    protected sealed record ToolEntry(string Name, string Description);

    protected sealed record ToolCallOutcome(string Id, string Name, JsonElement Result, string? Error)
    {
        public WebsitesPage? Page => Result.ValueKind == JsonValueKind.Object
            ? Result.Deserialize<WebsitesPage>(JsonSerializerOptions.Web)
            : null;
    }

    protected sealed record WebsitesPage(int RoomId, int Total, int Offset, List<string> Urls);
}
