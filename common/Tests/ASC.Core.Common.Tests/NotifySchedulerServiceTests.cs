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
/// What a replica runs when it takes over from the active one: the active replica has run the occurrences that came due
/// while this one was passive.
/// </summary>
public sealed class NotifySchedulerServiceTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    private readonly NotifyEngine _engine = new(new Context(), NullLoggerFactory.Instance);
    private readonly Replica _replica = new();

    [Fact]
    public async Task TakeOver_OccurrenceOfThePassiveTime_IsNotRunAgain()
    {
        var old = Register(TimeSpan.FromHours(1));
        var recent = Register(TimeSpan.FromSeconds(20));

        await RunAsync(passiveChecks: 1, recent.Task);

        // The previous replica may have stopped before the recent one
        old.Task.IsCompleted.Should().BeFalse();
        _engine.SendMethods.Should().OnlyContain(w => w.ScheduleDate > DateTime.UtcNow);
    }

    [Fact]
    public async Task ActiveFromTheStart_OverdueOccurrence_IsRun()
    {
        var overdue = Register(TimeSpan.FromHours(1));

        await RunAsync(passiveChecks: 0, overdue.Task);

        overdue.Task.IsCompletedSuccessfully.Should().BeTrue();
    }

    [Fact]
    public async Task StateUnknownForAWhile_OverdueOccurrence_IsRun()
    {
        // Not being able to tell is not being passive: no other replica is known to have run it
        _replica.Failures = 1;
        var overdue = Register(TimeSpan.FromHours(1));

        await RunAsync(passiveChecks: 0, overdue.Task);

        overdue.Task.IsCompletedSuccessfully.Should().BeTrue();
    }

    private TaskCompletionSource Register(TimeSpan overdue)
    {
        var run = new TaskCompletionSource();
        var due = DateTime.UtcNow - overdue;
        // Once a day, so that the next occurrence is far from the test
        _engine.RegisterSendMethod(_ => { run.TrySetResult(); return Task.CompletedTask; }, $"{due.Second} {due.Minute} {due.Hour} ? * *");
        _engine.SendMethods[^1].UpdateScheduleDate(due.AddSeconds(-2));

        return run;
    }

    private async Task RunAsync(int passiveChecks, Task awaited)
    {
        _replica.PassiveChecks = passiveChecks;

        await using var provider = new ServiceCollection()
            .AddOptions()
            .AddSingleton<IRegisterInstanceManager<NotifySchedulerService>>(_replica)
            .BuildServiceProvider();

        using var service = new NotifySchedulerService(_engine, NullLogger<NotifyEngine>.Instance, provider.GetRequiredService<IServiceScopeFactory>());

        await service.StartAsync(TestContext.Current.CancellationToken);
        await awaited.WaitAsync(_timeout, TestContext.Current.CancellationToken);
        await service.StopAsync(TestContext.Current.CancellationToken);
    }

    private sealed class Replica : IRegisterInstanceManager<NotifySchedulerService>
    {
        public int PassiveChecks { get; set; }

        public int Failures { get; set; }

        public Task Register() => Task.CompletedTask;

        public Task UnRegister() => Task.CompletedTask;

        public Task<bool> IsActive()
        {
            return Failures-- > 0 ? throw new InvalidOperationException("the database is down") : Task.FromResult(PassiveChecks-- <= 0);
        }
    }
}
