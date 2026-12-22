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
/// The body of <c>setRecoveryKeyRoomWraps</c>: an <c>id</c> and 0 to 200 items, each file named once; otherwise the whole
/// call answers 400 and stores nothing. A failure of the store is the 500 of its item alone.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryWrapsStoreLimitsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TwoHundredItems_AreAnswered_AndTwoHundredAndOne400StoringNothing()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        var unknown = Enumerable.Range(int.MaxValue - 1000, 200).Select(id => (id, Wrap(Owner.Id))).ToList();

        (await StoreRoomWraps(scene.RoomId, currentId, [(files[0], Wrap(Owner.Id)), .. unknown])).Status.Should().Be(400);
        (await RowsUnder(currentId)).Should().Be(0);

        var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, [(files[0], Wrap(Owner.Id)), .. unknown.Skip(1)]);
        status.Should().Be(200);
        items.Should().HaveCount(200);
        items[0].Should().Be((files[0], null));
        items.Skip(1).Should().OnlyContain(i => i.Error == 404);
    }

    [Fact]
    public async Task ABodyThatIsNotWellFormed_Is400StoringNothing()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 1);
        var item = new { fileId = files[0], privateKeyEnc = Wrap(Owner.Id) };
        var bodies = new[]
        {
            JsonSerializer.Serialize(new { id = currentId, wraps = new[] { item, item } }),
            JsonSerializer.Serialize(new { id = currentId }),
            JsonSerializer.Serialize(new { wraps = new[] { item } }),
            JsonSerializer.Serialize(new { id = Guid.Empty, wraps = new[] { item } }),
            JsonSerializer.Serialize(new { id = currentId, wraps = new[] { item, null } }),
            JsonSerializer.Serialize(new { id = currentId, wraps = new object[] { item, new { fileId = "x", item.privateKeyEnc } } }),
            ""
        };

        foreach (var body in bodies)
        {
            (await StoreRoomWraps(scene.RoomId, body)).Status.Should().Be(400, body);
        }

        (await RowsUnder(currentId)).Should().Be(0);
    }

    [Fact]
    public async Task AnEmptyList_IsAnEmptyAnswer()
    {
        var (scene, _, currentId) = await RoomToCarryOver(files: 1);

        var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, []);

        status.Should().Be(200);
        items.Should().BeEmpty();
    }

    [Fact]
    public async Task AFailureOfTheStore_IsThe500OfItsItem_AndTheOthersAreStoredAndRecorded()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 3);
        var trigger = $"test_fail_wrap_store_{TenantId}";
        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON files_file_keys FOR EACH ROW
            BEGIN
                IF NEW.user_id = '{currentId}' AND NEW.file_id = {files[1]} THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            var (status, items) = await StoreRoomWraps(scene.RoomId, currentId, files.Select(f => (f, Wrap(Owner.Id))));

            status.Should().Be(200);
            items.Should().Equal((files[0], null), (files[1], 500), (files[2], null));
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }

        JsonSerializer.Deserialize<string[]>((await AuditRows(5192)).Should().ContainSingle().Which.Description)![1].Should().Be($"2 ({files[0]}, {files[2]})");
        (await StoreRoomWraps(scene.RoomId, currentId, (files[1], Wrap(Owner.Id)))).Items.Should().Equal((files[1], null));
    }
}
