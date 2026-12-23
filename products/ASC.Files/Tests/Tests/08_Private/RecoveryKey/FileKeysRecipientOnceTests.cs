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
/// <c>setEncryptionInfo</c> names each recipient once: a body that names a member, a link or the recovery key twice is
/// refused with 400 and stores nothing for anyone; in <c>PUT files/access</c> only that item is refused.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class FileKeysRecipientOnceTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AMemberNamedTwice_Is400_AndNothingIsStored()
    {
        var scene = await SceneWithRecoveryKey();
        var other = await KeyedMember(EmployeeType.User);
        await InviteToRoom(scene.RoomId, other, FileShare.Read);

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.Creator.Id, "first"), (scene.Creator.Id, "second"), (other.Id, "other"))).Status.Should().Be(400);

        (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().BeEmpty();
        (await StoredKeys(scene.FileId, other.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task ALinkNamedTwice_Is400_AndNothingIsStored()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        var linkId = await FileLink(scene.FileId);
        var before = await StoredKeys(scene.FileId, linkId);

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (linkId, "first"), (linkId, "second"), (scene.Creator.Id, "creator"))).Status.Should().Be(400);

        (await StoredKeys(scene.FileId, linkId)).Should().Equal(before);
        (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheRecoveryKeyNamedTwice_Is400_AndNothingIsStored()
    {
        var scene = await SceneWithRecoveryKey();

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)), (scene.KeyId, Wrap(scene.Creator.Id)), (scene.Creator.Id, "creator"))).Status.Should().Be(400);

        (await StoredKeys(scene.FileId, scene.KeyId)).Should().BeEmpty();
        (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnEntryThatIsNull_Is400_InOneFileAndInABatch_AndNothingIsStored()
    {
        var scene = await SceneWithRecoveryKey();
        var entry = JsonSerializer.Serialize(new { userId = scene.Creator.Id, publicKeyId = scene.Creator.Id, privateKeyEnc = "creator" });

        await _filesClient.Authenticate(scene.Creator);
        (await SendBatch(HttpMethod.Put, $"api/2.0/files/{scene.FileId}/access", $"[{entry},null]")).Status.Should().Be(400);
        (await SendBatch(HttpMethod.Put, "api/2.0/files/access", $$"""[{"fileId":{{scene.FileId}},"keys":[{{entry}},null]}]""")).Status.Should().Be(400);

        (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("abc", 404)]
    [InlineData("sbox-99999999", 400)]
    public async Task AnIdOfNoFileOfAConnectedStorage_IsTheCallersMistake(string fileId, int expected)
    {
        await _filesClient.Authenticate(Owner);
        var entry = JsonSerializer.Serialize(new { userId = Owner.Id, publicKeyId = Owner.Id, privateKeyEnc = "owner" });

        (await SendBatch(HttpMethod.Put, $"api/2.0/files/{fileId}/access", $"[{entry}]")).Status.Should().Be(expected);
    }

    [Fact]
    public async Task InABatch_OnlyTheItemThatNamesARecipientTwice_IsRefused()
    {
        var scene = await SceneWithRecoveryKey();
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");

        await _filesClient.Authenticate(scene.Creator);
        var (status, items) = await WriteBatch(new[]
        {
            Item(scene.FileId, (scene.Creator.Id, "first"), (scene.Creator.Id, "second")),
            Item(second, (scene.Creator.Id, "valid"))
        });

        status.Should().Be(200);
        ErrorStatus(items[0]).Should().Be(400);
        ErrorStatus(items[1]).Should().BeNull();
        (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().BeEmpty();
        (await StoredKeys(second, scene.Creator.Id)).Should().Equal("valid");
    }

    /// <summary>A working link with key material on the file, set as the current caller; returns its id.</summary>
    private async Task<Guid> FileLink(int fileId)
    {
        var link = (await _filesApi.SetFileExternalLinkAsync(fileId, new FileLinkRequest
        {
            Access = FileShare.Read,
            Title = "Private link",
            LinkPublicKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            LinkPrivateKeyEnc = Convert.ToBase64String(RandomNumberGenerator.GetBytes(96)),
            LinkProofHash = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            PasswordRequired = true
        }, TestContext.Current.CancellationToken)).Response;

        return link.SharedLink.Id;
    }
}
