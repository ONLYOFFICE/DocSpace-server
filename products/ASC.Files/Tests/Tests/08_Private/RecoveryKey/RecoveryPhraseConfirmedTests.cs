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
/// <c>setRecoveryKeyPhraseConfirmed</c>, over raw HTTP: the SDK does not have it yet. A recovery administrator
/// confirms the recovery phrase of the active key; the server stores its own time with the key.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryPhraseConfirmedTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int PhraseConfirmed = 5191;

    private async Task<(int Status, JsonElement Answer)> Confirm(object body)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.PutRawAsync("api/2.0/privacyroom/recoveryKey/phraseConfirmed", JsonSerializer.Serialize(body), TestContext.Current.CancellationToken);

        return response.IsSuccessStatusCode
            ? ((int)response.StatusCode, await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken))
            : ((int)response.StatusCode, default);
    }

    /// <summary><c>phraseConfirmedOn</c> in the settings of the current caller, or null.</summary>
    private async Task<DateTimeOffset?> InSettings() =>
        (await RecoveryKeyInSettings())!.Value.TryGetProperty("phraseConfirmedOn", out var value) && value.ValueKind == JsonValueKind.String ? value.GetDateTimeOffset() : null;

    [Fact]
    public async Task AListedAdministrator_StoresTheTimeOfTheServer_AndRecoveryAdministratorsReadIt()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var admin = await ListedAdmin();
        (await InSettings()).Should().BeNull();
        await using var socket = await ConnectSocket(admin);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);

        var (status, answer) = await Confirm(new { id = keyId });

        status.Should().Be(200);
        answer.GetProperty("id").GetGuid().Should().Be(keyId);
        var stored = answer.GetProperty("phraseConfirmedOn").GetDateTimeOffset();
        stored.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTimeOffset.UtcNow.AddSeconds(1));
        (await InSettings()).Should().Be(stored);
        await socket.WaitForAsync("s:change-recovery-key", payload => payload.GetProperty("id").GetGuid() == keyId, cancellationToken: TestContext.Current.CancellationToken);
        var row = (await AuditRows(PhraseConfirmed)).Should().ContainSingle().Which;
        row.UserId.Should().Be(admin.Id);
        row.Description.Should().Contain(keyId.ToString());
        await _filesClient.Authenticate(await InviteContact(EmployeeType.User));
        (await InSettings()).Should().BeNull("the time is for recovery administrators");
    }

    [Fact]
    public async Task AnotherId_NoId_AndNoActiveKey_AreRefused_AndTheTimeStays()
    {
        await _filesClient.Authenticate(Owner);
        (await Confirm(new { id = Guid.NewGuid() })).Status.Should().Be(404);
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await Confirm(new { id = keyId })).Status.Should().Be(200);
        var stored = await InSettings();

        (await Confirm(new { id = Guid.NewGuid() })).Status.Should().Be(409);
        (await Confirm(new { })).Status.Should().Be(400);

        (await InSettings()).Should().Be(stored);
        (await SetKeyState("disable", keyId)).Status.Should().Be(200);
        (await InSettings()).Should().Be(stored, "a disabled key keeps it");
        (await Confirm(new { id = keyId })).Status.Should().Be(404);
        (await AuditRows(PhraseConfirmed)).Should().ContainSingle();
    }

    [Fact]
    public async Task AReplacedKey_StartsWithoutTheTime()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        (await Confirm(new { id = keyId })).Status.Should().Be(200);

        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        (await InSettings()).Should().BeNull();
        (await Confirm(new { id = keyId })).Status.Should().Be(409);
    }

    [Fact]
    public async Task ADocSpaceAdminWhoIsNotListed_Is403()
    {
        var keyId = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await _filesClient.Authenticate(await InviteContact(EmployeeType.DocSpaceAdmin));
        (await Confirm(new { id = keyId })).Status.Should().Be(403);
        await _filesClient.Authenticate(null);
        (await Confirm(new { id = keyId })).Status.Should().Be(401);

        (await AuditRows(PhraseConfirmed)).Should().BeEmpty();
    }
}
