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

namespace ASC.AI.Tests.Tests.AgentMemberRemovalTests;

[Trait("Category", "Storage")]
[Trait("Feature", "AI/ProjectMemberRemoval")]
public class AgentMemberRemovalTests(AspireAppFixture fixture) : ThreadFilesTestBase(fixture)
{
    private sealed record MemberThread(User Member, Guid ThreadId, ThreadFile Artifact, ThreadFile Attachment);

    [Fact]
    public async Task RemoveMember_DeletesTheMemberThreadsAndFreesTheAgentSpace()
    {
        var agentId = await CreateAgentAsync();
        var spaceBefore = await UsedSpaceAsync(agentId);
        var member = await InviteMemberAsync(agentId);
        var thread = await CreateMemberThreadAsync(agentId, member);
        var readBefore = await ThreadStatusAsync(member, thread.ThreadId);

        await SetMemberAccessAsync(agentId, member, FileShare.None);

        var readAfter = await ThreadStatusAsync(member, thread.ThreadId);
        var state = await WaitForCleanupAsync(agentId, thread.Artifact.Id, thread.Attachment.Id, spaceBefore);

        readBefore.Should().Be(HttpStatusCode.OK);
        readAfter.Should().Be(HttpStatusCode.NotFound);
        state.ArtifactStatus.Should().Be(404);
        state.AttachmentStatus.Should().Be(404);
        state.UsedSpace.Should().Be(spaceBefore);
    }

    [Fact]
    public async Task LeaveAgent_DeletesTheMemberThreads()
    {
        var agentId = await CreateAgentAsync();
        var spaceBefore = await UsedSpaceAsync(agentId);
        var member = await InviteMemberAsync(agentId);
        var thread = await CreateMemberThreadAsync(agentId, member);

        await SetMemberAccessAsync(agentId, member, FileShare.None, actor: member);

        var readAfter = await ThreadStatusAsync(member, thread.ThreadId);
        var state = await WaitForCleanupAsync(agentId, thread.Artifact.Id, thread.Attachment.Id, spaceBefore);

        readAfter.Should().Be(HttpStatusCode.NotFound);
        state.ArtifactStatus.Should().Be(404);
        state.AttachmentStatus.Should().Be(404);
        state.UsedSpace.Should().Be(spaceBefore);
    }

    [Fact]
    public async Task RemoveDeactivatedMember_DeletesTheMemberThreads()
    {
        var agentId = await CreateAgentAsync();
        var spaceBefore = await UsedSpaceAsync(agentId);
        var member = await InviteMemberAsync(agentId);
        var thread = await CreateMemberThreadAsync(agentId, member);

        await PeopleHttpClient.Authenticate(Owner);
        await UserStatusApi.UpdateUserStatusAsync(
            EmployeeStatus.Terminated,
            new UpdateMembersRequestDto([member.Id], resendAll: false),
            TestContext.Current.CancellationToken);
        await SetMemberAccessAsync(agentId, member, FileShare.None);

        var state = await WaitForCleanupAsync(agentId, thread.Artifact.Id, thread.Attachment.Id, spaceBefore);

        state.ArtifactStatus.Should().Be(404);
        state.AttachmentStatus.Should().Be(404);
        state.UsedSpace.Should().Be(spaceBefore);
    }

    [Fact]
    public async Task RemoveMember_KeepsTheThreadsOfTheOtherMembers()
    {
        var agentId = await CreateAgentAsync();
        var kept = await CreateMemberThreadAsync(agentId, await InviteMemberAsync(agentId));
        var spaceAfterKept = await UsedSpaceAsync(agentId);
        var removed = await CreateMemberThreadAsync(agentId, await InviteMemberAsync(agentId));

        await SetMemberAccessAsync(agentId, removed.Member, FileShare.None);

        var state = await WaitForCleanupAsync(agentId, removed.Artifact.Id, removed.Attachment.Id, spaceAfterKept);
        var keptRead = await ThreadStatusAsync(kept.Member, kept.ThreadId);
        var keptArtifacts = await ListArtifactsAsAsync(kept.Member, agentId, kept.ThreadId);

        state.ArtifactStatus.Should().Be(404);
        state.UsedSpace.Should().Be(spaceAfterKept);
        keptRead.Should().Be(HttpStatusCode.OK);
        keptArtifacts.Files.Should().ContainSingle().Which.Id.Should().Be(kept.Artifact.Id);
    }

    [Fact]
    public async Task RemoveMember_ThenInviteAgain_TheOldThreadStaysDeleted()
    {
        var agentId = await CreateAgentAsync();
        var spaceBefore = await UsedSpaceAsync(agentId);
        var member = await InviteMemberAsync(agentId);
        var thread = await CreateMemberThreadAsync(agentId, member);

        await SetMemberAccessAsync(agentId, member, FileShare.None);
        await SetMemberAccessAsync(agentId, member, FileShare.ContentCreator);

        var read = await ThreadStatusAsync(member, thread.ThreadId);
        await FilesHttpClient.Authenticate(member);
        var artifacts = await ArtifactsStatusAsync(agentId, thread.ThreadId);
        await FilesHttpClient.Authenticate(Owner);
        var state = await WaitForCleanupAsync(agentId, thread.Artifact.Id, thread.Attachment.Id, spaceBefore);

        read.Should().Be(HttpStatusCode.NotFound);
        artifacts.Should().Be(404);
        state.ArtifactStatus.Should().Be(404);
        state.UsedSpace.Should().Be(spaceBefore);
    }

    [Fact]
    public async Task RemoveFromList_ByTheOwner_DeletesTheThreadsOfEveryMember()
    {
        var agentId = await CreateAgentAsync();
        var spaceBefore = await UsedSpaceAsync(agentId);
        var first = await CreateMemberThreadAsync(agentId, await InviteMemberAsync(agentId));
        var second = await CreateMemberThreadAsync(agentId, await InviteMemberAsync(agentId));

        await SharingApi.RemoveSecurityInfoAsync(new BaseBatchRequestDto { FolderIds = [new(agentId)] }, TestContext.Current.CancellationToken);

        var firstState = await WaitForCleanupAsync(agentId, first.Artifact.Id, first.Attachment.Id, spaceBefore);
        var secondState = await WaitForCleanupAsync(agentId, second.Artifact.Id, second.Attachment.Id, spaceBefore);
        var firstRead = await ThreadStatusAsync(first.Member, first.ThreadId);
        var secondRead = await ThreadStatusAsync(second.Member, second.ThreadId);

        firstState.ArtifactStatus.Should().Be(404);
        firstState.AttachmentStatus.Should().Be(404);
        secondState.ArtifactStatus.Should().Be(404);
        secondState.AttachmentStatus.Should().Be(404);
        secondState.UsedSpace.Should().Be(spaceBefore);
        firstRead.Should().Be(HttpStatusCode.NotFound);
        secondRead.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveFromList_ByAMember_KeepsTheMembershipAndTheThreads()
    {
        var agentId = await CreateAgentAsync();
        var member = await InviteMemberAsync(agentId);
        var thread = await CreateMemberThreadAsync(agentId, member);

        await FilesHttpClient.Authenticate(member);
        await SharingApi.RemoveSecurityInfoAsync(new BaseBatchRequestDto { FolderIds = [new(agentId)] }, TestContext.Current.CancellationToken);
        await FilesHttpClient.Authenticate(Owner);

        var read = await ThreadStatusAsync(member, thread.ThreadId);
        var artifacts = await ListArtifactsAsAsync(member, agentId, thread.ThreadId);
        var members = await MemberIdsAsync(agentId);

        read.Should().Be(HttpStatusCode.OK);
        artifacts.Files.Should().ContainSingle().Which.Id.Should().Be(thread.Artifact.Id);
        members.Should().Contain(member.Id);
    }

    [Fact]
    public async Task ChangeOwner_KeepsTheThreadsOfTheFormerAndTheNewOwner()
    {
        var agentId = await CreateAgentAsync();
        var spaceBefore = await UsedSpaceAsync(agentId);
        var formerOwnerThread = await CreateMemberThreadAsync(agentId, Owner);
        var newOwner = await InviteContact(EmployeeType.RoomAdmin, TestContext.Current.CancellationToken);
        await SetMemberAccessAsync(agentId, newOwner, FileShare.ContentCreator);
        var newOwnerThread = await CreateMemberThreadAsync(agentId, newOwner);
        var spaceWithOwners = await UsedSpaceAsync(agentId);
        var control = await CreateMemberThreadAsync(agentId, await InviteMemberAsync(agentId));

        await SharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new BatchRequestDtoAllOfFileIds(agentId)], userId: newOwner.Id),
            TestContext.Current.CancellationToken);
        await SetMemberAccessAsync(agentId, control.Member, FileShare.None, actor: newOwner);
        await FilesHttpClient.Authenticate(newOwner);

        var controlState = await WaitForCleanupAsync(agentId, control.Artifact.Id, control.Attachment.Id, spaceWithOwners);
        var formerRead = await ThreadStatusAsync(Owner, formerOwnerThread.ThreadId);
        var newRead = await ThreadStatusAsync(newOwner, newOwnerThread.ThreadId);
        var newArtifacts = await ListArtifactsAsAsync(newOwner, agentId, newOwnerThread.ThreadId);

        spaceWithOwners.Should().BeGreaterThan(spaceBefore);
        controlState.ArtifactStatus.Should().Be(404);
        controlState.UsedSpace.Should().Be(spaceWithOwners);
        formerRead.Should().Be(HttpStatusCode.OK);
        newRead.Should().Be(HttpStatusCode.OK);
        newArtifacts.Files.Should().ContainSingle().Which.Id.Should().Be(newOwnerThread.Artifact.Id);
    }

    private async Task<MemberThread> CreateMemberThreadAsync(int agentId, User member)
    {
        await _aiClient.Authenticate(member);
        await FilesHttpClient.Authenticate(member);

        var thread = await CreateThreadInternalAsync(entityId: agentId.ToString());
        var artifact = await UploadArtifactAsync(thread.Id, "report.txt");
        var attachment = await SendAsync(agentId, thread.Id, "notes.txt");

        await _aiClient.Authenticate(Owner);
        await FilesHttpClient.Authenticate(Owner);

        return new MemberThread(member, thread.Id, artifact, attachment);
    }

    private async Task<HttpStatusCode> ThreadStatusAsync(User author, Guid threadId)
    {
        await _aiClient.Authenticate(author);
        using var response = await _ai.GetAsync($"{ThreadsPath}/{threadId}", TestContext.Current.CancellationToken);
        await _aiClient.Authenticate(Owner);

        return response.StatusCode;
    }

    private async Task<ThreadFilesPage> ListArtifactsAsAsync(User author, int agentId, Guid threadId)
    {
        await FilesHttpClient.Authenticate(author);
        var page = await ListArtifactsAsync(agentId, threadId);
        await FilesHttpClient.Authenticate(Owner);

        return page;
    }

    private async Task SetMemberAccessAsync(int agentId, User member, FileShare access, User? actor = null)
    {
        await FilesHttpClient.Authenticate(actor ?? Owner);
        await RoomsApi.SetRoomSecurityAsync(
            agentId,
            new RoomInvitationRequest([new RoomInvitation(member.Id, access)], notify: false),
            TestContext.Current.CancellationToken);
        await FilesHttpClient.Authenticate(Owner);
    }

    private async Task<List<Guid?>> MemberIdsAsync(int agentId)
    {
        var shares = (await RoomsApi.GetRoomSecurityInfoAsync(agentId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return shares.Select(s => s.SharedToUser?.Id).ToList();
    }
}
