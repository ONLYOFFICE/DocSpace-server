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
/// <c>PUT files/access</c> (setEncryptionInfoBatch): each item is handled as <c>setEncryptionInfo</c> handles its file;
/// a refused item carries <c>error</c> and leaves the others as they are.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class FileKeysBatchWriteTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private async Task<(int RoomId, int FileId)> RoomWithFile(User member, FileShare access)
    {
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, member, access);

        return (roomId, await UploadEncryptedFile(roomId, "batched.docx"));
    }

    /// <summary>The message of the refusal the single-file call answers for the same file and entry.</summary>
    private async Task<string?> SingleCallRefusal(int fileId, Guid userId)
    {
        var refusal = await Assert.ThrowsAsync<ApiException>(async () => await _filesApi.SetEncryptionInfoAsync(
            fileId, [new AccessRequestKeyDto(userId, userId, "key")], TestContext.Current.CancellationToken));
        refusal.ErrorCode.Should().Be(403);
        using var body = JsonDocument.Parse(refusal.ErrorContent.ToString()!);

        return body.RootElement.GetProperty("error").GetProperty("message").GetString();
    }

    [Fact]
    public async Task FilesOfTwoRooms_AreWrittenInOneCall()
    {
        var member = await KeyedMember(EmployeeType.User);
        var (_, first) = await RoomWithFile(member, FileShare.ContentCreator);
        var (_, second) = await RoomWithFile(member, FileShare.ContentCreator);

        await _filesClient.Authenticate(member);
        var (status, items) = await WriteBatch(new[] { Item(first, (member.Id, "key-1")), Item(second, (member.Id, "key-2")) });

        status.Should().Be(200);
        items.EnumerateArray().Select(i => i.GetProperty("fileId").GetInt32()).Should().Equal(first, second);
        items.EnumerateArray().Select(ErrorStatus).Should().AllSatisfy(e => e.Should().BeNull());
        (await FileKeyValues(first)).Should().Equal("key-1");
        (await FileKeyValues(second)).Should().Equal("key-2");
    }

    [Fact]
    public async Task OneFileRefused_TheOtherIsStored()
    {
        var member = await KeyedMember(EmployeeType.User);
        var (_, allowed) = await RoomWithFile(member, FileShare.ContentCreator);
        var (_, readOnly) = await RoomWithFile(member, FileShare.Read);

        await _filesClient.Authenticate(member);
        var (status, items) = await WriteBatch(new[] { Item(allowed, (member.Id, "key-1")), Item(readOnly, (member.Id, "key-2")) });

        status.Should().Be(200);
        ErrorStatus(items[0]).Should().BeNull();
        ErrorStatus(items[1]).Should().Be(403);
        items[1].GetProperty("error").GetProperty("message").GetString().Should().Be(await SingleCallRefusal(readOnly, member.Id));
        (await FileKeyValues(allowed)).Should().Equal("key-1");
        (await FileKeyValues(readOnly)).Should().BeEmpty();
    }

    /// <summary>
    /// The call comes with an external link of the first room, which the member only reads through it; the second file is in
    /// a room where the member creates files.
    /// </summary>
    [Fact]
    public async Task OnALinkOfOneRoom_AFileOfTheMembersOwnRoom_IsWrittenAsInASingleCall()
    {
        var linked = await RecoveryRoomOfAnother();
        var linkedFile = await FileToRecover(linked, linked.RoomId, memberKeyId: null, wrapped: false);
        var member = await KeyedMember(EmployeeType.User);
        var (_, ownFile) = await RoomWithFile(member, FileShare.ContentCreator);
        var link = await OpenedRoomLink(linked, openedBy: member);

        await _filesClient.Authenticate(member);
        await OnLink(link, async () =>
        {
            (await WriteFileKeys(ownFile, (member.Id, "single"))).Status.Should().Be(200);

            var (status, items) = await WriteBatch(new[] { Item(linkedFile, (member.Id, "linked")), Item(ownFile, (member.Id, "batch")) });

            status.Should().Be(200);
            items.EnumerateArray().Select(ErrorStatus).Should().Equal(403, null);
        });

        (await StoredKeys(linkedFile, member.Id)).Should().BeEmpty();
        (await StoredKeys(ownFile, member.Id)).Should().Equal("batch");
    }

    /// <summary>
    /// The store fails for the second file only: a trigger of the test refuses every new file key row of that file. No
    /// route can make the store fail, and the trigger names one file, so parallel tests are not touched.
    /// </summary>
    [Fact]
    public async Task AStoreFailureForOneFile_Is500ForItsItem_AndTheOthersAreStored()
    {
        var member = await KeyedMember(EmployeeType.User);
        var (roomId, first) = await RoomWithFile(member, FileShare.ContentCreator);
        var failing = await UploadEncryptedFile(roomId, "failing.docx");
        var third = await UploadEncryptedFile(roomId, "third.docx");
        var trigger = $"test_fail_file_keys_{failing}";

        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.file_id = {failing} THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            await _filesClient.Authenticate(member);
            var (status, items) = await WriteBatch(new[] { Item(first, (member.Id, "key-1")), Item(failing, (member.Id, "key-2")), Item(third, (member.Id, "key-3")) });

            status.Should().Be(200);
            ErrorStatus(items[0]).Should().BeNull();
            ErrorStatus(items[1]).Should().Be(500);
            items[1].GetProperty("error").GetProperty("message").GetString().Should().Be("The file keys could not be stored. Try again later.");
            ErrorStatus(items[2]).Should().BeNull();
            (await FileKeyValues(first)).Should().Equal("key-1");
            (await FileKeyValues(third)).Should().Equal("key-3");

            var single = await Assert.ThrowsAsync<ApiException>(async () => await _filesApi.SetEncryptionInfoAsync(
                failing, [new AccessRequestKeyDto(member.Id, member.Id, "key-2")], TestContext.Current.CancellationToken));
            single.ErrorCode.Should().Be(500);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    [Fact]
    public async Task AFileOfAnArchivedRoom_IsRefused_AndNothingIsStoredForIt()
    {
        var member = await KeyedMember(EmployeeType.User);
        var (roomId, fileId) = await RoomWithFile(member, FileShare.ContentCreator);
        await ArchiveRoomAndWait(roomId);

        await _filesClient.Authenticate(member);
        var (status, items) = await WriteBatch(new[] { Item(fileId, (member.Id, "key")) });

        status.Should().Be(200);
        ErrorStatus(items[0]).Should().Be(403);
        (await FileKeyValues(fileId)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheRecoveryKeyInABatch_FollowsItsRules()
    {
        var scene = await SceneWithRecoveryKey();
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);

        var (status, items) = await WriteBatch(new[]
        {
            Item(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id))),
            Item(second, (scene.KeyId, Wrap(scene.Creator.Id, version: 2)))
        });

        status.Should().Be(200);
        Ids(items[0], "alreadyWrittenUserIds").Should().Equal(scene.KeyId);
        ErrorStatus(items[1]).Should().Be(400);
        (await StoredKeys(second, scene.KeyId)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnotherPublicKeyIdInABatch_RefusesItsItemAlone()
    {
        var scene = await SceneWithRecoveryKey();
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");
        await _filesClient.Authenticate(scene.Creator);

        var (status, items) = await WriteBatch(new object[]
        {
            new { fileId = scene.FileId, keys = new[] { new { userId = scene.KeyId, publicKeyId = Guid.NewGuid(), privateKeyEnc = Wrap(scene.Creator.Id) } } },
            Item(second, (scene.KeyId, Wrap(scene.Creator.Id)))
        });

        status.Should().Be(200);
        ErrorStatus(items[0]).Should().Be(400);
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().BeEmpty();
        ErrorStatus(items[1]).Should().BeNull();
        (await StoredKeys(second, scene.KeyId)).Should().HaveCount(1);
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        await _filesClient.Authenticate(null);

        (await WriteBatch(Array.Empty<object>())).Status.Should().Be(401);
    }
}
