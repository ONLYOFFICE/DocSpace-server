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

namespace ASC.Files.Tests.Tests._04_Security.PermissionCache;

/// <summary>
/// Permission cache consistency for files (SEC-007a/b/c/f): the rights of one file never leak to its neighbour, a right that is
/// taken away, lowered or given back is seen at once by that user and by nobody else, a revoked link closes the file for its holder
/// and leaves the holder of another file's link alone, and membership of one room opens that room's files and no other room's.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PermissionCache")]
public class PermissionCacheFileTests(AspireAppFixture fixture) : PermissionCacheTestBase(fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadAccessToOneFile_DoesNotOpenItsNeighbourInTheSameFolder(bool neighbourFirst)
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var markerA = $"<p>cache A {stamp}</p>";
        var markerB = $"<p>cache B {stamp}</p>";
        var (user, admin) = await EnrolActors();
        var fileA = await HtmlInMyDocuments($"Autotest Cache A {stamp}", markerA);
        var fileB = await HtmlInMyDocuments($"Autotest Cache B {stamp}", markerB);

        if (neighbourFirst)
        {
            await ExpectDenied(user, fileB, "before the grant");
        }

        await ExpectDenied(user, fileA, "before the grant");
        await ExpectDenied(admin, fileA, "before the grant");

        // Act
        await Grant(fileA, (user, FileShare.Read));

        // Assert
        await ExpectReads(user, fileA, markerA, "after the grant");
        await ExpectDenied(user, fileB, "after the grant");
        await ExpectDenied(admin, fileA, "after the grant");
        await ExpectDenied(admin, fileB, "after the grant");

        var onA = await SharedWith(fileA);
        onA[user.User.Id].Should().Be(FileShare.Read);
        onA.Should().NotContainKey(admin.User.Id);
        var onB = await SharedWith(fileB);
        onB.Should().NotContainKey(user.User.Id);
        onB.Should().NotContainKey(admin.User.Id);
    }

    [Fact]
    public async Task SetFileSecurityInfo_RightLoweredTakenAwayOrGivenBack_IsSeenAtOnceByThatUserAndByNobodyElse()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var markerA = $"levels A {stamp}";
        var markerB = $"levels B {stamp}";
        var (user, admin) = await EnrolActors();
        var fileA = await TextInMyDocuments($"Autotest Levels A {stamp}", markerA);
        var fileB = await TextInMyDocuments($"Autotest Levels B {stamp}", markerB);

        // The User gets ReadWrite and the RoomAdmin gets Read on A, in one call.
        await Grant(fileA, (user, FileShare.ReadWrite), (admin, FileShare.Read));
        await ExpectReads(user, fileA, markerA, "granted");
        await ExpectReads(admin, fileA, markerA, "granted");
        var onA = await SharedWith(fileA);
        onA[user.User.Id].Should().Be(FileShare.ReadWrite);
        onA[admin.User.Id].Should().Be(FileShare.Read);
        (await EditSessionStatus(user, fileA)).Should().Be(200, "ReadWrite: an edit session can be created");
        (await EditSessionStatus(admin, fileA)).Should().Be(403, "Read: an edit session is refused");

        // Lowering the User to Read changes that level only.
        await Grant(fileA, (user, FileShare.Read));
        onA = await SharedWith(fileA);
        onA[user.User.Id].Should().Be(FileShare.Read);
        onA[admin.User.Id].Should().Be(FileShare.Read, "the RoomAdmin's level is untouched");
        await ExpectReads(user, fileA, markerA, "after lowering");
        await ExpectReads(admin, fileA, markerA, "after lowering");
        (await EditSessionStatus(user, fileA)).Should().Be(403, "lowered to Read: an edit session is refused");

        // Taking the User's access away closes A for the User at once and not for the RoomAdmin.
        await Grant(fileA, (user, FileShare.None));
        await ExpectDenied(user, fileA, "after the revoke");
        (await EditSessionStatus(user, fileA)).Should().Be(403, "revoked: an edit session is refused");
        await ExpectReads(admin, fileA, markerA, "after the User's revoke");
        (await SharedWith(fileA)).Should().NotContainKey(user.User.Id);

        // Giving ReadWrite back opens A for reading and for an edit session again.
        await Grant(fileA, (user, FileShare.ReadWrite));
        await ExpectReads(user, fileA, markerA, "after the grant is repeated");
        (await EditSessionStatus(user, fileA)).Should().Be(200, "restored ReadWrite: an edit session can be created");
        await ExpectReads(admin, fileA, markerA, "after the User's grant is repeated");
        (await EditSessionStatus(admin, fileA)).Should().Be(403, "the RoomAdmin (Read): an edit session is still refused");

        // Taking the RoomAdmin's access away leaves the User with it.
        await Grant(fileA, (admin, FileShare.None));
        await ExpectDenied(admin, fileA, "after the RoomAdmin's revoke");
        await ExpectReads(user, fileA, markerA, "after the RoomAdmin's revoke");

        // Through all of it the neighbour file B was never opened to anyone.
        await ExpectDenied(user, fileB, "at the end");
        await ExpectDenied(admin, fileB, "at the end");
        var onB = await SharedWith(fileB);
        onB.Should().NotContainKey(user.User.Id);
        onB.Should().NotContainKey(admin.User.Id);
    }

    [Fact]
    public async Task SetFileExternalLink_RevokedLink_ClosesItsFileForItsHolderAndLeavesTheHolderOfAnotherFilesLinkAlone()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var markerA = $"<p>link A {stamp}</p>";
        var markerB = $"<p>link B {stamp}</p>";
        var (holderA, holderB) = await EnrolActors();
        var fileA = await HtmlInMyDocuments($"Autotest Link A {stamp}", markerA);
        var fileB = await HtmlInMyDocuments($"Autotest Link B {stamp}", markerB);

        var linkA = (await _filesApi.SetFileExternalLinkAsync(fileA, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink;
        var linkB = (await _filesApi.SetFileExternalLinkAsync(fileB, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)).Response.SharedLink;

        await holderA.Sharing.GetExternalShareDataAsync(linkA.RequestToken, cancellationToken: TestContext.Current.CancellationToken);
        await holderB.Sharing.GetExternalShareDataAsync(linkB.RequestToken, cancellationToken: TestContext.Current.CancellationToken);

        // Controls: each holder reads his file and gets its own bytes, and a link opens its own file and no other.
        await ExpectReads(holderA, fileA, markerA, "link A");
        await ExpectReads(holderB, fileB, markerB, "link B");
        await ExpectDenied(holderA, fileB, "link A holder on B");
        await ExpectDenied(holderB, fileA, "link B holder on A");

        // Act - the owner revokes the link of file A.
        await _filesApi.SetFileExternalLinkAsync(fileA, new FileLinkRequest(linkId: linkA.Id, access: FileShare.None), TestContext.Current.CancellationToken);

        // Assert - its holder is locked out at once, the other holder is not.
        await ExpectDenied(holderA, fileA, "after the revoke");
        await ExpectReads(holderB, fileB, markerB, "after the other link's revoke");
        await ExpectDenied(holderB, fileA, "after the revoke");

        var usersOfA = (await _sharingApi.GetSharedUsersAsync(fileA, TestContext.Current.CancellationToken)).Response.Select(e => e.Id);
        var usersOfB = (await _sharingApi.GetSharedUsersAsync(fileB, TestContext.Current.CancellationToken)).Response.Select(e => e.Id);
        usersOfA.Should().NotContain(holderA.User.Id.ToString(), "link users of A");
        usersOfB.Should().Contain(holderB.User.Id.ToString(), "link users of B");
    }

    [Fact]
    public async Task SetRoomSecurity_MembershipOfOneRoom_OpensThatRoomsFilesAndNoOtherRoomsAsMembersComeAndGo()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var markerA = $"<p>room A {stamp}</p>";
        var markerB = $"<p>room B {stamp}</p>";
        var (user, admin) = await EnrolActors();
        var roomA = await CreateEditingRoom($"Autotest Cache Room A {stamp}");
        var roomB = await CreateEditingRoom($"Autotest Cache Room B {stamp}");
        var fileA = await HtmlInFolder(roomA, $"Autotest Room File A {stamp}", markerA);
        var fileB = await HtmlInFolder(roomB, $"Autotest Room File B {stamp}", markerB);

        // Before any invitation the files of both rooms are closed to both users.
        await ExpectDenied(user, fileA, "before the invitation");
        await ExpectDenied(user, fileB, "before the invitation");

        // A member of room A reads A's file and not B's.
        await SetMember(roomA, user, FileShare.Editing);
        await ExpectReads(user, fileA, markerA, "member of A");
        await ExpectDenied(user, fileB, "member of A");

        // The other user, a member of neither room, gets neither file.
        await ExpectDenied(admin, fileA, "non-member");
        await ExpectDenied(admin, fileB, "non-member");

        // Removed from A, the User loses A's file at once and still has no access to B's.
        await SetMember(roomA, user, FileShare.None);
        await ExpectDenied(user, fileA, "removed from A");
        await ExpectDenied(user, fileB, "removed from A");

        // Added to B, the User reads B's file and A's stays closed.
        await SetMember(roomB, user, FileShare.Editing);
        await ExpectReads(user, fileB, markerB, "member of B");
        await ExpectDenied(user, fileA, "member of B");

        // The owner sees the User in room B only, and the RoomAdmin in neither.
        var inA = await RoomMembers(roomA);
        var inB = await RoomMembers(roomB);
        inA.Should().NotContain(user.User.Id);
        inB.Should().Contain(user.User.Id);
        inA.Should().NotContain(admin.User.Id);
        inB.Should().NotContain(admin.User.Id);
        await ExpectDenied(admin, fileA, "at the end");
        await ExpectDenied(admin, fileB, "at the end");
    }
}
