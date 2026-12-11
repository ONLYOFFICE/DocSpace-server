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
/// <c>POST /files/rooms/{id}/knowledgebase</c>: what the start checks before it queues the job.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "KnowledgeBaseFromRoom")]
public class KnowledgeBaseStartTests(AspireAppFixture fixture) : KnowledgeBaseFromRoomTestBase(fixture)
{
    [Fact]
    public async Task Start_SourceRoomWithEligibleFiles_ReturnsTheStatusOfTheJob()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB start");
        await CreateFile("document.docx", room.Id);

        var started = await StartAsync(room.Id, "Contracts");

        started.Should().BeEquivalentTo(new { SourceRoomId = room.Id, Error = (string?)null });
        started.Id.Should().NotBeNullOrEmpty();
        var ended = await WaitForJobAsync(started.Id);
        ended.Error.Should().BeNull();
        (await GetKnowledgeRoomsAsync()).Should().ContainSingle().Which.Title.Should().Be("Contracts");
    }

    [Theory]
    [InlineData("{}", MissingTitleMessage)]
    [InlineData("{\"title\": null}", BlankTitleMessage)]
    [InlineData("{\"title\": \"\"}", BlankTitleMessage)]
    [InlineData("{\"title\": \"   \"}", BlankTitleMessage)]
    public async Task Start_MissingOrBlankTitle_Returns400AndCreatesNoRoom(string body, string message)
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB start blank title");
        await CreateFile("document.docx", room.Id);

        using var response = await Files.PostRawAsync($"api/2.0/files/rooms/{room.Id}/knowledgebase", body, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorMessageAsync(response)).Should().Be(message);
        await NoJobAndNoRoomAsync();
    }

    [Fact]
    public async Task Start_TitleOf171Characters_Returns400_AndOf170IsAccepted()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB start long title");
        await CreateFile("document.docx", room.Id);

        using var tooLong = await StartResponseAsync(room.Id, new { title = new string('t', 171) });

        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorMessageAsync(tooLong)).Should().Be("The field Title must be a string with a maximum length of 170. (Parameter 'KnowledgeBase.Title')");
        await NoJobAndNoRoomAsync();

        var status = await RunJobAsync(room.Id, new string('t', 170));

        status.Error.Should().BeNull();
        (await GetKnowledgeRoomsAsync()).Should().ContainSingle().Which.Title.Should().Be(new string('t', 170));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_NothingEligible_JobEndsWithAnErrorAndCreatesNoRoom(bool withPictures)
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB start nothing eligible");
        if (withPictures)
        {
            await UploadAsync(room.Id, "one.png");
            await UploadAsync(room.Id, "two.png");
        }

        // the start does not read the files of the room: the job decides and ends with the error
        var status = await RunJobAsync(room.Id, "Autotest KB nothing eligible base");

        status.Should().BeEquivalentTo(new { Error = NoEligibleFilesMessage, RoomId = -1, CopiedCount = 0, SkippedCount = withPictures ? 2 : 0 });
        (await GetKnowledgeRoomsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Start_ByAUser_Returns403()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB start user");
        await CreateFile("document.docx", room.Id);
        var user = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, user, FileShare.ContentCreator);

        await _filesClient.Authenticate(user);
        using var response = await StartResponseAsync(room.Id, new { title = "Autotest KB user base" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        await _filesClient.Authenticate(Owner);
        (await GetKnowledgeRoomsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Start_ForAPrivateRoomOrAKnowledgeRoom_Returns403()
    {
        await SetUpVectorizationAsync();
        var privateRoom = await CreatePrivateRoom("Autotest KB start private", RoomType.CustomRoom);
        var knowledgeRoomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, "Autotest KB start knowledge")).Id;

        using var forPrivate = await StartResponseAsync(privateRoom.Id, new { title = "Autotest KB private base" });
        using var forKnowledge = await StartResponseAsync(knowledgeRoomId, new { title = "Autotest KB knowledge base" });

        forPrivate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(forPrivate)).Should().Be(NoRightMessage);
        forKnowledge.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(forKnowledge)).Should().Be(NoRightMessage);
        (await GetKnowledgeRoomsAsync()).Should().ContainSingle("only the Knowledge room of the arrangement");
    }

    [Fact]
    public async Task Start_NoSuchRoom_Returns404_AndAnonymous401()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB start anonymous");
        await CreateFile("document.docx", room.Id);

        using var missing = await StartResponseAsync(int.MaxValue, new { title = "Autotest KB missing base" });
        await _filesClient.Authenticate(null);
        using var anonymous = await StartResponseAsync(room.Id, new { title = "Autotest KB anonymous base" });

        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(missing)).Should().Be(NoRoomMessage);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await _filesClient.Authenticate(Owner);
        await NoJobAndNoRoomAsync();
    }

    [Fact]
    public async Task Start_WhileTheCallersJobRuns_StartsASecondJob()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB start twice");
        await Task.WhenAll(Enumerable.Range(0, 30).Select(i => UploadAsync(room.Id, $"note {i}.md")));

        var started = await Task.WhenAll(
            StartAsync(room.Id, "Autotest KB twice first"),
            StartAsync(room.Id, "Autotest KB twice second"));

        started.Select(s => s.Id).Should().OnlyHaveUniqueItems();
        (await GetStatusesAsync()).Select(s => s.Id).Should().BeEquivalentTo(started.Select(s => s.Id));

        var ended = new[] { await WaitForJobAsync(started[0].Id), await WaitForJobAsync(started[1].Id) };
        ended.Should().AllSatisfy(status => status.Should().BeEquivalentTo(new { Error = (string?)null, CopiedCount = 30 }));
        (await GetKnowledgeRoomsAsync()).Select(r => r.Id).Should().BeEquivalentTo(ended.Select(s => s.RoomId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public async Task Start_VirtualDataRoomWithoutConfirmation_Returns400AndCreatesNoRoom(bool? confirmProtected)
    {
        await SetUpVectorizationAsync();
        var room = await CreateVirtualRoom("Autotest KB start VDR");
        await CreateFile("document.docx", room.Id);

        using var response = await StartResponseAsync(room.Id, new { title = "Autotest KB VDR base", confirmProtected });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorMessageAsync(response)).Should().Be(ProtectedRoomMessage);
        await NoJobAndNoRoomAsync();
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, null)]
    public async Task Start_ProtectedAndConfirmed_OrNotProtected_StartsTheJob(bool denyDownload, bool? confirmProtected)
    {
        await SetUpVectorizationAsync();
        var room = await CreateRoom(new CreateRoomRequestDto("Autotest KB start protection", roomType: RoomType.CustomRoom, denyDownload: denyDownload));
        await CreateFile("document.docx", room.Id);

        var status = await RunJobAsync(room.Id, "Autotest KB protection base", confirmProtected);

        status.Should().BeEquivalentTo(new { Error = (string?)null, CopiedCount = 1 });
        (await GetKnowledgeRoomsAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Start_VectorizationNotSetUp_AnswersAsCreateRoomDoesForAKnowledgeRoom()
    {
        var room = await CreateCustomRoom("Autotest KB start no vectorization");
        await CreateFile("document.docx", room.Id);

        var createRoom = await Assert.ThrowsAsync<ApiException>(
            async () => await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest KB plain knowledge", roomType: RoomType.KnowledgeRoom), TestContext.Current.CancellationToken));
        using var start = await StartResponseAsync(room.Id, new { title = "Autotest KB no vectorization base" });

        createRoom.ErrorCode.Should().Be(403);
        ((int)start.StatusCode).Should().Be(createRoom.ErrorCode);
        (await ErrorMessageAsync(start)).Should().Be(NoRightMessage, "the room is not a source while vectorization is not set up");
        await NoJobAndNoRoomAsync();
    }

    // the messages of the model validation as the error envelope carries them
    private const string MissingTitleMessage = "JSON deserialization for type 'ASC.Files.ApiModels.RequestDto.CreateKnowledgeBaseFromRoomRequest' was missing required properties including: 'title'. (Parameter '$')";

    private const string BlankTitleMessage = "A room title cannot be empty or consist of whitespace only. (Parameter 'KnowledgeBase.Title')";

    private async Task NoJobAndNoRoomAsync()
    {
        (await GetStatusesAsync()).Should().BeEmpty("nothing was queued");
        (await GetKnowledgeRoomsAsync()).Should().BeEmpty();
    }
}
