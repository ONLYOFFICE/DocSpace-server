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

namespace ASC.Files.Tests.Tests._04_Security.Sharing;

/// <summary>
/// <c>GET /files/file/{fileId}/sharedusers</c> for a user an external link admitted: that user is listed while the link
/// lives and dropped when it is revoked or has expired.
/// </summary>
/// <remarks>
/// The users an external link admitted are appended to the answer of <c>FileSecurity.WhoCanAsync</c> from their
/// RecentByLink tags, unfiltered. Revoking a link deletes those tags with the link record; expiry deletes nothing.
/// </remarks>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class SharedUsersViaLinkTests(
    AspireAppFixture fixture)
    : SharingTestBase(fixture)
{
    [Fact]
    public async Task GetSharedUsers_UserAdmittedByALink_IsDroppedWhenTheLinkIsRevoked()
    {
        var (file, member, link) = await FileOpenedByLink(null);

        await _filesClient.Authenticate(Owner);
        await _filesApi.SetFileExternalLinkAsync(
            file.Id, new FileLinkRequest(linkId: link.Id, access: FileShare.None), TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(member);
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        (await SharedUserIds(file.Id)).Should().NotContain(member.Id.ToString());
    }

    /// <remarks>
    /// BUG 85375: the member is locked out of the file once the link expires, but the tag the member was recorded with
    /// survives and the listing (and the socket events addressed from it) still names them.
    /// </remarks>
    [Fact]
    [Trait("Bug", "85375")]
    public async Task GetSharedUsers_UserAdmittedByALink_IsDroppedWhenTheLinkExpires()
    {
        var (file, member, link) = await FileOpenedByLink(new ApiDateTime { UtcTime = DateTime.UtcNow.AddSeconds(20) });

        // the link is watched, not the clock: a past date is ignored by the setter and the portal reads the one it got
        // in its own time zone
        await _filesClient.Authenticate(member);
        var status = await PollLinkStatus(link.RequestToken, ExternalShareStatus.Expired);
        status.Should().Be(ExternalShareStatus.Expired, "setup: the link has to expire");

        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(403);
        (await SharedUserIds(file.Id)).Should().NotContain(member.Id.ToString());
    }

    private async Task<(FileDto File, User Member, FileShareLink Link)> FileOpenedByLink(ApiDateTime? expirationDate)
    {
        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy("Autotest Link Shared Users.docx", Owner);

        var link = (await _filesApi.SetFileExternalLinkAsync(
            file.Id, new FileLinkRequest(access: FileShare.Read, expirationDate: expirationDate!), TestContext.Current.CancellationToken)).Response.SharedLink;

        var member = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(member);

        var data = (await _sharingApi.GetExternalShareDataAsync(link.RequestToken, cancellationToken: TestContext.Current.CancellationToken)).Response;
        data.Status.Should().Be(ExternalShareStatus.Ok, "setup: the member follows a live link");

        (await SharedUserIds(file.Id)).Should().Contain(member.Id.ToString(), "setup: following the link puts the member into the listing");

        return (file, member, link);
    }

    /// <summary>The listing as the owner reads it; the shared client stays authenticated as the owner afterwards.</summary>
    private async Task<List<string>> SharedUserIds(int fileId)
    {
        await _filesClient.Authenticate(Owner);

        var users = (await _sharingApi.GetSharedUsersAsync(fileId, TestContext.Current.CancellationToken)).Response;

        return [.. users.Select(u => u.Id)];
    }

    private async Task<ExternalShareStatus?> PollLinkStatus(string requestToken, ExternalShareStatus expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(90);

        while (true)
        {
            var status = (await _sharingApi.GetExternalShareDataAsync(requestToken, cancellationToken: TestContext.Current.CancellationToken)).Response.Status;

            if (status == expected || DateTime.UtcNow >= deadline)
            {
                return status;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }
}
