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
/// A change of a room that fails after it was stored counts as made; one that is not in the store is taken back and its
/// failure thrown; one whose state cannot be read tells the undo so. The integration stack cannot make the second read
/// fail, so the decision is tested here.
/// </summary>
public class StoredChangeTests
{
    private readonly List<string> _steps = [];

    [Fact]
    public async Task AChangeThatSucceeds_IsNotReadAgain()
    {
        await StoredChange.RunAsync(() => Task.CompletedTask, () => Read(true), Report, Undo);

        _steps.Should().BeEmpty();
    }

    [Fact]
    public async Task AFailedChange_ThatIsStored_IsReported_AndTheCallGoesOn()
    {
        await StoredChange.RunAsync(Fail, () => Read(true), Report, Undo);

        _steps.Should().Equal("read", "stored anyway: change failed");
    }

    [Fact]
    public async Task AFailedChange_ThatIsNotStored_IsTakenBack_AndThrown()
    {
        var act = () => StoredChange.RunAsync(Fail, () => Read(false), Report, Undo);

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("change failed");
        _steps.Should().Equal("read", "undo, known: True");
    }

    [Fact]
    public async Task AFailedChange_WhoseStateCannotBeRead_TellsTheUndoSo_AndTheFirstFailureIsThrown()
    {
        var act = () => StoredChange.RunAsync(Fail, () => throw new TimeoutException("read failed"), Report, Undo);

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("change failed");
        _steps.Should().Equal("undo, known: False");
    }

    [Fact]
    public async Task WithoutAnUndo_TheFailureIsThrown()
    {
        var act = () => StoredChange.RunAsync(Fail, () => Read(false), Report);

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("change failed");
        _steps.Should().Equal("read");
    }

    private static Task Fail() => throw new InvalidOperationException("change failed");

    private Task<bool> Read(bool stored)
    {
        _steps.Add("read");

        return Task.FromResult(stored);
    }

    private void Report(Exception e) => _steps.Add($"stored anyway: {e.Message}");

    private Task Undo(bool known)
    {
        _steps.Add($"undo, known: {known}");

        return Task.CompletedTask;
    }
}
