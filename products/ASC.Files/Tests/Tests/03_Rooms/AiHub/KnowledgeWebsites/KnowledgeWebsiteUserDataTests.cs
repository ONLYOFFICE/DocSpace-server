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
/// What becomes of the websites a user added when the user's data is removed (<c>startRemove</c>) or handed to another
/// user (<c>startReassign</c>): they follow the files of the user in the same rooms, to the owner of each room or to the
/// recipient.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiHub")]
public class KnowledgeWebsiteUserDataTests(AspireAppFixture fixture) : KnowledgeWebsitesTestBase(fixture)
{
    [Fact]
    public async Task RemoveUserData_WebsitesInRoomsOfOthers_GoToTheOwnerOfEachRoom()
    {
        await SetUpWebsitesAsync();
        var manager = await InviteContact(EmployeeType.RoomAdmin);
        var other = await InviteContact(EmployeeType.User);
        var leaving = await InviteContact(EmployeeType.User);
        var ownersRoomId = await CreateRoomWithCreatorsAsync(Owner, leaving, other);
        var managersRoomId = await CreateRoomWithCreatorsAsync(manager, leaving);
        await _filesClient.Authenticate(other);
        var othersWebsite = await AddWebsiteAsync(ownersRoomId, "https://203.0.113.1/other");
        await _filesClient.Authenticate(leaving);
        var ownersWebsite = await AddWebsiteAsync(ownersRoomId, "https://203.0.113.1/pricing");
        var managersWebsite = await AddWebsiteAsync(managersRoomId, "https://203.0.113.1/pricing");

        await RemoveDataAsync(leaving);

        await _filesClient.Authenticate(Owner);
        (await CreatorsAsync(ownersRoomId)).Should().BeEquivalentTo(new Dictionary<int, Guid> { [othersWebsite.Id] = other.Id, [ownersWebsite.Id] = Owner.Id });
        await _filesClient.Authenticate(manager);
        (await CreatorsAsync(managersRoomId)).Should().BeEquivalentTo(new Dictionary<int, Guid> { [managersWebsite.Id] = manager.Id });
    }

    [Fact]
    public async Task RemoveUserData_WebsiteInTheirOwnRoom_GoesWithTheRoomToTheCaller()
    {
        await SetUpWebsitesAsync();
        var leaving = await InviteContact(EmployeeType.RoomAdmin);
        var roomId = await CreateRoomWithCreatorsAsync(leaving);
        var website = await AddWebsiteAsync(roomId, "https://203.0.113.1/pricing");

        await RemoveDataAsync(leaving);

        await _filesClient.Authenticate(Owner);
        (await CreatorsAsync(roomId)).Should().BeEquivalentTo(new Dictionary<int, Guid> { [website.Id] = Owner.Id });
    }

    [Fact]
    public async Task RemoveUserData_WebsiteMarkedDeleted_IsLeftToTheSweep()
    {
        await SetUpWebsitesAsync();
        var leaving = await InviteContact(EmployeeType.User);
        var roomId = await CreateRoomWithCreatorsAsync(Owner, leaving);
        var marked = await InsertWebsiteAsync(roomId, "https://203.0.113.1/marked", leaving.Id);
        await MarkDeletedAsync(marked, DateTime.UtcNow.AddDays(1));
        var live = await InsertWebsiteAsync(roomId, "https://203.0.113.1/live", leaving.Id);

        await RemoveDataAsync(leaving);

        (await StoredCreatorAsync(live)).Should().Be(Owner.Id);
        (await StoredCreatorAsync(marked)).Should().Be(leaving.Id);
    }

    [Fact]
    public async Task ReassignUserData_ProfileKept_WebsitesGoToTheRecipient()
    {
        await SetUpWebsitesAsync();
        var recipient = await InviteContact(EmployeeType.RoomAdmin);
        var leaving = await InviteContact(EmployeeType.RoomAdmin);
        var ownersRoomId = await CreateRoomWithCreatorsAsync(Owner, leaving);
        var leavingsRoomId = await CreateRoomWithCreatorsAsync(leaving);
        var ownersWebsite = await AddWebsiteAsync(ownersRoomId, "https://203.0.113.1/pricing");
        var leavingsWebsite = await AddWebsiteAsync(leavingsRoomId, "https://203.0.113.1/pricing");

        await TerminateUser(leaving);
        await _peopleClient.Authenticate(Owner);
        await _userDataApi.StartReassignAsync(new StartReassignRequestDto(leaving.Id, recipient.Id, deleteProfile: false), TestContext.Current.CancellationToken);
        await WaitForCompletionAsync(async () => (await _userDataApi.GetReassignProgressAsync(leaving.Id, TestContext.Current.CancellationToken)).Response);

        await _filesClient.Authenticate(Owner);
        (await CreatorsAsync(ownersRoomId)).Should().BeEquivalentTo(new Dictionary<int, Guid> { [ownersWebsite.Id] = recipient.Id });
        await _filesClient.Authenticate(recipient);
        (await CreatorsAsync(leavingsRoomId)).Should().BeEquivalentTo(new Dictionary<int, Guid> { [leavingsWebsite.Id] = recipient.Id });
    }

    /// <summary>A Knowledge room of this owner where the others may add websites; the owner is signed in afterwards.</summary>
    private async Task<int> CreateRoomWithCreatorsAsync(User owner, params User[] creators)
    {
        await _filesClient.Authenticate(owner);
        var roomId = await CreateKnowledgeRoomAsync();

        foreach (var creator in creators)
        {
            await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        }

        return roomId;
    }

    private async Task RemoveDataAsync(User user)
    {
        await TerminateUser(user);
        await _peopleClient.Authenticate(Owner);
        await _userDataApi.StartRemoveAsync(new TerminateRequestDto(user.Id), TestContext.Current.CancellationToken);

        await WaitForCompletionAsync(async () => (await _userDataApi.GetRemoveProgressAsync(user.Id, TestContext.Current.CancellationToken)).Response);
    }

    private static async Task WaitForCompletionAsync(Func<Task<TaskProgressResponseDto>> progress)
    {
        var deadline = DateTime.UtcNow.AddMinutes(1);
        var state = await progress();

        while (!state.IsCompleted && DateTime.UtcNow < deadline)
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
            state = await progress();
        }

        state.IsCompleted.Should().BeTrue();
        state.Error.Should().BeNullOrEmpty();
    }

    private async Task<Dictionary<int, Guid>> CreatorsAsync(int roomId)
    {
        return (await GetWebsitesAsync(roomId)).Response!.ToDictionary(w => w.Id, w => w.CreatedBy.Id);
    }

    /// <summary>The creator as stored: a website that is marked deleted is in no answer of the API.</summary>
    private async Task<Guid> StoredCreatorAsync(int websiteId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT create_by FROM files_knowledge_website WHERE tenant_id = @tenantId AND id = @id;";
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@id", websiteId);

        return Guid.Parse(Convert.ToString(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
    }
}
