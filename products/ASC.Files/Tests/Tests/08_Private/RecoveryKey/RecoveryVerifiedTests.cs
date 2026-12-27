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
/// <c>PUT privacyroom/recoveryKey/verified</c> stores the time a verification began, the <c>readOn</c> of its first page of
/// the room list, for the current recovery key; the coverage summary and the room list report it as <c>verifiedOn</c> until
/// the key is replaced. An archived room does not stop it; another key's id is 409, a missing id or time 400.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryVerifiedTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int KeyVerified = 5185;

    /// <summary><c>verifiedOn</c> of the coverage summary and of the room list, read as the portal owner.</summary>
    private async Task<(string? Summary, string? Rooms)> ReportedTimes()
    {
        await _filesClient.Authenticate(Owner);
        var (coverageStatus, coverage) = await Coverage();
        coverageStatus.Should().Be(200);
        var (roomsStatus, rooms) = await RecoveryRoute("rooms");
        roomsStatus.Should().Be(200);

        return (VerifiedOn(coverage), VerifiedOn(rooms));
    }

    [Fact]
    public async Task TheTimeTheVerificationBegan_IsStored_AndTheSummaryAndTheRoomListReportIt()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await ReportedTimes()).Should().Be((null, null));

        var startedOn = await ReadOn();

        var (status, answer) = await Verified(keyId, startedOn);

        status.Should().Be(200);
        answer.GetProperty("id").GetGuid().Should().Be(keyId);
        VerifiedOn(answer).Should().Be(startedOn);
        (await ReportedTimes()).Should().Be((startedOn, startedOn));
    }

    [Fact]
    public async Task NoTime_NoDate_AndATimeToCome_Are400_AndTheStoredTimeStays()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var stored = VerifiedOn((await Verified(keyId)).Answer);

        (await Verified(JsonSerializer.Serialize(new { id = keyId }))).Status.Should().Be(400);
        (await Verified(keyId, "no date")).Status.Should().Be(400);
        (await Verified(keyId, DateTime.UtcNow.AddHours(1).ToString("O", CultureInfo.InvariantCulture))).Status.Should().Be(400);

        (await ReportedTimes()).Should().Be((stored, stored));
    }

    [Fact]
    public async Task AVerificationThatBeganEarlier_ReportedLater_KeepsTheLaterTime()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var earlier = await ReadOn();
        var later = await ReadOn();

        var first = await Verified(keyId, later);
        var second = await Verified(keyId, earlier);

        (first.Status, VerifiedOn(first.Answer)).Should().Be((200, later));
        (second.Status, VerifiedOn(second.Answer)).Should().Be((200, later));
        (await ReportedTimes()).Should().Be((later, later));
        (await AuditRecordsOf(KeyVerified)).Should().Be(1, "the second call stored nothing");
    }

    [Fact]
    public async Task AnArchivedRoom_DoesNotStopIt_AndStaysListed()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var roomId = (await CreatePrivateRoom("Autotest Recovery archived", RoomType.CustomRoom)).Id;
        await ArchiveRoomAndWait(roomId);
        await _filesClient.Authenticate(Owner);

        var (status, answer) = await Verified(keyId);

        status.Should().Be(200);
        VerifiedOn(answer).Should().NotBeNull();
        var (_, rooms) = await RecoveryRoute("rooms");
        rooms.GetProperty("rooms").EnumerateArray().Should().ContainSingle(r => r.GetProperty("roomId").GetInt32() == roomId)
            .Which.GetProperty("archived").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task AnotherKeysId_Is409_AndStoresNothing()
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        (await Verified(former)).Status.Should().Be(409);
        (await Verified(Guid.NewGuid())).Status.Should().Be(409);
        (await Verified(JsonSerializer.Serialize(new { startedOn = await ReadOn() }))).Status.Should().Be(400);

        (await ReportedTimes()).Should().Be((null, null));
    }

    [Fact]
    public async Task TheSummary_ReportsTheTime_AndANewKeyStartsWithoutIt()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var verifiedOn = VerifiedOn((await Verified(keyId)).Answer);
        (await ReportedTimes()).Summary.Should().Be(verifiedOn);

        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        (await ReportedTimes()).Should().Be((null, null));
    }

    [Fact]
    public async Task AListedAdministrator_StoresIt_AndAnAdminOutsideTheList_Is403()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var outsider = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(outsider);
        (await Verified(keyId, AMinuteAgo())).Status.Should().Be(403);
        (await ReportedTimes()).Should().Be((null, null));

        var listed = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(listed.Id)).Status.Should().Be(200);
        await _filesClient.Authenticate(listed);
        var (status, answer) = await Verified(keyId);

        status.Should().Be(200);
        (await ReportedTimes()).Rooms.Should().Be(VerifiedOn(answer));
    }
}
