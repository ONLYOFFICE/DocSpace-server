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
/// A bulk write of group memberships and the reset of what the cache keeps of them
/// (<see cref="CachedUserService.WriteThenResetAsync"/>): the cache is reset after the write, also after one that
/// failed, and a reset that fails then does not hide why the write failed.
/// </summary>
public class CachedUserGroupRefsWriteTests
{
    [Fact]
    public async Task WriteThenReset_WriteSucceeds_ResetsAfterIt()
    {
        List<string> steps = [];

        await CachedUserService.WriteThenResetAsync(() => Step(steps, "write"), () => Step(steps, "reset"), _ => steps.Add("reset failed"));

        steps.Should().Equal("write", "reset");
    }

    [Fact]
    public async Task WriteThenReset_WriteFails_ResetsAndThrowsTheFailureOfTheWrite()
    {
        List<string> steps = [];

        var run = () => CachedUserService.WriteThenResetAsync(() => throw new InvalidOperationException("the batch was refused"), () => Step(steps, "reset"), _ => steps.Add("reset failed"));

        (await run.Should().ThrowAsync<InvalidOperationException>()).WithMessage("the batch was refused");
        steps.Should().Equal("reset");
    }

    [Fact]
    public async Task WriteThenReset_WriteAndResetFail_ThrowsTheFailureOfTheWriteAndReportsTheReset()
    {
        List<Exception> resetFailures = [];

        var run = () => CachedUserService.WriteThenResetAsync(() => throw new InvalidOperationException("the batch was refused"), () => throw new TimeoutException("the cache does not answer"), resetFailures.Add);

        (await run.Should().ThrowAsync<InvalidOperationException>()).WithMessage("the batch was refused");
        resetFailures.Should().ContainSingle().Which.Should().BeOfType<TimeoutException>();
    }

    /// <summary>After a write that took effect the caller has to learn that the cache may still hold the old memberships.</summary>
    [Fact]
    public async Task WriteThenReset_ResetFailsAfterAWriteThatSucceeded_ThrowsTheFailureOfTheReset()
    {
        var run = () => CachedUserService.WriteThenResetAsync(() => Task.CompletedTask, () => throw new TimeoutException("the cache does not answer"), _ => { });

        await run.Should().ThrowAsync<TimeoutException>();
    }

    private static Task Step(List<string> steps, string step)
    {
        steps.Add(step);

        return Task.CompletedTask;
    }
}
