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
/// <c>POST files/access/own</c> (getOwnEncryptionInfoBatch): the caller's own file keys of several files, nobody
/// else's; a file the caller cannot read carries <c>error</c> instead.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class FileKeysBatchReadTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task OwnKeysOfTwoFiles_AndNobodyElses()
    {
        var scene = await SceneWithRecoveryKey();
        var other = await KeyedMember(EmployeeType.User);
        await InviteToRoom(scene.RoomId, other, FileShare.Read);
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.Creator.Id, "own-1"), (other.Id, "other-1"), (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        (await WriteFileKeys(second, (scene.Creator.Id, "own-2"))).Status.Should().Be(200);

        var (status, items) = await ReadBatch(scene.FileId, second);

        status.Should().Be(200);
        items.EnumerateArray().Select(i => i.GetProperty("fileId").GetInt32()).Should().Equal(scene.FileId, second);
        items[0].GetProperty("fileKeys").EnumerateArray().Select(k => k.GetProperty("privateKeyEnc").GetString()).Should().Equal("own-1");
        items[1].GetProperty("fileKeys").EnumerateArray().Select(k => k.GetProperty("privateKeyEnc").GetString()).Should().Equal("own-2");
        items[0].GetProperty("fileKeys")[0].GetProperty("userId").GetGuid().Should().Be(scene.Creator.Id);
    }

    [Fact]
    public async Task AReadableFileWithoutAKeyForTheCaller_HasAnEmptyList()
    {
        var scene = await SceneWithRecoveryKey();

        await _filesClient.Authenticate(scene.Creator);
        var (status, items) = await ReadBatch(scene.FileId);

        status.Should().Be(200);
        items[0].GetProperty("fileKeys").GetArrayLength().Should().Be(0);
        ErrorStatus(items[0]).Should().BeNull();
    }

    [Fact]
    public async Task AFileOfAnotherRoom_IsRefused_AndTheOtherIsRead()
    {
        var scene = await SceneWithRecoveryKey();
        var foreignRoom = await OwnerRoom();
        var foreignFile = await UploadEncryptedFile(foreignRoom, "foreign.docx");
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.Creator.Id, "own"))).Status.Should().Be(200);

        var (status, items) = await ReadBatch(scene.FileId, foreignFile);

        status.Should().Be(200);
        items[0].GetProperty("fileKeys").GetArrayLength().Should().Be(1);
        ErrorStatus(items[1]).Should().Be(403);
        items[1].TryGetProperty("fileKeys", out _).Should().BeFalse();
    }

    [Fact]
    public async Task AReadFile_NamesTheAddressOfItsContent_AndARefusedOneDoesNot()
    {
        var scene = await SceneWithRecoveryKey();
        var foreignFile = await UploadEncryptedFile(await OwnerRoom(), "foreign.docx");
        await _filesClient.Authenticate(scene.Creator);
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");

        var (_, items) = await ReadBatch(scene.FileId, second, foreignFile);

        foreach (var (item, fileId) in new[] { (items[0], scene.FileId), (items[1], second) })
        {
            var file = (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
            item.GetProperty("viewUrl").GetString().Should().NotBeNullOrEmpty().And.Be(file.ViewUrl);
        }

        ErrorStatus(items[2]).Should().Be(403);
        items[2].TryGetProperty("viewUrl", out _).Should().BeFalse();
    }

    [Fact]
    public async Task AFileThatIsNotThere_GetsTheStatusOfTheSingleCall_AndTheOtherIsRead()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(scene.Creator);
        var single = await Assert.ThrowsAsync<ApiException>(async () => await _filesApi.GetEncryptionInfoAsync(int.MaxValue, TestContext.Current.CancellationToken));

        var (status, items) = await ReadBatch(scene.FileId, int.MaxValue);

        status.Should().Be(200);
        ErrorStatus(items[0]).Should().BeNull();
        single.ErrorCode.Should().Be(403);
        ErrorStatus(items[1]).Should().Be(403, "an item answers as the call for this file alone");
        items[1].TryGetProperty("fileKeys", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        await _filesClient.Authenticate(null);

        (await ReadBatch(1)).Status.Should().Be(401);
    }
}
