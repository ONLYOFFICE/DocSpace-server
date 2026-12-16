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
/// How the parse and the import of a Nextcloud backup report their progress stage by stage. Every report is a
/// line of the migration log, <c>{progress} progress: {status}</c>, so the whole sequence is read from there:
/// polling the status would see only some of the values.
/// </summary>
[Trait("Category", "Migration")]
public class MigrationProgressTests(
    AspireAppFixture fixture)
    : MigrationTestBase(fixture)
{
    private const int UserCount = 38;
    private const int GroupCount = 21;

    /// <summary>
    /// The step of a stage was an integer division of the stage's share by the number of items, so it was 0 with
    /// more than 30 users (20 groups) and the progress stood still for the whole stage. The share is now divided
    /// as a fraction.
    /// </summary>
    [Fact]
    [Trait("Bug", "86120")]
    public async Task StartMigration_MoreItemsThanPercentsOfAStage_ProgressGrowsWithEveryItem()
    {
        // Arrange
        var users = await UploadAndParse();

        // Act
        var status = await Import(new MigrationApiInfo(migratorName: "Nextcloud", users: users, importGroups: true, importPersonalFiles: true));

        // Assert
        status.Should().NotBeNull();
        status!.Error.Should().BeEmpty();
        status.Progress.Should().Be(100);
        status.ParseResult.SuccessedUsers.Should().Be(UserCount);

        var log = await ReadLog();
        AssertGrowsEvenly(ReportedProgress(log, "User migration "), 0, 30, UserCount);
        AssertGrowsEvenly(ReportedProgress(log, "Group migration "), 30, 50, GroupCount);
        AssertGrowsEvenly(ReportedProgress(log, "Migrating user files "), 50, 80, UserCount);
    }

    /// <summary>
    /// The parse gives the users of the dump 20 percent, from 60 to 80, and had the same integer division, so with
    /// more than 20 users its progress stood at 60 until all of them were read.
    /// </summary>
    [Fact]
    [Trait("Bug", "86120")]
    public async Task ParseNextcloud_MoreUsersThanPercentsOfTheStage_ProgressGrowsWithEveryUser()
    {
        // Arrange & Act
        await UploadAndParse();

        // Assert
        var reported = ReportedProgress(await ReadLog(), "Data processing...");

        // each user is reported before it is read, so the first report is the start of the stage; the last one, 90,
        // belongs to the groups
        reported.Should().HaveCount(UserCount + 1);
        reported[0].Should().Be(60);
        reported[^1].Should().Be(90);
        AssertGrowsEvenly(reported[1..^1], 60, 80 - 20d / UserCount, UserCount - 1);
    }

    /// <summary>Uploads and parses a backup of <see cref="UserCount"/> new users, each with a file, in <see cref="GroupCount"/> groups.</summary>
    private async Task<List<MigratingApiUser>> UploadAndParse()
    {
        var users = Enumerable.Range(1, UserCount).Select(i => (Uid: $"user{i}", Email: NewEmail())).ToList();

        var backup = new NextcloudBackup();
        foreach (var (uid, email) in users)
        {
            backup.Account(uid, $"{uid} Import", email, "readme.txt");
        }

        for (var i = 1; i <= GroupCount; i++)
        {
            backup.Group($"progressteam{i}", users[i].Uid);
        }

        await UploadBackup("nc.zip", backup.ToZip());
        var parsed = await Parse("Nextcloud");
        parsed!.Error.Should().BeEmpty();
        parsed.ParseResult.Users.Should().HaveCount(UserCount);

        return users.Select(u => Select(u.Uid, u.Email)).ToList();
    }

    private async Task<string> ReadLog()
    {
        // raw HTTP: the SDK's GetMigrationLogs parses the text/plain body as JSON and throws on the first line
        using var response = await _webApiClient.GetAsync("api/2.0/migration/logs", TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The progress values of the log lines whose status starts with <paramref name="status"/>, in order.</summary>
    private static List<double> ReportedProgress(string log, string status)
    {
        return System.Text.RegularExpressions.Regex
            .Matches(log, $@": (\d+[.,]\d+) progress: {System.Text.RegularExpressions.Regex.Escape(status)}")
            .Select(m => double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture))
            .ToList();
    }

    /// <summary>The log rounds a value to two decimals, hence the tolerance.</summary>
    private static void AssertGrowsEvenly(List<double> reported, double from, double to, int count)
    {
        reported.Should().HaveCount(count);
        for (var i = 0; i < count; i++)
        {
            reported[i].Should().BeApproximately(from + (to - from) * (i + 1) / count, 0.011, "report {0} of {1} is one step further", i + 1, count);
        }
    }
}
