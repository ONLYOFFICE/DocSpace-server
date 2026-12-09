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
/// The audit actions a room writes when it is created, renamed, deleted and duplicated, and whether the audit trail shows
/// it under AI Chat: an AI agent and an AI project write the agent actions, an Instructions room the skill set actions, a
/// Knowledge room the knowledge base actions, every other room the room actions. An AI agent and an AI project cannot
/// be duplicated; the copied action of their kind is the room's.
/// </summary>
public class DocSpaceHelperAuditActionTests
{
    public static TheoryData<FolderType, ASC.MessagingSystem.Core.MessageAction, ASC.MessagingSystem.Core.MessageAction, ASC.MessagingSystem.Core.MessageAction> RoomActions => new()
    {
        { FolderType.AiRoom, ASC.MessagingSystem.Core.MessageAction.AgentCreated, ASC.MessagingSystem.Core.MessageAction.AgentRenamed, ASC.MessagingSystem.Core.MessageAction.AgentDeleted },
        { FolderType.AiProjectRoom, ASC.MessagingSystem.Core.MessageAction.AgentCreated, ASC.MessagingSystem.Core.MessageAction.AgentRenamed, ASC.MessagingSystem.Core.MessageAction.AgentDeleted },
        { FolderType.InstructionsRoom, ASC.MessagingSystem.Core.MessageAction.SkillSetCreated, ASC.MessagingSystem.Core.MessageAction.SkillSetRenamed, ASC.MessagingSystem.Core.MessageAction.SkillSetDeleted },
        { FolderType.KnowledgeRoom, ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCreated, ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseRenamed, ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseDeleted },
        { FolderType.CustomRoom, ASC.MessagingSystem.Core.MessageAction.RoomCreated, ASC.MessagingSystem.Core.MessageAction.RoomRenamed, ASC.MessagingSystem.Core.MessageAction.RoomDeleted },
        { FolderType.EditingRoom, ASC.MessagingSystem.Core.MessageAction.RoomCreated, ASC.MessagingSystem.Core.MessageAction.RoomRenamed, ASC.MessagingSystem.Core.MessageAction.RoomDeleted },
        { FolderType.FillingFormsRoom, ASC.MessagingSystem.Core.MessageAction.RoomCreated, ASC.MessagingSystem.Core.MessageAction.RoomRenamed, ASC.MessagingSystem.Core.MessageAction.RoomDeleted },
        { FolderType.PublicRoom, ASC.MessagingSystem.Core.MessageAction.RoomCreated, ASC.MessagingSystem.Core.MessageAction.RoomRenamed, ASC.MessagingSystem.Core.MessageAction.RoomDeleted },
        { FolderType.VirtualDataRoom, ASC.MessagingSystem.Core.MessageAction.RoomCreated, ASC.MessagingSystem.Core.MessageAction.RoomRenamed, ASC.MessagingSystem.Core.MessageAction.RoomDeleted }
    };

    [Theory]
    [MemberData(nameof(RoomActions))]
    public void RoomActions_AreTheActionsOfTheRoomKind(
        FolderType roomType,
        ASC.MessagingSystem.Core.MessageAction created,
        ASC.MessagingSystem.Core.MessageAction renamed,
        ASC.MessagingSystem.Core.MessageAction deleted)
    {
        roomType.RoomCreatedAction().Should().Be(created);
        roomType.RoomRenamedAction().Should().Be(renamed);
        roomType.RoomDeletedAction().Should().Be(deleted);
    }

    [Theory]
    [InlineData(FolderType.InstructionsRoom, ASC.MessagingSystem.Core.MessageAction.SkillSetCopied)]
    [InlineData(FolderType.KnowledgeRoom, ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseCopied)]
    [InlineData(FolderType.AiRoom, ASC.MessagingSystem.Core.MessageAction.RoomCopied)]
    [InlineData(FolderType.AiProjectRoom, ASC.MessagingSystem.Core.MessageAction.RoomCopied)]
    [InlineData(FolderType.CustomRoom, ASC.MessagingSystem.Core.MessageAction.RoomCopied)]
    [InlineData(FolderType.EditingRoom, ASC.MessagingSystem.Core.MessageAction.RoomCopied)]
    [InlineData(FolderType.FillingFormsRoom, ASC.MessagingSystem.Core.MessageAction.RoomCopied)]
    [InlineData(FolderType.PublicRoom, ASC.MessagingSystem.Core.MessageAction.RoomCopied)]
    [InlineData(FolderType.VirtualDataRoom, ASC.MessagingSystem.Core.MessageAction.RoomCopied)]
    public void RoomCopiedAction_IsTheCopiedActionOfTheRoomKind(FolderType roomType, ASC.MessagingSystem.Core.MessageAction copied)
    {
        roomType.RoomCopiedAction().Should().Be(copied);
    }

    [Theory]
    [InlineData(FolderType.AiRoom, true)]
    [InlineData(FolderType.AiProjectRoom, true)]
    [InlineData(FolderType.InstructionsRoom, true)]
    [InlineData(FolderType.KnowledgeRoom, true)]
    [InlineData(FolderType.CustomRoom, false)]
    [InlineData(FolderType.EditingRoom, false)]
    [InlineData(FolderType.FillingFormsRoom, false)]
    [InlineData(FolderType.PublicRoom, false)]
    [InlineData(FolderType.VirtualDataRoom, false)]
    [InlineData(FolderType.DEFAULT, false)]
    public void IsAiChatRoom_IsTrueForTheAiRoomsOnly(FolderType roomType, bool expected)
    {
        roomType.IsAiChatRoom().Should().Be(expected);
    }
}
