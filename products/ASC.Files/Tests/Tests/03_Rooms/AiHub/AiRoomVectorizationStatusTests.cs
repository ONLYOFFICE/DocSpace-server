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

namespace ASC.Files.Tests.Tests._03_Rooms.AiHub;

/// <summary>
/// <c>vectorizationStatus</c> of a Knowledge room: the state of its files' indexing, in the AI rooms section and in
/// the room's own answer. The stand refuses to create a Knowledge room (no embedding provider), so an Instructions
/// room is turned into one in the database, and the files' indexing states the stand cannot reach are written there
/// too. The field is read from the raw answer: the pinned SDK predates it.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class AiRoomVectorizationStatusTests(AspireAppFixture fixture) : AiHubTestBase(fixture)
{
    private const int KnowledgeRoomFolderType = 39;
    private const int InProgress = 0;
    private const int Completed = 1;
    private const int Failed = 2;

    [Fact]
    public async Task VectorizationStatus_OneFileFailed_IsFailedInTheSectionAndInTheRoom()
    {
        var roomId = await CreateKnowledgeRoomAsync(Completed, InProgress, Failed);

        (await StatusInSectionAsync(roomId)).Should().Be(Failed);
        (await StatusInRoomAsync(roomId)).Should().Be(Failed);
    }

    [Fact]
    public async Task VectorizationStatus_OneFileInProgress_IsInProgressInTheSectionAndInTheRoom()
    {
        var roomId = await CreateKnowledgeRoomAsync(Completed, InProgress);

        (await StatusInSectionAsync(roomId)).Should().Be(InProgress);
        (await StatusInRoomAsync(roomId)).Should().Be(InProgress);
    }

    [Fact]
    public async Task VectorizationStatus_AllFilesCompleted_IsCompletedInTheSectionAndInTheRoom()
    {
        var roomId = await CreateKnowledgeRoomAsync(Completed, Completed);

        (await StatusInSectionAsync(roomId)).Should().Be(Completed);
        (await StatusInRoomAsync(roomId)).Should().Be(Completed);
    }

    [Fact]
    public async Task VectorizationStatus_SeveralRoomsInTheSection_EachCarriesItsOwn()
    {
        var failedId = await CreateKnowledgeRoomAsync(Failed);
        var completedId = await CreateKnowledgeRoomAsync(Completed);

        var section = await GetAiHubSectionAsync();

        StatusOf(section, failedId).Should().Be(Failed);
        StatusOf(section, completedId).Should().Be(Completed);
    }

    [Fact]
    public async Task VectorizationStatus_NoFileQueuedForIndexing_IsNull()
    {
        var roomId = await CreateKnowledgeRoomAsync([null]);

        (await StatusInSectionAsync(roomId)).Should().BeNull();
        (await StatusInRoomAsync(roomId)).Should().BeNull();
    }

    [Fact]
    public async Task VectorizationStatus_FailedIndexingOfAFileTakenOutOfTheIndex_IsNotCounted()
    {
        var roomId = await CreateInstructionsRoomAsync();
        await WriteVectorizationAsync(await UploadSkillAsync(roomId, $"kept{Guid.NewGuid():N}"[..12]), Completed);
        await WriteVectorizationAsync(await UploadSkillAsync(roomId, $"removed{Guid.NewGuid():N}"[..12]), Failed, deleted: true);
        await MakeKnowledgeRoomAsync(roomId);

        (await StatusInSectionAsync(roomId)).Should().Be(Completed);
        (await StatusInRoomAsync(roomId)).Should().Be(Completed);
    }

    [Fact]
    public async Task VectorizationStatus_InstructionsRoomAndProject_CarryNoField()
    {
        var instructionsId = await CreateInstructionsRoomAsync();
        var fileId = await UploadSkillAsync(instructionsId, $"skill{Guid.NewGuid():N}"[..12]);
        await WriteVectorizationAsync(fileId, Failed);
        var projectId = await CreateProjectAsync();

        (await StatusInSectionAsync(instructionsId)).Should().BeNull();
        (await StatusInRoomAsync(instructionsId)).Should().BeNull();
        (await StatusInRoomAsync(projectId)).Should().BeNull();
    }

    private async Task<int> CreateKnowledgeRoomAsync(params int?[] fileStatuses)
    {
        var roomId = await CreateInstructionsRoomAsync();

        foreach (var status in fileStatuses)
        {
            var fileId = await UploadSkillAsync(roomId, $"skill{Guid.NewGuid():N}"[..12]);
            if (status.HasValue)
            {
                await WriteVectorizationAsync(fileId, status.Value);
            }
        }

        await MakeKnowledgeRoomAsync(roomId);

        return roomId;
    }

    private async Task MakeKnowledgeRoomAsync(int roomId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_folder SET folder_type = @type WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@type", KnowledgeRoomFolderType);
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", roomId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    private async Task WriteVectorizationAsync(int fileId, int status, bool deleted = false)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO files_file_vectorization (tenant_id, file_id, status, updated_on, deleted_on)
            VALUES (@tenantId, @fileId, @status, UTC_TIMESTAMP(), IF(@deleted, UTC_TIMESTAMP(), NULL));
            """;
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@fileId", fileId);
        command.Parameters.AddWithValue("@status", status);
        command.Parameters.AddWithValue("@deleted", deleted);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }

    private async Task<int?> StatusInSectionAsync(int roomId)
    {
        return StatusOf(await GetAiHubSectionAsync(), roomId);
    }

    private async Task<int?> StatusInRoomAsync(int roomId)
    {
        using var response = await GetRoomResponseAsync(roomId);

        return StatusOf(await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken));
    }

    private static int? StatusOf(JsonElement section, int roomId)
    {
        return StatusOf(section.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("id").GetInt32() == roomId));
    }

    private static int? StatusOf(JsonElement folder)
    {
        return folder.TryGetProperty("vectorizationStatus", out var status) && status.ValueKind != JsonValueKind.Null
            ? status.GetInt32()
            : null;
    }
}
