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
namespace ASC.Core.Common.Tests;

/// <summary>
/// The size in use that a storage counts while it works (<see cref="ASC.Data.Storage.QuotaRunningTotal"/>): the
/// stored size is read once, at the first use, and the thread of the caller is not held while it is read.
/// </summary>
public class QuotaRunningTotalTests
{
    private static readonly TimeSpan _held = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task StoredSizeStillBeingRead_TheCallerGetsItsThreadBack()
    {
        var read = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var total = new ASC.Data.Storage.QuotaRunningTotal(() => read.Task);

        // on a thread of its own: a call that waits for the read in place holds that thread, not the one of the test
        var call = Task.Factory.StartNew(() => total.GetAsync().AsTask(), TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var returned = await Task.WhenAny(call, Task.Delay(_held, TestContext.Current.CancellationToken)) == call;

        read.SetResult(40);

        returned.Should().BeTrue("the call hands out a task and leaves its thread while the stored size is read");
        (await await call).Should().Be(40);
    }

    [Fact]
    public async Task ChangeStillWaitingForTheStoredSize_TheCallerGetsItsThreadBack()
    {
        var read = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var total = new ASC.Data.Storage.QuotaRunningTotal(() => read.Task);

        var call = Task.Factory.StartNew(() => total.AddAsync(2).AsTask(), TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var returned = await Task.WhenAny(call, Task.Delay(_held, TestContext.Current.CancellationToken)) == call;

        read.SetResult(40);

        returned.Should().BeTrue("the call hands out a task and leaves its thread while the stored size is read");
        await await call;
        (await total.GetAsync()).Should().Be(42);
    }

    [Fact]
    public async Task FirstChange_ReadsTheStoredSizeBeforeItIsCounted_AndTheSizeIsReadOnce()
    {
        var reads = 0;
        var total = new ASC.Data.Storage.QuotaRunningTotal(() =>
        {
            Interlocked.Increment(ref reads);

            return Task.FromResult(100L);
        });

        reads.Should().Be(0, "a storage that counts nothing reads nothing");

        await total.AddAsync(5);

        reads.Should().Be(1, "the stored size is taken before the change of this storage is written");

        await total.AddAsync(-2);

        (await total.GetAsync()).Should().Be(103);
        (await total.GetAsync()).Should().Be(103);
        reads.Should().Be(1);
    }

    [Fact]
    public async Task UsesAtTheSameMoment_ReadTheStoredSizeOnce_AndLoseNoChange()
    {
        var reads = 0;
        var read = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var total = new ASC.Data.Storage.QuotaRunningTotal(() =>
        {
            Interlocked.Increment(ref reads);

            return read.Task;
        });

        var changes = Enumerable.Range(0, 64).Select(_ => Task.Run(() => total.AddAsync(3).AsTask(), TestContext.Current.CancellationToken)).ToList();

        read.SetResult(1000);
        await Task.WhenAll(changes);

        (await total.GetAsync()).Should().Be(1000 + 64 * 3);
        reads.Should().Be(1);
    }

    [Fact]
    public async Task ReadOfTheStoredSizeFails_EveryUseFailsWithTheErrorOfTheRead()
    {
        var reads = 0;
        var total = new ASC.Data.Storage.QuotaRunningTotal(() =>
        {
            Interlocked.Increment(ref reads);

            return Task.FromException<long>(new InvalidOperationException("no database"));
        });

        await FluentActions.Awaiting(() => total.GetAsync().AsTask()).Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("no database");
        await FluentActions.Awaiting(() => total.AddAsync(1).AsTask()).Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("no database");
        reads.Should().Be(1);
    }
}
