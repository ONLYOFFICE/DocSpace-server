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
/// <c>GET privacyroom/recoveryKey/coverage</c> (getRecoveryKeyCoverage): the portal owner reads how many encrypted files of
/// the private rooms have a wrap for the recovery key, and the rooms with files without one, a room the owner is not a
/// member of included, by its title and nothing else of it. Raw HTTP: the SDK has no method for the route yet.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyCoverageTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task TwoRooms_OneCovered_GiveTheTotals_AndTheOtherRoomAlone()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await OwnerRoomWithFiles(keyId, files: 2, covered: 2);
        var (roomId, title, _) = await OwnerRoomWithFiles(keyId, files: 3, covered: 1);

        var (status, coverage) = await Coverage();

        status.Should().Be(200);
        coverage.GetProperty("totalFiles").GetInt32().Should().Be(5);
        coverage.GetProperty("uncoveredFiles").GetInt32().Should().Be(2);
        var room = coverage.GetProperty("rooms").EnumerateArray().Should().ContainSingle().Subject;
        room.GetProperty("roomId").GetInt32().Should().Be(roomId);
        room.GetProperty("title").GetString().Should().Be(title);
        room.GetProperty("totalFiles").GetInt32().Should().Be(3);
        room.GetProperty("uncoveredFiles").GetInt32().Should().Be(2);
        room.GetProperty("archived").GetBoolean().Should().BeFalse();
        room.GetProperty("ownerId").GetGuid().Should().Be(Owner.Id);
        room.GetProperty("ownerRemoved").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task AnArchivedRoom_IsMarked_AndStaysInTheTotals()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (roomId, _, _) = await OwnerRoomWithFiles(keyId, files: 2, covered: 1);
        await ArchiveRoomAndWait(roomId);

        var (_, coverage) = await Coverage();

        coverage.GetProperty("totalFiles").GetInt32().Should().Be(2);
        coverage.GetProperty("uncoveredFiles").GetInt32().Should().Be(1);
        coverage.GetProperty("rooms")[0].GetProperty("archived").GetBoolean().Should().BeTrue();
    }

    /// <summary>A room a room admin created, which the portal owner is not a member of.</summary>
    private async Task<(int RoomId, string Title, User Creator)> RoomOfAnotherWithAnUncoveredFile()
    {
        var creator = await InviteWithKeys(EmployeeType.RoomAdmin);
        var title = "Autotest Outside " + Guid.NewGuid().ToString("N")[..6];
        var roomId = (await CreatePrivateRoom(title, RoomType.CustomRoom)).Id;
        await UploadEncryptedFile(roomId, "outside.docx");

        return (roomId, title, creator);
    }

    [Fact]
    public async Task OwnerOutsideTheRoom_ReadsItsTitleInTheSummary_AndNothingElseOfIt()
    {
        await CreateRecoveryKeyAsOwner();
        var (roomId, title, creator) = await RoomOfAnotherWithAnUncoveredFile();

        await _filesClient.Authenticate(Owner);
        var (_, coverage) = await Coverage();

        var room = coverage.GetProperty("rooms").EnumerateArray().Should().ContainSingle().Subject;
        room.GetProperty("roomId").GetInt32().Should().Be(roomId);
        room.GetProperty("title").GetString().Should().Be(title);
        room.GetProperty("ownerId").GetGuid().Should().Be(creator.Id);
        var listed = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.PrivateRooms, cancellationToken: TestContext.Current.CancellationToken)).Response;
        listed.Folders.Select(f => f.Title).Should().NotContain(title);
        var keys = await Assert.ThrowsAsync<ApiException>(() => _privacyRoomApi.GetUserKeysForRoomAsync(roomId, TestContext.Current.CancellationToken));
        keys.ErrorCode.Should().Be(403);
        (await Missing(roomId)).Status.Should().Be(403);
    }

    [Fact]
    public async Task AdminOutsideTheRoom_Gets403_AndNoRoomIsNamed()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await CreateRecoveryKeyAsOwner();
        await RoomOfAnotherWithAnUncoveredFile();

        await _filesClient.Authenticate(admin);
        var (status, coverage) = await Coverage();

        status.Should().Be(403);
        coverage.ValueKind.Should().Be(JsonValueKind.Undefined);
    }

    [Fact]
    public async Task AListedAdministratorOutsideTheRooms_ReadsTheSummaryOfThePortalOwner()
    {
        await CreateRecoveryKeyAsOwner();
        await RoomOfAnotherWithAnUncoveredFile();
        await _filesClient.Authenticate(Owner);
        var (_, ofOwner) = await Coverage();

        await ListedAdmin();
        var (status, ofAdmin) = await Coverage();

        status.Should().Be(200);
        ofAdmin.GetProperty("rooms").GetArrayLength().Should().Be(1);
        ofAdmin.GetRawText().Should().Be(ofOwner.GetRawText());
    }

    [Fact]
    public async Task AMemberOfTheRoom_Gets403()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var member = await KeyedMember(EmployeeType.User);
        var (roomId, _, _) = await OwnerRoomWithFiles(keyId, files: 1, covered: 0);
        await InviteToRoom(roomId, member, FileShare.ContentCreator);

        await _filesClient.Authenticate(member);
        (await Coverage()).Status.Should().Be(403);
    }

    [Fact]
    public async Task APortalWithoutAKey_Gets404()
    {
        await _filesClient.Authenticate(Owner);

        (await Coverage()).Status.Should().Be(404);
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        await CreateRecoveryKeyAsOwner();
        await _filesClient.Authenticate(null);

        (await Coverage()).Status.Should().Be(401);
    }

    [Fact]
    public async Task WithTheAppOff_Is404_AndWithItOnAgainTheSummaryIsBack()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (roomId, title, _) = await OwnerRoomWithFiles(keyId, files: 2, covered: 1);
        await SetApp(false);
        await _filesClient.Authenticate(Owner);

        var raw = new RawApiClient(_filesClient);
        using (var response = await raw.GetAsync("api/2.0/privacyroom/recoveryKey/coverage", TestContext.Current.CancellationToken))
        {
            ((int)response.StatusCode).Should().Be(404);
            (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().NotContain(title);
        }

        await SetApp(true);
        await _filesClient.Authenticate(Owner);
        var (status, coverage) = await Coverage();

        status.Should().Be(200);
        coverage.GetProperty("uncoveredFiles").GetInt32().Should().Be(1);
        coverage.GetProperty("rooms").EnumerateArray().Should().ContainSingle().Which.GetProperty("roomId").GetInt32().Should().Be(roomId);
    }

    private static List<int> Counts(JsonElement element) =>
        [.. new[] { "totalFiles", "uncoveredFiles", "formerKeyFiles" }.Select(name => element.GetProperty(name).GetInt32())];

    [Fact]
    public async Task FilesThatRestOnTheFormerKeyAlone_AreCounted_UntilItsWrapsAreDeleted()
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (roomId, _, files) = await OwnerRoomWithFiles(former, files: 3, covered: 2);
        var (archivedId, _, _) = await OwnerRoomWithFiles(former, files: 1, covered: 1);
        await ArchiveRoomAndWait(archivedId);
        var (_, before) = await Coverage();
        Counts(before).Should().Equal(4, 1, 0);
        Counts(before.GetProperty("rooms")[0]).Should().Equal(3, 1, 0);

        var current = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Response.GetProperty("id").GetGuid();

        var (_, replaced) = await Coverage();
        Counts(replaced).Should().Equal(4, 4, 3);
        replaced.GetProperty("rooms").EnumerateArray().Select(r => (r.GetProperty("roomId").GetInt32(), r.GetProperty("formerKeyFiles").GetInt32()))
            .Should().Equal((roomId, 2), (archivedId, 1));

        (await WriteFileKeys(files[0], (current, Wrap(Owner.Id)))).Status.Should().Be(200);
        var (_, carried) = await Coverage();
        Counts(carried).Should().Equal(4, 3, 2);
        Counts(carried.GetProperty("rooms")[0]).Should().Equal(3, 2, 1);

        (await DeleteFormerWraps(former)).Status.Should().Be(204);
        var (_, finished) = await Coverage();
        Counts(finished).Should().Equal(4, 3, 0);
        Counts(finished.GetProperty("rooms")[0]).Should().Equal(3, 2, 0);
    }
}
