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
/// A stored change of the recovery key is recorded whatever follows: a release of the lock that fails after the change
/// was stored is reported, the change is recorded and the call answers; a change that fails records nothing. The
/// integration stack cannot make a release fail, so the order is tested here.
/// </summary>
public class RecoveryKeyChangeOrderTests
{
    [Fact]
    public async Task AReleaseThatFails_StillRecordsAndAnswers()
    {
        var steps = new List<string>();
        var reported = new List<Exception>();

        var result = await RecoveryKeyChangeOrder.RunAsync(
            new Handle(steps, fails: true),
            () => { steps.Add("save"); return Task.FromResult(("new key", true)); },
            key => { steps.Add($"record {key}"); return Task.CompletedTask; },
            reported.Add);

        result.Should().Be("new key");
        steps.Should().Equal("save", "record new key", "release");
        reported.Should().ContainSingle().Which.Message.Should().Be("release failed");
    }

    [Fact]
    public async Task AFailedSave_RecordsNothing()
    {
        var steps = new List<string>();
        var reported = new List<Exception>();

        var act = () => RecoveryKeyChangeOrder.RunAsync<string>(
            new Handle(steps, fails: true),
            () => throw new InvalidOperationException("save failed"),
            key => { steps.Add($"record {key}"); return Task.CompletedTask; },
            reported.Add);

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("save failed");
        steps.Should().Equal("release");
        reported.Should().ContainSingle();
    }

    [Fact]
    public async Task AChangeThatStoredNothing_RecordsNothing_AndReleases()
    {
        var steps = new List<string>();

        var result = await RecoveryKeyChangeOrder.RunAsync(
            new Handle(steps, fails: false),
            () => Task.FromResult(("current key", false)),
            key => { steps.Add($"record {key}"); return Task.CompletedTask; },
            _ => steps.Add("reported"));

        result.Should().Be("current key");
        steps.Should().Equal("release");
    }

    private sealed class Handle(List<string> steps, bool fails) : IDistributedLockHandle
    {
        public ValueTask ReleaseAsync()
        {
            steps.Add("release");

            return fails ? ValueTask.FromException(new InvalidOperationException("release failed")) : ValueTask.CompletedTask;
        }

        public void Release() => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ReleaseAsync();

        public void Dispose() => throw new NotSupportedException();
    }
}
