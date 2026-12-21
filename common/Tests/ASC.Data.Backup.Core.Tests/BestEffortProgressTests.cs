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


namespace ASC.Data.Backup.Core.Tests;

/// <summary>
/// <c>BestEffortProgress</c>: the report of progress <c>BackupPortalTask</c> hands to the backup writers, which call
/// it after an entry is in the archive. A report that fails does not reach the writer, and a run of failures is
/// handed on once.
/// </summary>
public class BestEffortProgressTests
{
    [Fact]
    public async Task ReportAsync_ReportThrows_DoesNotThrowAndHandsTheFailureOn()
    {
        // Arrange
        var failure = new InvalidOperationException("the socket service is down");
        var handed = new List<Exception>();
        var progress = new BestEffortProgress(() => throw failure, handed.Add);

        // Act
        var act = progress.ReportAsync;

        // Assert
        await act.Should().NotThrowAsync();
        handed.Should().Equal(failure);
    }

    [Fact]
    public async Task ReportAsync_ReportFailsAfterItsFirstAwait_DoesNotThrow()
    {
        // Arrange
        var handed = new List<Exception>();
        var progress = new BestEffortProgress(async () =>
        {
            await Task.Yield();

            throw new TimeoutException();
        }, handed.Add);

        // Act
        var act = progress.ReportAsync;

        // Assert
        await act.Should().NotThrowAsync();
        handed.Should().ContainSingle().Which.Should().BeOfType<TimeoutException>();
    }

    [Fact]
    public async Task ReportAsync_ReportIsCancelled_TheCancellationReachesTheCaller()
    {
        // Arrange
        var handed = new List<Exception>();
        var progress = new BestEffortProgress(() => throw new OperationCanceledException(), handed.Add);

        // Act
        var act = progress.ReportAsync;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        handed.Should().BeEmpty();
    }

    [Fact]
    public async Task ReportAsync_RunOfFailures_IsHandedOnOnceAndAgainAfterAReportWentThrough()
    {
        // Arrange: fails, fails, fails, goes through, fails, fails
        var outcomes = new Queue<bool>([false, false, false, true, false, false]);
        var reported = 0;
        var handed = new List<Exception>();
        var progress = new BestEffortProgress(() =>
        {
            reported++;

            return outcomes.Dequeue() ? Task.CompletedTask : throw new InvalidOperationException("down");
        }, handed.Add);

        // Act
        for (var i = 0; i < 6; i++)
        {
            await progress.ReportAsync();
        }

        // Assert: every report was attempted; the first failure of each run was handed on
        reported.Should().Be(6);
        handed.Should().HaveCount(2);
    }
}
