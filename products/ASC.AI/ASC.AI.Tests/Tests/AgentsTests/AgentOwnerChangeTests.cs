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

namespace ASC.AI.Tests.Tests.AgentsTests;

/// <summary>
/// <c>POST files/owner</c> naming an AI project: only an active DocSpace admin or Room admin becomes its owner, and
/// only the owner hands it over; a DocSpace admin who is not in the project is refused it like any outsider. The
/// previous owner stays in the project as Content creator, the only role a project offers.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AI/Agents")]
public class AgentOwnerChangeTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    private Task<FileEntryBaseArrayWrapper> ChangeOwnerAsync(int projectId, Guid newOwnerId) =>
        SharingApi.ChangeFileOwnerAsync(
            new ChangeOwnerRequestDto(folderIds: [new BatchRequestDtoAllOfFileIds(projectId)], userId: newOwnerId),
            TestContext.Current.CancellationToken);

    /// <summary>
    /// <c>FileStorageService.ChangeOwnerAsync</c> gave the previous owner <c>RoomManager</c>, a role
    /// <c>AvailableRoomAccesses</c> no longer offered for an AI project after c17aaf7877, so the handover answered 403
    /// "The role is not available for this user type". It now gives the previous owner of a project
    /// <c>ContentCreator</c>.
    /// </summary>
    [Fact]
    [Trait("Bug", "85475")]
    public async Task ChangeOwner_OwnerHandsTheProjectToARoomAdmin_TheNewOwnerManagesItAndTheModelStays()
    {
        // Arrange
        var (_, chat) = await NewChatModelAsync();
        var (_, other) = await NewChatModelAsync();
        var projectId = await CreateProjectOnAsync(chat);
        var admin = await NewMemberAsync(EmployeeType.RoomAdmin);

        await ActAsync(admin);
        (await ModelWriteStatusAsync(projectId, other)).Should().Be(403, "the premise: before the handover the Room admin is an outsider");
        await ActAsync(Owner);

        // Act
        var changed = await StatusOfAsync(async () => await ChangeOwnerAsync(projectId, admin.Id));

        // Assert
        changed.Should().Be(200);
        (await RoomInfoAsOwnerAsync(projectId)).CreatedBy.Id.Should().Be(admin.Id);
        var shares = (await RoomsApi.GetRoomSecurityInfoAsync(projectId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        shares.Should().ContainSingle(share => share.SharedToUser != null && share.SharedToUser.Id == Owner.Id)
            .Which.Access.Should().Be(FileShare.ContentCreator, "a project offers no Room manager, so the former owner stays as Content creator");

        await ActAsync(admin);
        (await ProjectModelAsync(projectId, admin)).Should().Be(chat.Id, "changing the owner leaves the model as it was");
        (await ListedAgentIdsAsync()).Should().Contain(projectId);
        (await ModelWriteStatusAsync(projectId, other)).Should().Be(200, "the new owner manages the project");
    }

    [Fact]
    public async Task ChangeOwner_DocSpaceAdminOutsideARoomAdminsProject_Returns403AndTheOwnerStays()
    {
        // Arrange
        await CreateProjectAsync();
        var docSpaceAdmin = await NewMemberAsync(EmployeeType.DocSpaceAdmin);
        var roomAdmin = await NewMemberAsync(EmployeeType.RoomAdmin);
        await ActAsync(roomAdmin);
        var projectId = await AgentsTests.AiProjects.CreateAsync(RoomsApi);

        // Act
        await ActAsync(docSpaceAdmin);
        var changed = await StatusOfAsync(async () => await ChangeOwnerAsync(projectId, docSpaceAdmin.Id));

        // Assert
        changed.Should().Be(403);
        await ActAsync(roomAdmin);
        (await RoomsApi.GetRoomInfoAsync(projectId, TestContext.Current.CancellationToken)).Response.CreatedBy.Id.Should().Be(roomAdmin.Id);
    }

    [Theory]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task ChangeOwner_ToAUserOrAGuest_Returns403AndTheOwnerStays(EmployeeType type)
    {
        // Arrange
        var projectId = await CreateProjectAsync();
        var candidate = await NewMemberAsync(type);
        await ActAsync(Owner);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await ChangeOwnerAsync(projectId, candidate.Id));

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("You cannot select this user");
        (await RoomInfoAsOwnerAsync(projectId)).CreatedBy.Id.Should().Be(Owner.Id);
    }

    [Fact]
    public async Task ChangeOwner_ByAMember_Returns403AndTheOwnerStays()
    {
        // Arrange
        var projectId = await CreateProjectAsync();
        var admin = await NewMemberAsync(EmployeeType.RoomAdmin);
        var member = await InviteToProjectAsync(projectId, EmployeeType.User);
        await ActAsync(member);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await ChangeOwnerAsync(projectId, admin.Id));

        // Assert
        exception.ErrorCode.Should().Be(403);
        (await RoomInfoAsOwnerAsync(projectId)).CreatedBy.Id.Should().Be(Owner.Id);
    }
}
