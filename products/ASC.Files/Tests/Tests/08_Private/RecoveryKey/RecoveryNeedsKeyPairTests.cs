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
/// The wraps and the write of recovery answer 409 while the user holds no key pair, or a key set that cannot be read,
/// after the checks of the caller, the user and the room: nothing is handed out, stored or recorded. Once the user
/// creates a pair, the same call is served.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryNeedsKeyPairTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int WrapsIssuedAction = 5179;
    private const int AccessRestoredAction = 5180;

    [Fact]
    public async Task AUserWithoutAKeyPair_Is409_AndNothingIsHandedOutOrStored()
    {
        var (scene, fileId) = await SceneWithAFileToRecover();
        await _filesClient.Authenticate(scene.Member);
        await _privacyRoomApi.DeleteKeysAsync(scene.MemberKeyId, TestContext.Current.CancellationToken);

        await AssertRefused(scene, fileId);

        await _filesClient.Authenticate(scene.Member);
        await SetFakeKeys(Guid.NewGuid(), "renewed");
        await _filesClient.Authenticate(Owner);
        var (status, wraps) = await RecoveryWraps(scene.Member.Id, scene.RoomId, fileId);
        status.Should().Be(200);
        wraps.Select(w => w.FileId).Should().Equal(fileId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a key set")]
    [InlineData("[null]")]
    public async Task AKeySetThatCannotBeRead_Is409(string? decrypted)
    {
        var (scene, fileId) = await SceneWithAFileToRecover();
        await _filesClient.Authenticate(scene.Member);
        var spare = Guid.NewGuid();
        await SetFakeKeys(spare, "spare");
        // Deleting a key saves the set and clears the cached copies; nothing reads it again before the row is changed.
        await _privacyRoomApi.DeleteKeysAsync(spare, TestContext.Current.CancellationToken);
        await MakeKeySetUnreadable(scene.Member.Id, decrypted);

        await AssertRefused(scene, fileId);
        (await RecoveryRooms(scene.Member.Id)).Status.Should().Be(409);
        (await RecoveryFiles(scene.Member.Id, scene.RoomId)).Status.Should().Be(409);
        (await RecoveryRoute($"users/{scene.Member.Id}/keys")).Status.Should().Be(409);
    }

    private async Task<(RecoveryScene Scene, int FileId)> SceneWithAFileToRecover()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        return (scene, fileId);
    }

    /// <summary>The owner gets 409 from both routes, and no file key and no audit event of recovery appear.</summary>
    private async Task AssertRefused(RecoveryScene scene, int fileId)
    {
        await _filesClient.Authenticate(Owner);

        (await RecoveryWraps(scene.Member.Id, scene.RoomId, fileId)).Status.Should().Be(409);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (fileId, scene.MemberKeyId, Wrap(Owner.Id)))).Status.Should().Be(409);

        (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();
        (await AuditRecordsOf(WrapsIssuedAction)).Should().Be(0);
        (await AuditRecordsOf(AccessRestoredAction)).Should().Be(0);
    }

    /// <summary>
    /// Replaces the stored key set of the user in the database: with <paramref name="decrypted"/> encrypted, or without
    /// it with a value the server cannot decrypt.
    /// </summary>
    private async Task MakeKeySetUnreadable(Guid userId, string? decrypted)
    {
        var value = "not a key set";
        if (decrypted != null)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = Fixture.GetAppHostSetting("core:machinekey") })
                .Build();
            value = await new InstanceCrypto(new MachinePseudoKeys(configuration)).EncryptAsync(decrypted);
        }

        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE account_links SET profile = @profile WHERE id = @id AND provider = 'e2e';";
        command.Parameters.AddWithValue("@profile", $"Id→{userId}·APr→e2e·N→{value}");
        command.Parameters.AddWithValue("@id", userId.ToString());

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1, "the user has a stored key set");
    }
}
