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
/// <c>GET privacyroom/{roomId}/recoveryKey/missing</c> (getRoomRecoveryKeyMissingFiles): the encrypted files of the room,
/// at any depth, that the caller holds a key for and that have no wrap for the recovery key. Raw HTTP: the SDK has no
/// method for the route yet.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyMissingFilesTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TwoFiles_OneInASubfolder_AreReported_UntilTheirWrapIsStored()
    {
        var (roomId, fileIds, keyId, creator) = await RoomWithKeyedFiles(1);
        await _filesClient.Authenticate(Owner);
        var nested = await UploadEncryptedFile((await CreateSubfolder(roomId, "Nested")).Id, "nested.docx");
        await _filesClient.Authenticate(creator);
        (await WriteFileKeys(nested, (creator.Id, "creator-key"))).Status.Should().Be(200);

        var before = await Missing(roomId);
        (await WriteFileKeys(fileIds[0], (keyId, Wrap(creator.Id)))).Status.Should().Be(200);
        var after = await Missing(roomId);

        before.Should().Be(new MissingPage(200, before.FileIds, false));
        before.FileIds.Should().Equal(fileIds[0], nested);
        after.FileIds.Should().Equal(nested);
    }

    [Fact]
    public async Task AFileTheCallerHoldsNoKeyFor_IsLeftOut()
    {
        var (roomId, fileIds, _, creator) = await RoomWithKeyedFiles(1);
        await _filesClient.Authenticate(Owner);
        var unkeyed = await UploadEncryptedFile(roomId, "unkeyed.docx");

        await _filesClient.Authenticate(creator);
        var page = await Missing(roomId);

        page.FileIds.Should().Equal(fileIds[0]).And.NotContain(unkeyed);
    }

    /// <summary>A private room takes no file stored without encryption; the test marks one so in the database.</summary>
    [Fact]
    public async Task AFileStoredWithoutEncryption_IsLeftOut()
    {
        var (roomId, fileIds, _, _) = await RoomWithKeyedFiles(2);
        await using (var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken))
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "UPDATE files_file SET encrypted = 0 WHERE tenant_id = @tenant AND id = @file;";
            command.Parameters.AddWithValue("@tenant", TenantId);
            command.Parameters.AddWithValue("@file", fileIds[1]);
            (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().BeGreaterThan(0);
        }

        (await Missing(roomId)).FileIds.Should().Equal(fileIds[0]);
    }

    [Fact]
    public async Task APortalWithoutAKey_AnswersAnEmptyPage()
    {
        var (roomId, _, _, _) = await RoomWithKeyedFiles(2, withRecoveryKey: false);

        (await Missing(roomId)).Should().BeEquivalentTo(new MissingPage(200, [], false));
    }
}
