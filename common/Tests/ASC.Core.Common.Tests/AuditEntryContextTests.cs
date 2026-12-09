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
/// The location the audit trail shows for an event of a room or an entry in it, read from the description stored with
/// the event: under AI Chat for an event marked <c>IsAiChat</c> and for an AI agent's event stored before that mark,
/// which has only <c>IsAgent</c>; under Rooms for any other room; a rename shows the title before it.
/// </summary>
public class AuditEntryContextTests
{
    [Theory]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.AgentCreated, """{"RoomId":12,"RoomTitle":"Agent","IsAgent":true,"ParentType":34}""", true, "Agent")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.FileUploaded, """{"RoomId":12,"RoomTitle":"Agent","IsAgent":true,"ParentType":31}""", true, "Agent")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.AgentCreated, """{"RoomId":12,"RoomTitle":"Agent","IsAgent":true,"IsAiChat":true,"ParentType":34}""", true, "Agent")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.SkillSetCreated, """{"RoomId":5,"RoomTitle":"Skills","IsAiChat":true,"ParentType":41}""", true, "Skills")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.RoomCreated, """{"RoomId":7,"RoomTitle":"Room","ParentType":14}""", false, "Room")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.FileUploaded, """{"RoomId":7,"RoomTitle":"Room","IsAgent":false,"ParentType":7}""", false, "Room")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.AgentRenamed, """{"RoomId":12,"RoomTitle":"New","RoomOldTitle":"Old","IsAgent":true}""", true, "Old")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.SkillSetRenamed, """{"RoomId":5,"RoomTitle":"New","RoomOldTitle":"Old","IsAiChat":true}""", true, "Old")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.KnowledgeBaseRenamed, """{"RoomId":6,"RoomTitle":"New","RoomOldTitle":"Old","IsAiChat":true}""", true, "Old")]
    [InlineData(ASC.MessagingSystem.Core.MessageAction.RoomRenamed, """{"RoomId":7,"RoomTitle":"New","RoomOldTitle":"Old"}""", false, "Old")]
    public void StoredDescription_GivesTheModuleAndTheTitle(ASC.MessagingSystem.Core.MessageAction action, string storedDescription, bool aiChat, string title)
    {
        var description = JsonSerializer.Deserialize<ASC.MessagingSystem.Core.EventDescription<JsonElement>>(storedDescription);

        var context = ASC.AuditTrail.Models.Mappings.EventTypeConverter.GetEntryContext((int)action, description);

        var module = aiChat ? ASC.AuditTrail.AuditReportResource.AgentsModule : ASC.AuditTrail.AuditReportResource.RoomsModule;
        context.Should().Be($"{module}: {title}");
    }

    [Fact]
    public void StoredDescription_WithoutARoom_GivesTheRootFolder()
    {
        var description = JsonSerializer.Deserialize<ASC.MessagingSystem.Core.EventDescription<JsonElement>>("""{"RootFolderTitle":"My documents","ParentType":5}""");

        var context = ASC.AuditTrail.Models.Mappings.EventTypeConverter.GetEntryContext((int)ASC.MessagingSystem.Core.MessageAction.FileUploaded, description);

        context.Should().Be("My documents");
    }
}
