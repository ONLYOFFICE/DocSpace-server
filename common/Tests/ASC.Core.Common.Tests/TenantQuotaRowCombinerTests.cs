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
/// Every write of a portal adds to the portal's quota row, and the database keeps that row locked until the write is
/// committed, so the additions of one portal run one after another. <see cref="TenantQuotaRowCombiner"/> lets the
/// additions that arrive while one is being written go to the database together, as one write with their sum.
/// </summary>
public sealed class TenantQuotaRowCombinerTests
{
    private const int Tenant = 7;
    private const string FilesPath = "/files/";

    [Fact]
    public async Task AddAsync_NothingInFlight_WritesTheRowsOfTheCallerAtOnce()
    {
        var writer = new RecordingWriter();
        var owner = Guid.NewGuid();

        var notStored = await new TenantQuotaRowCombiner().AddAsync(Rows(owner, 10), writer.WriteAsync);

        notStored.Should().BeEmpty();
        writer.Writes.Should().ContainSingle().Which.Should().Equal((owner, 10L), (Guid.Empty, 10L));
    }

    [Fact]
    public async Task AddAsync_CallsThatArriveDuringAWrite_GoOutAsOneWriteWithTheirSum()
    {
        var writer = new RecordingWriter();
        var combiner = new TenantQuotaRowCombiner();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var held = writer.HoldNextWrite();
        var inFlight = combiner.AddAsync(Rows(first, 1), writer.WriteAsync);
        await held.Started;

        // five more additions while the first one is being written: two owners, the portal's row in each
        var waiting = new[] { 10, 20, 30, 40, 50 }.Select((size, i) => combiner.AddAsync(Rows(i % 2 == 0 ? first : second, size), writer.WriteAsync)).ToList();
        waiting.Should().OnlyContain(t => !t.IsCompleted);

        held.Release();
        await inFlight;
        await Task.WhenAll(waiting);

        writer.Writes.Should().HaveCount(2, "the five additions that waited are written together");
        writer.Writes[1].Should().BeEquivalentTo([(first, 90L), (second, 60L), (Guid.Empty, 150L)]);
        writer.Writes[1][^1].Should().Be((Guid.Empty, 150L), "the portal's row is updated last, so its lock is held for the commit only");
    }

    [Fact]
    public async Task AddAsync_CallsThatArriveDuringTheSecondWrite_AreWrittenByAThird()
    {
        var writer = new RecordingWriter();
        var combiner = new TenantQuotaRowCombiner();
        var owner = Guid.NewGuid();

        var firstHeld = writer.HoldNextWrite();
        var first = combiner.AddAsync(Rows(owner, 1), writer.WriteAsync);
        await firstHeld.Started;

        var secondHeld = writer.HoldNextWrite();
        var second = combiner.AddAsync(Rows(owner, 2), writer.WriteAsync);
        firstHeld.Release();
        await first;
        await secondHeld.Started;

        var third = combiner.AddAsync(Rows(owner, 4), writer.WriteAsync);
        var fourth = combiner.AddAsync(Rows(owner, 8), writer.WriteAsync);
        secondHeld.Release();
        await Task.WhenAll(second, third, fourth);

        writer.Writes.Select(w => w[^1]).Should().Equal((Guid.Empty, 1L), (Guid.Empty, 2L), (Guid.Empty, 12L));
    }

    [Fact]
    public async Task AddAsync_RowOfTheSumIsNotStoredYet_EachCallerGetsItsOwnRowBack()
    {
        var writer = new RecordingWriter();
        var combiner = new TenantQuotaRowCombiner();
        var known = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        writer.NotStoredUsers.Add(unknown);

        var held = writer.HoldNextWrite();
        var inFlight = combiner.AddAsync(Rows(known, 1), writer.WriteAsync);
        await held.Started;

        var toKnown = combiner.AddAsync(Rows(known, 10), writer.WriteAsync);
        var toUnknown = combiner.AddAsync(Rows(unknown, 20), writer.WriteAsync);
        var toUnknownAgain = combiner.AddAsync(Rows(unknown, 40), writer.WriteAsync);
        held.Release();
        await inFlight;

        (await toKnown).Should().BeEmpty();
        (await toUnknown).Should().ContainSingle().Which.Should().Match<TenantQuotaRow>(r => r.UserId == unknown && r.Counter == 20);
        (await toUnknownAgain).Should().ContainSingle().Which.Should().Match<TenantQuotaRow>(r => r.UserId == unknown && r.Counter == 40);
    }

    [Fact]
    public async Task AddAsync_TheSharedWriteFails_EveryCallerOfItFailsAndTheNextCallIsWritten()
    {
        var writer = new RecordingWriter();
        var combiner = new TenantQuotaRowCombiner();
        var owner = Guid.NewGuid();

        var held = writer.HoldNextWrite();
        var inFlight = combiner.AddAsync(Rows(owner, 1), writer.WriteAsync);
        await held.Started;

        writer.FailNextWrite = new InvalidOperationException("the database is away");
        var second = combiner.AddAsync(Rows(owner, 2), writer.WriteAsync);
        var third = combiner.AddAsync(Rows(owner, 4), writer.WriteAsync);
        held.Release();
        await inFlight;

        (await Assert.ThrowsAsync<InvalidOperationException>(() => second)).Message.Should().Be("the database is away");
        (await Assert.ThrowsAsync<InvalidOperationException>(() => third)).Message.Should().Be("the database is away");

        (await combiner.AddAsync(Rows(owner, 8), writer.WriteAsync)).Should().BeEmpty();
        writer.Writes[^1].Should().Equal((owner, 8L), (Guid.Empty, 8L));
    }

    [Fact]
    public async Task AddAsync_AnotherPortal_DoesNotWaitForTheWriteOfTheFirst()
    {
        var writer = new RecordingWriter();
        var combiner = new TenantQuotaRowCombiner();
        var owner = Guid.NewGuid();

        var held = writer.HoldNextWrite();
        var inFlight = combiner.AddAsync(Rows(owner, 1), writer.WriteAsync);
        await held.Started;

        var other = await combiner.AddAsync(Rows(owner, 2, tenant: Tenant + 1), writer.WriteAsync);

        other.Should().BeEmpty();
        inFlight.IsCompleted.Should().BeFalse();
        held.Release();
        await inFlight;
    }

    [Fact]
    public void Sum_SeveralOwners_OrdersTheRowsTheSameWayWhateverTheOrderOfTheCalls()
    {
        var a = Guid.Parse("00000000-0000-0000-0000-00000000000a");
        var b = Guid.Parse("00000000-0000-0000-0000-00000000000b");

        var forward = TenantQuotaRowCombiner.Sum([Rows(a, 1), Rows(b, 2)]).Select(r => (r.UserId, r.Counter));
        var backward = TenantQuotaRowCombiner.Sum([Rows(b, 2), Rows(a, 1)]).Select(r => (r.UserId, r.Counter));

        // two processes that lock the rows of the same owners in different orders would wait for each other
        forward.Should().Equal(backward);
        forward.Last().Should().Be((Guid.Empty, 3L));
    }

    private static List<TenantQuotaRow> Rows(Guid owner, long size, int tenant = Tenant)
    {
        return
        [
            new TenantQuotaRow { TenantId = tenant, Path = FilesPath, Counter = size, UserId = Guid.Empty },
            new TenantQuotaRow { TenantId = tenant, Path = FilesPath, Counter = size, UserId = owner }
        ];
    }

    /// <summary>Stands for the transaction of the quota service: records each write, and can hold one or fail one.</summary>
    private sealed class RecordingWriter
    {
        private readonly Lock _lock = new();
        private HeldWrite? _held;

        public List<List<(Guid User, long Counter)>> Writes { get; } = [];
        public HashSet<Guid> NotStoredUsers { get; } = [];
        public Exception? FailNextWrite { get; set; }

        public HeldWrite HoldNextWrite()
        {
            lock (_lock)
            {
                return _held = new HeldWrite();
            }
        }

        public async Task<List<TenantQuotaRow>> WriteAsync(IReadOnlyList<TenantQuotaRow> rows)
        {
            HeldWrite? held;
            Exception? failure;

            lock (_lock)
            {
                held = _held;
                _held = null;
                failure = held == null ? FailNextWrite : null;

                if (failure != null)
                {
                    FailNextWrite = null;
                }
                else
                {
                    Writes.Add(rows.Select(r => (r.UserId, r.Counter)).ToList());
                }
            }

            if (held != null)
            {
                await held.WaitAsync();
            }

            if (failure != null)
            {
                throw failure;
            }

            return rows.Where(r => NotStoredUsers.Contains(r.UserId)).ToList();
        }
    }

    private sealed class HeldWrite
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        public void Release()
        {
            _released.TrySetResult();
        }

        public Task WaitAsync()
        {
            _started.TrySetResult();

            return _released.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }
}
