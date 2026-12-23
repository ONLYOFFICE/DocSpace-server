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
/// <c>setEncryptionInfo</c> takes the recovery key as a recipient: its wrap is stored once per file, a later one is
/// reported in <c>alreadyWrittenUserIds</c> and kept out, and the other entries of the request are stored as before.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyRecipientTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task FirstWrap_IsStored()
    {
        var scene = await SceneWithRecoveryKey();
        var wrap = Wrap(scene.Creator.Id);

        await _filesClient.Authenticate(scene.Creator);
        var written = await WriteFileKeys(scene.FileId, (scene.KeyId, wrap));

        written.Status.Should().Be(200);
        written.Skipped.Should().BeEmpty();
        written.AlreadyWritten.Should().BeEmpty();
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().Equal(wrap);
    }

    [Fact]
    public async Task ASecondWrap_IsReportedAndKeptOut_WhileTheMembersEntryIsStored()
    {
        var scene = await SceneWithRecoveryKey();
        var first = Wrap(scene.Creator.Id);
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, first))).Status.Should().Be(200);

        await _filesClient.Authenticate(Owner);
        var written = await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)), (scene.Creator.Id, "creator-key"));

        written.Status.Should().Be(200);
        written.AlreadyWritten.Should().Equal(scene.KeyId);
        written.Skipped.Should().BeEmpty();
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().Equal(first);
        await _filesClient.Authenticate(scene.Creator);
        (await FileKeyValues(scene.FileId)).Should().Equal("creator-key");
    }

    [Fact]
    public async Task TwoRequestsAtOnce_StoreOneWrap()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(scene.Creator);

        var both = await Task.WhenAll(
            WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id))),
            WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id))));

        both.Select(w => w.Status).Should().Equal(200, 200);
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().ContainSingle();
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).AlreadyWritten.Should().Equal(scene.KeyId);
    }

    [Fact]
    public async Task WithoutARecoveryKey_TheIdIsSkipped()
    {
        var creator = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, creator, FileShare.ContentCreator);
        var fileId = await UploadEncryptedFile(roomId, "uncovered.docx");
        var nobody = Guid.NewGuid();

        await _filesClient.Authenticate(creator);
        var written = await WriteFileKeys(fileId, (nobody, Wrap(creator.Id)));

        written.Status.Should().Be(200);
        written.Skipped.Should().Equal(nobody);
        written.AlreadyWritten.Should().BeEmpty();
        (await StoredKeys(fileId, nobody)).Should().BeEmpty();
    }

    [Fact]
    public async Task AReadMember_Is403_AndStoresNothing()
    {
        var scene = await SceneWithRecoveryKey();
        var reader = await KeyedMember(EmployeeType.User);
        await InviteToRoom(scene.RoomId, reader, FileShare.Read);

        await _filesClient.Authenticate(reader);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(reader.Id)))).Status.Should().Be(403);

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).AlreadyWritten.Should().BeEmpty();
    }

    [Fact]
    public async Task AFileOfAnArchivedRoom_Is403_AndStoresNothing()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(Owner);
        await ArchiveRoomAndWait(scene.RoomId);

        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(403);

        (await StoredKeys(scene.FileId, scene.KeyId)).Should().BeEmpty();
    }
}
