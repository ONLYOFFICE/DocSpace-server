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

namespace ASC.Files.Tests.Tests._04_Security.Sharing;

/// <summary>
/// The access list of a folder and of a file in it, <c>GET /files/{folder|file}/{id}/share</c>: the entry's own records
/// and those of the folders above it, one line per account.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class InheritedAccessListTests(AspireAppFixture fixture) : SharingTestBase(fixture)
{
    /// <summary>
    /// An account with access on several levels is listed once: with its own record of the entry, else with the record of
    /// the folder with the greatest id among those above, here the nearest one; one with access to a folder above is
    /// listed for everything inside; one with access to a neighbour is not.
    /// </summary>
    [Fact]
    public async Task GetSecurityInfo_OfANestedEntry_ListsEachAccountOnceWithTheNearestAccess()
    {
        var ofTop = await InviteContact(EmployeeType.User);
        var ofTopAndMiddle = await InviteContact(EmployeeType.User);
        var ofAll = await InviteContact(EmployeeType.User);
        var ofNeighbour = await InviteContact(EmployeeType.User);

        var top = await CreateFolderInMy("Autotest Inherited Top", Owner);
        var middle = await CreateFolder("Autotest Inherited Middle", top.Id);
        var neighbour = await CreateFolder("Autotest Inherited Neighbour", top.Id);
        var inner = await CreateFolder("Autotest Inherited Inner", middle.Id);
        var file = await CreateFile("Autotest Inherited.docx", inner.Id);

        // the nearest level last: access given to a folder replaces the records of the account inside it
        await ShareFolder(top.Id, ofTop.Id, FileShare.Read);
        await ShareFolder(top.Id, ofTopAndMiddle.Id, FileShare.Read);
        await ShareFolder(top.Id, ofAll.Id, FileShare.Read);
        await ShareFolder(neighbour.Id, ofNeighbour.Id, FileShare.Read);
        await ShareFolder(middle.Id, ofTopAndMiddle.Id, FileShare.Comment);
        await ShareFolder(middle.Id, ofAll.Id, FileShare.Comment);
        await ShareFolder(inner.Id, ofAll.Id, FileShare.Editing);

        var ofFolder = await _sharingApi.GetFolderSecurityInfoAsync(inner.Id, cancellationToken: TestContext.Current.CancellationToken);
        var ofFile = await _sharingApi.GetFileSecurityInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken);

        (Guid, FileShare)[] expected = [(ofTop.Id, FileShare.Read), (ofTopAndMiddle.Id, FileShare.Comment), (ofAll.Id, FileShare.Editing)];

        MembersOf(ofFolder).Should().BeEquivalentTo(expected);
        MembersOf(ofFile).Should().BeEquivalentTo(expected);
        ofFolder.Total.Should().Be(ofFolder.Response.Count);
        ofFile.Total.Should().Be(ofFile.Response.Count);
    }

    /// <summary>A group is inherited like an account; a reader, who may not manage the access, is given no records.</summary>
    [Fact]
    public async Task GetSecurityInfo_OfANestedEntry_ListsTheInheritedGroupToTheOwnerOnly()
    {
        var reader = await InviteContact(EmployeeType.User);
        var groupMember = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var group = (await _groupApi.AddGroupAsync(new GroupRequestDto([groupMember.Id], groupMember.Id, $"Inherited {Guid.NewGuid():N}"), TestContext.Current.CancellationToken)).Response;

        var top = await CreateFolderInMy("Autotest Inherited Group Top", Owner);
        var inner = await CreateFolder("Autotest Inherited Group Inner", top.Id);
        var file = await CreateFile("Autotest Inherited Group.docx", inner.Id);
        await ShareFolder(top.Id, reader.Id, FileShare.Read);
        await ShareFolder(top.Id, group.Id, FileShare.Comment);

        var ofOwner = await SharesAsync(file.Id, inner.Id);
        await _filesClient.Authenticate(reader);
        var ofReader = await SharesAsync(file.Id, inner.Id);

        ofOwner.Should().BeEquivalentTo([$"file {reader.Id} Read", $"file {group.Id} Comment", $"folder {reader.Id} Read", $"folder {group.Id} Comment"]);
        ofReader.Should().BeEmpty();
    }

    /// <summary>The members of a room are inherited by a folder in it, for the owner and for a manager of the room alike.</summary>
    [Fact]
    public async Task GetSecurityInfo_OfAFolderInARoom_ListsTheMembersOfTheRoom()
    {
        var manager = await InviteContact(EmployeeType.RoomAdmin);
        var member = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Inherited Room");
        await InviteToRoom(room.Id, manager, FileShare.RoomManager);
        await InviteToRoom(room.Id, member, FileShare.Read);
        var folder = await CreateFolder("Autotest Inherited In Room", room.Id);
        var file = await CreateFile("Autotest Inherited In Room.docx", folder.Id);

        var ofOwner = await SharesAsync(file.Id, folder.Id);
        await _filesClient.Authenticate(manager);
        var ofManager = await SharesAsync(file.Id, folder.Id);

        ofOwner.Should().BeEquivalentTo([$"file {manager.Id} RoomManager", $"file {member.Id} Read", $"folder {manager.Id} RoomManager", $"folder {member.Id} Read"]);
        ofManager.Should().BeEquivalentTo(ofOwner);
    }

    /// <summary>A record that takes the access away is a record of its own: it stands in place of the inherited one.</summary>
    [Fact]
    public async Task GetSecurityInfo_AccessTakenAwayInside_IsListedInsteadOfTheInheritedOne()
    {
        var member = await InviteContact(EmployeeType.User);
        var top = await CreateFolderInMy("Autotest Inherited Restrict Top", Owner);
        var middle = await CreateFolder("Autotest Inherited Restrict Middle", top.Id);
        var inner = await CreateFolder("Autotest Inherited Restrict Inner", middle.Id);
        var file = await CreateFile("Autotest Inherited Restrict.docx", inner.Id);
        await ShareFolder(top.Id, member.Id, FileShare.Read);
        await ShareFolder(middle.Id, member.Id, FileShare.Restrict);

        (await SharesAsync(file.Id, inner.Id)).Should().BeEquivalentTo([$"file {member.Id} Restrict", $"folder {member.Id} Restrict"]);
    }

    /// <summary>The pages of a list of own and inherited records hold each account once, and each page gives the whole total.</summary>
    [Fact]
    public async Task GetSecurityInfo_OwnAndInheritedRecords_ArePagedAsOneList()
    {
        var top = await CreateFolderInMy("Autotest Inherited Pages Top", Owner);
        var inner = await CreateFolder("Autotest Inherited Pages Inner", top.Id);
        var members = new List<Guid>();

        for (var i = 0; i < 4; i++)
        {
            var member = await InviteContact(EmployeeType.User);
            members.Add(member.Id);
            await ShareFolder(i % 2 == 0 ? top.Id : inner.Id, member.Id, FileShare.Read);
        }

        var whole = await _sharingApi.GetFolderSecurityInfoAsync(inner.Id, cancellationToken: TestContext.Current.CancellationToken);
        var paged = new List<Guid>();

        for (var start = 0; start < 5; start++)
        {
            var page = await _sharingApi.GetFolderSecurityInfoAsync(inner.Id, 1, start, TestContext.Current.CancellationToken);
            page.Total.Should().Be(5);
            paged.Add(page.Response.Should().ContainSingle().Subject.SharedToUser.Id);
        }

        paged.Should().Equal(whole.Response.Select(s => s.SharedToUser.Id));
        paged.Should().BeEquivalentTo(members.Append(Owner.Id));
    }

    private async Task<List<string>> SharesAsync(int fileId, int folderId)
    {
        var ofFile = await _sharingApi.GetFileSecurityInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken);
        var ofFolder = await _sharingApi.GetFolderSecurityInfoAsync(folderId, cancellationToken: TestContext.Current.CancellationToken);

        return
        [
            .. ofFile.Response.Where(s => !s.IsOwner).Select(s => $"file {(s.SharedToUser?.Id ?? s.SharedToGroup.Id)} {s.Access}"),
            .. ofFolder.Response.Where(s => !s.IsOwner).Select(s => $"folder {(s.SharedToUser?.Id ?? s.SharedToGroup.Id)} {s.Access}")
        ];
    }

    private static List<(Guid, FileShare)> MembersOf(FileShareArrayWrapper list)
    {
        return list.Response.Where(s => !s.IsOwner).Select(s => (s.SharedToUser.Id, s.Access!.Value)).ToList();
    }
}
