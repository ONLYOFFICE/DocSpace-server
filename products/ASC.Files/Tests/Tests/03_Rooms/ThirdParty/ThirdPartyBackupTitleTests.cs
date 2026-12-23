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
/// The title of the backup storage account: a re-save must clean it the way the first connection does.
/// </summary>
[Trait("Category", "Rooms")]
public class ThirdPartyBackupTitleTests(
    AspireAppFixture fixture)
    : ThirdPartyTestBase(fixture)
{
    private static ThirdPartyBackupRequestDto NextcloudBackupRequest(string customerTitle)
    {
        return new ThirdPartyBackupRequestDto(
            url: NextcloudUrl,
            login: NextcloudLogin,
            password: NextcloudPassword,
            customerTitle: customerTitle,
            providerKey: "Nextcloud");
    }

    /// <summary>
    /// The first connection cleans the title: the reference for the re-save below.
    /// </summary>
    [Fact]
    public async Task SaveThirdPartyBackup_FirstSaveWithInvalidChars_StoresCleanedTitle()
    {
        // Arrange
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var suffix = Guid.NewGuid().ToString("N");

        // Act
        var folder = (await _thirdPartyApi.SaveThirdPartyBackupAsync(
            NextcloudBackupRequest($"Autotest Backup:{suffix}?"), TestContext.Current.CancellationToken)).Response;

        // Assert
        folder.Title.Should().Be($"Autotest Backup_{suffix}_");
    }

    /// <summary>
    /// Bug 86402: a second <c>saveThirdPartyBackup</c> updates the existing backup account through
    /// <c>UpdateBackupProviderInfoAsync</c> and stores the new title as sent, without the invalid-character cleaning
    /// the first connection and a re-save of an ordinary connection (bug 83303) apply.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86402")]
    public async Task SaveThirdPartyBackup_ReSaveWithInvalidChars_StoresCleanedTitle()
    {
        // Arrange
        RequireNextcloud();
        await _filesClient.Authenticate(Owner);
        var suffix = Guid.NewGuid().ToString("N");
        await _thirdPartyApi.SaveThirdPartyBackupAsync(
            NextcloudBackupRequest(UniqueTitle("Backup")), TestContext.Current.CancellationToken);

        // Act
        await _thirdPartyApi.SaveThirdPartyBackupAsync(
            NextcloudBackupRequest($"Autotest Backup:{suffix}?"), TestContext.Current.CancellationToken);

        // Assert
        var folder = (await _thirdPartyApi.GetBackupThirdPartyAccountAsync(TestContext.Current.CancellationToken)).Response;
        folder.Title.Should().Be($"Autotest Backup_{suffix}_");
    }
}
