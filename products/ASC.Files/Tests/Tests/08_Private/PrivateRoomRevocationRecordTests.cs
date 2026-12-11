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

namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// The revocation record of a private room follows the file keys that were deleted: a member who leaves with file keys
/// gets one, a member who leaves holding none gets none. The member without keys leaves first, and the record of the
/// later removal is awaited before that absence is read, so a record still on its way would be seen.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomRevocationRecordTests(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    private const int RoomFileKeysRevoked = 5165;

    private async Task RemoveFromRoom(int roomId, Guid userId)
    {
        await _filesClient.Authenticate(Owner);
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = userId, Access = FileShare.None }], Notify = false },
            cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AMemberWhoLeavesWithKeys_GetsOneRecord_AndOneWithoutKeysNone()
    {
        var withKeys = await InviteWithKeys(EmployeeType.User);
        var withoutKeys = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        var fileId = await UploadEncryptedFile(room.Id, "Encrypted.docx");
        await InviteToRoom(room.Id, withKeys, FileShare.Read);
        await InviteToRoom(room.Id, withoutKeys, FileShare.Read);
        (await WriteKeys(fileId, withKeys.Id)).Should().BeEmpty();

        await RemoveFromRoom(room.Id, withoutKeys.Id);
        await RemoveFromRoom(room.Id, withKeys.Id);

        (await PollUntil(() => AuditRecords(RoomFileKeysRevoked, withKeys.Id), count => count > 0)).Should().Be(1);
        (await AuditRecords(RoomFileKeysRevoked, withoutKeys.Id)).Should().Be(0, "nothing was revoked from a member who held no key");
    }

    [Fact]
    public async Task TwoMembersWhoLeaveInOneRequest_TheRecordNamesOnlyTheOneWithKeys()
    {
        var withKeys = await InviteWithKeys(EmployeeType.User);
        var withoutKeys = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        var fileId = await UploadEncryptedFile(room.Id, "Encrypted.docx");
        await InviteToRoom(room.Id, withKeys, FileShare.Read);
        await InviteToRoom(room.Id, withoutKeys, FileShare.Read);
        (await WriteKeys(fileId, withKeys.Id)).Should().BeEmpty();

        await _filesClient.Authenticate(Owner);
        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest
            {
                Invitations =
                [
                    new RoomInvitation { Id = withoutKeys.Id, Access = FileShare.None },
                    new RoomInvitation { Id = withKeys.Id, Access = FileShare.None }
                ],
                Notify = false
            },
            cancellationToken: TestContext.Current.CancellationToken);

        (await PollUntil(() => AuditRecords(RoomFileKeysRevoked, withKeys.Id), count => count > 0)).Should().Be(1);
        (await AuditRecords(RoomFileKeysRevoked, withoutKeys.Id)).Should().Be(0, "the record names only who held a key");
    }
}
