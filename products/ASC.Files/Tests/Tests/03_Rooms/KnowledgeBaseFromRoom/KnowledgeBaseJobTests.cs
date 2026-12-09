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
/// What the job of <c>POST /files/rooms/{id}/knowledgebase</c> creates, what it skips and what it leaves behind when
/// it fails.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "KnowledgeBaseFromRoom")]
public class KnowledgeBaseJobTests(AspireAppFixture fixture) : KnowledgeBaseFromRoomTestBase(fixture)
{
    private const string AiAgentFeature = "aiagent";

    [Fact]
    public async Task Job_NestedFolders_AreFlattenedIntoTheRootWithFreeNames()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB job nested");
        var folder = await CreateFolder("nested", room.Id);
        await CreateFile("a.docx", room.Id);
        await CreateFile("a.docx", folder.Id);
        await UploadAsync(folder.Id, "b.md");

        var status = await RunJobAsync(room.Id, "Autotest KB nested base");

        status.Should().BeEquivalentTo(new { Error = (string?)null, Progress = 100d, CopiedCount = 3, SkippedCount = 0 });
        var content = await GetFolderContentAsync(status.RoomId);
        content.Folders.Should().BeEmpty();
        FileTitlesOf(content).Should().BeEquivalentTo("a.docx", "a (1).docx", "b.md");
        content.Files.OfType<FileDto>().Select(f => f.VectorizationStatus.HasValue).Should().Equal([true, true, true], "every copy is queued for vectorization");
    }

    [Fact]
    public async Task Job_PublicRoomWithMembersTagsLogoAndASetting_CarriesNothingOverAndLeavesTheSourceAsItWas()
    {
        await SetUpVectorizationAsync();
        var room = await CreateRoom(new CreateRoomRequestDto("Autotest KB job public", roomType: RoomType.PublicRoom, tags: ["autotest-kb-tag"], denyDownload: true));
        await InviteToRoom(room.Id, await InviteContact(EmployeeType.RoomAdmin), FileShare.RoomManager);
        await InviteToRoom(room.Id, await InviteContact(EmployeeType.User), FileShare.ContentCreator);
        await SetLogoAsync(room.Id);
        await CreateFile("document.docx", room.Id);
        var sourceShare = await ShareOfAsync(room.Id);
        var sourceLogo = (await GetRoomInfoAsync(room.Id)).Logo.Original;
        sourceLogo.Should().NotBeNullOrEmpty("the source has a logo to carry over");

        var status = await RunJobAsync(room.Id, "Autotest KB public base", confirmProtected: true);

        status.Error.Should().BeNull();
        var created = await GetRoomInfoAsync(status.RoomId);
        created.Title.Should().Be("Autotest KB public base");
        created.RoomType.Should().Be(RoomType.KnowledgeRoom);
        created.CreatedBy.Id.Should().Be(Owner.Id);
        created.Tags.Should().BeEmpty();
        created.Logo.Original.Should().BeEmpty();
        created.DenyDownload.Should().BeFalse();
        (await ShareOfAsync(status.RoomId)).Should().Equal(Owner.Id.ToString());
        (await LinkCountAsync(status.RoomId)).Should().Be(0);

        var source = await GetRoomInfoAsync(room.Id);
        source.Tags.Should().Equal("autotest-kb-tag");
        source.Logo.Original.Should().Be(sourceLogo);
        source.DenyDownload.Should().BeTrue();
        (await ShareOfAsync(room.Id)).Should().Equal(sourceShare).And.HaveCount(3);
        (await LinkCountAsync(room.Id)).Should().Be(1, "the primary external link of a public room");
        FileTitlesOf(await GetFolderContentAsync(room.Id)).Should().Equal("document.docx");
    }

    [Fact]
    public async Task Job_StartedByARoomAdminWithReadAccess_MakesTheRoomOfThatAccount()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB job room admin");
        await CreateFile("document.docx", room.Id);
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(room.Id, roomAdmin, FileShare.Read);

        await _filesClient.Authenticate(roomAdmin);
        var status = await RunJobAsync(room.Id, "Autotest KB room admin base");

        status.Should().BeEquivalentTo(new { Error = (string?)null, CopiedCount = 1, SkippedCount = 0 });
        (await GetRoomInfoAsync(status.RoomId)).CreatedBy.Id.Should().Be(roomAdmin.Id);
        (await ShareOfAsync(status.RoomId)).Should().Equal(roomAdmin.Id.ToString());
    }

    [Fact]
    public async Task Job_NewRoom_IsListedInTheAiSectionAndCountsTowardTheAiAgentLimit()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB job counted");
        await CreateFile("document.docx", room.Id);
        var before = await GetAiAgentCountAsync();

        var status = await RunJobAsync(room.Id, "Autotest KB counted base");

        status.Error.Should().BeNull();
        (await GetKnowledgeRoomsAsync()).Should().ContainSingle().Which.Id.Should().Be(status.RoomId);
        (await GetAiAgentCountAsync()).Should().Be(before + 1);
    }

    [Fact]
    public async Task Job_FilesAKnowledgeRoomDoesNotAccept_AreSkippedAndCounted()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB job skipped");
        await CreateFile("one.docx", room.Id);
        await CreateFile("two.docx", room.Id);
        await CreateFile("three.docx", room.Id);
        await UploadAsync(room.Id, "one.png");
        await UploadAsync(room.Id, "two.png");

        var status = await RunJobAsync(room.Id, "Autotest KB skipped base");

        status.Should().BeEquivalentTo(new { Error = (string?)null, CopiedCount = 3, SkippedCount = 2 });
        FileTitlesOf(await GetFolderContentAsync(status.RoomId)).Should().BeEquivalentTo("one.docx", "two.docx", "three.docx");
    }

    [Fact]
    public async Task Job_AFileWhoseCopyFails_IsSkippedAndTheOthersAreCopied()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB job broken copy");
        await CreateFile("kept.docx", room.Id);
        await LoseContentAsync((await CreateFile("broken.docx", room.Id)).Id);

        var status = await RunJobAsync(room.Id, "Autotest KB broken copy base");

        status.Should().BeEquivalentTo(new { Error = (string?)null, CopiedCount = 1, SkippedCount = 1 });
        FileTitlesOf(await GetFolderContentAsync(status.RoomId)).Should().Equal("kept.docx");
    }

    [Fact]
    public async Task Job_NoFileCouldBeCopied_EndsWithAnErrorAndLeavesNoRoom()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB job nothing copied");
        await LoseContentAsync((await CreateFile("only.docx", room.Id)).Id);
        var before = await GetAiAgentCountAsync();

        var status = await RunJobAsync(room.Id, "Autotest KB nothing copied base");

        status.Should().BeEquivalentTo(new { Error = "No file of the room could be copied into the knowledge base", RoomId = -1, CopiedCount = 0, SkippedCount = 1 });
        (await GetKnowledgeRoomsAsync()).Should().BeEmpty();
        (await GetAiAgentCountAsync()).Should().Be(before);
        FileTitlesOf(await GetFolderContentAsync(room.Id)).Should().Equal("only.docx");
    }

    private async Task<int> LinkCountAsync(int roomId)
    {
        return (await _roomsApi.GetRoomLinksAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response.Count;
    }

    /// <summary>Gives the room a 1x1 PNG as its logo.</summary>
    private async Task SetLogoAsync(int roomId)
    {
        await using var image = new MemoryStream(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="));
        var uploaded = await _roomsApi.UploadRoomLogoAsync(new FileParameter("logo.png", "image/png", image), TestContext.Current.CancellationToken);

        await _roomsApi.CreateRoomLogoAsync(roomId, new LogoRequest(uploaded.Response.Data?.ToString() ?? string.Empty, 0, 0, 1, 1), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The ids of the accounts the room is shared with. Read over raw HTTP: the SDK types <c>sharedTo</c> as an
    /// untyped object, so the id is taken from the JSON.
    /// </summary>
    private async Task<List<string>> ShareOfAsync(int roomId)
    {
        using var response = await Files.GetAsync($"api/2.0/files/rooms/{roomId}/share", TestContext.Current.CancellationToken);
        var share = await Files.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return share.EnumerateArray().Select(s => s.GetProperty("sharedTo").GetProperty("id").GetString()!).Order().ToList();
    }

    private async Task<int> GetAiAgentCountAsync()
    {
        await _webApiClient.Authenticate(Owner);
        var quota = (await _paymentApi.GetQuotaPaymentInformationAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        return Convert.ToInt32(quota.Features.Single(f => f.Id == AiAgentFeature).Used.Value);
    }

    /// <summary>
    /// Makes the record of a file point at a version that has no content in the storage: the summary still counts the
    /// file, and its copy fails.
    /// </summary>
    private async Task LoseContentAsync(int fileId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE files_file SET version = version + 50 WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", fileId);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }
}
