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
/// What an issued download address does after it has been issued, and the other addresses a private file carries. Who may
/// be ISSUED an address is in <see cref="PrivateRoomDownloadIsolationTests"/>. The SDK says an address is built with a token
/// that can expire but gives no lifetime and no revocation rule, so what an old address does for a holder who presents NO
/// credentials after a membership change is not asserted here; the assertions are the parts that hold either way: a
/// refusal carries no bytes, a removed member's own credentials never open the file, and a new address is never issued
/// to them.
/// </summary>
[Trait("Category", "Download")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomPresignedAddressTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    private async Task<(int RoomId, Uploaded File)> RoomWithFile(string marker)
    {
        var roomId = await OwnerRoom();

        return (roomId, await UploadBytes(roomId, MarkedBytes(marker)));
    }

    private static string WithoutSignature(string url)
    {
        var builder = new UriBuilder(url);
        var query = HttpUtility.ParseQueryString(builder.Query);
        query.Remove("stream_auth");
        builder.Query = query.ToString();

        return builder.Uri.ToString();
    }

    private async Task<Fetched> FetchAs(User? who, string url)
    {
        await _filesClient.Authenticate(who);

        return await Fetch(url);
    }

    [Fact]
    public async Task BothPresignedMethods_ServeAMemberTheFile_TheSecondAddsADocumentServiceToken()
    {
        var (roomId, file) = await RoomWithFile("P3-FILEURI");
        var member = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        (await AccessOf(roomId, member)).Should().Be(FileShare.Read);

        await _filesClient.Authenticate(member);
        var plain = (await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;
        var signed = (await _filesApi.GetPresignedFileUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;

        signed.Filetype.Should().Be(".docx");
        signed.Token.Should().NotBeNullOrEmpty();
        // Both address the same file and version, and both serve its bytes.
        var a = HttpUtility.ParseQueryString(new Uri(plain).Query);
        var b = HttpUtility.ParseQueryString(new Uri(signed.Url).Query);
        b["fileid"].Should().Be(a["fileid"]);
        b["version"].Should().Be(a["version"]);

        foreach (var (name, url) in new[] { ("getPresignedUri", plain), ("getPresignedFileUri", signed.Url) })
        {
            var got = await Fetch(url);
            got.Status.Should().Be(200, name);
            got.Bytes.Should().Equal(file.Bytes, $"{name}: bytes");
        }
    }

    [Fact]
    public async Task AnAddress_OpensForItsHoldersSession_AndNeverForAnotherUserOrWithoutItsSignature()
    {
        var (roomId, file) = await RoomWithFile("P3-BEARER");
        var member = await KeyedMember(EmployeeType.User);
        var stranger = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await _filesClient.Authenticate(member);
        var url = (await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;
        url.Should().Contain("stream_auth=");
        var unsigned = WithoutSignature(url);

        // The holder's own session opens it: the control for every refusal below.
        var own = await FetchAs(member, url);
        own.Status.Should().Be(200);
        own.Bytes.Should().Equal(file.Bytes);
        // Without its signature it opens only for someone who may read the file.
        var bare = await FetchAs(null, unsigned);
        bare.Status.Should().Be(403);
        ContainsMarker(bare.Bytes, "P3-BEARER").Should().BeFalse();
        (await FetchAs(member, unsigned)).Status.Should().Be(200);
        // Another signed-in user is refused, signature or not.
        var other = await FetchAs(stranger, url);
        other.Status.Should().Be(403);
        ContainsMarker(other.Bytes, "P3-BEARER").Should().BeFalse();
    }

    [Fact]
    public async Task AfterTheMemberIsRemoved_NoNewAddressIsIssued_AndTheOldOneNeverOpensForTheirOwnCredentials()
    {
        var (roomId, file) = await RoomWithFile("P3-REMOVED");
        var member = await KeyedMember(EmployeeType.User);
        var stranger = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await _filesClient.Authenticate(member);
        var old = (await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;
        var oldSigned = (await _filesApi.GetPresignedFileUriAsync(file.Id, TestContext.Current.CancellationToken)).Response.Url;
        (await Fetch(old)).Status.Should().Be(200, "control: before removal");

        await _filesClient.Authenticate(Owner);
        await InviteToRoom(roomId, member, FileShare.None);
        (await MemberOfRoomAsync(roomId, member.Id)).Should().BeNull();

        // A new address: refused, for both methods.
        await _filesClient.Authenticate(member);
        (await StatusOf(() => _filesApi.GetPresignedUriWithHttpInfoAsync(file.Id, TestContext.Current.CancellationToken))).Should().Be(403);
        (await StatusOf(() => _filesApi.GetPresignedFileUriWithHttpInfoAsync(file.Id, TestContext.Current.CancellationToken))).Should().Be(403);

        // The old one with the removed member's own session or another user's.
        foreach (var (who, user) in new[] { ("the removed member", member), ("another user", stranger) })
        {
            foreach (var (name, url) in new[] { ("address", old), ("document-service address", oldSigned) })
            {
                var got = await FetchAs(user, url);
                got.Status.Should().Be(403, $"{name} used by {who}");
                ContainsMarker(got.Bytes, "P3-REMOVED").Should().BeFalse($"{name} used by {who}: bytes");
            }
        }

        // The file itself is untouched and the owner still downloads it. What the old address does for a holder with
        // no credentials at all is deliberately not asserted.
        await ExpectDownloads(Owner, file, "owner");
    }

    [Fact]
    public async Task AfterTheFileIsDeleted_AnOldAddressServesNoBytes()
    {
        var (roomId, file) = await RoomWithFile("P3-DELFILE");
        var url = (await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;
        (await Fetch(url)).Bytes.Should().Equal(file.Bytes, "control");

        await _filesApi.DeleteFileAsync(file.Id, new DeleteFileRequest(immediately: true), cancellationToken: TestContext.Current.CancellationToken);
        (await WaitLongOperation())!.Should().OnlyContain(o => string.IsNullOrEmpty(o.Error));
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(404);

        var holder = await FetchAs(null, url);
        var asOwner = await FetchAs(Owner, url);

        holder.Status.Should().Be(403);
        ContainsMarker(holder.Bytes, "P3-DELFILE").Should().BeFalse();
        // The refusal status for the owner's own session is not fixed: a client refusal, no bytes.
        asOwner.Status.Should().BeInRange(400, 499);
        ContainsMarker(asOwner.Bytes, "P3-DELFILE").Should().BeFalse();
        (await StatusOf(() => _foldersApi.GetFolderByFolderIdWithHttpInfoAsync(roomId, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(200);
    }

    [Fact]
    public async Task AfterTheRoomIsDeleted_AnOldAddressServesNoBytes()
    {
        var (roomId, file) = await RoomWithFile("P3-DELROOM");
        var url = (await _filesApi.GetPresignedUriAsync(file.Id, TestContext.Current.CancellationToken)).Response;
        (await FetchAs(null, url)).Bytes.Should().Equal(file.Bytes, "control: the address works");

        await _filesClient.Authenticate(Owner);
        await ArchiveRoom(roomId);
        await _roomsApi.DeleteRoomAsync(roomId, new DeleteRoomRequest(false), TestContext.Current.CancellationToken);
        (await WaitLongOperation())!.Should().OnlyContain(o => string.IsNullOrEmpty(o.Error));
        (await StatusOf(() => _roomsApi.GetRoomInfoWithHttpInfoAsync(roomId, TestContext.Current.CancellationToken))).Should().Be(404);

        var holder = await FetchAs(null, url);

        holder.Status.Should().Be(403);
        ContainsMarker(holder.Bytes, "P3-DELROOM").Should().BeFalse();
    }

    [Fact]
    public async Task TheViewAddress_OpensForAMemberAndForNobodyElse_TheEditorAddressCarriesNothingOfTheFile()
    {
        var (roomId, file) = await RoomWithFile("P3-VIEW");
        var member = await KeyedMember(EmployeeType.User);
        var stranger = await KeyedMember(EmployeeType.User);
        await InviteToRoom(roomId, member, FileShare.Read);
        await _filesClient.Authenticate(member);
        var info = (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        info.ViewUrl.Should().NotBeNullOrEmpty();
        info.WebUrl.Should().NotBeNullOrEmpty();
        // It is an address by id, not a signed one: no credentials travel in it.
        HttpUtility.ParseQueryString(new Uri(new Uri("http://portal/"), info.ViewUrl).Query).AllKeys.Order().Should().Equal("action", "fileid");

        // Controls: the member and the owner read the bytes through it.
        foreach (var (who, user) in new[] { ("member", member), ("owner", Owner) })
        {
            var got = await FetchAs(user, info.ViewUrl);
            got.Status.Should().Be(200, $"control: {who}");
            got.Bytes.Should().Equal(file.Bytes, $"control: {who}: bytes");
        }

        foreach (var (who, user) in new[] { ("a user outside the room", (User?)stranger), ("an anonymous caller", null) })
        {
            var got = await FetchAs(user, info.ViewUrl);
            got.Status.Should().Be(403, $"view address used by {who}");
            ContainsMarker(got.Bytes, "P3-VIEW").Should().BeFalse($"view address used by {who}: bytes");

            // The editor page is a shell: whatever it answers, it names neither the file nor its content.
            var page = await FetchAs(user, info.WebUrl);
            page.Status.Should().BeLessThan(500, $"editor address used by {who}: not a server error");
            ContainsMarker(page.Bytes, file.ServerName).Should().BeFalse($"editor address used by {who}: file name");
            ContainsMarker(page.Bytes, "P3-VIEW").Should().BeFalse($"editor address used by {who}: bytes");
        }

        // The same call from outside answers an outsider nothing about the file.
        await _filesClient.Authenticate(stranger);
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(403);
        await _filesClient.Authenticate(null);
        (await StatusOf(() => _filesApi.GetFileInfoWithHttpInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken))).Should().Be(401);
    }
}
