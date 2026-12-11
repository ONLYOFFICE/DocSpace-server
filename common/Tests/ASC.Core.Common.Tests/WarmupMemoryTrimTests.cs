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
/// <c>WarmupMemoryTrim</c>: no collection unless the configuration switches it on; with it on, one collection when
/// every warm-up left running in the background has ended, however it ended; a failure of the collection stays in
/// the log. <c>RunWithTasksAsync</c> hands it the start-up tasks it does not wait for.
/// </summary>
public class WarmupMemoryTrimTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Start_WarmupsStillRunning_CollectsWhenTheLastOneEnds()
    {
        // Arrange
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        var collections = 0;

        // Act
        var trim = WarmupMemoryTrim.StartAsync(Configuration("true"), [first.Task, second.Task], new RecordingLogger(), () => collections++);
        first.SetResult();
        var afterTheFirst = (collections, trim.IsCompleted);
        second.SetResult();
        await trim.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        afterTheFirst.Should().Be((0, false));
        collections.Should().Be(1);
    }

    [Fact]
    public async Task Start_NoWarmupInTheBackground_CollectsOnce()
    {
        // Arrange
        var collections = 0;

        // Act
        await WarmupMemoryTrim.StartAsync(Configuration("true"), [], new RecordingLogger(), () => collections++).WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        collections.Should().Be(1);
    }

    [Fact]
    public async Task Start_AWarmupFailedAndAnotherWasCanceled_StillCollects()
    {
        // Arrange
        var failed = Task.FromException(new InvalidOperationException("the warm-up failed"));
        var canceled = Task.FromCanceled(new CancellationToken(true));
        var logger = new RecordingLogger();
        var collections = 0;

        // Act
        await WarmupMemoryTrim.StartAsync(Configuration("true"), [failed, canceled], logger, () => collections++).WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert: the failure of a warm-up is not this code's to report
        collections.Should().Be(1);
        logger.Entries.Should().NotContain(entry => entry.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("not a flag")]
    public async Task Start_NotSwitchedOn_DoesNotCollect(string? trimMemory)
    {
        // Arrange
        var collections = 0;

        // Act
        await WarmupMemoryTrim.StartAsync(Configuration(trimMemory), [], new RecordingLogger(), () => collections++).WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        collections.Should().Be(0);
    }

    [Fact]
    public async Task Start_TheCollectionThrows_IsLoggedAndGoesNoFurther()
    {
        // Arrange
        var failure = new InvalidOperationException("the collection failed");
        var logger = new RecordingLogger();

        // Act
        var trim = WarmupMemoryTrim.StartAsync(Configuration("true"), [], logger, () => throw failure);
        await trim.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        trim.IsCompletedSuccessfully.Should().BeTrue();
        logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Error).Which.Exception.Should().BeSameAs(failure);
    }

    [Fact]
    public void Collect_AnObjectOfTheOldestGeneration_IsGoneWhenItReturns()
    {
        // Arrange
        var dropped = DropAnObjectOfTheOldestGeneration();

        // Act
        WarmupMemoryTrim.Collect();

        // Assert
        dropped.IsAlive.Should().BeFalse();
    }

    [Fact]
    public async Task RunWithTasks_AStartupTaskLeftRunning_CollectsOnlyWhenItEnds()
    {
        // Arrange
        var warmup = new TaskCompletionSource();
        var logger = new RecordingLogger();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddProvider(new RecordingProvider(logger));
        builder.Configuration[WarmupMemoryTrim.ConfigurationKey] = "true";
        BackgroundServiceFaultWatch.AddBackgroundServiceFaultWatch(builder.Services);
        builder.Services.AddSingleton<IStartupTask>(new HeldWarmup(warmup.Task));
        var app = builder.Build();
        var started = new TaskCompletionSource();
        app.Lifetime.ApplicationStarted.Register(() => started.TrySetResult());

        // Act: the host starts only after the start-up tasks were run, the one left running included
        var run = app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(_timeout, TestContext.Current.CancellationToken);
        var collectedWhileTheWarmupRan = logger.Has(CollectedMessage);
        warmup.SetResult();
        var collectedAfterIt = await WaitForAsync(() => logger.Has(CollectedMessage));
        app.Lifetime.StopApplication();
        await run.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        collectedWhileTheWarmupRan.Should().BeFalse();
        collectedAfterIt.Should().BeTrue();
    }

    [Fact]
    public async Task RunWithTasks_NothingConfigured_DoesNotCollect()
    {
        // Arrange
        var logger = new RecordingLogger();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddProvider(new RecordingProvider(logger));
        BackgroundServiceFaultWatch.AddBackgroundServiceFaultWatch(builder.Services);
        var app = builder.Build();
        var started = new TaskCompletionSource();
        app.Lifetime.ApplicationStarted.Register(() => started.TrySetResult());

        // Act: with no start-up task left running, a collection would have run before the host started
        var run = app.RunWithTasksAsync(cancellationToken: TestContext.Current.CancellationToken);
        await started.Task.WaitAsync(_timeout, TestContext.Current.CancellationToken);
        var hostStarted = logger.Has("All startup tasks completed");
        app.Lifetime.StopApplication();
        await run.WaitAsync(_timeout, TestContext.Current.CancellationToken);

        // Assert
        hostStarted.Should().BeTrue();
        logger.Has(CollectedMessage).Should().BeFalse();
    }

    private const string CollectedMessage = "The collection after the warm-up took";

    private static async Task<bool> WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + _timeout;

        while (true)
        {
            var met = condition();

            if (met || DateTime.UtcNow >= deadline)
            {
                return met;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    // in a method of its own: a local of the test would keep the object alive in a debug build
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference DropAnObjectOfTheOldestGeneration()
    {
        var survivor = new byte[1024];

        for (var i = 0; i < GC.MaxGeneration; i++)
        {
            GC.Collect();
        }

        GC.GetGeneration(survivor).Should().Be(GC.MaxGeneration);

        return new WeakReference(survivor);
    }

    private static IConfiguration Configuration(string? trimMemory = null)
    {
        var values = new Dictionary<string, string?>();

        if (trimMemory is not null)
        {
            values[WarmupMemoryTrim.ConfigurationKey] = trimMemory;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private sealed class HeldWarmup(Task until) : IStartupTaskNotAwaitable
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default) => until;
    }

    private sealed class RecordingProvider(RecordingLogger logger) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => logger;

        public void Dispose()
        {
        }
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public bool Has(string messageStart)
        {
            lock (Entries)
            {
                return Entries.Exists(entry => entry.Message.StartsWith(messageStart, StringComparison.Ordinal));
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Entries)
            {
                Entries.Add((logLevel, formatter(state, exception), exception));
            }
        }
    }
}
