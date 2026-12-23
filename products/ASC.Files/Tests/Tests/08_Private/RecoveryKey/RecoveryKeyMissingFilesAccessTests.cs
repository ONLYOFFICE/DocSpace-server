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
namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// Who may ask <c>GET privacyroom/{roomId}/recoveryKey/missing</c>: who may add content to the private room, as for the
/// file key write. Raw HTTP: the SDK has no method for the route yet.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyMissingFilesAccessTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AContentCreator_Gets200()
    {
        var (roomId, fileIds, _, _) = await RoomWithKeyedFiles(1);

        (await Missing(roomId)).Should().BeEquivalentTo(new MissingPage(200, fileIds, false));
    }

    [Fact]
    public async Task AReadMember_Gets403()
    {
        var (roomId, _, _, _) = await RoomWithKeyedFiles(1);
        var reader = await KeyedMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, reader, FileShare.Read);

        await _filesClient.Authenticate(reader);
        (await Missing(roomId)).Status.Should().Be(403);
    }

    [Theory]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    public async Task SomebodyOutsideTheRoom_Gets403(EmployeeType employeeType)
    {
        var (roomId, _, _, _) = await RoomWithKeyedFiles(1);
        var outsider = await InviteMember(employeeType);

        await _filesClient.Authenticate(outsider);
        (await Missing(roomId)).Status.Should().Be(403);
    }

    [Fact]
    public async Task TheOwnerOnAnArchivedRoom_Gets403()
    {
        var (roomId, _, _, _) = await RoomWithKeyedFiles(1);
        await _filesClient.Authenticate(Owner);
        await ArchiveRoomAndWait(roomId);

        (await Missing(roomId)).Status.Should().Be(403);
    }

    [Fact]
    public async Task ARoomThatIsNotPrivate_AndAFolderInsideARoom_Get400()
    {
        var (roomId, _, _, _) = await RoomWithKeyedFiles(1);
        await _filesClient.Authenticate(Owner);
        var ordinary = await CreateCustomRoom("Autotest ordinary " + Guid.NewGuid().ToString("N")[..6]);
        var folder = await CreateSubfolder(roomId, "Nested");

        (await Missing(ordinary.Id)).Status.Should().Be(400);
        (await Missing(folder.Id)).Status.Should().Be(400);
    }

    [Fact]
    public async Task AnUnknownRoom_Gets404()
    {
        await _filesClient.Authenticate(Owner);

        (await Missing(int.MaxValue)).Status.Should().Be(404);
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        var (roomId, _, _, _) = await RoomWithKeyedFiles(1);
        await _filesClient.Authenticate(null);

        (await Missing(roomId)).Status.Should().Be(401);
    }
}
