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
/// <c>IdleMemoryTrim</c>: a collection only when the process has made a collection of generation 2 of its own,
/// allocated little over the last period and enough since the previous collection made here; none when the
/// configuration switches it off; a failure stays in the log and is not repeated every period.
/// <c>RunWithTasksAsync</c> starts it.
/// </summary>
public class IdleMemoryTrimTests
{
    private const long Mb = 1024 * 1024;
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);
    private static readonly IdleMemoryTrim.Limits _limits = new(16 * Mb, 256 * Mb);

    [Theory]
    [InlineData(16 * Mb, 256 * Mb, 1, true)]
    [InlineData(0, 256 * Mb, 1, true)]
    [InlineData(16 * Mb + 1, 256 * Mb, 1, false)]
    [InlineData(16 * Mb, 256 * Mb - 1, 1, false)]
    [InlineData(16 * Mb, 256 * Mb, 0, false)]
    [InlineData(16 * Mb, 4096 * Mb, 7, true)]
    public void ShouldCollect_DecidesByTheLimits(long allocatedInPeriod, long allocatedSinceCollection, int gen2Collections, bool expected)
    {
        IdleMemoryTrim.ShouldCollect(allocatedInPeriod, allocatedSinceCollection, gen2Collections, _limits).Should().Be(expected);
    }

    [Theory]
    [InlineData(null, null, 16, 256)]
    [InlineData("64", "512", 64, 512)]
    [InlineData("1", "16", 1, 16)]
    [InlineData("1024", "65536", 1024, 65536)]
    [InlineData("0", "15", 1, 16)]
    [InlineData("-3", "-1", 1, 16)]
    [InlineData("1025", "65537", 1024, 65536)]
    [InlineData("many", "lots", 16, 256)]
    // the idle limit is held to half the minimum: at or above it a busy process would count as idle
    [InlineData("128", "256", 128, 256)]
    [InlineData("129", "256", 128, 256)]
    [InlineData("300", "256", 128, 256)]
    [InlineData("16", "16", 8, 16)]
    public void ReadLimits_ComesFromTheConfigurationWithinItsBounds(string? idleAllocatedMb, string? minAllocatedMb, long expectedIdleMb, long expectedMinMb)
    {
        // Arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [IdleMemoryTrim.IdleAllocatedKey] = idleAllocatedMb,
                [IdleMemoryTrim.MinAllocatedKey] = minAllocatedMb
            })
            .Build();

        // Act
        var limits = IdleMemoryTrim.ReadLimits(configuration, new MessageLogger());

        // Assert
        limits.Should().Be(new IdleMemoryTrim.Limits(expectedIdleMb * Mb, expectedMinMb * Mb));
    }

    [Theory]
    [InlineData("128", 0)]
    [InlineData("129", 1)]
    public void ReadLimits_IdleLimitAboveHalfTheMinimum_IsLoweredWithOneWarning(string idleAllocatedMb, int warnings)
    {
        // Arrange
        var logger = new MessageLogger();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [IdleMemoryTrim.IdleAllocatedKey] = idleAllocatedMb,
                [IdleMemoryTrim.MinAllocatedKey] = "256"
            })
            .Build();

        // Act
        var limits = IdleMemoryTrim.ReadLimits(configuration, logger);

        // Assert
        limits.IdleAllocatedBytes.Should().Be(128 * Mb);
        logger.Entries.Count(e => e.Level == LogLevel.Warning).Should().Be(warnings);
    }

    [Fact]
    public async Task Start_BusyThenIdle_CollectsOnceWhenTheAllocationDrops()
    {
        // Arrange: the counters at the start, after a busy period, after an idle one, after the collection, after two more idle ones
        using var probe = new Probe(At(0), At(300), At(310), At(310), At(320), At(330));
        var time = new ManualTimeProvider();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // Act
        var trim = IdleMemoryTrim.StartAsync(Configuration(), new MessageLogger(), stop.Token, time, probe.Sample, probe.Collect);
        await probe.WaitForSamplesAsync(1);
        time.Tick();
        await probe.WaitForSamplesAsync(2);
        var afterTheBusyPeriod = probe.Collections;
        time.Tick();
        await probe.WaitForSamplesAsync(4);
        var afterTheIdlePeriod = probe.Collections;
        time.Tick();
        await probe.WaitForSamplesAsync(5);
        time.Tick();
        await probe.WaitForSamplesAsync(6);
        await stop.CancelAsync();
        await trim.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        afterTheBusyPeriod.Should().Be(0);
        afterTheIdlePeriod.Should().Be(1);
        probe.Collections.Should().Be(1);
    }

    [Fact]
    public async Task Start_NoCollectionOfGeneration2Yet_DoesNotCollect()
    {
        // Arrange
        using var probe = new Probe(At(0, 0), At(300, 0), At(310, 0));
        var time = new ManualTimeProvider();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // Act
        var trim = IdleMemoryTrim.StartAsync(Configuration(), new MessageLogger(), stop.Token, time, probe.Sample, probe.Collect);
        await probe.WaitForSamplesAsync(1);
        time.Tick();
        await probe.WaitForSamplesAsync(2);
        time.Tick();
        await probe.WaitForSamplesAsync(3);
        await stop.CancelAsync();
        await trim.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        probe.Collections.Should().Be(0);
    }

    [Fact]
    public async Task Start_CollectionFails_LogsItAndWaitsForTheMinimumAgain()
    {
        // Arrange: idle from the first period on, with enough allocated before it; the collection throws
        using var probe = new Probe(At(0), At(300), At(310), At(310), At(320)) { Failure = new InvalidOperationException("no collection") };
        var time = new ManualTimeProvider();
        var logger = new MessageLogger();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // Act
        var trim = IdleMemoryTrim.StartAsync(Configuration(), logger, stop.Token, time, probe.Sample, probe.Collect);
        await probe.WaitForSamplesAsync(1);
        time.Tick();
        await probe.WaitForSamplesAsync(2);
        time.Tick();
        await probe.WaitForSamplesAsync(4);
        time.Tick();
        await probe.WaitForSamplesAsync(5);
        await stop.CancelAsync();
        await trim.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        probe.Collections.Should().Be(1);
        logger.Entries.Should().ContainSingle(r => r.Level == LogLevel.Error && r.Message == "The collection of the idle process failed" && r.Error == probe.Failure);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("off")]
    public void Start_SwitchedOff_StartsNothing(string enabled)
    {
        // Arrange
        using var probe = new Probe();
        var time = new ManualTimeProvider();
        var logger = new MessageLogger();

        // Act
        var trim = IdleMemoryTrim.StartAsync(Configuration(enabled), logger, TestContext.Current.CancellationToken, time, probe.Sample, probe.Collect);

        // Assert
        trim.IsCompletedSuccessfully.Should().BeTrue();
        time.Timers.Should().Be(0);
        probe.Samples.Should().Be(0);
        logger.Entries.Should().ContainSingle(r => r.Level == LogLevel.Information && r.Message == "core:memory:idleTrim:enabled is off: the memory of an idle process is not collected");
    }

    [Fact]
    public async Task RunWithTasks_StartsTheCheck()
    {
        // Arrange: switched off, so that the line it writes then shows that the host asked for it
        var logger = new MessageLogger();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddProvider(new MessageLoggerProvider(logger));
        builder.Configuration[IdleMemoryTrim.EnabledKey] = "false";
        BackgroundServiceFaultWatch.AddBackgroundServiceFaultWatch(builder.Services);
        var app = builder.Build();
        var started = new TaskCompletionSource();
        app.Lifetime.ApplicationStarted.Register(() => started.TrySetResult());

        // Act
        var run = app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(_timeout, TestContext.Current.CancellationToken);
        app.Lifetime.StopApplication();
        await run.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        logger.Entries.Should().Contain(r => r.Message.StartsWith("core:memory:idleTrim:enabled is off", StringComparison.Ordinal));
    }

    private static IdleMemoryTrim.Sample At(long allocatedMb, int gen2Collections = 1)
    {
        return new IdleMemoryTrim.Sample(allocatedMb * Mb, gen2Collections);
    }

    private static IConfiguration Configuration(string? enabled = null)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [IdleMemoryTrim.EnabledKey] = enabled })
            .Build();
    }

    /// <summary>Hands out the prepared counters one by one and counts the collections asked for.</summary>
    private sealed class Probe(params IdleMemoryTrim.Sample[] samples) : IDisposable
    {
        private readonly SemaphoreSlim _taken = new(0);
        private int _waitedFor;

        public int Samples { get; private set; }
        public int Collections { get; private set; }
        public Exception? Failure { get; init; }

        public IdleMemoryTrim.Sample Sample()
        {
            var sample = samples[Math.Min(Samples, samples.Length - 1)];
            Samples++;
            _taken.Release();

            return sample;
        }

        public void Collect()
        {
            Collections++;

            if (Failure != null)
            {
                throw Failure;
            }
        }

        public async Task WaitForSamplesAsync(int count)
        {
            while (_waitedFor < count)
            {
                (await _taken.WaitAsync(_timeout, TestContext.Current.CancellationToken)).Should().BeTrue("the check was to read the counters {0} times", count);
                _waitedFor++;
            }
        }

        public void Dispose()
        {
            _taken.Dispose();
        }
    }

    /// <summary>A clock whose periodic timers fire only when the test says so.</summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];

        public int Timers => _timers.Count;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state);
            _timers.Add(timer);

            return timer;
        }

        public void Tick()
        {
            foreach (var timer in _timers)
            {
                timer.Fire();
            }
        }

        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            private bool _disposed;

            public void Fire()
            {
                if (!_disposed)
                {
                    callback(state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
                _disposed = true;
            }

            public ValueTask DisposeAsync()
            {
                _disposed = true;

                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed record Entry(LogLevel Level, string Message, Exception? Error);

    private sealed class MessageLogger : ILogger
    {
        private readonly ConcurrentQueue<Entry> _entries = new();

        public IReadOnlyCollection<Entry> Entries => _entries;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            _entries.Enqueue(new Entry(logLevel, formatter(state, exception), exception));
        }
    }

    private sealed class MessageLoggerProvider(MessageLogger logger) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => logger;

        public void Dispose()
        {
        }
    }
}
