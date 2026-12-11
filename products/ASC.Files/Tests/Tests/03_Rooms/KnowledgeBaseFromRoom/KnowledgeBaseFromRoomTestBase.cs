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

namespace ASC.Files.Tests.Tests._03_Rooms.KnowledgeBaseFromRoom;

/// <summary>
/// Helpers for a Knowledge room made from a room. The stand has no embedding provider, so a test that needs
/// vectorization set up writes the provider settings into the database before its first call. The three operations
/// and the <c>CreateKnowledgeBase</c> flag are read over raw HTTP, since the pinned SDK predates them; everything else
/// goes through the SDK.
/// </summary>
public abstract class KnowledgeBaseFromRoomTestBase(AspireAppFixture fixture) : AiHubTestBase(fixture)
{
    /// <summary>Sets vectorization up on the portal. Call it before the first request of the test.</summary>
    protected Task SetUpVectorizationAsync()
    {
        return Fixture.PlantVectorizationSettingsAsync(TenantId, TestContext.Current.CancellationToken);
    }

    /// <summary><c>security.CreateKnowledgeBase</c> of the room, as the account signed in on the files client reads it.</summary>
    protected async Task<bool> CanCreateKnowledgeBaseAsync(int roomId)
    {
        using var response = await GetRoomResponseAsync(roomId);
        var room = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return room.GetProperty("security").GetProperty("CreateKnowledgeBase").GetBoolean();
    }

    /// <summary>
    /// The size limit of a file in a Knowledge room: <c>ai:vectorization:maxContentLengthBytes</c> of the services'
    /// <c>appsettings.json</c>, which the AppHost configuration does not carry.
    /// </summary>
    protected const long MaxContentLength = 31457280;

    /// <summary>Uploads a small file with this name into the folder and returns its id.</summary>
    protected async Task<int> UploadAsync(int folderId, string fileName)
    {
        var file = new FileParameter(fileName, "application/octet-stream", new MemoryStream(Encoding.UTF8.GetBytes($"content of {fileName}")));
        var uploaded = await _foldersApi.UploadFileAsync(folderId, file: file, cancellationToken: TestContext.Current.CancellationToken);

        return uploaded.Response.Single().Id;
    }

    /// <summary>
    /// Writes the size of a file into the database: a file over the limit of a Knowledge room is tens of megabytes,
    /// and the summary and the job read the size from the file's record.
    /// </summary>
    protected async Task SetContentLengthAsync(int fileId, long contentLength)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_file SET content_length = @length WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@length", contentLength);
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", fileId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    /// <summary>
    /// Uploads the shared <c>new.pdf</c> asset, a real ONLYOFFICE PDF form, into the room without starting its filling.
    /// </summary>
    protected async Task<int> UploadFormAsync(int roomId, string title)
    {
        await using var stream = typeof(KnowledgeBaseFromRoomTestBase).Assembly.GetManifestResourceStream("ASC.Files.Tests.Data.new.pdf")!;

        var session = (await _filesOperationsApi.CreateUploadSessionInFolderAsync(
            roomId,
            new SessionRequest(title, stream.Length),
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        await _filesOperationsApi.UploadAsyncSessionAsync(roomId, session.Id, 1, new FileParameter(stream), TestContext.Current.CancellationToken);

        return (await _filesOperationsApi.FinalizeSessionAsync(roomId, session.Id, TestContext.Current.CancellationToken)).Response.File.Id;
    }

    protected Task<HttpResponseMessage> GetSummaryResponseAsync(int roomId)
    {
        return Files.GetAsync($"api/2.0/files/rooms/{roomId}/knowledgebase/summary", TestContext.Current.CancellationToken);
    }

    protected async Task<SourceSummary> GetSummaryAsync(int roomId)
    {
        using var response = await GetSummaryResponseAsync(roomId);

        return await Files.ReadAsync<SourceSummary>(response, TestContext.Current.CancellationToken);
    }

    protected async Task<List<SourceFile>> GetSummaryFilesAsync(int roomId)
    {
        using var response = await GetSummaryResponseAsync(roomId);

        return (await Files.ReadAsync<SourceSummaryFiles>(response, TestContext.Current.CancellationToken)).Files;
    }

    protected Task<HttpResponseMessage> StartResponseAsync(int roomId, object body)
    {
        return Files.PostAsync($"api/2.0/files/rooms/{roomId}/knowledgebase", body, TestContext.Current.CancellationToken);
    }

    protected async Task<JobStatus> StartAsync(int roomId, string title, bool? confirmProtected = null)
    {
        using var response = await StartResponseAsync(roomId, new { title, confirmProtected });

        return await Files.ReadAsync<JobStatus>(response, TestContext.Current.CancellationToken);
    }

    protected Task<HttpResponseMessage> GetStatusResponseAsync()
    {
        return Files.GetAsync("api/2.0/files/rooms/knowledgebase/status", TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Polls the status of the job of the account signed in on the files client until the job ends or 60 seconds
    /// pass, and returns the last status read; null when the account had no job record at the last poll.
    /// </summary>
    private async Task<JobStatus?> PollJobAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            JobStatus? status = null;

            using (var response = await GetStatusResponseAsync())
            {
                if (!await HasNoRecordAsync(response))
                {
                    status = await Files.ReadAsync<JobStatus>(response, TestContext.Current.CancellationToken);
                }
            }

            if (status is { IsCompleted: true } || DateTime.UtcNow >= deadline)
            {
                return status;
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The last status of <see cref="PollJobAsync"/>, which has to be of a job that ended.</summary>
    protected async Task<JobStatus> WaitForJobAsync()
    {
        var status = await PollJobAsync();

        status.Should().NotBeNull("the account must keep its job record");
        status!.IsCompleted.Should().BeTrue("the job must end within 60 seconds (progress {0}, error '{1}')", status.Progress, status.Error);

        return status;
    }

    /// <summary>Starts the job, waits for its end and returns the last status.</summary>
    protected async Task<JobStatus> RunJobAsync(int roomId, string title, bool? confirmProtected = null)
    {
        await StartAsync(roomId, title, confirmProtected);

        return await WaitForJobAsync();
    }

    /// <summary>The Knowledge rooms of the AI rooms section, as the account signed in on the files client lists them.</summary>
    protected async Task<List<FolderDto>> GetKnowledgeRoomsAsync()
    {
        return [.. (await GetAiHubFoldersAsync()).Where(f => f.RoomType == RoomType.KnowledgeRoom)];
    }

    protected async Task<FolderContentDto> GetFolderContentAsync(int folderId)
    {
        return (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    protected static List<string> FileTitlesOf(FolderContentDto content)
    {
        return [.. content.Files.Select(f => f.Title)];
    }

    /// <summary>The message of a refusal: several refusals of one operation share a status code.</summary>
    protected static async Task<string?> ErrorMessageAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return body.RootElement.GetProperty("error").GetProperty("message").GetString();
    }

    /// <summary>Whether the answer of the status call carries no job record: the envelope has no <c>response</c>.</summary>
    protected static async Task<bool> HasNoRecordAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return !body.RootElement.TryGetProperty("response", out var record) || record.ValueKind == JsonValueKind.Null;
    }

    // The text of a 403 for a refused right in these tests; it is not the message of the exception.
    protected const string NoRightMessage = "Access denied";

    protected const string NoRoomMessage = "The required folder was not found";

    protected const string NoEligibleFilesMessage = "The room has no file that a knowledge base accepts";

    protected const string ProtectedRoomMessage = "The room protects its content, and a knowledge base does not keep that protection. Confirm it to continue";

    protected record JobStatus(int RoomId, double Progress, string? Error, bool IsCompleted, int CopiedCount, int SkippedCount);

    // a room of a test holds a few files, so its summary is complete
    protected record SourceSummary(int EligibleCount, long EligibleSize, SkippedFiles Skipped, bool Protected, bool Complete = true);

    protected record SkippedFiles(int UnsupportedFormat, int TooLarge, int NoAccess);

    protected record SourceSummaryFiles(List<SourceFile> Files);

    protected record SourceFile(int Id, string Title, string Reason);
}
