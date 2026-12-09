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


namespace ASC.Core.Common.Tests;

public class AiChatRoomsInfoProviderTests
{
    private static readonly Guid _profileId = Guid.NewGuid();

    [Fact]
    public void ResolveModels_DatabaseProfileFound_ReturnsItsIdAndName()
    {
        var models = AiChatRoomsInfoProvider.ResolveModels([Assigned(7, "GPT-4.1")], false, null);

        models[7].ProfileId.Should().Be(_profileId);
        models[7].Name.Should().Be("GPT-4.1");
    }

    [Fact]
    public void ResolveModels_DatabaseProfileDeleted_ReturnsNoModel()
    {
        var models = AiChatRoomsInfoProvider.ResolveModels([Assigned(7, null)], false, null);

        models.Should().NotContainKey(7);
    }

    [Fact]
    public void ResolveModels_GatewayKnowsTheModel_ReturnsTheGatewayName()
    {
        var models = AiChatRoomsInfoProvider.ResolveModels([Assigned(7, null)], true, new Dictionary<Guid, string> { [_profileId] = "Claude" });

        models[7].Name.Should().Be("Claude");
    }

    [Fact]
    public void ResolveModels_GatewayNoLongerOffersTheModel_ReturnsNoModel()
    {
        var models = AiChatRoomsInfoProvider.ResolveModels([Assigned(7, null)], true, new Dictionary<Guid, string> { [Guid.NewGuid()] = "Claude" });

        models.Should().NotContainKey(7);
    }

    [Fact]
    public void ResolveModels_GatewayDidNotAnswer_KeepsTheProfileIdWithoutAName()
    {
        var models = AiChatRoomsInfoProvider.ResolveModels([Assigned(7, null)], true, null);

        models[7].ProfileId.Should().Be(_profileId);
        models[7].Name.Should().BeNull();
    }

    [Fact]
    public void ResolveModels_GatewayMode_IgnoresANameLeftInTheDatabase()
    {
        var models = AiChatRoomsInfoProvider.ResolveModels([Assigned(7, "stale")], true, new Dictionary<Guid, string>());

        models.Should().NotContainKey(7);
    }

    [Fact]
    public void GetSorted_RoomsOfTheType_SortedByTitleIgnoringCaseThenById()
    {
        var rooms = AiChatRoomsInfoProvider.GetSorted(
            [Linked(9, "Skills"), Linked(3, "Skills"), Linked(12, "alpha"), Linked(5, "Beta")],
            FolderType.SkillSet);

        rooms.Select(r => (r.Id, r.Title)).Should().Equal((12, "alpha"), (5, "Beta"), (3, "Skills"), (9, "Skills"));
    }

    [Fact]
    public void GetSorted_RoomsOfAnotherType_LeftOut()
    {
        var rooms = AiChatRoomsInfoProvider.GetSorted(
            [Linked(3, "Skills", FolderType.SkillSet), Linked(4, "Docs", FolderType.KnowledgeBase)],
            FolderType.KnowledgeBase);

        rooms.Select(r => r.Id).Should().Equal(4);
    }

    [Fact]
    public async Task ReadNamesAsync_ProfilesRead_ReturnsTheFirstNameOfEachId()
    {
        var names = await AiChatRoomsInfoProvider.ReadNamesAsync(Task.FromResult(new List<AiProfile> { Profile("Claude"), Profile("duplicate") }), TimeSpan.FromSeconds(2));

        names.Should().Equal(new Dictionary<Guid, string> { [_profileId] = "Claude" });
    }

    [Fact]
    public async Task ReadNamesAsync_NoAnswerWithinTheWait_ReturnsUnknown()
    {
        var never = new TaskCompletionSource<List<AiProfile>>();

        var names = await AiChatRoomsInfoProvider.ReadNamesAsync(never.Task, TimeSpan.FromMilliseconds(50));

        names.Should().BeNull();
    }

    [Fact]
    public async Task ReadNamesAsync_ServerError_ReturnsUnknown()
    {
        var names = await AiChatRoomsInfoProvider.ReadNamesAsync(Task.FromException<List<AiProfile>>(new HttpRequestException("503")), TimeSpan.FromSeconds(2));

        names.Should().BeNull();
    }

    [Fact]
    public async Task ReadNamesAsync_UnreadableAnswer_ReturnsUnknown()
    {
        var names = await AiChatRoomsInfoProvider.ReadNamesAsync(Task.FromResult<List<AiProfile>>(null!), TimeSpan.FromSeconds(2));

        names.Should().BeNull();
    }

    [Fact]
    public async Task ReadNamesAsync_AnyOtherFailure_ReturnsUnknown()
    {
        var names = await AiChatRoomsInfoProvider.ReadNamesAsync(Task.FromException<List<AiProfile>>(new InvalidOperationException()), TimeSpan.FromSeconds(2));

        names.Should().BeNull();
    }

    [Fact]
    public void AggregateVectorizationStatuses_OneFailedAmongInProgressAndCompleted_IsFailed()
    {
        var statuses = AiChatRoomsInfoProvider.AggregateVectorizationStatuses(
            [Status(7, VectorizationStatus.Completed), Status(7, VectorizationStatus.InProgress), Status(7, VectorizationStatus.Failed)]);

        statuses[7].Should().Be(VectorizationStatus.Failed);
    }

    [Fact]
    public void AggregateVectorizationStatuses_FailedFirst_StaysFailed()
    {
        var statuses = AiChatRoomsInfoProvider.AggregateVectorizationStatuses(
            [Status(7, VectorizationStatus.Failed), Status(7, VectorizationStatus.InProgress), Status(7, VectorizationStatus.Completed)]);

        statuses[7].Should().Be(VectorizationStatus.Failed);
    }

    [Fact]
    public void AggregateVectorizationStatuses_InProgressAndCompleted_IsInProgress()
    {
        var statuses = AiChatRoomsInfoProvider.AggregateVectorizationStatuses(
            [Status(7, VectorizationStatus.Completed), Status(7, VectorizationStatus.InProgress), Status(7, VectorizationStatus.Completed)]);

        statuses[7].Should().Be(VectorizationStatus.InProgress);
    }

    [Fact]
    public void AggregateVectorizationStatuses_OnlyCompleted_IsCompleted()
    {
        var statuses = AiChatRoomsInfoProvider.AggregateVectorizationStatuses([Status(7, VectorizationStatus.Completed)]);

        statuses[7].Should().Be(VectorizationStatus.Completed);
    }

    [Fact]
    public void AggregateVectorizationStatuses_SeveralRooms_DecidesPerRoom()
    {
        var statuses = AiChatRoomsInfoProvider.AggregateVectorizationStatuses(
            [Status(7, VectorizationStatus.Failed), Status(8, VectorizationStatus.Completed), Status(9, VectorizationStatus.InProgress)]);

        statuses.Should().BeEquivalentTo(new Dictionary<int, VectorizationStatus>
        {
            [7] = VectorizationStatus.Failed,
            [8] = VectorizationStatus.Completed,
            [9] = VectorizationStatus.InProgress
        });
    }

    [Fact]
    public void AggregateVectorizationStatuses_NoRows_LeavesTheRoomOut()
    {
        var statuses = AiChatRoomsInfoProvider.AggregateVectorizationStatuses([]);

        statuses.Should().BeEmpty();
    }

    [Theory]
    [InlineData(FolderType.KnowledgeBase, FolderType.AiChat, true)]
    [InlineData(FolderType.SkillSet, FolderType.AiChat, false)]
    [InlineData(FolderType.AiAgent, FolderType.AiChat, false)]
    [InlineData(FolderType.LegacyKnowledge, FolderType.LegacyAiAgents, false)]
    [InlineData(FolderType.KnowledgeBase, FolderType.Archive, false)]
    public void CarriesVectorizationStatus_ByTypeAndSection(FolderType type, FolderType root, bool expected)
    {
        var folder = new Folder<int>(null!) { FolderType = type, RootFolderType = root };

        AiChatRoomsInfoProvider.CarriesVectorizationStatus(folder).Should().Be(expected);
    }

    private static AiRoomVectorizationStatus Status(int roomId, VectorizationStatus status)
    {
        return new AiRoomVectorizationStatus { RoomId = roomId, Status = status };
    }

    private static AiAgentLinkedRoom Linked(int roomId, string title, FolderType type = FolderType.SkillSet)
    {
        return new AiAgentLinkedRoom { AgentId = 1, RoomId = roomId, Title = title, FolderType = type };
    }

    private static AiProfile Profile(string name)
    {
        return new AiProfile { Id = _profileId, Name = name, ProviderType = "openai", BaseUrl = "https://example.com", ModelId = "model" };
    }

    private static EntryAssignedProfile Assigned(int entryId, string? name)
    {
        return new EntryAssignedProfile { EntryId = entryId, ProfileId = _profileId, ProfileName = name };
    }
}
