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
/// <c>DELETE privacyroom/recoveryKey/rooms/{roomId}/wraps</c> deletes, for a recovery administrator with their own
/// password, the wraps for the current recovery key, which the call names, of the named encrypted files of the room and
/// names those files. The id of another key is refused. No other file key is deleted; a file without a wrap and a file of
/// another room are left as they are. A deletion is recorded once.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryWrapsDeleteTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int WrapsDeleted = 5184;

    private string OwnerPassword => Initializer.GetClientPassword(Owner.Password);

    /// <summary>The deletion of wraps of the scene's key as the portal owner with the owner's password.</summary>
    private Task<(int Status, JsonElement Answer)> Delete(RecoveryScene scene, params IEnumerable<int> fileIds) => Delete(scene.RoomId, scene.RecoveryKeyId, fileIds);

    private async Task<(int Status, JsonElement Answer)> Delete(int roomId, Guid keyId, params IEnumerable<int> fileIds)
    {
        await _filesClient.Authenticate(Owner);

        return await DeleteRoomWraps(roomId, keyId, OwnerPassword, fileIds);
    }

    [Fact]
    public async Task AWrapDeleted_IsNamed_AndTheFileHasNoWrapAnyMore()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(scene.Member);
        (await Missing(scene.RoomId)).FileIds.Should().NotContain(fileId);

        var (status, answer) = await Delete(scene, fileId);

        status.Should().Be(200);
        DeletedFiles(answer).Should().Equal(fileId);
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().BeEmpty();
        var (coverageStatus, coverage) = await Coverage();
        coverageStatus.Should().Be(200);
        coverage.GetProperty("uncoveredFiles").GetInt32().Should().Be(1);
        await _filesClient.Authenticate(scene.Member);
        (await Missing(scene.RoomId)).FileIds.Should().Contain(fileId);
    }

    [Fact]
    public async Task DuringAChange_OnlyTheWrapsOfTheCurrentKeyAreDeleted()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 2);
        (await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(Owner.Id)))).Items.Should().Equal((files[0], null));

        var (status, answer) = await Delete(scene.RoomId, currentId, files);

        status.Should().Be(200);
        DeletedFiles(answer).Should().Equal(files[0]);
        (await RowsUnder(currentId)).Should().Be(0);
        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(2, "the wraps of the former key are the owner's to delete");
    }

    [Fact]
    public async Task TheIdOfTheFormerKey_Is409_AndEveryWrapStays()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        (await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(Owner.Id)))).Items.Should().Equal((files[0], null));

        (await Delete(scene, files)).Status.Should().Be(409);

        (await RowsUnder(currentId)).Should().Be(1);
        (await RowsUnder(scene.RecoveryKeyId)).Should().Be(1);
        (await AuditRecordsOf(WrapsDeleted)).Should().Be(0);
    }

    [Fact]
    public async Task NoId_OrOneOfZeros_Is400_AndTheWrapStays()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);

        (await Delete(scene.RoomId, Guid.Empty, fileId)).Status.Should().Be(400);
        (await DeleteRoomWraps(scene.RoomId, JsonSerializer.Serialize(new { fileIds = new[] { fileId }, passwordHash = OwnerPassword }))).Status.Should().Be(400);

        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
    }

    /// <summary>The deletion passes its checks while the key is still active, and waits for the disabling.</summary>
    [Fact]
    public async Task AKeyDisabledMeanwhile_Is404_AndTheWrapStays()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(Owner);

        await WhileTheKeySaveIsHeld(async saveStarted =>
        {
            var disable = SetKeyState("disable", scene.RecoveryKeyId);
            await saveStarted();

            (await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, OwnerPassword, fileId)).Status.Should().Be(404);

            (await disable).Status.Should().Be(200);
        });

        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
        (await AuditRecordsOf(WrapsDeleted)).Should().Be(0);
    }

    [Fact]
    public async Task TheKeysOfTheMembers_AreKept()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        DeletedFiles((await Delete(scene, fileId)).Answer).Should().Equal(fileId);

        (await StoredKeys(fileId, scene.Member.Id)).Should().Equal("member-key");
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().BeEmpty();
    }

    [Fact]
    public async Task AWrapOfAnotherRoom_IsKept_AndAFileWithoutAWrapIsNotNamed()
    {
        var scene = await RecoveryRoomOfAnother();
        var unwrapped = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);
        await _filesClient.Authenticate(scene.RoomOwner);
        var otherRoomId = (await CreatePrivateRoom("Autotest Recovery other", RoomType.CustomRoom)).Id;
        var otherFile = await FileWithWrap(scene with { RoomId = otherRoomId }, otherRoomId, Wrap(scene.RoomOwner.Id));

        var (status, answer) = await Delete(scene, unwrapped, otherFile);

        status.Should().Be(200);
        DeletedFiles(answer).Should().BeEmpty();
        (await StoredKeys(otherFile, scene.RecoveryKeyId)).Should().ContainSingle();
        (await AuditRows(WrapsDeleted)).Should().BeEmpty();
    }

    [Fact]
    public async Task ADeletion_IsOneRecord_OfTheRoomAndTheFiles_AndARepeatDeletesAndRecordsNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var first = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        var second = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        DeletedFiles((await Delete(scene, second, first, first)).Answer).Should().Equal(first, second);
        var (repeatStatus, repeat) = await Delete(scene, first, second);

        repeatStatus.Should().Be(200);
        DeletedFiles(repeat).Should().BeEmpty();
        var row = (await AuditRows(WrapsDeleted)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Target.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture));
        row.Description.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture)).And.Contain($"2 ({first}, {second})");
    }

    [Fact]
    public async Task TwoHundredIds_AreTaken_AndTwoHundredOne_Are400_AndDeleteNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        List<int> IdsWith(int count) => [fileId, .. Enumerable.Range(int.MaxValue - count + 2, count - 1)];

        (await Delete(scene, IdsWith(201))).Status.Should().Be(400);
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();

        var (status, answer) = await Delete(scene, IdsWith(200));
        status.Should().Be(200);
        DeletedFiles(answer).Should().Equal(fileId);
    }

    [Fact]
    public async Task AnEmptyList_IsAnEmptyAnswer_AndNoList_OrAWord_Is400()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);

        var (status, answer) = await Delete(scene);
        status.Should().Be(200);
        DeletedFiles(answer).Should().BeEmpty();
        var (otherKeyStatus, otherKeyAnswer) = await Delete(scene.RoomId, Guid.NewGuid());
        otherKeyStatus.Should().Be(200, "the id is compared only when there is something to delete");
        DeletedFiles(otherKeyAnswer).Should().BeEmpty();

        (await DeleteRoomWraps(scene.RoomId, JsonSerializer.Serialize(new { id = scene.RecoveryKeyId, passwordHash = OwnerPassword }))).Status.Should().Be(400);
        (await DeleteRoomWraps(scene.RoomId, $"{{\"id\":\"{scene.RecoveryKeyId}\",\"fileIds\":[{fileId},\"abc\"],\"passwordHash\":\"{OwnerPassword}\"}}")).Status.Should().Be(400);
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
    }

    [Fact]
    public async Task TheRoute_RefusesAnOrdinaryRoom_AndAnAdminOutsideTheList()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(scene.RoomOwner);
        var ordinaryRoomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest ordinary", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;

        (await Delete(ordinaryRoomId, scene.RecoveryKeyId, fileId)).Status.Should().Be(400);

        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        (await DeleteRoomWraps(scene.RoomId, scene.RecoveryKeyId, Initializer.GetClientPassword(admin.Password), fileId)).Status.Should().Be(403);
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
        (await AuditRows(WrapsDeleted)).Should().BeEmpty();
    }
}
