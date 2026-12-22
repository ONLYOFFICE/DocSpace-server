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
/// The optional <c>keyId</c> of <c>getRecoveryKeyRoomWraps</c> and <c>getRecoveryKeyFileHeaders</c>: the id of the former
/// key serves the files of the room that have a wrap for it and none for the current key, until its wraps are deleted.
/// Any other id is 404. The event of a read holds the id of the key whose wraps were read.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryFormerWrapsReadTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int HeadersRead = 5183;
    private const int RoomWrapsRead = 5186;

    /// <summary>The wraps of the room as the current caller: the status, the file ids and the makers.</summary>
    private async Task<(int Status, List<int> FileIds, List<Guid> Makers)> Wraps(int roomId, string query = "")
    {
        var (status, answer) = await RecoveryRoute($"rooms/{roomId}/wraps{query}");
        var wraps = status == 200 ? answer.GetProperty("wraps").EnumerateArray().ToList() : [];

        return (status, [.. wraps.Select(w => w.GetProperty("fileId").GetInt32())], [.. wraps.Select(w => w.GetProperty("makerId").GetGuid())]);
    }

    private Task<(int Status, List<(int FileId, byte[] Header)> Headers)> Headers(int roomId, Guid keyId, params IEnumerable<int> fileIds) =>
        RoomHeaders(roomId, JsonSerializer.Serialize(new { fileIds, keyId }));

    /// <summary>The room owner stores a wrap for the current key of the file.</summary>
    private async Task Cover(RecoveryScene scene, int fileId, Guid currentId)
    {
        await _filesClient.Authenticate(scene.RoomOwner);
        (await WriteFileKeys(fileId, (currentId, Wrap(scene.RoomOwner.Id)))).Status.Should().Be(200);
        await _filesClient.Authenticate(Owner);
    }

    [Fact]
    public async Task TheFormerId_ServesTheFilesThatRestOnItAlone_UntilNoneIsLeft()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 3);
        var former = $"?keyId={scene.RecoveryKeyId}";
        await Cover(scene, files[1], currentId);

        var (status, left, makers) = await Wraps(scene.RoomId, former);
        var (headersStatus, headers) = await Headers(scene.RoomId, scene.RecoveryKeyId, files);

        status.Should().Be(200);
        left.Should().Equal(files[0], files[2]);
        makers.Should().Equal(scene.RoomOwner.Id, scene.RoomOwner.Id);
        headersStatus.Should().Be(200);
        headers.Select(h => h.FileId).Should().Equal(files[0], files[2]);

        await Cover(scene, files[0], currentId);
        await Cover(scene, files[2], currentId);

        var (doneStatus, none, _) = await Wraps(scene.RoomId, former);
        doneStatus.Should().Be(200);
        none.Should().BeEmpty("every file has a wrap for the current key");
        (await Headers(scene.RoomId, scene.RecoveryKeyId, files)).Headers.Should().BeEmpty();
    }

    [Fact]
    public async Task ThePagesOfTheFormerKey_LeaveOutTheCoveredFiles()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 4);
        await Cover(scene, files[1], currentId);

        var (_, first) = await RecoveryRoute($"rooms/{scene.RoomId}/wraps?keyId={scene.RecoveryKeyId}&count=2");
        var (_, second) = await RecoveryRoute($"rooms/{scene.RoomId}/wraps?keyId={scene.RecoveryKeyId}&count=2&afterFileId={files[2]}");

        first.GetProperty("wraps").EnumerateArray().Select(w => w.GetProperty("fileId").GetInt32()).Should().Equal(files[0], files[2]);
        first.GetProperty("hasMore").GetBoolean().Should().BeTrue();
        second.GetProperty("wraps").EnumerateArray().Select(w => w.GetProperty("fileId").GetInt32()).Should().Equal(files[3]);
        second.GetProperty("hasMore").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task TheCurrentId_ServesWhatTheCallWithoutItDoes()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 2);
        await Cover(scene, files[0], currentId);

        var (_, without) = await RecoveryRoute($"rooms/{scene.RoomId}/wraps");
        var (_, with) = await RecoveryRoute($"rooms/{scene.RoomId}/wraps?keyId={currentId}");

        with.GetRawText().Should().Be(without.GetRawText());
        without.GetProperty("wraps").EnumerateArray().Select(w => w.GetProperty("fileId").GetInt32()).Should().Equal(files[0]);
        (await Headers(scene.RoomId, currentId, files)).Headers.Select(h => h.FileId).Should().Equal(files[0]);
        (await RoomHeaders(scene.RoomId, files)).Headers.Select(h => h.FileId).Should().Equal(files[0]);
    }

    [Fact]
    public async Task AnUnknownId_AndTheFormerIdAfterItsWrapsWereDeleted_Are404()
    {
        var (scene, files, _) = await RoomToCarryOver(files: 1);

        (await Wraps(scene.RoomId, $"?keyId={Guid.NewGuid()}")).Status.Should().Be(404);
        (await Headers(scene.RoomId, Guid.NewGuid(), files)).Status.Should().Be(404);

        (await DeleteFormerWraps(scene.RecoveryKeyId)).Status.Should().Be(204);

        (await Wraps(scene.RoomId, $"?keyId={scene.RecoveryKeyId}")).Status.Should().Be(404);
        (await Headers(scene.RoomId, scene.RecoveryKeyId, files)).Status.Should().Be(404);
    }

    [Fact]
    public async Task AKeyReplacedBeforeTheLastOne_Is404()
    {
        var oldest = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var former = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();
        var (roomId, _, files) = await OwnerRoomWithFiles(former, files: 1, covered: 1);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        (await Wraps(roomId, $"?keyId={former}")).FileIds.Should().Equal(files);
        (await Wraps(roomId, $"?keyId={oldest}")).Status.Should().Be(404);
        (await Headers(roomId, oldest, files)).Status.Should().Be(404);
    }

    [Fact]
    public async Task AnArchivedRoom_IsServedByTheFormerId()
    {
        var (scene, files, _) = await RoomToCarryOver(files: 1);
        await _filesClient.Authenticate(scene.RoomOwner);
        await ArchiveRoomAndWait(scene.RoomId);
        await _filesClient.Authenticate(Owner);

        (await Wraps(scene.RoomId, $"?keyId={scene.RecoveryKeyId}")).FileIds.Should().Equal(files);
        (await Headers(scene.RoomId, scene.RecoveryKeyId, files)).Headers.Select(h => h.FileId).Should().Equal(files);
    }

    [Fact]
    public async Task AListedAdministrator_IsServed_AndAMemberOfTheRoom_Is403()
    {
        var (scene, files, _) = await RoomToCarryOver(files: 1);
        await ListedAdmin();

        (await Wraps(scene.RoomId, $"?keyId={scene.RecoveryKeyId}")).FileIds.Should().Equal(files);

        await _filesClient.Authenticate(scene.RoomOwner);
        (await Wraps(scene.RoomId, $"?keyId={scene.RecoveryKeyId}")).Status.Should().Be(403);
    }

    [Fact]
    public async Task TheEventOfARead_HoldsTheIdOfTheKeyThatWasRead()
    {
        var (scene, files, currentId) = await RoomToCarryOver(files: 2);
        await Cover(scene, files[1], currentId);
        var room = scene.RoomId.ToString(CultureInfo.InvariantCulture);

        await Wraps(scene.RoomId, $"?keyId={scene.RecoveryKeyId}");
        await Wraps(scene.RoomId);
        await Headers(scene.RoomId, scene.RecoveryKeyId, files);
        await RoomHeaders(scene.RoomId, files);

        foreach (var action in new[] { RoomWrapsRead, HeadersRead })
        {
            // Joined: the rows come in any order, the values of each do not.
            (await AuditRows(action)).Select(r => string.Join('|', JsonSerializer.Deserialize<string[]>(r.Description)!)).Should().BeEquivalentTo(
                $"{room}|1 ({files[0]})|{scene.RecoveryKeyId}",
                $"{room}|1 ({files[1]})|{currentId}");
        }
    }
}
