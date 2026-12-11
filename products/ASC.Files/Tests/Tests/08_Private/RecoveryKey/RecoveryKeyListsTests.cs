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
/// The recovery key is no member and no link: the key lists of a room and a file never name it, before or after a wrap
/// for it is stored, and <c>getEncryptionInfo</c> returns the caller's own rows only.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyListsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private async Task<string> ListsOf(Scene scene)
    {
        await _filesClient.Authenticate(Owner);
        var roomKeys = (await _privacyRoomApi.GetUserKeysForRoomAsync(scene.RoomId, TestContext.Current.CancellationToken)).Response;
        var fileKeys = (await _sharingApi.GetEncryptionAccessAsync(scene.FileId, TestContext.Current.CancellationToken)).Response;
        var missing = await GetMissing(scene.RoomId);
        var info = await EncryptionInfo(scene.FileId);

        return JsonSerializer.Serialize(new object[] { roomKeys, fileKeys, missing, info });
    }

    [Fact]
    public async Task TheKeyListsOfARoomAndAFile_NeverNameTheRecoveryKey()
    {
        var scene = await SceneWithRecoveryKey();

        var before = await ListsOf(scene);
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)), (scene.Creator.Id, "creator-key"))).Status.Should().Be(200);
        var after = await ListsOf(scene);

        before.Should().Contain(Owner.Id.ToString()).And.NotContain(scene.KeyId.ToString());
        after.Should().Contain(scene.Creator.Id.ToString()).And.NotContain(scene.KeyId.ToString());
    }

    [Fact]
    public async Task TheMissingKeysOfARoom_DoNotNameTheRecoveryKey_EvenWhenAsked()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);

        var missing = await GetMissing(scene.RoomId, scene.KeyId, scene.Creator.Id);

        JsonSerializer.Serialize(missing).Should().Contain(scene.Creator.Id.ToString()).And.NotContain(scene.KeyId.ToString());
    }
}
