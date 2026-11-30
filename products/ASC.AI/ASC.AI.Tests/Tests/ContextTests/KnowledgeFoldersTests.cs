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

namespace ASC.AI.Tests.Tests.ContextTests;

/// <summary>
/// <c>GET /api/2.0/ai/context/get-knowledge-folders</c>: the Knowledge rooms the caller can connect to a chat.
/// </summary>
/// <remarks>
/// Not ported: every TypeScript case that needs a Knowledge room (the documented shape, several rooms, rename, delete,
/// archive, an invitation and its revocation, a link to a project). Creating a Knowledge room needs vectorization, which
/// needs an embedding provider the stand cannot have (<c>IsVectorizationEnabledAsync</c> is false without the gateway;
/// setting a provider verifies the key against the fixed OpenAI or OpenRouter address), so the room is refused with 403.
/// What is left is the answer for a caller who has none.
/// </remarks>
[Trait("Category", "Read")]
[Trait("Feature", "AI/Context")]
public class KnowledgeFoldersTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private async Task<List<AiContextFolder>> ReadAsync() =>
        await _aiContext.AiContextGetKnowledgeFoldersAsync(TestContext.Current.CancellationToken);

    [Fact]
    public async Task Get_OwnerWithOnlyRoomsOfOtherTypes_GetsAnEmptyList()
    {
        // Arrange: the other types are the positive control that the route answers while rooms exist.
        await FilesHttpClient.Authenticate(Owner);
        await CreateAiProjectAsync();
        await RoomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest Instructions", roomType: RoomType.InstructionsRoom), TestContext.Current.CancellationToken);
        await RoomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest Custom", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken);

        // Act
        var folders = await ReadAsync();

        // Assert
        folders.SelectMany(folder => folder.Rooms ?? []).Should().BeEmpty("an Instructions room, a project and a custom room are not Knowledge rooms");
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task Get_Member_GetsAnEmptyListWhenNoKnowledgeRoomIsTheirs(EmployeeType type)
    {
        var member = type == EmployeeType.Guest
            ? await InviteGuest(TestContext.Current.CancellationToken)
            : await InviteContact(type, TestContext.Current.CancellationToken);
        await _aiChatClient.Authenticate(member);

        var folders = await ReadAsync();

        folders.SelectMany(folder => folder.Rooms ?? []).Should().BeEmpty();
    }

    [Fact]
    public async Task Get_Anonymous_Returns401()
    {
        (await ReadAsync()).Should().NotBeNull("the premise: the owner is answered");
        await _aiChatClient.Authenticate(null);

        var status = await StatusOfAsync(async () => await ReadAsync());

        status.Should().Be(401);
    }

    [Fact]
    public async Task Get_AiSwitchedOff_Returns403AndItIsBackWhenSwitchedOn()
    {
        (await ReadAsync()).Should().NotBeNull("the premise: the route answers while AI is on");
        await SwitchPortalAiOffAsync();

        var off = await StatusOfAsync(async () => await ReadAsync());
        await SetPortalAiAccessAsync(true);
        var on = await StatusOfAsync(async () => await ReadAsync());

        off.Should().Be(403);
        on.Should().Be(200);
    }
}
