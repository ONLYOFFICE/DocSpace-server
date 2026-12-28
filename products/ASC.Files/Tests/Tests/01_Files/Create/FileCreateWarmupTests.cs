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

namespace ASC.Files.Tests.Tests._01_Files.Create;

/// <summary>
/// The warm-up of the file creation that ASC.Files runs when it starts (<c>WarmupFileCreationStartupTask</c>). Its steps
/// repeat code of the creation by hand, and a step that fails is only a warning in the log: without these tests the
/// first document would become slow again and nothing would say so.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "Files")]
public partial class FileCreateWarmupTests(AspireAppFixture fixture)
{
    private static readonly string[] _steps = ["sign in", "services", "template", "checks", "rows", "answer", "request"];

    // the longest a service answers /ready with 503 because of its warm-up (WarmupState.Limit)
    private static readonly TimeSpan _warmupLimit = TimeSpan.FromMinutes(3);

    [Fact]
    public async Task Start_EveryStepOfTheWarmupSucceeds()
    {
        var results = await WaitForWarmupAsync();

        results.Should().BeEquivalentTo(_steps.Select(step => $"{step} took"), "a step that failed leaves its code cold for the first user");
    }

    [Fact]
    public async Task Start_WarmupLeavesNoRows()
    {
        await WaitForWarmupAsync();

        // the rows belong to no portal, so no API call would show them
        await using var connection = await fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 'files_file' FROM files_file WHERE id = -1
            UNION ALL SELECT 'files_folder' FROM files_folder WHERE tenant_id = -1 AND title = 'warmup.docx'
            UNION ALL SELECT 'files_bunch_objects' FROM files_bunch_objects WHERE tenant_id = -1 AND right_node LIKE 'files/warmup/%'
            """;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);

        var tables = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            tables.Add(reader.GetString(0));
        }

        tables.Should().BeEmpty("the warm-up rolls its rows back");
    }

    /// <summary>
    /// What the log says about each step, such as "rows took", once all steps have succeeded, one has failed or the time is
    /// up. The suites of one checkout write to the same log, so one that runs at the same time can repeat a result.
    /// </summary>
    private async Task<List<string>> WaitForWarmupAsync()
    {
        var deadline = DateTime.UtcNow.Add(_warmupLimit);

        while (true)
        {
            var lines = await fixture.FindLogLinesAsync("files", "Warm-up of the file creation: ");
            var results = lines.Select(line => StepResult().Match(line).Value).Distinct().ToList();
            if (results.Count(result => result.EndsWith("took", StringComparison.Ordinal)) >= _steps.Length
                || results.Exists(result => result.EndsWith("failed", StringComparison.Ordinal))
                || DateTime.UtcNow >= deadline)
            {
                return results;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    [GeneratedRegex("(?<=Warm-up of the file creation: ).+? (took|failed)")]
    private static partial Regex StepResult();
}
