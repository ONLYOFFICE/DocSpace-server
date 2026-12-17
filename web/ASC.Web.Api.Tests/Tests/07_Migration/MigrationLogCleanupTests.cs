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

namespace ASC.Web.Api.Tests.Tests._07_Migration;

/// <summary>
/// The logs of the data import in the storage. A log can be downloaded only while the portal holds its job, so it is
/// deleted with the job; before that every parse and every import left one behind.
/// </summary>
[Trait("Category", "Migration")]
[Trait("Bug", "86188")]
public class MigrationLogCleanupTests(
    AspireAppFixture fixture)
    : MigrationTestBase(fixture)
{
    private string _email = null!;

    [Fact]
    public async Task StartMigration_AfterAParse_LeavesOnlyTheLogOfTheImport()
    {
        // Arrange
        await UploadAndParse();
        var parseLog = GetLogs().Should().ContainSingle().Subject;

        // Act
        await ImportAlice();

        // Assert
        var importLog = GetLogs().Should().ContainSingle().Subject;
        importLog.Should().NotBe(parseLog);
        (await DownloadLog()).Should().Be(await File.ReadAllTextAsync(importLog, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClearMigration_AfterAnImport_DeletesTheLog(bool finish)
    {
        // Arrange
        await UploadAndParse();
        await ImportAlice();
        GetLogs().Should().ContainSingle();

        // Act
        if (finish)
        {
            await _migrationApi.FinishMigrationAsync(new FinishDto(false), TestContext.Current.CancellationToken);
        }
        else
        {
            await _migrationApi.ClearMigrationAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        (await WaitFor(GetLogs, logs => logs.Length == 0)).Should().BeEmpty();
        (await WaitForStatus(s => s == null)).Should().BeNull();
    }

    [Fact]
    public async Task CancelMigration_AfterAParse_DeletesTheLog()
    {
        // Arrange
        await UploadAndParse();
        GetLogs().Should().ContainSingle();

        // Act
        await _migrationApi.CancelMigrationAsync(TestContext.Current.CancellationToken);

        // Assert
        (await WaitFor(GetLogs, logs => logs.Length == 0)).Should().BeEmpty();
        (await WaitForStatus(s => s == null)).Should().BeNull();
    }

    /// <summary>
    /// A clear leaves the job of a parse on the portal, so its log has to stay too. The clear deletes the upload last,
    /// which shows that it is over.
    /// </summary>
    [Fact]
    public async Task ClearMigration_AfterAParse_KeepsTheLogOfTheJob()
    {
        // Arrange
        await UploadAndParse();
        var upload = GetUploadFolder();
        var log = GetLogs().Should().ContainSingle().Subject;

        // Act
        await _migrationApi.ClearMigrationAsync(TestContext.Current.CancellationToken);
        (await WaitFor(() => Directory.Exists(upload), exists => !exists)).Should().BeFalse();

        // Assert
        GetLogs().Should().Equal(log);
        (await DownloadLog()).Should().NotBeEmpty();
    }

    /// <summary>The log names the users and the files of the portal, so it goes with the portal.</summary>
    [Fact]
    public async Task DeletePortal_AfterAParse_DeletesTheLog()
    {
        // Arrange
        await UploadAndParse();
        GetLogs().Should().ContainSingle();

        // Act: hidden from the API document, so it is called over raw HTTP
        using var response = await _webApiClient.DeleteAsync("api/2.0/portal/deleteportalimmediately", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await WaitFor(GetLogs, logs => logs.Length == 0)).Should().BeEmpty();
    }

    /// <summary>
    /// The end of the job used to be lost with its log: the status stayed unfinished, and no other job could start.
    /// A file in the place of the folder of the logs makes the save fail.
    /// </summary>
    [Fact]
    public async Task Parse_LogIsNotSaved_JobEnds()
    {
        // Arrange
        Directory.CreateDirectory(GetPortalStorage("log"));
        await File.WriteAllTextAsync(GetPortalStorage("log", "migration"), "not a folder", TestContext.Current.CancellationToken);

        // Act
        await UploadAndParse();

        // Assert
        (await WaitForStatus(s => s != null))!.IsCompleted.Should().BeTrue();
        using var log = await _webApiClient.GetAsync("api/2.0/migration/logs", TestContext.Current.CancellationToken);
        log.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// A log that cannot be deleted stops neither the import that starts nor the clear, which deletes the upload after
    /// the log.
    /// </summary>
    [Fact]
    public async Task StartAndClearMigration_LogInUse_GoOnWithoutDeletingIt()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "An open file does not stop its deletion here");

        // Arrange
        await UploadAndParse();
        var parseLog = GetLogs().Should().ContainSingle().Subject;
        var upload = GetUploadFolder();

        // Act
        await using (File.OpenRead(parseLog))
        {
            await ImportAlice();
        }

        var logs = GetLogs();

        await using (File.OpenRead(logs.Single(l => l != parseLog)))
        {
            await _migrationApi.ClearMigrationAsync(TestContext.Current.CancellationToken);
            (await WaitFor(() => Directory.Exists(upload), exists => !exists)).Should().BeFalse();
        }

        // Assert
        logs.Should().HaveCount(2).And.Contain(parseLog);
        GetLogs().Should().BeEquivalentTo(logs);
    }

    private async Task UploadAndParse()
    {
        _email = NewEmail();
        await UploadBackup("nc.zip", new NextcloudBackup().Account("alice", "Alice Import", _email).ToZip());
        (await Parse("Nextcloud"))!.Error.Should().BeEmpty();
    }

    private async Task ImportAlice()
    {
        var info = new MigrationApiInfo(migratorName: "Nextcloud", users: [Select("alice", _email)]);
        (await Import(info))!.Error.Should().BeEmpty();
    }

    private string[] GetLogs()
    {
        var folder = GetPortalStorage("log", "migration");

        return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }

    /// <summary>The SDK reads the plain text body as JSON and throws, so the log is read over raw HTTP.</summary>
    private async Task<string> DownloadLog()
    {
        using var response = await _webApiClient.GetAsync("api/2.0/migration/logs", TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }
}
