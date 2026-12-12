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
// design elements, icons, logos, and text, are the property of
// Ascensio System SIA and are protected by copyright and trademark laws.
// These elements may not be used in derivative works or modified in any way
// without prior written permission from Ascensio System SIA.
//
// Pursuant to Section 7 § 3(b) of the License you must retain the original
// Product logo when distributing the program. Pursuant to Section 7 § 3(e) we
// decline to grant you any rights under trademark law for use of our trademarks.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Files.Tests.Tests._04_Security;

/// <summary>
/// <c>GET /files/share/{key}</c> and <c>POST /files/share/{key}/password</c> of a password-protected link: the password
/// guards the link, not the room, and a refused password travels in the body of a 200. The attempt limit lives in
/// <see cref="ExternalSharePasswordLimitTests"/>.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class ExternalSharePasswordTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string Password = "SecretPasswordAutotest";

    [Fact]
    public async Task GetExternalShareData_RoomMember_ResolvesAPasswordProtectedLinkWithoutThePassword()
    {
        var (room, key) = await PasswordProtectedRoom("Autotest Share Password Member Room");
        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Read);

        // the password guards the link, not the room: somebody who may already read the room is never asked for it
        await _filesClient.Authenticate(member);
        var data = (await _sharingApi.GetExternalShareDataAsync(key, cancellationToken: TestContext.Current.CancellationToken)).Response;

        data.Status.Should().Be(ExternalShareStatus.Ok);
        data.Title.Should().Be(room.Title);
    }

    [Fact]
    public async Task GetExternalShareData_SignedInNonMember_StillHasToSupplyThePassword()
    {
        var (_, key) = await PasswordProtectedRoom("Autotest Share Password Non Member Room");
        var stranger = await InviteContact(EmployeeType.User);

        // being signed in is not what opens the link: reading the room is
        await _filesClient.Authenticate(stranger);
        var data = (await _sharingApi.GetExternalShareDataAsync(key, cancellationToken: TestContext.Current.CancellationToken)).Response;

        data.Status.Should().Be(ExternalShareStatus.RequiredPassword);
    }

    [Fact]
    public async Task ApplyExternalSharePassword_RightPassword_UnlocksTheLinkAndResolvesTheRoom()
    {
        var (room, key) = await PasswordProtectedRoom("Autotest Share Password Unlock Room");
        await _filesClient.Authenticate(null);

        var locked = (await _sharingApi.GetExternalShareDataAsync(key, cancellationToken: TestContext.Current.CancellationToken)).Response;
        locked.Status.Should().Be(ExternalShareStatus.RequiredPassword);

        var data = (await _sharingApi.ApplyExternalSharePasswordAsync(key, new ExternalShareRequestParam { Password = Password }, TestContext.Current.CancellationToken)).Response;

        data.Status.Should().Be(ExternalShareStatus.Ok);
        data.Id.Should().Be(room.Id.ToString());
        data.Title.Should().Be(room.Title);
        data.IsRoom.Should().BeTrue();
    }

    [Fact]
    public async Task ApplyExternalSharePassword_WrongPassword_IsRefusedInTheBodyAndTheLinkStaysLocked()
    {
        var (_, key) = await PasswordProtectedRoom("Autotest Share Wrong Password Room");
        await _filesClient.Authenticate(null);

        var answer = await _sharingApi.ApplyExternalSharePasswordWithHttpInfoAsync(
            key, new ExternalShareRequestParam { Password = Password + "x" }, TestContext.Current.CancellationToken);

        // a caller that reads only the HTTP code would take this for an unlock
        answer.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.Data.Response.Status.Should().Be(ExternalShareStatus.InvalidPassword);

        var after = (await _sharingApi.GetExternalShareDataAsync(key, cancellationToken: TestContext.Current.CancellationToken)).Response;
        after.Status.Should().Be(ExternalShareStatus.RequiredPassword);
    }

    [Fact]
    public async Task ApplyExternalSharePassword_EmptyPassword_LeavesTheLinkLocked()
    {
        var (_, key) = await PasswordProtectedRoom("Autotest Share Empty Password Room");
        await _filesClient.Authenticate(null);

        var data = (await _sharingApi.ApplyExternalSharePasswordAsync(key, new ExternalShareRequestParam { Password = "" }, TestContext.Current.CancellationToken)).Response;

        // an empty password is answered like no password at all, not like a wrong one
        data.Status.Should().Be(ExternalShareStatus.RequiredPassword);
    }

    private async Task<(FolderDto Room, string Key)> PasswordProtectedRoom(string title)
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom(title);
        var primary = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink;
        var link = (await _roomsApi.SetRoomLinkAsync(
            room.Id,
            new RoomLinkRequest(primary.Id, FileShare.Read, linkType: LinkType.External, password: Password),
            TestContext.Current.CancellationToken)).Response.SharedLink;

        return (room, link.RequestToken);
    }
}
