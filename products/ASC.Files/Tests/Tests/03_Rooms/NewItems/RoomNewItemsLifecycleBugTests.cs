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

namespace ASC.Files.Tests.Tests._03_Rooms.NewItems;

/// <summary>
/// What happens to the "new" marks of a room when the room changes state or the member loses access: archiving and restoring the
/// room keeps them, losing the access through a group clears them.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomNewItemsLifecycleBugTests(
    AspireAppFixture fixture)
    : RoomNewItemsTestBase(fixture)
{
    [Fact]
    [Trait("Bug", "85717")]
    public async Task GetNewRoomItems_AfterTheRoomIsArchivedAndRestored_FilesStayNew()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest News Archive Restore");
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.ContentCreator);
        await VisitRoom(room.Id);

        string[] titles = ["Autotest News Archive File 1.docx", "Autotest News Archive File 2.docx", "Autotest News Archive File 3.docx"];
        await _filesClient.Authenticate(member);

        foreach (var title in titles)
        {
            await CreateFile(title, room.Id);
        }

        // The owner must not open the room from here on: opening it marks the news as read.
        await _filesClient.Authenticate(Owner);
        var before = await PollNewsTitles(room.Id, t => t.Count >= titles.Length);
        before.Should().BeEquivalentTo(titles);

        // Act
        await ArchiveRoom(room.Id);
        await _roomsApi.UnarchiveRoomAsync(room.Id, new ArchiveRoomRequest(false), TestContext.Current.CancellationToken);
        await WaitLongOperation();

        // Assert
        var after = TitlesOf((await _roomsApi.GetNewRoomItemsAsync(room.Id, TestContext.Current.CancellationToken)).Response);
        after.Should().BeEquivalentTo(titles);
    }

    /// <summary>
    /// The user reaches the room only through a group and has seen it, then the owner adds three files, so the user holds "new"
    /// marks on them; the access is then taken away through the group.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Bug", "86195")]
    public async Task GetNewFolderItems_AccessLostThroughAGroup_ClearsTheNewMarksOfTheRoom(bool theGroupLeavesTheRoom)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var user = await InviteMember(EmployeeType.User);
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(members: [user.Id], groupManager: Owner.Id, groupName: Guid.NewGuid().ToString("N")[..10]),
            TestContext.Current.CancellationToken)).Response;
        var room = await CreateCustomRoom("Autotest News Group Room");
        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest { Invitations = [new() { Id = group.Id, Access = FileShare.Editing }], Notify = false },
            TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(user);
        await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(Owner);

        for (var n = 1; n <= 3; n++)
        {
            await CreateFile($"news-{n}.docx", room.Id);
        }

        await _filesClient.Authenticate(user);
        var before = await RoomsSection(section => section.New == 3);
        before.New.Should().Be(3, "setup: the user holds a new mark on each of the three files");

        // Act
        await _filesClient.Authenticate(Owner);

        if (theGroupLeavesTheRoom)
        {
            await _roomsApi.SetRoomSecurityAsync(
                room.Id,
                new RoomInvitationRequest { Invitations = [new() { Id = group.Id, Access = FileShare.None }], Notify = false },
                TestContext.Current.CancellationToken);
        }
        else
        {
            await _groupApi.UpdateGroupAsync(group.Id, new UpdateGroupRequest(membersToRemove: [user.Id]), TestContext.Current.CancellationToken);
        }

        // Assert
        await _filesClient.Authenticate(user);
        var open = await Assert.ThrowsAsync<ApiException>(
            async () => await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken));
        open.ErrorCode.Should().Be(403);

        var news = (await _foldersApi.GetNewFolderItemsAsync(before.Current.Id, TestContext.Current.CancellationToken)).Response;
        news.Should().BeEmpty();
        (await RoomsSection(section => section.New == 0)).New.Should().Be(0);
    }

    /// <summary>The Rooms section of the caller's root, polled until <paramref name="until"/> holds: the marks are written asynchronously.</summary>
    private async Task<FolderContentDto> RoomsSection(Func<FolderContentDto, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var sections = (await _foldersApi.GetRootFoldersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
            var rooms = sections.First(s => s.Current.RootFolderType == FolderType.VirtualRooms);

            if (until(rooms) || DateTime.UtcNow >= deadline)
            {
                return rooms;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
