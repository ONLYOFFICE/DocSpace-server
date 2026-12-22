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
/// <c>setRecoveryKeyRoomWraps</c>, over raw HTTP: the SDK does not have it yet. A recovery administrator who need not be a
/// member stores wraps for the current key of the files that have one for the former key. The former wraps stay, and a
/// wrap for the current key that is stored already is never replaced.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryWrapsStoreTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int RoomWrapsStored = 5192;

    [Fact]
    public async Task AnAdministratorOutsideTheRoom_StoresWraps_AndTheFormerOnesStay()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 2);
        var admin = await ListedAdmin();
        var wraps = files.Select(f => (FileId: f, Wrap: Wrap(admin.Id))).Reverse().ToList();

        var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, wraps);

        status.Should().Be(200);
        items.Should().Equal(wraps.Select(w => (w.FileId, (int?)null)), "the items come in the order sent");
        foreach (var (fileId, wrap) in wraps)
        {
            (await StoredKeys(fileId, currentId)).Should().Equal(wrap);
            (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
        }

        var row = (await AuditRows(RoomWrapsStored)).Should().ContainSingle().Which;
        row.UserId.Should().Be(admin.Id);
        JsonSerializer.Deserialize<string[]>(row.Description).Should().Equal(scene.RoomId.ToString(CultureInfo.InvariantCulture), $"2 ({files[1]}, {files[0]})");
    }

    [Fact]
    public async Task ARefusedItem_NamesItsReason_AndTheOthersAreStored()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 3);
        var (carried, covered, foreign) = (files[0], files[1], files[2]);
        await _filesClient.Authenticate(scene.RoomOwner);
        var stored = Wrap(scene.RoomOwner.Id);
        (await WriteFileKeys(covered, (currentId, stored))).Status.Should().Be(200);
        var without = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: false);
        var otherRoomId = (await CreatePrivateRoom("Autotest Recovery other", RoomType.CustomRoom)).Id;
        var outside = await UploadEncryptedFile(otherRoomId, "outside.docx");
        await ExecuteSql("INSERT INTO files_file_keys (tenant_id, file_id, user_id, public_key_id, private_key_enc, create_on) " +
            $"VALUES ({TenantId}, {outside}, '{scene.RecoveryKeyId}', '{scene.RecoveryKeyId}', '{Wrap(Owner.Id)}', UTC_TIMESTAMP());");
        await _filesClient.Authenticate(Owner);

        var (status, items) = await StoreRoomWraps(scene.RoomId, currentId,
            (covered, Wrap(Owner.Id)), (without, Wrap(Owner.Id)), (outside, Wrap(Owner.Id)), (foreign, Wrap(scene.RoomOwner.Id)), (carried, Wrap(Owner.Id)));

        status.Should().Be(200);
        items.Should().Equal((covered, 409), (without, 404), (outside, 404), (foreign, 400), (carried, null));
        (await StoredKeys(covered, currentId)).Should().Equal(stored);
        (await RowsUnder(currentId)).Should().Be(2);
        JsonSerializer.Deserialize<string[]>((await AuditRows(RoomWrapsStored)).Should().ContainSingle().Which.Description)![1].Should().Be($"1 ({carried})");
    }

    [Theory]
    [InlineData(2, 102)]
    [InlineData(3, 101)]
    [InlineData(3, 0)]
    public async Task AValueThatIsNoWrapOfTheFixedFormat_Is400(byte version, int length)
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);

        var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, (files[0], length == 0 ? "" : Wrap(Owner.Id, version, length)));

        status.Should().Be(200);
        items.Should().Equal((files[0], 400));
        (await RowsUnder(currentId)).Should().Be(0);
        (await AuditRows(RoomWrapsStored)).Should().BeEmpty("nothing was stored");
    }

    [Fact]
    public async Task ARepeatedCall_Is409ForEachItem_AndChangesNothing()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 2);
        var first = files.Select(f => (f, Wrap(Owner.Id))).ToList();
        (await StoreRoomWraps(scene.RoomId, currentId, first)).Items.Should().OnlyContain(i => i.Error == null);

        var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, files.Select(f => (f, Wrap(Owner.Id))));

        status.Should().Be(200);
        items.Should().Equal((files[0], 409), (files[1], 409));
        (await StoredKeys(files[0], currentId)).Should().Equal(first[0].Item2);
        (await StoredKeys(files[1], currentId)).Should().Equal(first[1].Item2);
        (await AuditRows(RoomWrapsStored)).Should().ContainSingle();
    }

    [Fact]
    public async Task AnotherKey_Is409ForTheCall_AndNothingIsStored()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);

        foreach (var id in new[] { scene.RecoveryKeyId, Guid.NewGuid() })
        {
            (await StoreRoomWraps(scene.RoomId, id, (files[0], Wrap(Owner.Id)))).Status.Should().Be(409);
        }

        (await StoredKeys(files[0], scene.RecoveryKeyId)).Should().ContainSingle();
        (await RowsUnder(currentId)).Should().Be(0);
    }

    [Fact]
    public async Task AfterTheFormerWrapsWereDeleted_TheItemIs404()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        (await DeleteFormerWraps(scene.RecoveryKeyId)).Status.Should().Be(204);

        var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(Owner.Id)));

        status.Should().Be(200);
        items.Should().Equal((files[0], 404));
        (await RowsUnder(currentId)).Should().Be(0);
    }

    [Fact]
    public async Task TheFilesOfAnArchivedRoom_AreCarriedOver()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        await _filesClient.Authenticate(scene.RoomOwner);
        await ArchiveRoomAndWait(scene.RoomId);
        await _filesClient.Authenticate(Owner);

        (await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(Owner.Id)))).Items.Should().Equal((files[0], null));

        (await RowsUnder(currentId)).Should().Be(1);
    }

    /// <summary>
    /// One write comes while the other holds the insert of its wrap: a trigger of the test database keeps the insert for a
    /// few seconds and holds a named lock of the database server meanwhile. The owner makes both calls, as a member of the
    /// room and as a recovery administrator, so neither switches the identity of the other. The trigger and the lock name
    /// one portal, so parallel tests are not touched.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMemberAndAnAdministratorAtOnce_StoreOneWrap_AndTheOtherIsToldSo(bool memberFirst)
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (roomId, _, files) = await OwnerRoomWithFiles(former, files: 1, covered: 1);
        var currentId = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();
        var (ofMember, ofAdministrator) = (Wrap(Owner.Id), Wrap(Owner.Id));
        var trigger = $"test_hold_wrap_store_{TenantId}";
        var marker = $"test_wrap_store_started_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.user_id = '{currentId}' THEN
                    DO GET_LOCK('{marker}', 0);
                    DO SLEEP(4);
                    DO RELEASE_LOCK('{marker}');
                END IF;
            END
            """);
        try
        {
            Task<Written> Member() => WriteFileKeys(files[0], (currentId, ofMember));
            Task<(int Status, List<(int FileId, int? Error)> Items)> Administrator() => StoreRoomWraps(roomId, currentId, (files[0], ofAdministrator));

            Task<Written> member;
            Task<(int Status, List<(int FileId, int? Error)> Items)> administrator;
            if (memberFirst)
            {
                member = Member();
                await SaveStarted(marker);
                administrator = Administrator();
            }
            else
            {
                administrator = Administrator();
                await SaveStarted(marker);
                member = Member();
            }

            var written = await member;
            var (status, items) = await administrator;

            written.Status.Should().Be(200);
            written.AlreadyWritten.Should().Equal(memberFirst ? Array.Empty<Guid>() : new[] { currentId });
            status.Should().Be(200);
            items.Should().Equal((files[0], memberFirst ? 409 : (int?)null));
            (await StoredKeys(files[0], currentId)).Should().Equal(memberFirst ? ofMember : ofAdministrator);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }
    }

    [Fact]
    public async Task TheCallersOfNoRight_AreRefusedBeforeTheBody_AndNothingIsStored()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);

        foreach (var caller in new[] { admin, scene.RoomOwner, scene.Member })
        {
            await _filesClient.Authenticate(caller);
            (await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(caller.Id)))).Status.Should().Be(403);
            (await StoreRoomWraps(scene.RoomId, "{}")).Status.Should().Be(403);
        }

        await _filesClient.Authenticate(null);
        (await StoreRoomWraps(scene.RoomId, "{}")).Status.Should().Be(401);

        (await RowsUnder(currentId)).Should().Be(0);
    }

    [Fact]
    public async Task ThePortalWithoutAKey_AnUnknownRoom_AndAnOrdinaryRoom_AreRefusedBeforeTheBody()
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: false);
        var ordinaryRoomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest ordinary", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;
        await _filesClient.Authenticate(Owner);

        (await StoreRoomWraps(scene.RoomId, "{}")).Status.Should().Be(404, "the portal has no key");

        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await StoreRoomWraps(int.MaxValue, "{}")).Status.Should().Be(404);
        (await StoreRoomWraps(ordinaryRoomId, keyId, [])).Status.Should().Be(400);
    }

    [Fact]
    public async Task WithTheAppOff_TheAnswerIs404_AndNothingIsStored()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        await SetApp(false);
        await _filesClient.Authenticate(Owner);

        (await StoreRoomWraps(scene.RoomId, currentId, (files[0], Wrap(Owner.Id)))).Status.Should().Be(404);

        (await RowsUnder(currentId)).Should().Be(0);
    }
}
