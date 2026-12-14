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
/// <c>GET</c> and <c>PUT privacyroom/recoveryKey/pin</c>: every signed-in user keeps one pin record of their own, with or
/// without a recovery key and the private rooms app; it goes with the user. Raw HTTP: the SDK has no method for the
/// routes yet.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyPinTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private static string NewPin(int bytes = 189) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    [Fact]
    public async Task APin_IsStored_Read_AndReplaced()
    {
        var user = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(user);
        var (first, second) = (NewPin(), NewPin());

        (await StorePinValue(first)).Should().Be((200, first));
        (await ReadPin()).Should().Be((200, first));
        (await StorePinValue(second)).Should().Be((200, second));
        (await ReadPin()).Should().Be((200, second));
    }

    [Fact]
    public async Task NothingStored_IsAnsweredWithoutAValue()
    {
        await _filesClient.Authenticate(await InviteMember(EmployeeType.User));

        (await ReadPin()).Should().Be((200, (string?)null));
    }

    [Fact]
    public async Task AnotherUser_ReadsNothingOfIt()
    {
        var (owner, other) = (await InviteMember(EmployeeType.User), await InviteMember(EmployeeType.User));
        await _filesClient.Authenticate(owner);
        (await StorePinValue(NewPin())).Status.Should().Be(200);

        await _filesClient.Authenticate(other);
        (await ReadPin()).Should().Be((200, (string?)null));
    }

    [Fact]
    public async Task AGuest_StoresAndReads()
    {
        await _filesClient.Authenticate(await InviteMember(EmployeeType.Guest));
        var pin = NewPin();

        (await StorePinValue(pin)).Status.Should().Be(200);
        (await ReadPin()).Should().Be((200, pin));
    }

    [Fact]
    public async Task WithThePrivateRoomsAppOff_ThePinStillWorks()
    {
        await _webApiClient.Authenticate(Owner);
        var apps = new DocSpace.API.SDK.Api.Apps.AppsApi(_webApiClient, new Configuration { BasePath = _webApiClient.BaseAddress!.ToString().TrimEnd('/') });
        await apps.SetEnabledAsync("e2e-rooms", new SetAppEnabledRequest(false), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(await InviteMember(EmployeeType.User));
        var pin = NewPin();

        (await StorePinValue(pin)).Status.Should().Be(200);
        (await ReadPin()).Should().Be((200, pin));
    }

    [Fact]
    public async Task OnAPortalWithAKey_ThePinWorksTheSame()
    {
        await CreateRecoveryKeyAsOwner();
        var pin = NewPin();

        (await StorePinValue(pin)).Status.Should().Be(200);
        (await ReadPin()).Should().Be((200, pin));
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        await _filesClient.Authenticate(null);

        (await ReadPin()).Status.Should().Be(401);
        (await StorePinValue(NewPin())).Status.Should().Be(401);
    }

    [Fact]
    public async Task ADeletedUser_LeavesNoPinRecord()
    {
        var user = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(user);
        (await StorePinValue(NewPin())).Status.Should().Be(200);
        (await PinRows(user.Id)).Should().Be(1);

        await TerminateUser(user);
        await _peopleClient.Authenticate(Owner);
        await _userDataApi.StartRemoveAsync(new TerminateRequestDto(user.Id), TestContext.Current.CancellationToken);
        var removal = await PollUntil(
            async () => (await _userDataApi.GetRemoveProgressAsync(user.Id, TestContext.Current.CancellationToken)).Response,
            progress => progress.IsCompleted,
            TimeSpan.FromSeconds(60));
        removal.IsCompleted.Should().BeTrue();
        removal.Error.Should().BeNullOrEmpty();

        (await PinRows(user.Id)).Should().Be(0);
    }

    /// <summary>The settings rows of the pin record of a user, read in the database: no route reads another user's record.</summary>
    private async Task<long> PinRows(Guid userId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM webstudio_settings WHERE TenantID = @tenant AND ID = '6f0b9c1e-3b6a-4e1d-9c57-2a8e4d7b1f30' AND UserID = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", userId.ToString());

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }
}
