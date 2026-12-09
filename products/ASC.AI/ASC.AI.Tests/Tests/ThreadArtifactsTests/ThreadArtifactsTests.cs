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

namespace ASC.AI.Tests.Tests.ThreadArtifactsTests;

[Trait("Category", "Storage")]
[Trait("Feature", "AI/ThreadArtifacts")]
public class ThreadArtifactsTests(AspireAppFixture fixture) : ThreadFilesTestBase(fixture)
{
    [Fact]
    public async Task Upload_ByAuthor_AppearsInTheThreadList()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        var uploaded = await UploadArtifactAsync(thread.Id, "report.txt");

        var page = await ListArtifactsAsync(agentId, thread.Id);

        uploaded.Title.Should().Be("report.txt");
        page.Total.Should().Be(1);
        page.Files.Should().ContainSingle().Which.Id.Should().Be(uploaded.Id);
    }

    [Fact]
    public async Task Upload_Twice_LandsInTheSameFolder()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        var first = await UploadArtifactAsync(thread.Id, "first.txt");
        var second = await UploadArtifactAsync(thread.Id, "second.txt");

        var page = await ListArtifactsAsync(agentId, thread.Id);

        second.FolderId.Should().Be(first.FolderId);
        page.Total.Should().Be(2);
        page.Files.Select(f => f.Id).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    [Fact]
    public async Task Upload_SameTitleTwice_KeepsBothFiles()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        var first = await UploadArtifactAsync(thread.Id, "report.txt");
        var second = await UploadArtifactAsync(thread.Id, "report.txt");

        var page = await ListArtifactsAsync(agentId, thread.Id);

        second.Id.Should().NotBe(first.Id);
        second.Title.Should().NotBe(first.Title);
        page.Total.Should().Be(2);
    }

    [Fact]
    public async Task Upload_InParallelToANewThread_CreatesOneFolder()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        var uploaded = await Task.WhenAll(
            UploadArtifactAsync(thread.Id, "first.txt"),
            UploadArtifactAsync(thread.Id, "second.txt"),
            UploadArtifactAsync(thread.Id, "third.txt"));

        var page = await ListArtifactsAsync(agentId, thread.Id);

        uploaded.Select(f => f.FolderId).Distinct().Should().ContainSingle();
        page.Total.Should().Be(3);
    }

    [Fact]
    public async Task Upload_ToThreadsOfTheSameAgent_UsesAFolderPerThread()
    {
        var agentId = await CreateAgentAsync();
        var firstThread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var secondThread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        var first = await UploadArtifactAsync(firstThread.Id, "first.txt");
        var second = await UploadArtifactAsync(secondThread.Id, "second.txt");

        var firstPage = await ListArtifactsAsync(agentId, firstThread.Id);
        var secondPage = await ListArtifactsAsync(agentId, secondThread.Id);

        second.FolderId.Should().NotBe(first.FolderId);
        firstPage.Files.Should().ContainSingle().Which.Id.Should().Be(first.Id);
        secondPage.Files.Should().ContainSingle().Which.Id.Should().Be(second.Id);
    }

    [Fact]
    public async Task Upload_ToAThreadOutsideAnAgent_Returns400()
    {
        var thread = await CreateThreadInternalAsync();

        using var response = await PostArtifactAsync(thread.Id, "report.txt");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upload_ToAnUnknownThread_Returns404()
    {
        using var response = await PostArtifactAsync(Guid.CreateVersion7(), "report.txt");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_ToSomeoneElsesThread_Returns403AndAddsNothing()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var member = await InviteMemberAsync(agentId);

        await _aiClient.Authenticate(member);
        using var response = await PostArtifactAsync(thread.Id, "report.txt");
        await _aiClient.Authenticate(Owner);

        var page = await ListArtifactsAsync(agentId, thread.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task Upload_AnEmptyFile_Returns400AndAddsNothing()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        using var response = await PostArtifactAsync(thread.Id, "empty.txt", []);

        var page = await ListArtifactsAsync(agentId, thread.Id);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task Upload_AFileOverTheLimit_Returns400AndAddsNothing()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        using var response = await PostArtifactAsync(thread.Id, "large.txt", new byte[(100 * 1024 * 1024) + 1]);

        var page = await ListArtifactsAsync(agentId, thread.Id);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task Upload_DoesNotExposeFolderIdsInTheThread()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        await UploadArtifactAsync(thread.Id, "report.txt");

        using var response = await _ai.GetAsync($"{ThreadsPath}/{thread.Id}", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().NotContainEquivalentOf("folderId");
    }

    [Fact]
    public async Task List_ThreadWithoutArtifacts_ReturnsAnEmptyPage()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());

        var page = await ListArtifactsAsync(agentId, thread.Id);

        page.Files.Should().BeEmpty();
        page.Total.Should().Be(0);
    }

    [Fact]
    public async Task List_WithCountAndStartIndex_ReturnsThatPage()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        await UploadArtifactAsync(thread.Id, "first.txt");
        await UploadArtifactAsync(thread.Id, "second.txt");

        var page = await ListArtifactsAsync(agentId, thread.Id, count: 1, startIndex: 1);

        page.Files.Should().ContainSingle();
        page.Total.Should().Be(2);
    }

    [Fact]
    public async Task List_WithSortBy_KeepsTheSavedDefaultOrder()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        await UploadArtifactAsync(thread.Id, "report.txt");

        await FoldersApi.GetMyFolderAsync(sortBy: nameof(SortedByType.AZ), sortOrder: SortOrder.Ascending, cancellationToken: TestContext.Current.CancellationToken);

        await RoomsAiApi.GetThreadArtifactsAsync(agentId, thread.Id, sortBy: nameof(SortedByType.Size), sortOrder: SortOrder.Descending, cancellationToken: TestContext.Current.CancellationToken);

        var settings = await FilesSettingsApi.GetFilesSettingsAsync(TestContext.Current.CancellationToken);

        settings.Response.DefaultOrder.Property.Should().Be(SortedByType.AZ);
        settings.Response.DefaultOrder.IsAsc.Should().BeTrue();
    }

    [Fact]
    public async Task List_SomeoneElsesThread_Returns404EvenToTheAgentOwner()
    {
        var agentId = await CreateAgentAsync();
        var member = await InviteMemberAsync(agentId);

        await _aiClient.Authenticate(member);
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var uploaded = await UploadArtifactAsync(thread.Id, "report.txt");
        await _aiClient.Authenticate(Owner);

        await FilesHttpClient.Authenticate(member);
        var memberPage = await ListArtifactsAsync(agentId, thread.Id);

        await FilesHttpClient.Authenticate(Owner);
        var ownerStatus = await ArtifactsStatusAsync(agentId, thread.Id);

        memberPage.Files.Should().ContainSingle().Which.Id.Should().Be(uploaded.Id);
        ownerStatus.Should().Be(404);
    }

    [Fact]
    public async Task List_ThreadOfAnotherAgent_Returns404()
    {
        var agentId = await CreateAgentAsync();
        var otherAgentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        await UploadArtifactAsync(thread.Id, "report.txt");

        var status = await ArtifactsStatusAsync(otherAgentId, thread.Id);

        status.Should().Be(404);
    }

    [Fact]
    public async Task List_ByAMemberWithoutAccessToTheAgent_Returns403()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var outsider = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);

        await FilesHttpClient.Authenticate(outsider);
        var status = await ArtifactsStatusAsync(agentId, thread.Id);
        await FilesHttpClient.Authenticate(Owner);

        status.Should().Be(403);
    }
}
