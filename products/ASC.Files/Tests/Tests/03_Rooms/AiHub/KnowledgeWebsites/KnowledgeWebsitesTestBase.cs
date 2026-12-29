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
/// Helpers for the websites of a Knowledge room. The website calls are made over raw HTTP, since the pinned
/// <c>sdk/docspace-api-sdk-csharp</c> predates them (the rebuilt DocSpace.API.SDK 4.1.0 package has them under an
/// unchanged version, so a machine that cached the earlier 4.1.0 builds without them); the rooms, the invitations
/// and the audit trail go through the SDK. A Knowledge room needs
/// vectorization, and adding a website or indexing one again also needs web search, so a test calls
/// <see cref="SetUpWebsitesAsync"/> before its first request; a test of a portal without one of the two sets up the other
/// alone.
/// </summary>
public abstract class KnowledgeWebsitesTestBase(AspireAppFixture fixture) : AiHubTestBase(fixture)
{
    protected const string ModifyKnowledgeWebsite = "s:modify-knowledge-website";

    private const int KnowledgeRoomFolderType = 39;

    protected const string NoRightMessage = "Access denied";

    protected const string NoRoomMessage = "The required folder was not found";

    protected const string ExistsMessage = "The knowledge base already holds this website";

    protected const string NoWebsiteMessage = "The knowledge base holds no such website";

    protected const string InvalidUrlMessage = "The website must be an absolute http or https address with a host and without a user name, spaces or control characters, at most 2048 characters long (Parameter 'url')";

    protected const string HostRefusedMessage = "Couldn't add the website. Check that the address is correct and the site is publicly accessible (Parameter 'url')";

    /// <summary>
    /// Sets up what a website of a Knowledge room needs: vectorization and web search. Call it before the first request of
    /// the test.
    /// </summary>
    protected async Task SetUpWebsitesAsync()
    {
        await SetUpVectorizationAsync();
        await SetUpWebSearchAsync();
    }

    /// <summary>
    /// Turns web search on for the portal, with a provider that reads no page. Call it before the first request of the test.
    /// </summary>
    protected Task SetUpWebSearchAsync()
    {
        return Fixture.PlantWebSearchSettingsAsync(TenantId, TestContext.Current.CancellationToken);
    }

    protected async Task<int> CreateKnowledgeRoomAsync()
    {
        return (await CreateSectionRoomAsync(RoomType.KnowledgeRoom)).Id;
    }

    protected Task<HttpResponseMessage> AddWebsiteResponseAsync(int roomId, object body)
    {
        return Files.PostAsync($"api/2.0/files/rooms/{roomId}/websites", body, TestContext.Current.CancellationToken);
    }

    protected Task<HttpResponseMessage> AddWebsiteResponseAsync(int roomId, string url)
    {
        return AddWebsiteResponseAsync(roomId, new { url });
    }

    protected async Task<Website> AddWebsiteAsync(int roomId, string url)
    {
        using var response = await AddWebsiteResponseAsync(roomId, url);

        return await Files.ReadAsync<Website>(response, TestContext.Current.CancellationToken);
    }

    protected Task<HttpResponseMessage> GetWebsitesResponseAsync(int roomId, string query = "")
    {
        return Files.GetAsync($"api/2.0/files/rooms/{roomId}/websites{query}", TestContext.Current.CancellationToken);
    }

    protected async Task<RawApiResponse<List<Website>>> GetWebsitesAsync(int roomId, string query = "")
    {
        using var response = await GetWebsitesResponseAsync(roomId, query);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return await Files.ReadEnvelopeAsync<List<Website>>(response, TestContext.Current.CancellationToken);
    }

    protected Task<HttpResponseMessage> DeleteWebsiteResponseAsync(int roomId, int websiteId)
    {
        return Files.DeleteAsync($"api/2.0/files/rooms/{roomId}/websites/{websiteId}", TestContext.Current.CancellationToken);
    }

    protected async Task DeleteWebsiteAsync(int roomId, int websiteId)
    {
        using var response = await DeleteWebsiteResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    protected Task<HttpResponseMessage> RetryWebsitesResponseAsync(int roomId, object body)
    {
        return Files.PostAsync($"api/2.0/files/rooms/{roomId}/websites/vectorization", body, TestContext.Current.CancellationToken);
    }

    protected Task<HttpResponseMessage> RetryWebsitesResponseAsync(int roomId, params int[] websiteIds)
    {
        return RetryWebsitesResponseAsync(roomId, new { websiteIds });
    }

    /// <summary>
    /// Polls the websites of the room until <paramref name="until"/> holds and returns the last page read: the outcome of an
    /// indexing is written by the AI worker after the call that queued it returns, and the suite does not wait for that
    /// worker to start.
    /// </summary>
    protected async Task<List<Website>> PollWebsitesAsync(int roomId, Func<List<Website>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddMinutes(2);

        while (true)
        {
            var websites = (await GetWebsitesAsync(roomId)).Response!;

            if (until(websites) || DateTime.UtcNow >= deadline)
            {
                return websites;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    protected static List<string> UrlsOf(RawApiResponse<List<Website>> page)
    {
        return [.. page.Response!.Select(w => w.Url)];
    }

    /// <summary>Moves the creation time of a stored website, so the order by time differs from the order of the ids.</summary>
    protected async Task SetCreatedAsync(int websiteId, DateTime createOn)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_knowledge_website SET create_on = @createOn WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@createOn", createOn);
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", websiteId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    /// <summary>
    /// Turns a room into a Knowledge room in the table, for a portal without vectorization, where creating one through
    /// the API is refused.
    /// </summary>
    protected async Task MakeKnowledgeRoomAsync(int roomId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_folder SET folder_type = @type WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@type", KnowledgeRoomFolderType);
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", roomId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    /// <summary>
    /// Writes a website of the room into the table, for a portal without vectorization or web search, where adding one
    /// through the API is refused. The hash is the one the server stores: SHA-256 of the address, lower-case hex. The state of the indexing
    /// is <c>InProgress</c> (0), the one an add stores, unless <paramref name="vectorizationStatus"/> says otherwise;
    /// <paramref name="title"/> is the page title a completed indexing stores.
    /// </summary>
    protected async Task<int> InsertWebsiteAsync(int roomId, string url, Guid createBy, int vectorizationStatus = 0, string? title = null)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO files_knowledge_website (tenant_id, room_id, url, url_hash, title, create_by, create_on, vectorization_status)
            VALUES (@tenantId, @roomId, @url, @urlHash, @title, @createBy, UTC_TIMESTAMP(), @vectorizationStatus);
            SELECT LAST_INSERT_ID();
            """;
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@roomId", roomId);
        command.Parameters.AddWithValue("@url", url);
        command.Parameters.AddWithValue("@urlHash", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url))));
        command.Parameters.AddWithValue("@title", (object?)title ?? DBNull.Value);
        command.Parameters.AddWithValue("@createBy", createBy.ToString());
        command.Parameters.AddWithValue("@vectorizationStatus", vectorizationStatus);

        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Marks a stored website deleted at <paramref name="deletedOn"/>, as a delete whose removal of the chunks failed leaves
    /// it. A mark in the future is never older than the period of the sweep, so the sweep leaves the row during the test.
    /// </summary>
    protected async Task MarkDeletedAsync(int websiteId, DateTime deletedOn)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_knowledge_website SET deleted_on = @deletedOn WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@deletedOn", deletedOn);
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", websiteId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    /// <summary>The addresses the room holds, read from the table in the order they were added, marked rows included.</summary>
    protected async Task<List<string>> StoredUrlsAsync(int roomId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT url FROM files_knowledge_website WHERE tenant_id = @tenantId AND room_id = @roomId ORDER BY id;";
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@roomId", roomId);

        var urls = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);

        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            urls.Add(reader.GetString(0));
        }

        return urls;
    }

    /// <summary>
    /// Polls <see cref="StoredUrlsAsync"/> until <paramref name="until"/> holds and returns the last addresses read: the AI
    /// worker removes the row of a deleted website after the answer.
    /// </summary>
    protected async Task<List<string>> PollStoredUrlsAsync(int roomId, Func<List<string>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddMinutes(2);

        while (true)
        {
            var stored = await StoredUrlsAsync(roomId);

            if (until(stored) || DateTime.UtcNow >= deadline)
            {
                return stored;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>An address of exactly <paramref name="length"/> characters.</summary>
    protected static string UrlOfLength(int length)
    {
        const string prefix = "https://203.0.113.1/";

        return prefix + new string('a', length - prefix.Length);
    }

    /// <summary>
    /// One page of <c>getFolderByFolderId</c>, read as raw JSON: the <c>FolderContentDto</c> of the pinned
    /// <c>sdk/docspace-api-sdk-csharp</c> predates <c>websites</c> and drops it. <see cref="Listing.Websites"/> is null when the answer carries no such field.
    /// </summary>
    protected async Task<Listing> GetListingAsync(int folderId, string query = "")
    {
        using var response = await Files.GetAsync($"api/2.0/files/{folderId}{query}", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var content = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        var websites = content.TryGetProperty("websites", out var websitesElement)
            ? websitesElement.Deserialize<List<Website>>(JsonSerializerOptions.Web)
            : null;

        List<string> files = [.. content.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("title").GetString()!)];

        return new Listing(websites, files, content.GetProperty("count").GetInt32(), content.GetProperty("total").GetInt32());
    }

    /// <summary>A Knowledge room holding these websites and these files, each added in the order given.</summary>
    protected async Task<int> CreateKnowledgeRoomAsync(string[] urls, string[] fileTitles)
    {
        await SetUpWebsitesAsync();
        var roomId = await CreateKnowledgeRoomAsync();

        foreach (var url in urls)
        {
            await AddWebsiteAsync(roomId, url);
        }

        foreach (var title in fileTitles)
        {
            await UploadFileAsync(roomId, title);
        }

        return roomId;
    }

    /// <summary>Uploads a small file with this name: a Knowledge room refuses to create a new document, it takes uploads.</summary>
    protected async Task UploadFileAsync(int folderId, string fileName)
    {
        var file = new FileParameter(fileName, "application/octet-stream", new MemoryStream(Encoding.UTF8.GetBytes($"content of {fileName}")));

        await _foldersApi.UploadFileAsync(folderId, file: file, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The history of a room (<c>getFolderHistory</c>), read as raw JSON: the <c>HistoryDataDto</c> of the pinned
    /// <c>sdk/docspace-api-sdk-csharp</c> carries only <c>initiatorName</c> and drops the fields of every kind of
    /// <c>data</c>, the website's <c>id</c> and <c>url</c> among them.
    /// </summary>
    protected async Task<List<HistoryRecord>> GetHistoryAsync(int roomId)
    {
        using var response = await Files.GetAsync($"api/2.0/files/folder/{roomId}/log", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return await Files.ReadAsync<List<HistoryRecord>>(response, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Polls the history of a room until <paramref name="until"/> holds and returns the last one read: the history is
    /// written after the call that caused it returns.
    /// </summary>
    protected async Task<List<HistoryRecord>> PollHistoryAsync(int roomId, Func<List<HistoryRecord>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var history = await GetHistoryAsync(roomId);

            if (until(history) || DateTime.UtcNow >= deadline)
            {
                return history;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The website records of the history, the ones folded into an entry included.</summary>
    protected static List<HistoryRecord> WebsiteRecordsOf(List<HistoryRecord> history, int action)
    {
        return [.. history.SelectMany(e => new[] { e }.Concat(e.Related ?? [])).Where(e => e.Action.Id == action)];
    }

    protected const int KnowledgeWebsiteAdded = 6132;

    protected const int KnowledgeWebsiteDeleted = 6133;

    protected record HistoryRecord(int Id, HistoryAction Action, Creator Initiator, JsonElement? Data, List<HistoryRecord>? Related)
    {
        public int? WebsiteId => Data is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number ? id.GetInt32() : null;

        public string? WebsiteUrl => Data is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("url", out var url) ? url.GetString() : null;
    }

    protected record HistoryAction(int Id, string Key);

    protected record Listing(List<Website>? Websites, List<string> Files, int Count, int Total)
    {
        public List<string>? WebsiteUrls => Websites?.Select(w => w.Url).ToList();
    }

    protected record Website(int Id, string Url, string? Title, Creator CreatedBy, DateTimeOffset Created, int? VectorizationStatus, Dictionary<string, bool>? Security);

    protected record Creator(Guid Id);
}
