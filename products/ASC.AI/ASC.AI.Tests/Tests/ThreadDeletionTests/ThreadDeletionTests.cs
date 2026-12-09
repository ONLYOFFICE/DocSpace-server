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

namespace ASC.AI.Tests.Tests.ThreadDeletionTests;

[Trait("Category", "Storage")]
[Trait("Feature", "AI/ThreadDeletion")]
public class ThreadDeletionTests(AspireAppFixture fixture) : ThreadFilesTestBase(fixture)
{
    private static readonly TimeSpan _beyondRetryWindow = TimeSpan.FromDays(40);

    [Fact]
    public async Task Delete_AgentThread_LeavesTheListAndTheSearchAtOnce()
    {
        var agentId = await CreateAgentAsync();
        var title = $"autotest-deleted-{Guid.NewGuid():N}";
        var thread = await CreateThreadInternalAsync(title, entityId: agentId.ToString());
        await UploadArtifactAsync(thread.Id, "report.txt");

        using var deleted = await DeleteThreadAsync(thread.Id);

        var listed = await ReadAllThreadsInternalAsync(agentId.ToString());
        var found = await ReadThreadsPageInternalAsync(DefaultPageCount, agentId.ToString(), query: title);
        using var read = await _ai.GetAsync($"{ThreadsPath}/{thread.Id}", TestContext.Current.CancellationToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        listed.Should().NotContain(t => t.Id == thread.Id);
        found.Items.Should().BeEmpty();
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_AgentThread_ClosesItsMessagesAndFilesAtOnce()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var message = await CreateMessageInternalAsync(thread.Id);
        await UploadArtifactAsync(thread.Id, "report.txt");

        using var deleted = await DeleteThreadAsync(thread.Id);

        using var renamed = await _ai.PutAsync($"{ThreadsPath}/{thread.Id}", new { title = "renamed" }, TestContext.Current.CancellationToken);
        using var readMessage = await _ai.GetAsync($"{MessagesPath}/{message.Id}", TestContext.Current.CancellationToken);
        using var appended = await _ai.PostAsync(
            $"{ThreadsPath}/{thread.Id}/messages",
            new { contents = BuildMessageContents() },
            TestContext.Current.CancellationToken);
        using var uploaded = await PostArtifactAsync(thread.Id, "late.txt");
        var artifacts = await ArtifactsStatusAsync(agentId, thread.Id);
        var attachments = await AttachmentsStatusAsync(agentId, thread.Id);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        renamed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        readMessage.StatusCode.Should().Be(HttpStatusCode.NotFound);
        appended.StatusCode.Should().Be(HttpStatusCode.NotFound);
        uploaded.StatusCode.Should().Be(HttpStatusCode.NotFound);
        artifacts.Should().Be(404);
        attachments.Should().Be(404);
    }

    [Fact]
    public async Task Delete_AgentThread_CleanerDeletesItsFilesAndFreesTheAgentSpace()
    {
        var agentId = await CreateAgentAsync();
        var spaceBefore = await UsedSpaceAsync(agentId);
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var artifact = await UploadArtifactAsync(thread.Id, "report.txt");
        var attachment = await SendAsync(agentId, thread.Id, "notes.txt");
        var spaceWithFiles = await UsedSpaceAsync(agentId);

        using var deleted = await DeleteThreadAsync(thread.Id);

        var state = await WaitForCleanupAsync(agentId, artifact.Id, attachment.Id, spaceBefore);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        spaceWithFiles.Should().BeGreaterThan(spaceBefore);
        state.ArtifactStatus.Should().Be(404);
        state.AttachmentStatus.Should().Be(404);
        state.UsedSpace.Should().Be(spaceBefore);
    }

    [Fact]
    public async Task Delete_AgentThread_KeepsTheOtherThreadsOfTheAgent()
    {
        var agentId = await CreateAgentAsync();
        var kept = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var keptArtifact = await UploadArtifactAsync(kept.Id, "kept.txt");
        var spaceAfterKept = await UsedSpaceAsync(agentId);
        var doomed = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var doomedArtifact = await UploadArtifactAsync(doomed.Id, "doomed.txt");
        var doomedAttachment = await SendAsync(agentId, doomed.Id, "doomed-notes.txt");

        using var deleted = await DeleteThreadAsync(doomed.Id);

        var state = await WaitForCleanupAsync(agentId, doomedArtifact.Id, doomedAttachment.Id, spaceAfterKept);
        var keptPage = await ListArtifactsAsync(agentId, kept.Id);
        var keptThread = await ReadThreadInternalAsync(kept.Id);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        state.ArtifactStatus.Should().Be(404);
        state.UsedSpace.Should().Be(spaceAfterKept);
        keptThread.Id.Should().Be(kept.Id);
        keptPage.Files.Should().ContainSingle().Which.Id.Should().Be(keptArtifact.Id);
    }

    [Fact]
    public async Task DeleteAgent_WithADeletedThread_Finishes()
    {
        var agentId = await CreateAgentAsync();
        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        await UploadArtifactAsync(thread.Id, "report.txt");
        using var deleted = await DeleteThreadAsync(thread.Id);

        var deletion = (await RoomsApi.DeleteRoomAsync(
            agentId,
            new DeleteRoomRequest(deleteAfter: false),
            TestContext.Current.CancellationToken)).Response;
        var statuses = await WaitForOperationAsync(deletion.Id);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        statuses.Should().OnlyContain(s => s.Finished && string.IsNullOrEmpty(s.Error));
    }

    [Fact]
    public async Task Cleaner_ThreadDeletedBeyondTheRetryWindow_IsLeftAlone()
    {
        var agentId = await CreateAgentAsync();
        var stale = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var staleArtifact = await UploadArtifactAsync(stale.Id, "stale.txt");
        var control = await CreateThreadInternalAsync(entityId: agentId.ToString());

        await MarkThreadDeletedAsync(stale.Id, _beyondRetryWindow);
        using var deleted = await DeleteThreadAsync(control.Id);

        var controlGone = await WaitForThreadRowGoneAsync(control.Id);
        var staleKept = await ThreadRowExistsAsync(stale.Id);
        var artifactStatus = await StatusOfAsync(() => FilesApi.GetFileInfoAsync(staleArtifact.Id, cancellationToken: TestContext.Current.CancellationToken));

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        controlGone.Should().BeTrue("the control thread shows that a cleaner pass ran");
        staleKept.Should().BeTrue();
        artifactStatus.Should().Be(200);
    }

    private async Task<bool> WaitForThreadRowGoneAsync(Guid threadId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            if (!await ThreadRowExistsAsync(threadId))
            {
                return true;
            }

            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private Task<HttpResponseMessage> DeleteThreadAsync(Guid threadId)
    {
        return _ai.DeleteAsync($"{ThreadsPath}/{threadId}", TestContext.Current.CancellationToken);
    }
}
