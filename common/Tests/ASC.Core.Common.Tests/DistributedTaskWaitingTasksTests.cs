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
/// The tasks a queue holds in the channel of its process: which of them a reader runs, which a cancel takes out so that they run cancelled, and when
/// the record of one is refreshed so that the cleaner does not take it for left behind.
/// </summary>
public class DistributedTaskWaitingTasksTests
{
    private static readonly DateTime _now = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void TryTake_TaskStillWaiting_IsTakenOnce()
    {
        var waiting = new WaitingTasks();
        var task = new DistributedTask { Id = "a" };
        waiting.Add(task);

        waiting.TryTake(task).Should().BeTrue();
        waiting.TryTake(task).Should().BeFalse();
    }

    [Fact]
    public void Cancel_WaitingTasksOfTheId_AreNotTakenAndOthersAre()
    {
        var waiting = new WaitingTasks();
        var first = new DistributedTask { Id = "a" };
        var second = new DistributedTask { Id = "a" };
        var other = new DistributedTask { Id = "b" };
        waiting.Add(first);
        waiting.Add(second);
        waiting.Add(other);

        waiting.Cancel("a");

        waiting.TryTake(first).Should().BeFalse();
        waiting.TryTake(second).Should().BeFalse();
        waiting.TryTake(other).Should().BeTrue();
    }

    [Fact]
    public void Add_TwoTasksOfOneId_AreKeptApart()
    {
        var waiting = new WaitingTasks();
        var first = new DistributedTask { Id = "a" };
        var second = new DistributedTask { Id = "a" };
        waiting.Add(first);
        waiting.Add(second);

        waiting.TryTake(first).Should().BeTrue();
        waiting.Snapshot().Should().ContainSingle().Which.Should().BeSameAs(second);
    }

    [Fact]
    public void CountWaiting_AddTakeAndCancel_CountsTheTasksOfTheIdStillWaiting()
    {
        var waiting = new WaitingTasks();
        var first = new DistributedTask { Id = "a" };
        var second = new DistributedTask { Id = "a" };
        var other = new DistributedTask { Id = "b" };
        waiting.Add(first);
        waiting.Add(second);
        waiting.Add(other);
        waiting.Add(first);

        waiting.CountWaiting("a").Should().Be(2);

        waiting.TryTake(first);
        waiting.CountWaiting("a").Should().Be(1);

        waiting.Cancel("a");
        waiting.CountWaiting("a").Should().Be(0);
        waiting.CountWaiting("b").Should().Be(1);

        waiting.TryTake(second).Should().BeFalse();
        waiting.CountWaiting("a").Should().Be(0);
    }

    [Fact]
    public void Cancel_IdNothingWaitsUnder_LeavesTheOthersWaiting()
    {
        var waiting = new WaitingTasks();
        var task = new DistributedTask { Id = "a" };
        waiting.Add(task);

        waiting.Cancel("b");

        waiting.CountWaiting("b").Should().Be(0);
        waiting.TryTake(task).Should().BeTrue();
    }

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(31, true)]
    public void IsDue_RecordPublishedHalfTheUnregisterTimeAgo_IsRefreshed(int secondsAgo, bool due)
    {
        WaitingTasks.IsDue(_now.AddSeconds(-secondsAgo), 60, _now).Should().Be(due);
    }
}
