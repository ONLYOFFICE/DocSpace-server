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

namespace ASC.Files.Tests.Tests._03_Rooms.AiChat;

/// <summary>
/// The AI Chat section of the root folders (`GET api/2.0/files/@root`) lists at most five AI agents the caller
/// created or was invited to: the pinned ones first, then the others, each group by the last change, newest first,
/// whatever paging, filters and order the request carries.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AiChat")]
public class AiChatRootAgentsTests(AspireAppFixture fixture) : AiChatTestBase(fixture)
{
    [Fact]
    public async Task GetRootFolders_PinnedAndUnpinnedAgents_PinnedFirstThenNewestFirst()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var first = await CreateAgentAsync();
        var second = await CreateAgentAsync();
        var third = await CreateAgentAsync();
        var fourth = await CreateAgentAsync();
        var instructions = await CreateSkillSetAsync();
        await PinRoomAsync(first);
        await PinRoomAsync(second);
        await PinRoomAsync(instructions);

        // Act
        var section = await GetRootAiChatSectionAsync(filterType: FilterType.FoldersOnly, count: 1, startIndex: 5, sortBy: "AZ", filterValue: "NoProjectHasThisTitle");

        // Assert
        IdsOf(section).Should().Equal(second, first, fourth, third);
        PinnedOf(section).Should().Equal(second, first);
        section.Total.Should().Be(4);
        section.Count.Should().Be(4);
        section.StartIndex.Should().Be(0);
        AiChatIdsOf(await GetAiChatFoldersAsync()).Should().Contain(instructions);
    }

    [Fact]
    public async Task GetRootFolders_NothingPinned_FiveNewestAgentsListed()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var agents = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            agents.Add(await CreateAgentAsync());
        }

        // Act
        var section = await GetRootAiChatSectionAsync();

        // Assert
        IdsOf(section).Should().Equal(Enumerable.Reverse(agents).Take(5));
        PinnedOf(section).Should().BeEmpty();
        section.Total.Should().Be(5);
    }

    [Fact]
    public async Task GetRootFolders_SixPinnedAgents_FiveNewestPinnedListedWithoutUnpinned()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var pinned = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            pinned.Add(await CreateAgentAsync());
        }

        var unpinned = await CreateAgentAsync();

        foreach (var agent in pinned)
        {
            await PinRoomAsync(agent);
        }

        // Act
        var section = await GetRootAiChatSectionAsync();

        // Assert
        IdsOf(section).Should().Equal(Enumerable.Reverse(pinned).Take(5));
        IdsOf(section).Should().NotContain(unpinned);
        section.Total.Should().Be(5);
    }

    [Fact]
    public async Task GetRootFolders_OlderAgentRenamed_MovesToTheTop()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var older = await CreateAgentAsync();
        var middle = await CreateAgentAsync();
        var newer = await CreateAgentAsync();
        IdsOf(await GetRootAiChatSectionAsync()).Should().Equal(newer, middle, older);
        await Task.Delay(1_100, TestContext.Current.CancellationToken);

        // Act
        using var response = await UpdateRoomResponseAsync(older, new { title = "Autotest Renamed Agent" });
        response.EnsureSuccessStatusCode();
        var section = await GetRootAiChatSectionAsync();

        // Assert
        IdsOf(section).Should().Equal(older, newer, middle);
    }

    [Fact]
    public async Task GetRootFolders_OnlySkillSetInTheSection_SectionIsListedEmpty()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var instructions = await CreateSkillSetAsync();
        await PinRoomAsync(instructions);

        // Act
        var section = await GetRootAiChatSectionAsync();

        // Assert
        AiChatPinnedOf(await GetAiChatFoldersAsync()).Should().Contain(instructions);
        IdsOf(section).Should().BeEmpty();
        section.Total.Should().Be(0);
    }

    [Fact]
    public async Task GetRootFolders_UnpinnedAgent_MovesBehindThePinnedOnes()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var older = await CreateAgentAsync();
        var newer = await CreateAgentAsync();
        await PinRoomAsync(older);
        IdsOf(await GetRootAiChatSectionAsync()).Should().Equal(older, newer);

        // Act
        await UnpinRoomAsync(older);
        var section = await GetRootAiChatSectionAsync();

        // Assert
        IdsOf(section).Should().Equal(newer, older);
        PinnedOf(section).Should().BeEmpty();
    }

    [Fact]
    public async Task GetRootFolders_CountOne_RoomsSectionKeepsItsPaging()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        await CreateCustomRoom("Autotest Root Agents Room 1");
        await CreateCustomRoom("Autotest Root Agents Room 2");
        var agent = await CreateAgentAsync();
        var otherAgent = await CreateAgentAsync();
        await PinRoomAsync(agent);
        var roomsRootId = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.Active, cancellationToken: TestContext.Current.CancellationToken)).Response.Current.Id;

        // Act
        var sections = await GetRootSectionsAsync(count: 1);

        // Assert
        var rooms = sections.Single(s => s.Current.Id == roomsRootId);
        IdsOf(rooms).Should().HaveCount(1);
        rooms.Total.Should().Be(2);
        IdsOf(AiChatSectionOf(sections)).Should().Equal(agent, otherAgent);
    }

    [Fact]
    public async Task GetRootFolders_MemberPinsAgent_PinnedForTheMemberOnly()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var agent = await CreateAgentAsync();
        var member = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(agent, member.Id, FileShare.ContentCreator);

        await _filesClient.Authenticate(member);
        await PinRoomAsync(agent);

        // Act
        var memberSection = await GetRootAiChatSectionAsync();
        await _filesClient.Authenticate(Owner);
        var ownerSection = await GetRootAiChatSectionAsync();

        // Assert
        IdsOf(memberSection).Should().Equal(agent);
        PinnedOf(memberSection).Should().Equal(agent);
        IdsOf(ownerSection).Should().Equal(agent);
        PinnedOf(ownerSection).Should().BeEmpty();
    }

    [Fact]
    public async Task GetRootFolders_MemberLosesAccessAndRegainsIt_ListedAgainWithThePin()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var agent = await CreateAgentAsync();
        var unpinnedAgent = await CreateAgentAsync();
        var member = await InviteContact(EmployeeType.User);
        await ShareRoomAsync(agent, member.Id, FileShare.ContentCreator);
        await ShareRoomAsync(unpinnedAgent, member.Id, FileShare.ContentCreator);

        await _filesClient.Authenticate(member);
        await PinRoomAsync(agent);
        IdsOf(await GetRootAiChatSectionAsync()).Should().Equal(agent, unpinnedAgent);

        // Act
        await _filesClient.Authenticate(Owner);
        await ShareRoomAsync(agent, member.Id, FileShare.None);
        await _filesClient.Authenticate(member);
        var whileOut = await GetRootAiChatSectionAsync();

        await _filesClient.Authenticate(Owner);
        await ShareRoomAsync(agent, member.Id, FileShare.ContentCreator);
        await _filesClient.Authenticate(member);
        var afterReinvite = await GetRootAiChatSectionAsync();

        // Assert
        IdsOf(whileOut).Should().Equal(unpinnedAgent);
        whileOut.Total.Should().Be(1);
        IdsOf(afterReinvite).Should().Equal(agent, unpinnedAgent);
        PinnedOf(afterReinvite).Should().Equal(agent);
    }

    [Fact]
    public async Task GetRootFolders_DocSpaceAdminNeverInvited_AgentsAreNotListedAndCannotBePinned()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var agent = await CreateAgentAsync();
        var unpinnedAgent = await CreateAgentAsync();
        AiChatIdsOf(await GetAiChatFoldersAsync()).Should().Contain([agent, unpinnedAgent], "the owner's listing of the section shows both agents");
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);

        // Act
        var pin = await Assert.ThrowsAsync<ApiException>(async () => await PinRoomAsync(agent));
        var listing = AiChatIdsOf(await GetAiChatFoldersAsync());
        var section = await GetRootAiChatSectionAsync();

        // Assert
        pin.ErrorCode.Should().Be(403, pin.ErrorContent!.ToString());
        listing.Should().NotContain([agent, unpinnedAgent]);
        IdsOf(section).Should().BeEmpty();
        section.Total.Should().Be(0);
    }

    [Fact]
    public async Task GetRootFolders_RoomAdminCreator_OwnAgentsListedWithoutShareRecord()
    {
        // Arrange
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(roomAdmin);
        var agent = await CreateAgentAsync();
        var unpinnedAgent = await CreateAgentAsync();
        await PinRoomAsync(agent);

        // Act
        var section = await GetRootAiChatSectionAsync();

        // Assert
        IdsOf(section).Should().Equal(agent, unpinnedAgent);
        section.Total.Should().Be(2);
    }

    private static List<int> PinnedOf(FolderContentDto section)
    {
        return [.. section.Folders.OfType<FolderDto>().Where(f => f.Pinned == true).Select(f => f.Id)];
    }

    private static List<int> AiChatIdsOf(List<FolderDto> folders)
    {
        return [.. folders.Select(f => f.Id)];
    }

    private static List<int> AiChatPinnedOf(List<FolderDto> folders)
    {
        return [.. folders.Where(f => f.Pinned == true).Select(f => f.Id)];
    }
}
