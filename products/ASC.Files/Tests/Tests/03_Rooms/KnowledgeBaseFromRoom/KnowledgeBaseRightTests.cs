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

namespace ASC.Files.Tests.Tests._03_Rooms.KnowledgeBaseFromRoom;

/// <summary>
/// <c>security.CreateKnowledgeBase</c> of a room: who may make a Knowledge room from it and which rooms are a source.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "KnowledgeBaseFromRoom")]
public class KnowledgeBaseRightTests(AspireAppFixture fixture) : KnowledgeBaseFromRoomTestBase(fixture)
{
    [Theory]
    [InlineData(RoomType.CustomRoom)]
    [InlineData(RoomType.EditingRoom)]
    [InlineData(RoomType.PublicRoom)]
    [InlineData(RoomType.FillingFormsRoom)]
    [InlineData(RoomType.VirtualDataRoom)]
    public async Task CreateKnowledgeBase_OwnerOnASourceRoom_IsTrue(RoomType roomType)
    {
        await SetUpVectorizationAsync();
        var room = await CreateRoom(new CreateRoomRequestDto($"Autotest KB source {roomType}", roomType: roomType));

        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task CreateKnowledgeBase_RoomAdminWithReadAccess_IsTrue()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB right room admin");
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(room.Id, roomAdmin, FileShare.Read);

        await _filesClient.Authenticate(roomAdmin);

        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Summary_RoomAdminWhoIsNotAMember_Returns403()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB right not a member");
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);

        await _filesClient.Authenticate(roomAdmin);
        using var response = await GetSummaryResponseAsync(room.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
    }

    [Theory]
    [InlineData(EmployeeType.User, FileShare.ContentCreator)]
    [InlineData(EmployeeType.Guest, FileShare.ContentCreator)]
    public async Task CreateKnowledgeBase_UserOrGuestInTheRoom_IsFalse(EmployeeType employeeType, FileShare access)
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom($"Autotest KB right {employeeType}");
        var member = await InviteMember(employeeType);
        await InviteToRoom(room.Id, member, access);

        await _filesClient.Authenticate(member);

        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateKnowledgeBase_RoomAdminWhoFillsFormsInAVirtualDataRoom_IsFalse()
    {
        await SetUpVectorizationAsync();
        var room = await CreateRoom(new CreateRoomRequestDto("Autotest KB right VDR form filler", roomType: RoomType.VirtualDataRoom));
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(room.Id, roomAdmin, FileShare.Read);

        await _filesClient.Authenticate(roomAdmin);
        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeTrue("a reader of the room lists all of it");

        await _filesClient.Authenticate(Owner);
        await InviteToRoom(room.Id, roomAdmin, FileShare.FillForms);

        await _filesClient.Authenticate(roomAdmin);
        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeFalse("a form filler lists only the forms of its step, and the job would read them all");

        using var response = await GetSummaryResponseAsync(room.Id);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateKnowledgeBase_PrivateRoom_IsFalse()
    {
        await SetUpVectorizationAsync();
        var room = await CreatePrivateRoom("Autotest KB right private", RoomType.CustomRoom);

        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateKnowledgeBase_ArchivedRoom_IsFalse()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB right archived");
        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeTrue("the room is a source until it is archived");

        await ArchiveRoom(room.Id);

        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateKnowledgeBase_RoomTemplate_IsFalse()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB right template source");
        await _roomsApi.CreateRoomTemplateAsync(new RoomTemplateDto(room.Id, "Autotest KB right template"), TestContext.Current.CancellationToken);
        var templateId = await WaitForRoomTemplate();

        (await CanCreateKnowledgeBaseAsync(templateId)).Should().BeFalse();
    }

    [Theory]
    [InlineData(RoomType.InstructionsRoom)]
    [InlineData(RoomType.KnowledgeRoom)]
    [InlineData(RoomType.AiProjectRoom)]
    public async Task CreateKnowledgeBase_RoomOfTheAiSection_IsFalse(RoomType roomType)
    {
        await SetUpVectorizationAsync();
        var room = await CreateSectionRoomAsync(roomType, $"Autotest KB right hub {roomType}");

        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateKnowledgeBase_VectorizationNotSetUp_IsFalse()
    {
        var room = await CreateCustomRoom("Autotest KB right no vectorization");

        (await CanCreateKnowledgeBaseAsync(room.Id)).Should().BeFalse();
    }
}
