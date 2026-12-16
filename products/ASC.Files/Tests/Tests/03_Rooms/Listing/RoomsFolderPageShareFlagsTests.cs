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

namespace ASC.Files.Tests.Tests._03_Rooms.Listing;

/// <summary>
/// The share flags of the rooms a page of a GET /files/rooms listing shows (<c>shared</c>, <c>sharedForUser</c>,
/// <c>sharedExternal</c>): each room of the page carries the flags its own share records give, whichever page it is
/// on, and they are the flags of a listing sorted by tags, which reads the share records with the list.
/// </summary>
[Trait("Category", "Rooms")]
public class RoomsFolderPageShareFlagsTests(AspireAppFixture fixture) : RoomsFolderTestBase(fixture)
{
    private sealed record Flags(int Id, bool Shared, bool SharedForUser, bool SharedExternal);

    private async Task<List<Flags>> PageAsync(int? count, int startIndex = 0, string sortBy = "AZ")
    {
        var content = (await _roomsApi.GetRoomsFolderAsync(
            count: count,
            startIndex: startIndex,
            sortBy: sortBy,
            sortOrder: SortOrder.Ascending,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        return content.Folders.OfType<FolderDto>().Select(r => new Flags(r.Id, r.Shared == true, r.SharedForUser == true, r.SharedExternal == true)).ToList();
    }

    private async Task<RoomLinkResult> PrimaryLinkAsync(int roomId)
    {
        var link = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return new RoomLinkResult(link.SharedLink.Id);
    }

    private sealed record RoomLinkResult(Guid Id);

    /// <summary>
    /// Five rooms in the order a sort by title lists them: one with an external link, one with a member, one with
    /// neither, one with a group, one whose only link is internal.
    /// </summary>
    private async Task<(FolderDto WithLink, FolderDto WithMember, FolderDto Bare, FolderDto WithGroup, FolderDto WithInternalLink)> CreateRoomsAsync()
    {
        await _filesClient.Authenticate(Owner);

        var withLink = await CreateCustomRoom("Page Share A");
        var withMember = await CreateCustomRoom("Page Share B");
        var bare = await CreateCustomRoom("Page Share C");
        var withGroup = await CreateCustomRoom("Page Share D");
        var withInternalLink = await CreateCustomRoom("Page Share E");

        await PrimaryLinkAsync(withLink.Id);

        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(withMember.Id, member, FileShare.Read);

        var groupMember = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto([groupMember.Id], groupMember.Id, $"Page Share Group {Guid.NewGuid():N}"),
            TestContext.Current.CancellationToken)).Response;
        await _roomsApi.SetRoomSecurityAsync(
            withGroup.Id,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = group.Id, Access = FileShare.Read }],
                Notify = false
            },
            cancellationToken: TestContext.Current.CancellationToken);

        var link = await PrimaryLinkAsync(withInternalLink.Id);
        await _roomsApi.SetRoomLinkAsync(
            withInternalLink.Id,
            new RoomLinkRequest(linkId: link.Id, access: FileShare.Read, linkType: LinkType.External, @internal: true),
            TestContext.Current.CancellationToken);

        return (withLink, withMember, bare, withGroup, withInternalLink);
    }

    [Fact]
    public async Task GetRoomsFolder_EachPageOfOne_CarriesTheShareFlagsOfItsOwnRoom()
    {
        var (withLink, withMember, bare, withGroup, withInternalLink) = await CreateRoomsAsync();

        var pages = new List<Flags>();
        for (var i = 0; i < 5; i++)
        {
            pages.Add((await PageAsync(1, i)).Should().ContainSingle().Subject);
        }

        pages.Should().Equal(
            new Flags(withLink.Id, Shared: true, SharedForUser: false, SharedExternal: true),
            new Flags(withMember.Id, Shared: false, SharedForUser: true, SharedExternal: false),
            new Flags(bare.Id, Shared: false, SharedForUser: false, SharedExternal: false),
            new Flags(withGroup.Id, Shared: false, SharedForUser: true, SharedExternal: false),
            new Flags(withInternalLink.Id, Shared: true, SharedForUser: false, SharedExternal: false));
    }

    [Fact]
    public async Task GetRoomsFolder_APage_CarriesTheShareFlagsAListingSortedByTagsGives()
    {
        await CreateRoomsAsync();

        // a sort by tags reads the marks and the share records of every room with the list
        var withTheList = await PageAsync(null, sortBy: "Tags");
        var firstPage = await PageAsync(3);
        var secondPage = await PageAsync(3, 3);

        withTheList.Should().HaveCount(5);
        firstPage.Concat(secondPage).Should().BeEquivalentTo(withTheList);
    }

    /// <summary>A member of a room sees the flags of the rooms of a page the way the owner does.</summary>
    [Fact]
    public async Task GetRoomsFolder_APageSeenByAMember_CarriesTheShareFlagsOfTheRoom()
    {
        await _filesClient.Authenticate(Owner);
        var withLink = await CreateCustomRoom("Page Share Member A");
        var plain = await CreateCustomRoom("Page Share Member B");
        await PrimaryLinkAsync(withLink.Id);
        var member = await InviteMember(EmployeeType.User);
        await InviteToRoom(withLink.Id, member, FileShare.Read);
        await InviteToRoom(plain.Id, member, FileShare.Read);

        await _filesClient.Authenticate(member);
        var seenByMember = await PageAsync(2);

        seenByMember.Should().Equal(
            new Flags(withLink.Id, Shared: true, SharedForUser: true, SharedExternal: true),
            new Flags(plain.Id, Shared: false, SharedForUser: true, SharedExternal: false));
    }
}
