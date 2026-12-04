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

namespace ASC.Files.Tests.Tests._08_Privacy.ExternalLinks;

/// <summary>
/// The entries of a request on a private room that the check pass used to let through before its role checks - the
/// owner's own entry and an entry whose id names a link of the room - are refused before the file keys of a member the
/// same request takes out are revoked.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomCheckPassTests(AspireAppFixture fixture) : PrivateLinkTestBase(fixture)
{
    private const string KeyRows = "SELECT COUNT(*) FROM files_file_keys WHERE user_id = @user;";

    private async Task<long> KeyRowsOf(Guid userId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = KeyRows;
        command.Parameters.AddWithValue("@user", userId.ToString());

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>A private room with an encrypted file and a member who holds its key.</summary>
    private async Task<(FolderDto Room, User Leaving)> RoomWithAKeyHolder()
    {
        var leaving = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "Encrypted.docx");
        await InviteToRoom(room.Id, leaving, FileShare.Read);
        (await WriteKeys(fileId, leaving.Id)).Should().BeEmpty();
        (await KeyRowsOf(leaving.Id)).Should().Be(1);

        return (room, leaving);
    }

    private async Task<ApiException> SetRoomSecurityRefused(int roomId, params RoomInvitation[] invitations)
    {
        await _filesClient.Authenticate(Owner);

        return await Assert.ThrowsAsync<ApiException>(() => _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest { Invitations = [.. invitations], Notify = false },
            cancellationToken: TestContext.Current.CancellationToken));
    }

    private async Task ShouldStillBeAMemberWithKeys(int roomId, User leaving)
    {
        (await KeyRowsOf(leaving.Id)).Should().Be(1, "a refused request revokes nobody's keys");
        (await _roomsApi.GetRoomSecurityInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response
            .Should().Contain(s => s.SharedToUser != null && s.SharedToUser.Id == leaving.Id);
    }

    [Fact]
    public async Task TheOwnersOwnEntryWithARoleTheRoomDoesNotOffer_RevokesNobodysKeys()
    {
        var (room, leaving) = await RoomWithAKeyHolder();

        // A custom room offers no ReadWrite to a user, so the write loop refuses the owner's entry.
        var exception = await SetRoomSecurityRefused(
            room.Id,
            new RoomInvitation { Id = Owner.Id, Access = FileShare.ReadWrite },
            new RoomInvitation { Id = leaving.Id, Access = FileShare.None });

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("The role is not available for this user type");
        await ShouldStillBeAMemberWithKeys(room.Id, leaving);
    }

    [Fact]
    public async Task AnEntryNamingALinkOfTheRoom_WithARoleNoLinkHas_RevokesNobodysKeys()
    {
        var (room, leaving) = await RoomWithAKeyHolder();
        using var stored = await PutRoomLink(room.Id, new LinkBody());
        ((int)stored.StatusCode).Should().Be(200);
        var linkId = Guid.Parse((await SharedLinkOf(stored)).GetProperty("id").GetString()!);

        // The write loop checks the entry by the link's kind, and no external link of a custom room manages it.
        var exception = await SetRoomSecurityRefused(
            room.Id,
            new RoomInvitation { Id = linkId, Access = FileShare.RoomManager },
            new RoomInvitation { Id = leaving.Id, Access = FileShare.None });

        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("The role is not available for this user type");
        await ShouldStillBeAMemberWithKeys(room.Id, leaving);
    }
}
