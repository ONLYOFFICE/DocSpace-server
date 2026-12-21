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
/// <c>retryKnowledgeWebsiteVectorization</c>: a website whose indexing failed, or that is <c>InProgress</c> while no task
/// holds it, is queued again and answered <c>InProgress</c>; the portal of a test cannot index a page (see
/// <see cref="KnowledgeWebsiteVectorizationTests"/>), so the new indexing ends <c>Failed</c> again. A <c>Completed</c>
/// website gets 409 (one a task holds is decided by <c>KnowledgeWebsiteIndexAgainTests</c>), a caller without the right
/// to create content 403, a website the room does not hold and an id that is no Knowledge room 404, and
/// <c>security.Vectorization</c> of each website says which of them a caller may index again. The websites are written by
/// SQL: reaching <c>Failed</c> through an add would take the whole indexing of the add first.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteRetryTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    private const int InProgress = 0;

    private const int Completed = 1;

    private const int Failed = 2;

    [Fact]
    public async Task Retry_FailedWebsite_AnswersInProgressAndEndsFailedAgain()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);

        using var response = await RetryWebsiteResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var website = await Files.ReadAsync<Website>(response, TestContext.Current.CancellationToken);
        (website.Id, website.Url, website.VectorizationStatus).Should().Be((websiteId, "https://203.0.113.1/pricing", InProgress));

        var websites = await PollWebsitesAsync(roomId, page => page.Single().VectorizationStatus != InProgress);
        websites.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((websiteId, Failed));
    }

    [Fact]
    public async Task Retry_InProgressWebsiteNoTaskHolds_AnswersInProgressAndEndsFailed()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, InProgress);

        using var response = await RetryWebsiteResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        (await Files.ReadAsync<Website>(response, TestContext.Current.CancellationToken)).VectorizationStatus.Should().Be(InProgress);

        var websites = await PollWebsitesAsync(roomId, page => page.Single().VectorizationStatus != InProgress);
        websites.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((websiteId, Failed));
    }

    [Fact]
    public async Task Retry_CompletedWebsite_Returns409AndStaysCompleted()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Completed);

        using var response = await RetryWebsiteResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorMessageAsync(response)).Should().Be(NotToIndexAgainMessage);
        (await GetWebsitesAsync(roomId)).Response!.Single().VectorizationStatus.Should().Be(Completed);
    }

    [Fact]
    public async Task Security_Vectorization_TrueForFailedAndStoppedWebsitesOfACreator_FalseForAViewer()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var failed = await InsertWebsiteAsync(roomId, "https://203.0.113.1/failed", Owner.Id, Failed);
        var completed = await InsertWebsiteAsync(roomId, "https://203.0.113.1/completed", Owner.Id, Completed);
        var stopped = await InsertWebsiteAsync(roomId, "https://203.0.113.1/stopped", Owner.Id, InProgress);
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);

        var owners = FlagsOf((await GetWebsitesAsync(roomId)).Response!);

        await _filesClient.Authenticate(viewer);
        var viewers = FlagsOf((await GetWebsitesAsync(roomId)).Response!);

        owners.Should().BeEquivalentTo(new Dictionary<int, bool> { [failed] = true, [completed] = false, [stopped] = true });
        viewers.Should().BeEquivalentTo(new Dictionary<int, bool> { [failed] = false, [completed] = false, [stopped] = false });
    }

    [Fact]
    public async Task Retry_TwoCallsAtOnce_OneAnswers200AndTheOther409()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);

        var responses = await Task.WhenAll(RetryWebsiteResponseAsync(roomId, websiteId), RetryWebsiteResponseAsync(roomId, websiteId));

        try
        {
            responses.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task Retry_ByAContentCreator_AWebsiteAnotherAccountAdded_AnswersInProgress()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);
        var creator = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);

        await _filesClient.Authenticate(creator);
        using var response = await RetryWebsiteResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        (await Files.ReadAsync<Website>(response, TestContext.Current.CancellationToken)).VectorizationStatus.Should().Be(InProgress);
    }

    [Fact]
    public async Task Retry_ByAViewer_Returns403AndTheWebsiteStaysFailed()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);
        var viewer = await InviteContact(EmployeeType.User);
        await InviteToRoom(roomId, viewer, FileShare.Read);

        await _filesClient.Authenticate(viewer);
        using var response = await RetryWebsiteResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
        (await GetWebsitesAsync(roomId)).Response!.Single().VectorizationStatus.Should().Be(Failed);
    }

    [Fact]
    public async Task Retry_WebsiteOfAnotherRoom_Returns404AndItStaysFailed()
    {
        await SetUpVectorizationAsync();
        var roomA = await CreateKnowledgeRoomAsync();
        var roomB = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomB, "https://203.0.113.1/pricing", Owner.Id, Failed);

        using var response = await RetryWebsiteResponseAsync(roomA, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoWebsiteMessage);
        (await GetWebsitesAsync(roomB)).Response!.Single().VectorizationStatus.Should().Be(Failed);
    }

    [Fact]
    public async Task Retry_DeletedWebsite_Returns404()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);
        await MarkDeletedAsync(websiteId, DateTime.UtcNow.AddDays(1));

        using var response = await RetryWebsiteResponseAsync(roomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoWebsiteMessage);
    }

    [Fact]
    public async Task Retry_IdThatIsNoKnowledgeRoom_Returns404()
    {
        await SetUpVectorizationAsync();
        var roomId = await CreateKnowledgeRoomAsync();
        var websiteId = await InsertWebsiteAsync(roomId, "https://203.0.113.1/pricing", Owner.Id, Failed);
        var instructionsRoomId = await CreateInstructionsRoomAsync();

        using var response = await RetryWebsiteResponseAsync(instructionsRoomId, websiteId);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(response)).Should().Be(NoRoomMessage);
    }

    private static Dictionary<int, bool> FlagsOf(List<Website> websites)
    {
        return websites.ToDictionary(w => w.Id, w => w.Security!["Vectorization"]);
    }
}
