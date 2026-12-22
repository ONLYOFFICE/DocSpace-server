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

namespace ASC.Files.Tests.Tests._03_Rooms.ThirdParty;

/// <summary>
/// POST /files/folder/{folderId} in a third-party room, with a title that carries a parent-directory sequence (F151). The title is
/// stripped of its slashes, but the WebDAV path used to be built from the unsanitized title, so the folder was created beside its
/// parent instead of inside it. The answer must name the parent, the parent must list the folder, and the room root must not hold a
/// copy. A Content creator's <c>../</c> in a room that is a new subfolder of the account must not leave the room either.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Requires", "Nextcloud")]
[Collection("Nextcloud")]
public class ThirdPartyFolderTraversalTests(
    AspireAppFixture fixture)
    : ThirdPartyTestBase(fixture)
{
    // Red on release/v4.1.0 (run of 2026-12-21): the folder lands beside its parent for all three prefixes.
    [Theory]
    [Trait("Category", "Bug")]
    [InlineData("../")]
    [InlineData("..\\")]
    [InlineData("a/../../")]
    public async Task CreateFolder_TitleStartingWithAParentSequence_CreatesTheFolderInsideTheParentNotBesideIt(string prefix)
    {
        // Arrange
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var stamp = Guid.NewGuid().ToString("N")[..6];
        var (_, _, roomId) = await CreateNextcloudRoom(UniqueTitle($"Autotest Traversal {stamp}"), createAsNewFolder: true);
        var parent = await CreateThirdPartyFolder(roomId, $"Autotest Parent {stamp}");

        // Act
        var created = (await _foldersApi.CreateFolderAsync(parent.Id, new CreateFolder($"{prefix}Autotest Escaped {stamp}"), TestContext.Current.CancellationToken)).Response;
        DeleteAfterTest(created.Id);

        // Assert
        var sanitized = $"Autotest Escaped {stamp}";
        var inParent = (await ListFolders(parent.Id)).Where(f => f.Title == sanitized).ToList();
        var inRoot = (await ListFolders(roomId)).Where(f => f.Title == sanitized).ToList();

        // Whatever landed in the wrong place is removed too.
        foreach (var folder in inParent.Concat(inRoot))
        {
            DeleteAfterTest(folder.Id);
        }

        inRoot.Should().BeEmpty("nothing appears beside the parent");
        inParent.Should().ContainSingle("the parent lists the new folder");
        created.ParentId.Should().Be(parent.Id, "the answer names the parent");
    }

    /// <summary>
    /// The room is a new subfolder of the account (<c>createAsNewFolder</c>), so a <c>../</c> in a title leaves the room for the
    /// account root. A Content creator can make folders in the room root; the folder must stay in the room. Whatever landed outside
    /// is removed straight over WebDAV (the API refuses to delete it) and the removal is verified, because the Nextcloud account is
    /// shared.
    /// </summary>
    [Fact]
    [Trait("Bug", "86279")]
    public async Task CreateFolder_ContentCreatorsParentSequenceInACreateAsNewFolderRoom_StaysInsideTheRoom()
    {
        // Arrange
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var stamp = Guid.NewGuid().ToString("N")[..6];
        var roomTitle = $"Autotest Escape Room {stamp}";
        var folderName = $"Autotest Escaped {stamp}";
        var dav = CreateNextcloudClient(NextcloudLogin, NextcloudPassword);
        var davBase = NextcloudUrl.EndsWith('/') ? NextcloudUrl : $"{NextcloudUrl}/";
        var outside = $"{davBase}{Uri.EscapeDataString(folderName)}";
        var roomUrl = $"{davBase}{Uri.EscapeDataString(roomTitle)}";
        var inside = $"{roomUrl}/{Uri.EscapeDataString(folderName)}";

        async Task<int> Probe(string url)
        {
            using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), url);
            request.Headers.Add("Depth", "0");
            using var response = await dav.SendAsync(request, TestContext.Current.CancellationToken);

            return (int)response.StatusCode;
        }

        async Task RemoveIfThere(string url)
        {
            if (await Probe(url) == 207)
            {
                using var response = await dav.DeleteAsync(url, TestContext.Current.CancellationToken);
            }
        }

        try
        {
            var (_, folderId, roomId) = await CreateNextcloudRoom(roomTitle, createAsNewFolder: true);
            roomId.Should().NotBe(folderId, "setup: the room is not the account root");
            string? created = null;

            var creator = await InviteContact(EmployeeType.User);
            await _roomsApi.SetRoomSecurityAsync(
                roomId,
                new RoomInvitationRequest { Invitations = [new() { Id = creator.Id, Access = FileShare.ContentCreator }], Notify = false },
                TestContext.Current.CancellationToken);

            // Control: an ordinary title makes a folder inside the room, as a Content creator is allowed to.
            await _filesClient.Authenticate(creator);
            await _foldersApi.CreateFolderAsync(roomId, new CreateFolder($"Autotest Control {stamp}"), TestContext.Current.CancellationToken);
            (await Probe($"{roomUrl}/{Uri.EscapeDataString($"Autotest Control {stamp}")}")).Should().Be(207, "control: that folder is in the room on the Nextcloud side");

            // Act
            var failure = await Record.ExceptionAsync(
                async () =>
                {
                    var made = (await _foldersApi.CreateFolderAsync(roomId, new CreateFolder($"../{folderName}"), TestContext.Current.CancellationToken)).Response;
                    DeleteAfterTest(made.Id);
                    created = made.Id;
                });

            // Where the folder went, observed first.
            var outsideStatus = await Probe(outside);
            var insideStatus = await Probe(inside);
            var readFailure = created is null
                ? null
                : await Record.ExceptionAsync(async () => await _foldersApi.GetFolderByFolderIdAsync(created, cancellationToken: TestContext.Current.CancellationToken));

            await _filesClient.Authenticate(Owner);
            var ownerDelete = created is null
                ? null
                : await Record.ExceptionAsync(async () => await _foldersApi.DeleteFolderAsync(created, new DeleteFolderRequest(false, true), TestContext.Current.CancellationToken));

            // Assert
            outsideStatus.Should().Be(404, "nothing appears outside the room");
            ownerDelete.Should().BeNull("the owner can remove it through the API");
            insideStatus.Should().Be(207, "the folder is inside the room");
            readFailure.Should().BeNull("the creator can read the folder they made");
            failure.Should().BeNull("the request itself");
        }
        finally
        {
            await RemoveIfThere(outside);
            await RemoveIfThere(inside);
            await RemoveIfThere(roomUrl);
            var left = new[] { await Probe(outside), await Probe(inside), await Probe(roomUrl) };
            left.Should().Equal(404, 404, 404);
        }
    }

    /// <summary>Every page of a third-party folder: a Nextcloud account root holds many folders.</summary>
    private async Task<List<ThirdPartyFolderDto>> ListFolders(string folderId)
    {
        const int page = 100;
        var found = new List<ThirdPartyFolderDto>();

        for (var startIndex = 0; ; startIndex += page)
        {
            var content = (await _foldersApi.GetFolderByFolderIdAsync(
                folderId, count: page, startIndex: startIndex, cancellationToken: TestContext.Current.CancellationToken)).Response;
            var folders = content.Folders.OfType<ThirdPartyFolderDto>().ToList();
            found.AddRange(folders);

            if (folders.Count == 0 || startIndex + page >= content.Total)
            {
                return found;
            }
        }
    }
}
