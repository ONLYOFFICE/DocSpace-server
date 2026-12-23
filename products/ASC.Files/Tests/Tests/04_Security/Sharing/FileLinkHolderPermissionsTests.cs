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
/// A member admitted to a file by a Read link holds no right to manage who has access to it: both management routes
/// (<c>PUT /files/file/{id}/share</c> and <c>PUT /files/file/{id}/links</c>) refuse the holder with 403 and leave the
/// file's rights and links exactly as they were. The owner's identical payload is the control.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "Sharing")]
public class FileLinkHolderPermissionsTests(AspireAppFixture fixture) : SharingTestBase(fixture)
{
    private async Task<(User Holder, FileShareDto Link, int FileId)> CreateFileWithReadLinkFollowedByHolder(string title)
    {
        await _filesClient.Authenticate(Owner);
        var file = await CreateFileInMy(title, Owner);
        var link = (await _filesApi.SetFileExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)).Response;

        var holder = await InviteContact(EmployeeType.User);
        await _filesClient.Authenticate(holder);
        await _sharingApi.GetExternalShareDataAsync(link.SharedLink.RequestToken, cancellationToken: TestContext.Current.CancellationToken);

        var read = await GetFile(file.Id);
        read.Access.Should().Be(FileShare.Read, "setup: the holder's own access is Read");

        await _filesClient.Authenticate(Owner);

        return (holder, link, file.Id);
    }

    /// <summary>The whole ACL as the owner sees it, as pairs of subject and level, sorted so that response order does not matter.</summary>
    private async Task<List<string>> Acl(int fileId)
    {
        var entries = (await _sharingApi.GetFileSecurityInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return [.. entries.Select(e => $"{e.SharedToUser?.Id ?? e.SharedToGroup?.Id ?? (Guid?)null}:{e.SharedLink?.Id}:{e.Access}").Order()];
    }

    [Fact]
    public async Task SetFileSecurityInfo_MemberAdmittedByAReadLink_CannotChangeWhoHasAccessToTheFile()
    {
        // Arrange
        var (holder, _, fileId) = await CreateFileWithReadLinkFollowedByHolder("Autotest Link Holder Share.docx");
        var bystander = await InviteContact(EmployeeType.User);
        var before = await Acl(fileId);
        var mentionedBefore = (await _sharingApi.GetSharedUsersAsync(fileId, TestContext.Current.CancellationToken)).Response.Select(e => e.Id).Order().ToList();
        mentionedBefore.Should().Contain(holder.Id.ToString(), "setup: the holder is listed");
        before.Should().NotContain(e => e.StartsWith(holder.Id.ToString()), "the holder came in through the link");
        before.Should().NotContain(e => e.StartsWith(bystander.Id.ToString()));

        // The same payload is sent by the holder (refused) and then by the owner (control), so the refusal cannot be put down to a bad request.
        var payload = new SecurityInfoSimpleRequestDto
        {
            Share = [new() { ShareTo = holder.Id, Access = FileShare.ReadWrite }, new() { ShareTo = bystander.Id, Access = FileShare.Read }],
            Notify = false
        };

        // Act - the holder tries to raise his own right and to admit another user.
        await _filesClient.Authenticate(holder);
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _sharingApi.SetFileSecurityInfoAsync(fileId, payload, TestContext.Current.CancellationToken));

        // Assert - state first: the whole ACL and the list of users are unchanged, and the holder still has exactly Read.
        exception.ErrorCode.Should().Be(403);
        (await GetFile(fileId)).Access.Should().Be(FileShare.Read, "the holder's own access is still exactly Read");

        await _filesClient.Authenticate(Owner);
        (await Acl(fileId)).Should().Equal(before);
        (await _sharingApi.GetSharedUsersAsync(fileId, TestContext.Current.CancellationToken)).Response.Select(e => e.Id).Order().Should().Equal(mentionedBefore);

        // Control: the owner's call with the identical payload is accepted and both entries appear.
        await _sharingApi.SetFileSecurityInfoAsync(fileId, payload, TestContext.Current.CancellationToken);
        var granted = await SharedUsersLevels(fileId);
        granted[bystander.Id].Should().Be(FileShare.Read);
        granted[holder.Id].Should().Be(FileShare.ReadWrite);
    }

    private async Task<Dictionary<Guid, FileShare?>> SharedUsersLevels(int fileId)
    {
        var entries = (await _sharingApi.GetFileSecurityInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return entries.Where(e => e.SharedToUser != null).ToDictionary(e => e.SharedToUser.Id, e => e.Access);
    }

    [Fact]
    public async Task SetFileExternalLink_MemberAdmittedByAReadLink_CannotChangeRevokeOrAddExternalLinksOfTheFile()
    {
        // Arrange
        var (holder, link, fileId) = await CreateFileWithReadLinkFollowedByHolder("Autotest Link Holder Links.docx");
        var linkId = link.SharedLink.Id;

        async Task<(List<string> Links, List<string> Acl)> State()
        {
            var links = (await _filesApi.GetFileLinksAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;

            return ([.. links.Select(e => $"{e.SharedLink?.Id}:{e.Access}:{e.SharedLink?.ExpirationDate?.UtcTime}").Order()], await Acl(fileId));
        }

        var before = await State();
        before.Links.Should().Contain(e => e.StartsWith($"{linkId}:{FileShare.Read}"), "setup: the Read link is listed");

        // A Read link for a document cannot be raised to ReadWrite (a 403 "level not allowed" would make a refusal ambiguous),
        // so the change is the expiry date.
        var raise = new FileLinkRequest(linkId: linkId, access: FileShare.Read, expirationDate: new ApiDateTime { UtcTime = DateTime.UtcNow.AddDays(30) });
        var revoke = new FileLinkRequest(linkId: linkId, access: FileShare.None);
        var another = new FileLinkRequest(access: FileShare.Read);

        // Act + Assert - the holder is refused each of the three
        await _filesClient.Authenticate(holder);

        foreach (var (what, request) in new[] { ("set an expiry date on the link", raise), ("revoke the link", revoke), ("create another link", another) })
        {
            var exception = await Assert.ThrowsAsync<ApiException>(
                async () => await _filesApi.SetFileExternalLinkAsync(fileId, request, TestContext.Current.CancellationToken));
            exception.ErrorCode.Should().Be(403, $"the holder tries to {what}");
        }

        await _filesClient.Authenticate(Owner);
        var after = await State();
        after.Links.Should().Equal(before.Links, "nothing changed after the refusals");
        after.Acl.Should().Equal(before.Acl, "nothing changed after the refusals");

        // Control: the owner's identical payload is accepted and takes effect.
        await _filesApi.SetFileExternalLinkAsync(fileId, raise, TestContext.Current.CancellationToken);
        var changed = await State();
        changed.Links.Should().NotEqual(before.Links);
        changed.Links.Single(e => e.StartsWith($"{linkId}:")).Should().NotEndWith(":", "the link now carries the expiry date");
    }
}
