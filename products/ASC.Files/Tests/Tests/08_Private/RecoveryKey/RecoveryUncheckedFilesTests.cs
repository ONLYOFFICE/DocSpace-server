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
/// <c>uncheckedFiles</c> of the coverage summary and of the room list: the files whose wrap was stored after the last
/// verification of the key began, every wrapped file while there was none. The dates are compared as moments, whatever time zone
/// the portal is set to.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryUncheckedFilesTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    /// <summary><c>uncheckedFiles</c> of the summary and of the only private room in the list.</summary>
    private async Task<(int Summary, int Room)> Unchecked()
    {
        var (_, coverage) = await Coverage();
        var room = (await RecoveryRoute("rooms")).Answer.GetProperty("rooms").EnumerateArray().Should().ContainSingle().Subject;

        return (coverage.GetProperty("uncheckedFiles").GetInt32(), room.GetProperty("uncheckedFiles").GetInt32());
    }

    [Fact]
    public async Task WithoutAVerification_EveryWrappedFileCounts_AndNoOther()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await OwnerRoomWithFiles(keyId, files: 4, covered: 3);

        (await Unchecked()).Should().Be((3, 3));
    }

    [Fact]
    public async Task AfterAVerification_OnlyTheWrapsStoredSinceCount()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (_, _, files) = await OwnerRoomWithFiles(keyId, files: 3, covered: 2);
        await ExecuteSql($"UPDATE files_file_keys SET create_on = create_on - INTERVAL 1 MINUTE WHERE user_id = '{keyId}';");
        (await Verified(keyId)).Status.Should().Be(200);
        (await Unchecked()).Should().Be((0, 0));

        (await WriteFileKeys(files[2], (keyId, Wrap(Owner.Id)))).Status.Should().Be(200);

        (await Unchecked()).Should().Be((1, 1));
    }

    [Fact]
    public async Task AWrapStoredWhileTheVerificationRuns_Counts_AndAnOlderOneDoesNot()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (_, _, files) = await OwnerRoomWithFiles(keyId, files: 2, covered: 1);
        await ExecuteSql($"UPDATE files_file_keys SET create_on = create_on - INTERVAL 2 SECOND WHERE user_id = '{keyId}';");
        var startedOn = await ReadOn();
        (await WriteFileKeys(files[1], (keyId, Wrap(Owner.Id)))).Status.Should().Be(200);
        // The dates of the wraps have whole seconds: the verification ends in a later one than the wrap was stored in.
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        (await Verified(keyId, startedOn)).Status.Should().Be(200);

        (await Unchecked()).Should().Be((1, 1));
    }

    [Fact]
    public async Task AWrapOfTheSecondOfTheVerification_Counts_AndOneOfTheSecondBeforeDoesNot()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (_, _, files) = await OwnerRoomWithFiles(keyId, files: 2, covered: 2);
        var (status, answer) = await Verified(keyId);
        status.Should().Be(200);
        var second = answer.GetProperty("verifiedOn").GetDateTime().ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        // The portal of a test keeps its dates in UTC.
        await ExecuteSql($"UPDATE files_file_keys SET create_on = '{second}' WHERE user_id = '{keyId}' AND file_id = {files[0]};");
        await ExecuteSql($"UPDATE files_file_keys SET create_on = '{second}' - INTERVAL 1 SECOND WHERE user_id = '{keyId}' AND file_id = {files[1]};");

        (await Unchecked()).Should().Be((1, 1));
    }

    [Fact]
    public async Task APortalNineHoursAheadOfUtc_ComparesTheMoments()
    {
        await _webApiClient.Authenticate(Owner);
        using (var answer = await new RawApiClient(_webApiClient).PutRawAsync("api/2.0/settings/timeandlanguage", """{"lng":"en-US","timeZoneID":"Asia/Tokyo"}""", TestContext.Current.CancellationToken))
        {
            answer.IsSuccessStatusCode.Should().BeTrue();
        }

        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var (_, _, files) = await OwnerRoomWithFiles(keyId, files: 2, covered: 2);
        (await Verified(keyId)).Status.Should().Be(200);
        // The stored date is the portal's: an hour before the verification, and an hour after it.
        await ExecuteSql($"UPDATE files_file_keys SET create_on = UTC_TIMESTAMP() + INTERVAL 8 HOUR WHERE user_id = '{keyId}' AND file_id = {files[0]};");
        await ExecuteSql($"UPDATE files_file_keys SET create_on = UTC_TIMESTAMP() + INTERVAL 10 HOUR WHERE user_id = '{keyId}' AND file_id = {files[1]};");

        (await Unchecked()).Should().Be((1, 1));
    }
}
