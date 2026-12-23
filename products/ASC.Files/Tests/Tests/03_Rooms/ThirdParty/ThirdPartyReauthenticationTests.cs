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

namespace ASC.Files.Tests.Tests._03_Rooms.ThirdParty;

/// <summary>
/// POST /files/thirdparty with a <c>providerId</c> (SEC-014): a re-authentication names the account by its id and the stored
/// password stays on the portal. If the request could change the server address without sending a password, the portal would hand
/// the stored password to whatever host the caller names. What is asserted is the part the API shows: each such call is refused
/// and the account is exactly as it was, with its folder still readable by the stored credentials. That the portal sent nothing
/// to the other host cannot be seen without a listener of ours; the host used is under <c>.invalid</c>, which never resolves.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Requires", "Nextcloud")]
[Collection("Nextcloud")]
public class ThirdPartyReauthenticationTests(
    AspireAppFixture fixture)
    : ThirdPartyTestBase(fixture)
{
    private const string Elsewhere = "https://attacker.invalid/remote.php/dav/files/autotest/";

    public static TheoryData<string, bool, bool, int> Attempts => new()
    {
        { "another address, the login and no password", true, false, 400 },
        { "another address and no credentials at all", false, false, 400 },
        { "another address, the login and a wrong password", true, true, 403 }
    };

    [Theory]
    [MemberData(nameof(Attempts))]
    public async Task SaveThirdParty_ResavingWithAnotherServerAddressAndNoPassword_IsRefusedAndChangesNothing(string name, bool withLogin, bool withWrongPassword, int expected)
    {
        // Arrange
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var connection = await ConnectNextcloud("Autotest Readdress");
        var providerId = connection.ProviderId!.Value;

        async Task<string> AccountOf()
        {
            var accounts = (await _thirdPartyApi.GetThirdPartyAccountsAsync(TestContext.Current.CancellationToken)).Response;

            return JsonSerializer.Serialize(accounts.Single(a => a.ProviderId == providerId));
        }

        var before = await AccountOf();
        var folder = await Record.ExceptionAsync(async () => await _foldersApi.GetFolderByFolderIdAsync(connection.Id, cancellationToken: TestContext.Current.CancellationToken));
        folder.Should().BeNull("setup: the stored credentials work");

        // Act
        var refusal = await Record.ExceptionAsync(
            async () => await _thirdPartyApi.SaveThirdPartyAsync(
                new ThirdPartyRequestDto(
                    url: Elsewhere,
                    login: withLogin ? NextcloudLogin : null!,
                    password: withWrongPassword ? "autotest-wrong-password" : null!,
                    customerTitle: "Autotest Readdress",
                    providerKey: "Nextcloud",
                    providerId: providerId),
                TestContext.Current.CancellationToken));

        // Assert - state first, then the status
        (await AccountOf()).Should().Be(before, $"{name}: the account is unchanged");
        (await Record.ExceptionAsync(async () => await _foldersApi.GetFolderByFolderIdAsync(connection.Id, cancellationToken: TestContext.Current.CancellationToken)))
            .Should().BeNull($"{name}: the stored credentials still work");
        refusal.Should().BeOfType<ApiException>($"{name}: refused").Which.ErrorCode.Should().Be(expected);
    }

    /// <summary>The control: the same account re-authenticates with its own address and full credentials.</summary>
    [Fact]
    public async Task SaveThirdParty_ResavingWithTheOwnAddressAndFullCredentials_IsAccepted()
    {
        // Arrange
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var connection = await ConnectNextcloud("Autotest Readdress Control");

        // Act
        var request = NextcloudRequest("Autotest Readdress Control");
        request.ProviderId = connection.ProviderId!.Value;
        var saved = await _thirdPartyApi.SaveThirdPartyAsync(request, TestContext.Current.CancellationToken);

        // Assert
        saved.Response.ProviderId.Should().Be(connection.ProviderId);
    }
}
