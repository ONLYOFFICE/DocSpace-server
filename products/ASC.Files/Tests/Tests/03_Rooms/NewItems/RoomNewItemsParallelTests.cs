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
/// The "new" marks of files created at the same moment. Several threads of a process work on the marks, and the marks
/// of one room add up in one counter per member, so none may be lost or counted twice.
/// </summary>
/// <remarks>
/// The stored marks are read, not the counters of the API: a listing corrects a wrong counter while it reads it.
/// </remarks>
[Trait("Category", "Rooms")]
public class RoomNewItemsParallelTests(
    AspireAppFixture fixture)
    : RoomNewItemsTestBase(fixture)
{
    private const int Files = 32;

    [Fact]
    public async Task News_FilesCreatedInParallel_AreCountedOnceForEveryMember()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest News Parallel");
        User[] members = [await InviteMember(EmployeeType.User), await InviteMember(EmployeeType.User)];

        foreach (var member in members)
        {
            await _filesClient.Authenticate(Owner);
            await InviteToRoom(room.Id, member, FileShare.Read);
            await _filesClient.Authenticate(member);
            await VisitRoom(room.Id);
        }

        await _filesClient.Authenticate(Owner);
        var section = (await _foldersApi.GetFolderInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response.RootFolderId;

        // Act
        var files = await Task.WhenAll(Enumerable.Range(0, Files).Select(i => CreateFile($"Autotest News Parallel {i}.docx", room.Id)));

        // Assert
        var expected = members.SelectMany(m => (string[])
        [
            .. files.Select(f => $"{m.Id} File {f.Id} 1"),
            $"{m.Id} Folder {room.Id} {Files}",
            $"{m.Id} Folder {section} {Files}"
        ]).ToList();

        (await PollMarksAsync(expected)).Should().BeEquivalentTo(expected);

        foreach (var member in members)
        {
            await _filesClient.Authenticate(member);
            var news = (await _roomsApi.GetNewRoomItemsAsync(room.Id, TestContext.Current.CancellationToken)).Response;
            TitlesOf(news).Should().BeEquivalentTo(files.Select(f => f.Title));
        }
    }

    /// <summary>
    /// The marks of all the members are read together: the counter of a member who has read the first file starts
    /// again, and the counter of the one who has not goes on.
    /// </summary>
    [Fact]
    public async Task News_SecondFileAfterOneMemberReadTheFirst_IsCountedForEachMemberByItself()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest News Counters");
        var reader = await InviteMember(EmployeeType.User);
        var other = await InviteMember(EmployeeType.User);

        foreach (var member in (User[])[reader, other])
        {
            await _filesClient.Authenticate(Owner);
            await InviteToRoom(room.Id, member, FileShare.Read);
            await _filesClient.Authenticate(member);
            await VisitRoom(room.Id);
        }

        await _filesClient.Authenticate(Owner);
        var section = (await _foldersApi.GetFolderInfoAsync(room.Id, TestContext.Current.CancellationToken)).Response.RootFolderId;
        var first = await CreateFile("Autotest News First.docx", room.Id);
        List<string> otherAfterFirst = [$"{other.Id} File {first.Id} 1", $"{other.Id} Folder {room.Id} 1", $"{other.Id} Folder {section} 1"];
        List<string> afterFirst = [$"{reader.Id} File {first.Id} 1", $"{reader.Id} Folder {room.Id} 1", $"{reader.Id} Folder {section} 1", .. otherAfterFirst];
        (await PollMarksAsync(afterFirst)).Should().BeEquivalentTo(afterFirst);

        await _filesClient.Authenticate(reader);
        await _filesOperationsApi.MarkAsReadAsync(new BaseBatchRequestDto { FileIds = [new(first.Id)] }, TestContext.Current.CancellationToken);
        (await PollMarksAsync(otherAfterFirst)).Should().BeEquivalentTo(otherAfterFirst);

        // Act
        await _filesClient.Authenticate(Owner);
        var second = await CreateFile("Autotest News Second.docx", room.Id);

        // Assert
        List<string> expected =
        [
            $"{reader.Id} File {second.Id} 1", $"{reader.Id} Folder {room.Id} 1", $"{reader.Id} Folder {section} 1",
            $"{other.Id} File {first.Id} 1", $"{other.Id} File {second.Id} 1", $"{other.Id} Folder {room.Id} 2", $"{other.Id} Folder {section} 2"
        ];
        (await PollMarksAsync(expected)).Should().BeEquivalentTo(expected);
    }

    /// <summary>The stored "new" marks of the portal, polled until they are the expected ones: they are written after the answer.</summary>
    private async Task<List<string>> PollMarksAsync(List<string> expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var marks = await MarksAsync();

            if (marks.Order().SequenceEqual(expected.Order()) || DateTime.UtcNow >= deadline)
            {
                return marks;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
