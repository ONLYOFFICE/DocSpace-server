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

/// <summary>
/// How the audit trail and the entry history take the actions of the rooms of AI Chat: the AI agent, skill set and
/// knowledge base actions are shown in the AI Chat location with their own action type, their created actions are
/// saved at once, and the created, renamed and copied actions of a skill set and a knowledge base are in the history of
/// the room. A Knowledge room cannot be created on the test stand, so its actions are pinned here only.
/// </summary>
public class AiChatAuditTrailTests
{
    public static TheoryData<ASC.MessagingSystem.Core.MessageAction, ASC.AuditTrail.Types.ActionType> AiChatActions => new()
    {
        { ASC.MessagingSystem.Core.MessageAction.AgentCreated, ASC.AuditTrail.Types.ActionType.Create },
        { ASC.MessagingSystem.Core.MessageAction.AgentRenamed, ASC.AuditTrail.Types.ActionType.Update },
        { ASC.MessagingSystem.Core.MessageAction.AgentDeleted, ASC.AuditTrail.Types.ActionType.Delete },
        { ASC.MessagingSystem.Core.MessageAction.RoomsLinkedToAiProject, ASC.AuditTrail.Types.ActionType.Update },
        { ASC.MessagingSystem.Core.MessageAction.RoomsUnlinkedFromAiProject, ASC.AuditTrail.Types.ActionType.Update },
        { ASC.MessagingSystem.Core.MessageAction.AiProjectProfileAssigned, ASC.AuditTrail.Types.ActionType.Update },
        { ASC.MessagingSystem.Core.MessageAction.SkillSetCreated, ASC.AuditTrail.Types.ActionType.Create },
        { ASC.MessagingSystem.Core.MessageAction.SkillSetRenamed, ASC.AuditTrail.Types.ActionType.Update },
        { ASC.MessagingSystem.Core.MessageAction.SkillSetCopied, ASC.AuditTrail.Types.ActionType.Copy },
        { ASC.MessagingSystem.Core.MessageAction.SkillSetDeleted, ASC.AuditTrail.Types.ActionType.Delete },
        { ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCreated, ASC.AuditTrail.Types.ActionType.Create },
        { ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseRenamed, ASC.AuditTrail.Types.ActionType.Update },
        { ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCopied, ASC.AuditTrail.Types.ActionType.Copy },
        { ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseDeleted, ASC.AuditTrail.Types.ActionType.Delete },
        { ASC.MessagingSystem.Core.MessageAction.KnowledgeWebsiteAdded, ASC.AuditTrail.Types.ActionType.Update },
        { ASC.MessagingSystem.Core.MessageAction.KnowledgeWebsiteDeleted, ASC.AuditTrail.Types.ActionType.Update }
    };

    [Theory]
    [MemberData(nameof(AiChatActions))]
    public void AiChatAction_IsShownUnderAiChat_WithItsActionTypeAndText(ASC.MessagingSystem.Core.MessageAction action, ASC.AuditTrail.Types.ActionType actionType)
    {
        var maps = new ASC.AuditTrail.Mappers.AuditActionMapper(NullLogger<ASC.AuditTrail.Mappers.AuditActionMapper>.Instance).GetMessageMaps((int)action);

        maps.Should().NotBeNull();
        maps.LocationType.Should().Be(ASC.AuditTrail.Types.LocationType.Agents);
        maps.ActionType.Should().Be(actionType);
        maps.EntryType1.Should().Be(ASC.AuditTrail.Types.EntryType.Room);
        maps.GetActionText().Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.RoomCreated, true)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.AgentCreated, true)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.SkillSetCreated, true)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCreated, true)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.SkillSetRenamed, false)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseRenamed, false)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCopied, false)]
    public void CreatedActionOfARoom_IsSavedAtOnce(ASC.MessagingSystem.Core.MessageAction action, bool forceSaved)
    {
        ASC.MessagingSystem.Data.MessagesRepository.IsForceSave(new ASC.MessagingSystem.EF.Model.EventMessage { Action = action }).Should().Be(forceSaved);
    }

    [Theory]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.SkillSetCreated)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.SkillSetCopied)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCreated)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCopied)]
    public async Task CreatedOrCopiedRoom_IsInItsHistory_WithItsTitle(ASC.MessagingSystem.Core.MessageAction action)
    {
        var entry = await ToHistoryAsync(action, ["Skills", """{"RoomId":5,"RoomTitle":"Skills","IsAiChat":true}"""]);

        entry.Action.Id.Should().Be(action);
        entry.Data.Should().BeOfType<ASC.Files.Core.ApiModels.ResponseDto.EntryHistoryDataDto>().Which.Title.Should().Be("Skills");
    }

    [Theory]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.SkillSetRenamed)]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseRenamed)]
    public async Task RenamedRoom_IsInItsHistory_WithBothTitles(ASC.MessagingSystem.Core.MessageAction action)
    {
        var entry = await ToHistoryAsync(action, ["New", """{"RoomId":5,"RoomTitle":"New","RoomOldTitle":"Old","IsAiChat":true}"""]);

        entry.Action.Id.Should().Be(action);
        var data = entry.Data.Should().BeOfType<ASC.Files.Core.ApiModels.ResponseDto.RenameEntryHistoryDataDto>().Subject;
        data.OldTitle.Should().Be("Old");
        data.NewTitle.Should().Be("New");
    }

    private static async Task<ASC.Files.Core.Core.Entries.HistoryEntry> ToHistoryAsync(ASC.MessagingSystem.Core.MessageAction action, string[] description)
    {
        ASC.Files.Core.Core.History.HistoryService.TrackedActions.Should().Contain(action);

        var @event = new ASC.MessagingSystem.EF.Model.DbAuditEvent
        {
            Id = 1,
            Action = (int)action,
            Target = "5",
            Date = DateTime.UtcNow,
            DescriptionRaw = JsonSerializer.Serialize(description)
        };

        var entry = await new ASC.Files.Core.Core.History.AuditInterpreter(null!).ToHistoryAsync(@event, new ASC.Core.Common.EF.Model.DbFilesAuditReference { EntryId = 5 });

        entry.Should().NotBeNull();

        return entry;
    }
}
