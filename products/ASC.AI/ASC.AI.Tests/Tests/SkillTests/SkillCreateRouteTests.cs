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

namespace ASC.AI.Tests.Tests.SkillTests;

/// <summary>
/// POST /api/2.0/ai/skills/create against the real Files service (<c>skillsController.create</c>, <c>createSkill</c>):
/// the Files service refuses a second skill of one name in a room, so the chat service numbers a name the room's
/// catalogue already carries before it saves the template.
/// </summary>
[Trait("Category", "Skills")]
[Trait("Feature", "AI/Skills")]
public class SkillCreateRouteTests(AspireAppFixture fixture) : SkillTestBase(fixture)
{
    private DocSpace.API.SDK.Api.AI.SkillsApi SkillsApi => new(
        _aiChatClient,
        new Configuration { BasePath = _aiChatClient.BaseAddress!.ToString().TrimEnd('/') });

    private async Task<AiSkillsCreate200Response> CreateAsync(int roomId, string title)
    {
        return await SkillsApi.AiSkillsCreateAsync(
            new AiSkillsCreateRequest(new AiSkillsCreateRequestDestId(roomId.ToString()), title),
            TestContext.Current.CancellationToken);
    }

    private async Task<List<string>> SkillNamesAsync(int roomId)
    {
        await FilesHttpClient.Authenticate(Owner);
        var skills = (await RoomsAiApi.GetRoomsSkillsAsync([roomId], TestContext.Current.CancellationToken)).Response;

        return [.. skills.Rooms.Single().Skills.Select(skill => skill.Name).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public async Task CreateSkill_TitleUsedTwice_SavesBothAndNumbersTheSecondName()
    {
        // Arrange
        var roomId = await CreateInstructionsRoomAsync();
        await _aiChatClient.Authenticate(Owner);
        var first = await CreateAsync(roomId, "Sales report");

        // Act
        var second = await CreateAsync(roomId, "Sales report");

        // Assert
        second.Id.Should().NotBe(first.Id);
        (await SkillNamesAsync(roomId)).Should().Equal("sales-report", "sales-report-2");
    }

    [Fact]
    public async Task CreateSkill_AnotherTitleThatGivesATakenName_SavesItUnderANumberedName()
    {
        // Arrange: the two titles differ, so the Files service numbers no file title, and give one name
        var roomId = await CreateInstructionsRoomAsync();
        await _aiChatClient.Authenticate(Owner);
        await CreateAsync(roomId, "Sales report");

        // Act
        var second = await CreateAsync(roomId, "Sales-Report");

        // Assert
        second.Title.Should().Be("Sales-Report.md");
        (await SkillNamesAsync(roomId)).Should().Equal("sales-report", "sales-report-2");
    }
}
