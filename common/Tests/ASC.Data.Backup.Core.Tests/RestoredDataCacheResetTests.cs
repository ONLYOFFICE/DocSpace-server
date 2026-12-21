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
/// <c>RestoredDataCacheReset</c>: the reset of what the processes keep in memory, which <c>RestorePortalTask</c>
/// wraps its restore in. A restore that fails or is cancelled after it began to write is followed by a reset, and its
/// own exception is the one that goes on.
/// </summary>
public class RestoredDataCacheResetTests
{
    [Fact]
    public async Task RunAsync_RestoreFailsAfterItWroteData_ResetsOnceAndThrowsTheFailureOfTheRestore()
    {
        // Arrange
        var failure = new IOException("the storage does not answer");
        var resets = 0;
        var handed = new List<Exception>();
        RestoredDataCacheReset reset = null!;
        reset = new RestoredDataCacheReset(() => { resets++; return Task.CompletedTask; }, handed.Add);

        // Act
        var act = () => reset.RunAsync(async () =>
        {
            reset.MarkDataWritten();
            await Task.Yield();

            throw failure;
        });

        // Assert
        (await act.Should().ThrowAsync<IOException>()).Which.Should().BeSameAs(failure);
        resets.Should().Be(1);
        handed.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_RestoreIsCancelledAfterItWroteData_Resets()
    {
        // Arrange
        var resets = 0;
        RestoredDataCacheReset reset = null!;
        reset = new RestoredDataCacheReset(() => { resets++; return Task.CompletedTask; }, _ => { });

        // Act
        var act = () => reset.RunAsync(() =>
        {
            reset.MarkDataWritten();

            throw new OperationCanceledException();
        });

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        resets.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_RestoreFailsBeforeItWroteData_ResetsNothing()
    {
        // Arrange
        var resets = 0;
        var reset = new RestoredDataCacheReset(() => { resets++; return Task.CompletedTask; }, _ => { });

        // Act
        var act = () => reset.RunAsync(() => throw new ArgumentException("not a dump"));

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
        resets.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_ResetFailsAfterAFailedRestore_ThrowsTheFailureOfTheRestoreAndHandsTheOtherOn()
    {
        // Arrange
        var failure = new IOException("the storage does not answer");
        var resetFailure = new TimeoutException("the backplane does not answer");
        var handed = new List<Exception>();
        RestoredDataCacheReset reset = null!;
        reset = new RestoredDataCacheReset(() => throw resetFailure, handed.Add);

        // Act
        var act = () => reset.RunAsync(() =>
        {
            reset.MarkDataWritten();

            throw failure;
        });

        // Assert
        (await act.Should().ThrowAsync<IOException>()).Which.Should().BeSameAs(failure);
        handed.Should().Equal(resetFailure);
    }

    [Fact]
    public async Task RunAsync_RestoreSucceeds_ResetsOnlyWhereTheRestoreAsksForIt()
    {
        // Arrange
        var resets = 0;
        RestoredDataCacheReset reset = null!;
        reset = new RestoredDataCacheReset(() => { resets++; return Task.CompletedTask; }, _ => { });

        // Act
        await reset.RunAsync(async () =>
        {
            reset.MarkDataWritten();
            await reset.ResetAsync();
        });

        // Assert
        resets.Should().Be(1);
    }
}
