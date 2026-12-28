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

namespace ASC.Data.Backup.Tests.Tests.Start;

/// <summary>
/// POST /api/2.0/backup/startbackup to an S3 target: the <c>serviceurl</c> comes from the request, so an address that
/// points inside the deployment has to be refused before the backup service opens a connection to it, as the AI
/// provider <c>baseUrl</c> is. Only the loopback address is used: a custom <c>serviceurl</c> is a normal feature of
/// S3-compatible storages, so an unresolvable public name proves nothing, while the loopback is the service's own host,
/// never a storage.
/// </summary>
public class StartBackupS3ServiceUrlTests(
    AspireAppFixture fixture)
    : BackupFunctionalTestBase(fixture)
{
    /// <summary>
    /// Bug 86280: the request was accepted with 200, the backup service dialled the address, and the job error gave the
    /// host and port back (<c>Connection refused (127.0.0.1:1)</c>).
    /// </summary>
    [Theory]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86280")]
    [InlineData("http://127.0.0.1:1/")]
    [InlineData("http://127.0.0.1:2/")]
    public async Task StartBackup_LoopbackServiceUrlOfAnS3Target_IsRefusedBeforeTheServiceConnects(string serviceUrl)
    {
        // Arrange: synthetic S3 keys, so the request reaches the service url
        await _webApiClient.Authenticate(Owner);
        await _settingsAuthorizationApi.SaveAuthKeysAsync(
            new SaveAuthKeysRequestDto
            {
                Name = "s3",
                Props = [new AuthKeyRequest("acesskey", "AUTOTESTKEY"), new AuthKeyRequest("secretaccesskey", "AUTOTESTSECRET")]
            },
            TestContext.Current.CancellationToken);
        await ActAsAsync(BackupCaller.Owner);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _backupApi.StartBackupAsync(
                new StartBackupRequestDto
                {
                    StorageType = BackupStorageType.ThirdPartyConsumer,
                    StorageParams =
                    [
                        new ItemKeyValuePairObjectObject("module", "s3"),
                        new ItemKeyValuePairObjectObject("bucket", "autotest-bucket"),
                        new ItemKeyValuePairObjectObject("region", "us-east-1"),
                        new ItemKeyValuePairObjectObject("serviceurl", serviceUrl),
                        new ItemKeyValuePairObjectObject("forcepathstyle", "false"),
                        new ItemKeyValuePairObjectObject("usehttp", "false")
                    ]
                },
                TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400, "the request is refused up front");
        exception.ErrorContent!.ToString().Should().NotContain("127.0.0.1", "the error does not give the host and port back");
    }
}
