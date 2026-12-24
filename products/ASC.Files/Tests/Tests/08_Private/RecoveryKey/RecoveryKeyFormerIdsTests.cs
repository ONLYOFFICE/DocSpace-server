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
/// The id of a recovery key that was replaced or deleted stays reserved: no link takes it, no file key is written under it, and
/// the revocation of a link leaves the file keys stored under it.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyFormerIdsTests(AspireAppFixture fixture) : ExternalLinks.PrivateLinkTestBase(fixture)
{
    [Fact]
    public async Task ALinkUnderAFormerId_IsRefused_AlsoAfterAnotherReplacementAndAVerification()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "linked.docx");
        var first = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var second = await Replaced();
        await AssertNoLinkUnder(fileId, first);

        var current = await Replaced();
        using (var verified = await SendRawPrivacyRoomRequest(HttpMethod.Put, "api/2.0/privacyroom/recoveryKey/verified", JsonSerializer.Serialize(new { id = current, startedOn = DateTime.UtcNow.AddMinutes(-1) })))
        {
            ((int)verified.StatusCode).Should().Be(200);
        }

        foreach (var id in new[] { first, second, current })
        {
            await AssertNoLinkUnder(fileId, id);
        }

        using var allowed = await PutFileLink(fileId, new LinkBody { LinkId = Guid.NewGuid() });
        ((int)allowed.StatusCode).Should().Be(200, "a link under a fresh id is written");
    }

    [Fact]
    public async Task ALinkUnderTheIdOfADeletedKey_IsRefused_AlsoAfterChangesOfTheNextKey()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "linked.docx");
        var deleted = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await SetKeyState("disable", deleted)).Status.Should().Be(200);
        using (var deletion = await SendRawPrivacyRoomRequest(HttpMethod.Delete, CreatePath, JsonSerializer.Serialize(new { id = deleted, passwordHash = Initializer.GetClientPassword(Owner.Password) })))
        {
            ((int)deletion.StatusCode).Should().Be(204);
        }

        await AssertNoLinkUnder(fileId, deleted);
        var next = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        using (var verified = await SendRawPrivacyRoomRequest(HttpMethod.Put, "api/2.0/privacyroom/recoveryKey/verified", JsonSerializer.Serialize(new { id = next, startedOn = DateTime.UtcNow.AddMinutes(-1) })))
        {
            ((int)verified.StatusCode).Should().Be(200);
        }

        (await SetKeyState("disable", next)).Status.Should().Be(200);
        (await SetKeyState("enable", next)).Status.Should().Be(200);
        await AssertNoLinkUnder(fileId, deleted);
    }

    /// <summary>
    /// No route makes a link under a reserved id, so the id of the replaced key is changed in the stored record to that of
    /// a link that exists.
    /// </summary>
    [Fact]
    public async Task ALinkUnderAFormerId_GetsNoFileKey_AndItsRevocationLeavesTheStoredOnes()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "linked.docx");
        await CreateRecoveryKeyAsOwner();
        await Replaced();
        var reserved = await StoreFileLink(fileId);
        var other = await StoreFileLink(fileId);
        (await WriteFileKeys(fileId, (reserved, "link-key"), (other, "link-key"))).Skipped.Should().BeEmpty();
        await Execute($"UPDATE webstudio_settings SET Data = JSON_SET(Data, '$.FormerKeys[0].Id', '{reserved}') " +
                      $"WHERE TenantID = {TenantId} AND ID = '2ce5ddbb-26c8-455b-9af3-d63f26a8e02a';");

        (await WriteFileKeys(fileId, (reserved, "newer-key"), (other, "newer-key"))).Skipped.Should().Equal(reserved);

        await RevokeFileLink(fileId, reserved);
        await RevokeFileLink(fileId, other);

        (await RowsUnder(reserved)).Should().Be(1);
        (await RowsUnder(other)).Should().Be(0);
    }

    /// <summary>
    /// A record as it was stored before it had the time of the creation and the mark of a former key: it is read, the mark
    /// is false, and the former id stays reserved. The verification stores the record again from what it read.
    /// </summary>
    [Fact]
    public async Task ARecordWithoutTheTimeAndTheMark_IsRead_AndItsFormerIdStaysReserved()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "linked.docx");
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var current = await Replaced();
        await Execute($"UPDATE webstudio_settings SET Data = JSON_REMOVE(Data, '$.CreatedOn', '$.FormerKeys[0].PhraseMayBeKnown') " +
                      $"WHERE TenantID = {TenantId} AND ID = '2ce5ddbb-26c8-455b-9af3-d63f26a8e02a';");

        using (var verified = await SendRawPrivacyRoomRequest(HttpMethod.Put, "api/2.0/privacyroom/recoveryKey/verified", JsonSerializer.Serialize(new { id = current, startedOn = DateTime.UtcNow.AddMinutes(-1) })))
        {
            ((int)verified.StatusCode).Should().Be(200);
        }

        using var settings = await SendRawPrivacyRoomRequest(HttpMethod.Get, "api/2.0/files/settings", null);
        var key = JsonDocument.Parse(await settings.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("response").GetProperty("recoveryKey");
        key.TryGetProperty("createdOn", out _).Should().BeFalse();
        var reported = key.GetProperty("formerKeys").EnumerateArray().Should().ContainSingle().Which;
        reported.GetProperty("id").GetGuid().Should().Be(former);
        reported.GetProperty("phraseMayBeKnown").GetBoolean().Should().BeFalse();
        await AssertNoLinkUnder(fileId, former);
    }

    /// <summary>
    /// A write of file keys stores none under the id of a key that is not active, nor under an id nobody has, whether the
    /// writer opens the room as a member or on a link of it. The member's own key is stored next to them.
    /// </summary>
    [Theory]
    [InlineData("replaced", false)]
    [InlineData("replaced", true)]
    [InlineData("deleted", false)]
    [InlineData("deleted", true)]
    [InlineData("disabled", false)]
    [InlineData("disabled", true)]
    public async Task AFileKeyUnderTheIdOfAKeyThatIsNotActive_IsSkipped_AndTheMembersIsStored(string state, bool onLink)
    {
        var member = await InviteWithKeys(EmployeeType.User);
        var room = await CreateRoomAsOwner();
        await InviteToRoom(room.Id, member, FileShare.ContentCreator);
        var single = await UploadEncryptedFile(room.Id, "single.docx");
        var batched = await UploadEncryptedFile(room.Id, "batched.docx");
        var proof = Proof.New();
        string token;
        using (var link = await PutRoomLink(room.Id, new LinkBody { LinkProofHash = proof.Hash }))
        {
            ((int)link.StatusCode).Should().Be(200);
            token = (await SharedLinkOf(link)).GetProperty("requestToken").GetString()!;
        }

        var reserved = await KeyIn(state);
        var nobody = Guid.NewGuid();
        await _filesClient.Authenticate(member);
        var cookies = onLink ? await OpenLinkSession(token, proof) : [];
        Task<T> Call<T>(Func<Task<T>> call) => onLink ? CallOnLink(token, cookies, call) : call();

        var written = await Call(() => WriteFileKeys(single, (member.Id, "member-key"), (reserved, Wrap(member.Id)), (nobody, "nobody-key")));
        var items = await Call(() => WriteBatch(batched, (member.Id, "member-key"), (reserved, Wrap(member.Id)), (nobody, "nobody-key")));

        written.Status.Should().Be(200);
        written.Skipped.Should().BeEquivalentTo([reserved, nobody]);
        items.EnumerateArray().Should().ContainSingle().Which.GetProperty("skippedUserIds").EnumerateArray().Select(e => e.GetGuid())
            .Should().BeEquivalentTo([reserved, nobody]);
        (await RowsUnder(member.Id)).Should().Be(2);
        (await RowsUnder(reserved)).Should().Be(0);
        (await RowsUnder(nobody)).Should().Be(0);
        foreach (var fileId in new[] { single, batched })
        {
            (await _filesApi.GetEncryptionInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response.FileKeys
                .Should().ContainSingle().Which.PrivateKeyEnc.Should().Be("member-key");
        }
    }

    /// <summary>The id of a recovery key the portal owner made and then replaced, deleted or disabled.</summary>
    private async Task<Guid> KeyIn(string state)
    {
        var id = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        if (state == "replaced")
        {
            await Replaced();

            return id;
        }

        (await SetKeyState("disable", id)).Status.Should().Be(200);
        if (state == "deleted")
        {
            using var deletion = await SendRawPrivacyRoomRequest(HttpMethod.Delete, CreatePath, JsonSerializer.Serialize(new { id, passwordHash = Initializer.GetClientPassword(Owner.Password) }));
            ((int)deletion.StatusCode).Should().Be(204);
        }

        return id;
    }

    /// <summary>A batch write of one file: the items of the answer.</summary>
    private async Task<JsonElement> WriteBatch(int fileId, params (Guid UserId, string Wrap)[] keys)
    {
        var raw = new RawApiClient(_filesClient);
        var body = new[] { new { fileId, keys = keys.Select(k => new { userId = k.UserId, publicKeyId = k.UserId, privateKeyEnc = k.Wrap }) } };
        using var response = await raw.PutAsync("api/2.0/files/access", body, TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(200);

        return await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
    }

    private async Task<Guid> Replaced()
    {
        var (status, answer) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200);

        return answer.GetProperty("id").GetGuid();
    }

    private async Task AssertNoLinkUnder(int fileId, Guid id)
    {
        using var response = await PutFileLink(fileId, new LinkBody { LinkId = id });

        ((int)response.StatusCode).Should().Be(400);
        (await FileLinkCount(fileId)).Should().Be(0);
    }

    private async Task<long> RowsUnder(Guid id) =>
        Convert.ToInt64(await Execute($"SELECT COUNT(*) FROM files_file_keys WHERE tenant_id = {TenantId} AND user_id = '{id}';"), CultureInfo.InvariantCulture);

    private async Task<object?> Execute(string sql)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
