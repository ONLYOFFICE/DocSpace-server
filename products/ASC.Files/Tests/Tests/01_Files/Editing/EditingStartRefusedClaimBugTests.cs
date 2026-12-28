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

namespace ASC.Files.Tests.Tests._01_Files.Editing;

/// <summary>
/// <c>POST /files/file/{fileId}/startedit</c>: the refusal of a second exclusive claim must leave the first
/// session as it is.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "Files")]
public class EditingStartRefusedClaimBugTests(AspireAppFixture fixture) : EditingTestBase(fixture)
{
    /// <summary>
    /// The owner holds the exclusive session; a member with Editing access asks for one too and is refused
    /// with 403. The refused claim must not drop the owner's session, and a repeat is refused again.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86071")]
    public async Task StartEditFile_RefusedEditingAloneClaimOfAnotherUser_KeepsTheOwnersSession()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var (room, file) = await CreateRoomWithFile("Autotest Start Edit Refused Room", "Autotest Start Edit Refused File");

        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Editing);

        var ownerResult = (await _filesApi.StartEditFileAsync(file.Id, new StartEditRequest(editingAlone: true), TestContext.Current.CancellationToken)).Response;
        ownerResult.Should().NotBeNullOrEmpty("setup: the owner holds the exclusive session");

        await _filesClient.Authenticate(member);

        // Act
        var refused = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.StartEditFileAsync(file.Id, new StartEditRequest(editingAlone: true), TestContext.Current.CancellationToken));

        // Assert
        refused.ErrorCode.Should().Be(403);

        await _filesClient.Authenticate(Owner);
        (await GetFile(file.Id)).FileStatus!.Value.HasFlag(FileStatus.IsEditing).Should().BeTrue("the refused claim leaves the owner's session");

        await _filesClient.Authenticate(member);
        var retry = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.StartEditFileAsync(file.Id, new StartEditRequest(editingAlone: true), TestContext.Current.CancellationToken));
        retry.ErrorCode.Should().Be(403, "the owner's session is still there, so the claim is refused again");
    }
}
