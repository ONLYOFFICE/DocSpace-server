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

namespace ASC.Files.Tests.Tests._01_Files.Recent;

/// <summary>
/// How long a file stays in the Recent section. The interface promises 90 days ("...stick around for 90
/// days"). The age of a mark cannot be set through the API, so each test rewrites
/// <c>files_tag_link.create_on</c> of the mark and then records another file as recent: the server drops
/// old marks when it saves a mark, not on a schedule.
/// </summary>
[Trait("Category", "Features")]
[Trait("Feature", "Recent")]
public class RecentRetentionTests(
    AspireAppFixture fixture)
    : RecentTestBase(fixture)
{
    /// <summary>The <c>flag</c> of a "recent" row in <c>files_tag</c> (<c>TagType.Recent</c>).</summary>
    private const int RecentTagFlag = 16;

    /// <remarks>
    /// Bug 85872: a mark older than one month is deleted when the next mark of the portal is saved
    /// (<c>TagDao.DeleteTagsBeforeSave</c>), so a file opened 60 days ago is gone from Recent although
    /// the product promises 90 days.
    /// </remarks>
    [Trait("Category", "Bug")]
    [Trait("Bug", "85872")]
    [Fact]
    public async Task Recent_FileOpened60DaysAgo_StaysInRecent()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var oldFile = await CreateFileInMy("Autotest Recent 60 Days.docx", Owner);
        await AddToRecentAndWaitAsync(oldFile);
        await AgeRecentMarkAsync(oldFile.Id, days: 60);
        var newFile = await CreateFileInMy("Autotest Recent Fresh After 60.docx", Owner);

        // Act
        await AddToRecentAndWaitAsync(newFile);

        // Assert
        var recent = await GetRecentAsync();
        recent.Files.Select(f => f.Title).Should().Contain(oldFile.Title);
    }

    [Fact]
    public async Task Recent_FileOpened100DaysAgo_LeavesRecent()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var oldFile = await CreateFileInMy("Autotest Recent 100 Days.docx", Owner);
        await AddToRecentAndWaitAsync(oldFile);
        await AgeRecentMarkAsync(oldFile.Id, days: 100);
        var newFile = await CreateFileInMy("Autotest Recent Fresh After 100.docx", Owner);

        // Act
        await AddToRecentAndWaitAsync(newFile);

        // Assert
        var recent = await GetRecentAsync();
        recent.Files.Select(f => f.Title).Should().NotContain(oldFile.Title);
    }

    private async Task AddToRecentAndWaitAsync(FileDto file)
    {
        await _filesApi.AddFileToRecentAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken);

        var recent = await PollRecentUntil(r => r.Files.Any(f => f.Title == file.Title));
        recent.Files.Select(f => f.Title).Should().Contain(file.Title);
    }

    private async Task AgeRecentMarkAsync(int fileId, int days)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            """
            UPDATE files_tag_link l
            JOIN files_tag t ON t.id = l.tag_id AND t.tenant_id = l.tenant_id
            SET l.create_on = DATE_SUB(UTC_TIMESTAMP(), INTERVAL @days DAY)
            WHERE l.tenant_id = @tenantId AND l.entry_id = @entryId AND t.flag = @flag;
            """;
        command.Parameters.AddWithValue("@days", days);
        command.Parameters.AddWithValue("@tenantId", TenantId);
        command.Parameters.AddWithValue("@entryId", fileId.ToString(CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@flag", RecentTagFlag);

        (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).Should().Be(1);
    }
}
