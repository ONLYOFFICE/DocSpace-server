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
/// The webhooks a room raises when it is created, updated, deleted and duplicated: an AI agent and an AI project raise
/// the agent events, an Instructions room the skill set events, a Knowledge room the knowledge base events, every other
/// room the room events. An AI agent and an AI project cannot be duplicated; the copied event of their kind is the room's.
/// </summary>
public class DocSpaceHelperWebhookTests
{
    public static TheoryData<FolderType, WebhookTrigger, WebhookTrigger, WebhookTrigger, WebhookTrigger> AgentWebhooks => new()
    {
        { FolderType.AiRoom, WebhookTrigger.AgentCreated, WebhookTrigger.AgentUpdated, WebhookTrigger.AgentDeleted, WebhookTrigger.RoomCopied },
        { FolderType.AiProjectRoom, WebhookTrigger.AgentCreated, WebhookTrigger.AgentUpdated, WebhookTrigger.AgentDeleted, WebhookTrigger.RoomCopied }
    };

    public static TheoryData<FolderType, WebhookTrigger, WebhookTrigger, WebhookTrigger, WebhookTrigger> RoomWebhooks => new()
    {
        { FolderType.InstructionsRoom, WebhookTrigger.SkillSetCreated, WebhookTrigger.SkillSetUpdated, WebhookTrigger.SkillSetDeleted, WebhookTrigger.SkillSetCopied },
        { FolderType.KnowledgeRoom, WebhookTrigger.KnowledgeBaseCreated, WebhookTrigger.KnowledgeBaseUpdated, WebhookTrigger.KnowledgeBaseDeleted, WebhookTrigger.KnowledgeBaseCopied },
        { FolderType.CustomRoom, WebhookTrigger.RoomCreated, WebhookTrigger.RoomUpdated, WebhookTrigger.RoomDeleted, WebhookTrigger.RoomCopied },
        { FolderType.EditingRoom, WebhookTrigger.RoomCreated, WebhookTrigger.RoomUpdated, WebhookTrigger.RoomDeleted, WebhookTrigger.RoomCopied },
        { FolderType.FillingFormsRoom, WebhookTrigger.RoomCreated, WebhookTrigger.RoomUpdated, WebhookTrigger.RoomDeleted, WebhookTrigger.RoomCopied },
        { FolderType.PublicRoom, WebhookTrigger.RoomCreated, WebhookTrigger.RoomUpdated, WebhookTrigger.RoomDeleted, WebhookTrigger.RoomCopied },
        { FolderType.VirtualDataRoom, WebhookTrigger.RoomCreated, WebhookTrigger.RoomUpdated, WebhookTrigger.RoomDeleted, WebhookTrigger.RoomCopied }
    };

    [Theory]
    [MemberData(nameof(RoomWebhooks))]
    public void RoomWebhooks_AreTheWebhooksOfTheRoomKind(
        FolderType roomType,
        WebhookTrigger created,
        WebhookTrigger updated,
        WebhookTrigger deleted,
        WebhookTrigger copied)
    {
        roomType.RoomCreatedWebhook().Should().Be(created);
        roomType.RoomUpdatedWebhook().Should().Be(updated);
        roomType.RoomDeletedWebhook().Should().Be(deleted);
        roomType.RoomCopiedWebhook().Should().Be(copied);
    }

    [Theory]
    [MemberData(nameof(AgentWebhooks))]
    public void AgentWebhooks_AreTheAgentEvents(
        FolderType roomType,
        WebhookTrigger created,
        WebhookTrigger updated,
        WebhookTrigger deleted,
        WebhookTrigger copied)
    {
        roomType.RoomCreatedWebhook().Should().Be(created);
        roomType.RoomUpdatedWebhook().Should().Be(updated);
        roomType.RoomDeletedWebhook().Should().Be(deleted);
        roomType.RoomCopiedWebhook().Should().Be(copied);
    }

    [Theory]
    [InlineData(WebhookTrigger.SkillSetCreated, "skillSet.created", "skillSet")]
    [InlineData(WebhookTrigger.SkillSetUpdated, "skillSet.updated", "skillSet")]
    [InlineData(WebhookTrigger.SkillSetDeleted, "skillSet.deleted", "skillSet")]
    [InlineData(WebhookTrigger.SkillSetCopied, "skillSet.copied", "skillSet")]
    [InlineData(WebhookTrigger.KnowledgeBaseCreated, "knowledgeBase.created", "knowledgeBase")]
    [InlineData(WebhookTrigger.KnowledgeBaseUpdated, "knowledgeBase.updated", "knowledgeBase")]
    [InlineData(WebhookTrigger.KnowledgeBaseDeleted, "knowledgeBase.deleted", "knowledgeBase")]
    [InlineData(WebhookTrigger.KnowledgeBaseCopied, "knowledgeBase.copied", "knowledgeBase")]
    public void AiChatWebhooks_HaveTheirOwnFamily(WebhookTrigger trigger, string name, string targetType)
    {
        trigger.ToCustomString().Should().Be(name);
        trigger.GetTargetType().Should().Be(targetType);
    }
}
