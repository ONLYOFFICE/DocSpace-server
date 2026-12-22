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
/// <c>GET privacyroom/recoveryKey/rooms/{roomId}/wraps</c> reads, for a recovery administrator, the wraps for the
/// recovery key of the encrypted files of a room in all its folders, each with the id of its maker read from the wrap,
/// in ascending order of the file id and in pages of at most 200. A file without a wrap and a file of another room are
/// not listed.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryRoomWrapsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private sealed record WrapRow(int FileId, string Wrap, Guid MakerId);

    /// <summary><c>getRecoveryKeyRoomWraps</c> as the portal owner: the status, the wraps and <c>hasMore</c>.</summary>
    private async Task<(int Status, List<WrapRow> Wraps, bool HasMore)> RoomWraps(int roomId, string query = "")
    {
        await _filesClient.Authenticate(Owner);
        var (status, answer) = await RecoveryRoute($"rooms/{roomId}/wraps{query}");

        return status != 200
            ? (status, [], false)
            : (status, [.. answer.GetProperty("wraps").EnumerateArray().Select(w => new WrapRow(
                w.GetProperty("fileId").GetInt32(), w.GetProperty("privateKeyEnc").GetString()!, w.GetProperty("makerId").GetGuid()))],
               answer.GetProperty("hasMore").GetBoolean());
    }

    /// <summary>An encrypted file the room owner uploads into the room, with a wrap the owner made; the wrap is returned.</summary>
    private async Task<(int FileId, string Wrap)> WrappedFile(RecoveryScene scene)
    {
        var wrap = Wrap(scene.RoomOwner.Id);

        return (await FileWithWrap(scene, scene.RoomId, wrap), wrap);
    }

    [Fact]
    public async Task FilesWithAndWithoutAWrap_AreListedWithTheirMakers()
    {
        var scene = await RecoveryRoomOfAnother();
        var (ownerFile, ownerWrap) = await WrappedFile(scene);
        await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);

        var author = await InviteWithKeys(EmployeeType.RoomAdmin);
        await _filesClient.Authenticate(scene.RoomOwner);
        await InviteToRoom(scene.RoomId, author, FileShare.ContentCreator);
        var folder = await CreateSubfolder(scene.RoomId, "inner");
        await _filesClient.Authenticate(author);
        var authorFile = await UploadEncryptedFile(folder.Id, $"inner-{Guid.NewGuid():N}.docx");
        var authorWrap = Wrap(author.Id);
        (await WriteFileKeys(authorFile, (scene.RecoveryKeyId, scene.RecoveryKeyId, authorWrap))).Status.Should().Be(200);

        var (status, wraps, hasMore) = await RoomWraps(scene.RoomId);

        status.Should().Be(200);
        wraps.Should().Equal(new WrapRow(ownerFile, ownerWrap, scene.RoomOwner.Id), new WrapRow(authorFile, authorWrap, author.Id));
        hasMore.Should().BeFalse();
    }

    /// <summary>
    /// The save of the event fails: a trigger of the test refuses the event of this action for this portal, so parallel
    /// tests are not touched. A page without a wrap has no event and is still served.
    /// </summary>
    [Fact]
    public async Task AnEventThatCannotBeSaved_Is500_AndHandsNoWrapOut()
    {
        var scene = await RecoveryRoomOfAnother();
        var (fileId, _) = await WrappedFile(scene);
        var trigger = $"test_fail_wraps_read_{scene.RoomId}";

        await ExecuteSql($"""
            CREATE TRIGGER {trigger} BEFORE INSERT ON audit_events FOR EACH ROW
            BEGIN
                IF NEW.tenant_id = {TenantId} AND NEW.action = 5186 THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'store failure of the test';
                END IF;
            END
            """);
        try
        {
            var (status, wraps, _) = await RoomWraps(scene.RoomId);

            status.Should().Be(500);
            wraps.Should().BeEmpty();
            (await RoomWraps(scene.RoomId, $"?afterFileId={fileId}")).Status.Should().Be(200);
        }
        finally
        {
            await ExecuteSql($"DROP TRIGGER IF EXISTS {trigger};");
        }

        (await RoomWraps(scene.RoomId)).Wraps.Should().ContainSingle();
    }

    [Fact]
    public async Task AFileOfAnotherRoom_IsNotListed()
    {
        var scene = await RecoveryRoomOfAnother();
        var (fileId, wrap) = await WrappedFile(scene);
        await _filesClient.Authenticate(scene.RoomOwner);
        var otherRoomId = (await CreatePrivateRoom("Autotest Recovery other", RoomType.CustomRoom)).Id;
        var otherFile = await FileWithWrap(scene with { RoomId = otherRoomId }, otherRoomId, Wrap(scene.RoomOwner.Id));

        var (status, wraps, _) = await RoomWraps(scene.RoomId);
        var (otherStatus, otherWraps, _) = await RoomWraps(otherRoomId);

        status.Should().Be(200);
        wraps.Should().Equal(new WrapRow(fileId, wrap, scene.RoomOwner.Id));
        otherStatus.Should().Be(200);
        otherWraps.Select(w => w.FileId).Should().Equal(otherFile);
    }

    [Fact]
    public async Task ThreeWraps_InPagesOfTwo()
    {
        var scene = await RecoveryRoomOfAnother();
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add((await WrappedFile(scene)).FileId);
        }

        ids.Sort();

        var (status, first, firstHasMore) = await RoomWraps(scene.RoomId, "?count=2");
        status.Should().Be(200);
        first.Select(w => w.FileId).Should().Equal(ids[0], ids[1]);
        firstHasMore.Should().BeTrue();

        var (_, second, secondHasMore) = await RoomWraps(scene.RoomId, $"?count=2&afterFileId={ids[1]}");
        second.Select(w => w.FileId).Should().Equal(ids[2]);
        secondHasMore.Should().BeFalse();
    }

    [Fact]
    public async Task ACountAtTheLimit_IsServed_AndValuesOutOfRange_Are400()
    {
        var scene = await RecoveryRoomOfAnother();
        var (fileId, _) = await WrappedFile(scene);

        var (status, wraps, _) = await RoomWraps(scene.RoomId, "?count=200");
        status.Should().Be(200);
        wraps.Select(w => w.FileId).Should().Equal(fileId);

        (await RoomWraps(scene.RoomId, "?count=201")).Status.Should().Be(400);
        (await RoomWraps(scene.RoomId, "?count=0")).Status.Should().Be(400);
        (await RoomWraps(scene.RoomId, "?count=-1")).Status.Should().Be(400);
        (await RoomWraps(scene.RoomId, "?afterFileId=-1")).Status.Should().Be(400);
    }

    [Fact]
    public async Task TheRoute_RefusesAnOrdinary_AndAnArchivedRoom_AndAnAdminOutsideTheList()
    {
        var scene = await RecoveryRoomOfAnother();
        await WrappedFile(scene);
        await _filesClient.Authenticate(scene.RoomOwner);
        var ordinaryRoomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest ordinary", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;
        var archivedRoomId = (await CreatePrivateRoom("Autotest Recovery archived", RoomType.CustomRoom)).Id;
        await ArchiveRoom(archivedRoomId);

        (await RoomWraps(ordinaryRoomId)).Status.Should().Be(400);
        (await RoomWraps(archivedRoomId)).Status.Should().Be(403);

        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        (await RecoveryRoute($"rooms/{scene.RoomId}/wraps")).Status.Should().Be(403);
    }
}
