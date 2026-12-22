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
/// <c>FileIdAllocator</c>: every caller gets an id of its own, taken from a block that one reservation covers; a
/// failed reservation gives out nothing and the next call reserves again; the block size comes from the configuration
/// within its bounds.
/// </summary>
public class FileIdAllocatorTests
{
    [Fact]
    public async Task Next_GivesTheIdsOfABlockInOrderAndReservesWhenItIsUsedUp()
    {
        var reservations = new List<int>();
        var highest = 100;
        var allocator = new FileIdAllocator(4, count =>
        {
            reservations.Add(count);
            highest += count;

            return Task.FromResult(highest);
        });

        var ids = new List<int>();
        for (var i = 0; i < 10; i++)
        {
            ids.Add(await allocator.NextAsync());
        }

        ids.Should().Equal(101, 102, 103, 104, 105, 106, 107, 108, 109, 110);
        reservations.Should().Equal(4, 4, 4);
    }

    [Fact]
    public async Task Next_BlockOfOne_ReservesForEveryId()
    {
        var reservations = 0;
        var highest = 7;
        var allocator = new FileIdAllocator(1, count =>
        {
            reservations++;
            highest += count;

            return Task.FromResult(highest);
        });

        var ids = new[] { await allocator.NextAsync(), await allocator.NextAsync(), await allocator.NextAsync() };

        ids.Should().Equal(8, 9, 10);
        reservations.Should().Be(3);
    }

    [Fact]
    public async Task Next_HighestIdMovedByAnotherWriter_ContinuesAboveIt()
    {
        var lastIds = new Queue<int>([20, 500]);
        var allocator = new FileIdAllocator(2, _ => Task.FromResult(lastIds.Dequeue()));

        var ids = new[] { await allocator.NextAsync(), await allocator.NextAsync(), await allocator.NextAsync(), await allocator.NextAsync() };

        ids.Should().Equal(19, 20, 499, 500);
    }

    [Fact]
    public async Task Next_ParallelCallers_GetDistinctIdsFromAsFewReservationsAsFit()
    {
        const int callers = 500;
        const int blockSize = 16;
        var reservations = 0;
        var highest = 1000;
        var allocator = new FileIdAllocator(blockSize, async count =>
        {
            await Task.Yield();
            Interlocked.Increment(ref reservations);

            return Interlocked.Add(ref highest, count);
        });

        var ids = await Task.WhenAll(Enumerable.Range(0, callers).Select(_ => Task.Run(allocator.NextAsync)));

        ids.Should().OnlyHaveUniqueItems();
        ids.Min().Should().Be(1001);
        ids.Max().Should().Be(1000 + callers);
        reservations.Should().Be(32);
    }

    [Fact]
    public async Task Next_ReservationFails_GivesNothingOutAndTheNextCallReservesAgain()
    {
        var calls = 0;
        var allocator = new FileIdAllocator(8, count =>
        {
            calls++;

            return calls == 1 ? Task.FromException<int>(new InvalidOperationException("no database")) : Task.FromResult(40 + count);
        });

        var failed = async () => await allocator.NextAsync();

        await failed.Should().ThrowAsync<InvalidOperationException>();
        (await allocator.NextAsync()).Should().Be(41);
        (await allocator.NextAsync()).Should().Be(42);
        calls.Should().Be(2);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(100, 16, 116)]
    [InlineData(int.MaxValue - 16, 16, int.MaxValue)]
    public void LastOfBlock_IsTheHighestIdPlusTheBlock(int highestId, int count, int expected)
    {
        FileIdAllocator.LastOfBlock(highestId, count).Should().Be(expected);
        FileIdAllocator.FirstOfBlock(expected, count).Should().Be(highestId + 1);
    }

    [Fact]
    public void LastOfBlock_AboveTheLargestId_Throws()
    {
        var overflow = () => FileIdAllocator.LastOfBlock(int.MaxValue - 15, 16);

        overflow.Should().Throw<OverflowException>();
    }

    [Theory]
    [InlineData(null, 16)]
    [InlineData("64", 64)]
    [InlineData("1", 1)]
    [InlineData("1024", 1024)]
    [InlineData("0", 1)]
    [InlineData("-5", 1)]
    [InlineData("1025", 1024)]
    [InlineData("many", 16)]
    public void BlockSize_ComesFromTheConfigurationWithinItsBounds(string? configured, int expected)
    {
        var values = new Dictionary<string, string?>();
        if (configured != null)
        {
            values[FileIdAllocator.BlockSizeKey] = configured;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var allocator = new FileIdAllocator(null, null, configuration, NullLogger<FileIdAllocator>.Instance);

        allocator.BlockSize.Should().Be(expected);
    }

    [Fact]
    public async Task RepeatOnDuplicateKey_RowWrittenByAnotherProcess_ReservesAgain()
    {
        var calls = 0;

        var last = await FileIdAllocator.RepeatOnDuplicateKeyAsync(() =>
        {
            calls++;

            return calls < FileIdAllocator.ReserveAttempts ? Task.FromException<int>(DuplicateKey()) : Task.FromResult(48);
        });

        last.Should().Be(48);
        calls.Should().Be(3);
    }

    [Fact]
    public async Task RepeatOnDuplicateKey_CollisionOnEveryAttempt_FailsAfterTheLastOne()
    {
        var calls = 0;
        var reserve = async () => await FileIdAllocator.RepeatOnDuplicateKeyAsync(() =>
        {
            calls++;

            return Task.FromException<int>(DuplicateKey());
        });

        await reserve.Should().ThrowAsync<DbUpdateException>();
        calls.Should().Be(3);
    }

    [Fact]
    public async Task RepeatOnDuplicateKey_AnotherFailure_IsNotRepeated()
    {
        var calls = 0;
        var reserve = async () => await FileIdAllocator.RepeatOnDuplicateKeyAsync(() =>
        {
            calls++;

            return Task.FromException<int>(new DbUpdateException("no connection", new TimeoutException()));
        });

        await reserve.Should().ThrowAsync<DbUpdateException>();
        calls.Should().Be(1);
    }

    private static DbUpdateException DuplicateKey()
    {
        return new DbUpdateException("duplicate", new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation));
    }

    [Fact]
    public void FileLockKey_IsOfTheTenantAndTheFile()
    {
        FileDao.GetFileLockKey(1, 20).Should().Be("file_1_20");
        FileDao.GetFileLockKey(1, 20).Should().NotBe(FileDao.GetFileLockKey(12, 0));
        FileDao.GetFileLockKey(1, 20).Should().NotBe(FileIdAllocator.LockKey);
    }

    [Fact]
    public async Task DropBlock_TheIdsLeftOfTheBlockAreGivenUpAndTheNextCallReservesFromTheTable()
    {
        // a restore puts another database in place of the one the block was reserved in
        var highest = 100;
        var allocator = new FileIdAllocator(8, count =>
        {
            highest += count;

            return Task.FromResult(highest);
        });

        var before = new[] { await allocator.NextAsync(), await allocator.NextAsync() };
        highest = 40;
        allocator.DropBlock();
        var after = new[] { await allocator.NextAsync(), await allocator.NextAsync() };

        before.Should().Equal(101, 102);
        after.Should().Equal(41, 42);
    }

    [Fact]
    public async Task DropBlock_Once_GivesUpOneBlockOnly()
    {
        var reservations = 0;
        var highest = 100;
        var allocator = new FileIdAllocator(4, count =>
        {
            reservations++;
            highest += count;

            return Task.FromResult(highest);
        });

        await allocator.NextAsync();
        allocator.DropBlock();
        await allocator.NextAsync();
        await allocator.NextAsync();

        reservations.Should().Be(2);
    }

    [Fact]
    public async Task Next_ReservationOfAnotherCallerDoesNotEnd_FailsAfterTheGateTimeoutAndTheFirstCallerStillGetsItsId()
    {
        var reservation = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var allocator = new FileIdAllocator(4, _ => reservation.Task, TimeSpan.FromMilliseconds(200));

        var first = allocator.NextAsync();
        var second = async () => await allocator.NextAsync();

        (await second.Should().ThrowAsync<DistributedLockException>()).Which.LockStatus.Should().Be(LockStatus.NotAcquired);
        first.IsCompleted.Should().BeFalse();

        reservation.SetResult(20);
        (await first).Should().Be(17);
        (await allocator.NextAsync()).Should().Be(18);
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData("00:02:00", 120)]
    [InlineData("00:00:05", 30)]
    [InlineData("02:00:00", 3600)]
    public void ReadGateTimeout_IsTheConfiguredWaitForALock_From30SecondsToAnHour(string? configured, int expectedSeconds)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [FileIdAllocator.LockTimeoutKey] = configured })
            .Build();

        FileIdAllocator.ReadGateTimeout(configuration, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance).Should().Be(TimeSpan.FromSeconds(expectedSeconds));
    }
}
