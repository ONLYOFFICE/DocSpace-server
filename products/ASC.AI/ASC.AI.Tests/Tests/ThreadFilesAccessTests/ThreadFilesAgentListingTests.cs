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

namespace ASC.AI.Tests.Tests.ThreadFilesAccessTests;

[Trait("Category", "Storage")]
[Trait("Feature", "AI/ThreadFiles")]
public class ThreadFilesAgentListingTests(AspireAppFixture fixture) : ThreadFilesAccessTestBase(fixture)
{
    public enum Viewer
    {
        Author,
        AgentOwner,
        PortalAdmin
    }

    [Theory]
    [InlineData(Viewer.Author)]
    [InlineData(Viewer.AgentOwner)]
    public async Task List_AgentWithThreadFiles_IsEmpty(Viewer viewer)
    {
        var artifact = await CreateAgentWithThreadFilesAsync();

        await AuthenticateAsync(viewer, artifact);
        var content = (await FoldersApi.GetFolderByFolderIdAsync(
            artifact.AgentId,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        content.Files.Should().BeEmpty();
        content.Folders.Should().BeEmpty();
        content.Total.Should().Be(0);
    }

    [Theory]
    [InlineData(Viewer.Author)]
    [InlineData(Viewer.AgentOwner)]
    public async Task ListFolders_AgentWithThreadFiles_IsEmpty(Viewer viewer)
    {
        var artifact = await CreateAgentWithThreadFilesAsync();

        await AuthenticateAsync(viewer, artifact);
        var folders = (await FoldersApi.GetFoldersAsync(artifact.AgentId, TestContext.Current.CancellationToken)).Response;

        folders.Should().BeEmpty();
    }

    [Fact]
    public async Task List_AgentWithThreadFiles_DocSpaceAdminOutsideTheAgent_Returns403()
    {
        var artifact = await CreateAgentWithThreadFilesAsync();

        await AuthenticateAsync(Viewer.PortalAdmin, artifact);
        var content = await Assert.ThrowsAsync<ApiException>(async () => await FoldersApi.GetFolderByFolderIdAsync(
            artifact.AgentId,
            cancellationToken: TestContext.Current.CancellationToken));
        var folders = await Assert.ThrowsAsync<ApiException>(async () => await FoldersApi.GetFoldersAsync(
            artifact.AgentId,
            TestContext.Current.CancellationToken));

        content.ErrorCode.Should().Be(403, content.ErrorContent!.ToString());
        folders.ErrorCode.Should().Be(403, folders.ErrorContent!.ToString());
    }

    [Fact]
    public async Task Search_InsideTheAgent_FindsNothing()
    {
        var artifact = await CreateAgentWithThreadFilesAsync();

        await FilesHttpClient.Authenticate(artifact.Author);
        var content = (await FoldersApi.GetFolderByFolderIdAsync(
            artifact.AgentId,
            filterValue: "report",
            withSubFolders: true,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        content.Files.Should().BeEmpty();
        content.Total.Should().Be(0);
    }

    [Fact]
    public async Task RoomInfo_AgentWithThreadFiles_ReportsNoFilesOrFolders()
    {
        var artifact = await CreateAgentWithThreadFilesAsync();

        var agent = (await RoomsApi.GetRoomInfoAsync(artifact.AgentId, TestContext.Current.CancellationToken)).Response;

        agent.FilesCount.Should().Be(0);
        agent.FoldersCount.Should().Be(0);
    }

    [Fact]
    public async Task Sources_AgentWithThreadFiles_StillListsTheLinkedRooms()
    {
        var artifact = await CreateAgentWithThreadFilesAsync();
        var instructions = (await RoomsApi.CreateRoomAsync(
            new CreateRoomRequestDto($"instructions-{Guid.NewGuid():N}", roomType: RoomType.SkillSet),
            TestContext.Current.CancellationToken)).Response;

        await RoomsAiApi.LinkAgentSourcesAsync(
            artifact.AgentId,
            new LinkAiAgentSourcesRequest([instructions.Id]),
            TestContext.Current.CancellationToken);

        var sources = (await RoomsAiApi.GetAgentSourcesAsync(artifact.AgentId, TestContext.Current.CancellationToken)).Response;
        var skills = (await RoomsAiApi.GetRoomSkillsAsync(artifact.AgentId, TestContext.Current.CancellationToken)).Response;

        sources.InstructionsRooms.Should().ContainSingle().Which.Id.Should().Be(instructions.Id);
        skills.Rooms.Should().NotBeNull();
    }

    private async Task<Artifact> CreateAgentWithThreadFilesAsync()
    {
        var artifact = await CreateArtifactAsync();

        await FilesHttpClient.Authenticate(artifact.Author);
        await UploadAsync(artifact.AgentId, "notes.txt");
        await FilesHttpClient.Authenticate(Owner);

        return artifact;
    }

    private async Task AuthenticateAsync(Viewer viewer, Artifact artifact)
    {
        var user = viewer switch
        {
            Viewer.Author => artifact.Author,
            Viewer.AgentOwner => Owner,
            Viewer.PortalAdmin => await InviteContact(EmployeeType.DocSpaceAdmin, TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(viewer))
        };

        await FilesHttpClient.Authenticate(user);
    }
}
