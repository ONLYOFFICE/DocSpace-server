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
/// <c>GET /api/2.0/ai/context/get-context-folders</c>. The route answered an empty array in every state the TypeScript
/// suite tried (empty portal, every room type, files, linked sources, an invited user), so what fills it is not known:
/// these tests pin the properties of the answer that are confirmed, not its content.
/// </summary>
[Trait("Category", "Read")]
[Trait("Feature", "AI/Context")]
public class ContextFoldersTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private async Task<List<AiContextFolder>> ReadAsync() =>
        await _aiContext.AiContextGetContextFoldersAsync(TestContext.Current.CancellationToken);

    private async Task<string> CreateOwnersRoomAsync()
    {
        await FilesHttpClient.Authenticate(Owner);
        var title = $"Autotest Context {Guid.NewGuid():N}";
        await RoomsApi.CreateRoomAsync(new CreateRoomRequestDto(title, roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken);

        return title;
    }

    [Fact]
    public async Task Get_Owner_GetsAJsonArray()
    {
        var folders = await ReadAsync();

        folders.Should().NotBeNull();
    }

    [Fact]
    public async Task Get_RepeatedReads_GiveTheSameAnswer()
    {
        var first = await ReadAsync();
        var second = await ReadAsync();

        JsonSerializer.Serialize(second).Should().Be(JsonSerializer.Serialize(first));
    }

    [Fact]
    public async Task Get_AnswerDoesNotExposeARoomTheOwnerJustCreated()
    {
        var title = await CreateOwnersRoomAsync();

        var folders = await ReadAsync();

        JsonSerializer.Serialize(folders).Should().NotContain(title, "an ordinary room is not a context folder");
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task Get_Member_GetsAJsonArrayWithoutTheOwnersRooms(EmployeeType type)
    {
        var title = await CreateOwnersRoomAsync();
        var member = type == EmployeeType.Guest
            ? await InviteGuest(TestContext.Current.CancellationToken)
            : await InviteContact(type, TestContext.Current.CancellationToken);
        await _aiChatClient.Authenticate(member);

        var folders = await ReadAsync();

        folders.Should().NotBeNull();
        JsonSerializer.Serialize(folders).Should().NotContain(title, "no room of the owner in a context list");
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
    public async Task Get_AiSwitchedOff_Returns403()
    {
        (await ReadAsync()).Should().NotBeNull("the premise: the route answers while AI is on");
        await SwitchPortalAiOffAsync();

        var status = await StatusOfAsync(async () => await ReadAsync());

        status.Should().Be(403);
    }
}
