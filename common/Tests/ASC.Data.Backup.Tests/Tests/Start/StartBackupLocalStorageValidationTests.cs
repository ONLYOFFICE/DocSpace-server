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
/// POST /api/2.0/backup/startbackup to the server's local disk without the <c>filePath</c> the storage needs. Each case
/// proves the request started nothing.
/// </summary>
/// <remarks>
/// <c>BackupService.StartBackupAsync</c> read <c>storageParams["filePath"]</c> without a check, so a missing key was a
/// KeyNotFoundException, a 500. It is now refused with 400, as a schedule without it already was. The test stack is a
/// standalone installation, where local storage is allowed at all; on a portal that is not one, local storage itself
/// is refused with 400 before the key is read.
/// </remarks>
public class StartBackupLocalStorageValidationTests(
    AspireAppFixture fixture)
    : StartBackupValidationTestBase(fixture)
{
    private static readonly Dictionary<string, Func<StartBackupRequestDto>> _withoutFilePath = new()
    {
        ["a Local request without storageParams"] = () => new StartBackupRequestDto { StorageType = BackupStorageType.Local },
        ["a Local request whose storageParams lack filePath"] = () => new StartBackupRequestDto
        {
            StorageType = BackupStorageType.Local,
            StorageParams = [Item("x", "1")]
        }
    };

    public static TheoryData<string> WithoutFilePathCases => [.. _withoutFilePath.Keys];

    [Theory]
    [MemberData(nameof(WithoutFilePathCases))]
    public async Task StartBackup_LocalWithoutFilePath_ReturnsBadRequestAndStartsNothing(string name)
    {
        // Act
        var rejection = await SendRejectedAsync(_withoutFilePath[name]());

        // Assert
        rejection.Status.Should().Be(400);
    }

    [Fact]
    public async Task StartBackup_LocalWithoutFilePathWhileABackupRuns_ReturnsBadRequest()
    {
        Assert.SkipWhen(
            AspireAppFixture.IsDocker("integration-test"),
            "The running backup writes to a socket of the test process on 127.0.0.1, which the services in containers do not reach.");

        var ct = TestContext.Current.CancellationToken;

        // Arrange
        using var sink = new SilentS3Sink();
        await _webApiClient.Authenticate(Owner);
        var running = await StartHangingBackupAsync(_settingsAuthorizationApi, _backupApi, sink, "running");

        try
        {
            (await sink.WaitForBucketsAsync(1, TimeSpan.FromSeconds(60))).Should().Be(1, "premise: the backup is writing to its storage");

            // Act
            var rejection = await BackupRejection.FromCallAsync(
                () => _backupApi.StartBackupAsync(new StartBackupRequestDto { StorageType = BackupStorageType.Local }, ct));

            // Assert
            var job = (await _backupApi.GetBackupProgressAsync(cancellationToken: ct)).Response;
            job.TaskId.Should().Be(running);
            job.IsCompleted.Should().BeFalse("premise: the backup still ran when the request arrived");
            rejection.Status.Should().Be(400);
        }
        finally
        {
            await _backupApi.CancelBackupAsync(ct);
        }
    }
}
