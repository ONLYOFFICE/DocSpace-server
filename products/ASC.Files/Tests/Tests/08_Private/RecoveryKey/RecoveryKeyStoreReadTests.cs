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
/// The file key write and the <c>linkId</c> check of a new link decide on the recovery key as stored, also while the
/// instance still answers <c>getFilesSettings</c> from a record it cached before the key was stored. The settings route
/// and the key's record go over raw HTTP and SQL: the SDK has no <c>recoveryKey</c> yet, and no route stores a key
/// without refreshing the cache, which is the state under test.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyStoreReadTests(AspireAppFixture fixture) : ExternalLinks.PrivateLinkTestBase(fixture)
{
    [Fact]
    public async Task AKeyStoredBehindACachedAnswer_IsAppliedByTheWriteAndTheLinkCheck()
    {
        var room = await CreateRoomAsOwner();
        var coveredFileId = await UploadEncryptedFile(room.Id, "covered.docx");
        var otherFileId = await UploadEncryptedFile(room.Id, "other.docx");
        (await HasRecoveryKeyInSettings()).Should().BeFalse("the answer without a key is cached now");

        var keyId = Guid.NewGuid();
        await StoreRecoveryKeyRecord(keyId);
        (await HasRecoveryKeyInSettings()).Should().BeFalse("the settings still answer from the cached record");

        var written = await WriteFileKeys(coveredFileId, (keyId, Wrap(Owner.Id)));
        written.Status.Should().Be(200);
        written.Skipped.Should().BeEmpty();
        (await WriteFileKeys(coveredFileId, (keyId, Wrap(Owner.Id)))).AlreadyWritten.Should().Equal(keyId);

        using var response = await PutFileLink(otherFileId, new LinkBody { LinkId = keyId });
        ((int)response.StatusCode).Should().Be(400);
        (await FileLinkCount(otherFileId)).Should().Be(0);
    }

    [Fact]
    public async Task AKeyStoredBehindACachedAnswer_IsAppliedByTheBatchWrite()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "covered.docx");
        (await HasRecoveryKeyInSettings()).Should().BeFalse("the answer without a key is cached now");

        var keyId = Guid.NewGuid();
        await StoreRecoveryKeyRecord(keyId);
        (await HasRecoveryKeyInSettings()).Should().BeFalse("the settings still answer from the cached record");

        var raw = new RawApiClient(_filesClient);
        var body = new[] { new { fileId, keys = new[] { new { userId = keyId, publicKeyId = keyId, privateKeyEnc = Wrap(Owner.Id) } } } };
        using var response = await raw.PutAsync("api/2.0/files/access", body, TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(200);
        var item = (await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken))[0];

        item.TryGetProperty("error", out _).Should().BeFalse();
        item.GetProperty("skippedUserIds").GetArrayLength().Should().Be(0);
        (await WriteFileKeys(fileId, (keyId, Wrap(Owner.Id)))).AlreadyWritten.Should().Equal(keyId);
    }

    /// <summary>
    /// A new link under the recovery key's id is refused by the key itself: no file has a wrap for it yet, so no file
    /// key row holds the id.
    /// </summary>
    [Fact]
    public async Task ALinkIdEqualToTheKeysId_IsRefused_BeforeAnyWrapExists()
    {
        var room = await CreateRoomAsOwner();
        var fileId = await UploadEncryptedFile(room.Id, "linked.docx");
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await _filesClient.Authenticate(Owner);
        using (var allowed = await PutFileLink(fileId, new LinkBody { LinkId = Guid.NewGuid() }))
        {
            ((int)allowed.StatusCode).Should().Be(200, "a link under a fresh id is written");
        }

        using var response = await PutFileLink(fileId, new LinkBody { LinkId = keyId });

        ((int)response.StatusCode).Should().Be(400);
        (await FileLinkCount(fileId)).Should().Be(1, "only the link under the fresh id is there");
    }

    private async Task<bool> HasRecoveryKeyInSettings()
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync("api/2.0/files/settings", TestContext.Current.CancellationToken);

        return (await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken)).TryGetProperty("recoveryKey", out _);
    }

    /// <summary>The portal's record of the recovery key, written straight into the settings table as another instance stores it.</summary>
    private async Task StoreRecoveryKeyRecord(Guid keyId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            INSERT INTO webstudio_settings (TenantID, ID, UserID, Data, last_modified)
            VALUES (@tenant, '2ce5ddbb-26c8-455b-9af3-d63f26a8e02a', @user, @data, UTC_TIMESTAMP());
            """;
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", Guid.Empty.ToString());
        command.Parameters.AddWithValue("@data", JsonSerializer.Serialize(new { Id = keyId, PublicKey = NewPublicKey(), State = "active" }));

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
