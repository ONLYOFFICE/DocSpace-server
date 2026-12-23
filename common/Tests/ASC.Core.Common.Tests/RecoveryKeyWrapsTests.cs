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
/// The wraps of one call for the recovery key are stored under one lock and one read of the key, taken with the first
/// wrap; a failed read costs its wrap alone, a lock that is not taken every wrap of the call, and a release that fails is reported. The
/// integration stack can make neither fail, so they are tested here.
/// </summary>
public class RecoveryKeyWrapsTests
{
    private readonly RecoveryKeySettings _key = new() { Id = Guid.NewGuid(), PublicKey = "key", State = RecoveryKeyState.Active };
    private readonly List<string> _steps = [];

    [Fact]
    public async Task ThreeWraps_TakeOneLock_AndReleaseItAfterTheLast()
    {
        await using (var wraps = Wraps())
        {
            (await wraps.StoreAsync(_key.Id, Store(true))).Should().BeTrue();
            (await wraps.StoreAsync(_key.Id, Store(false))).Should().BeFalse();
            (await wraps.StoreAsync(_key.Id, Store(true))).Should().BeTrue();
        }

        _steps.Should().Equal("lock", "read", "store", "store", "store", "release");
    }

    [Fact]
    public async Task ACallWithoutAWrap_TakesNoLock()
    {
        await using (Wraps())
        {
        }

        _steps.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherOrADisabledKey_StoresNothing(bool disabled)
    {
        await using (var wraps = Wraps(key: disabled ? _key with { State = RecoveryKeyState.Disabled } : _key))
        {
            (await wraps.StoreAsync(disabled ? _key.Id : Guid.NewGuid(), Store(true))).Should().BeNull();
        }

        _steps.Should().Equal("lock", "read", "release");
    }

    [Fact]
    public async Task AReadThatFails_CostsItsWrapAlone()
    {
        await using (var wraps = Wraps(failures: ["read"]))
        {
            await wraps.Awaiting(w => w.StoreAsync(_key.Id, Store(true))).Should().ThrowAsync<InvalidOperationException>().WithMessage("read");
            (await wraps.StoreAsync(_key.Id, Store(true))).Should().BeTrue();
        }

        _steps.Should().Equal("lock", "read", "read", "store", "release");
    }

    [Fact]
    public async Task ALockThatIsNotTaken_IsWaitedForOnce_AndFailsEveryWrapOfTheCall()
    {
        await using (var wraps = Wraps(failures: ["lock"]))
        {
            await wraps.Awaiting(w => w.StoreAsync(_key.Id, Store(true))).Should().ThrowAsync<InvalidOperationException>().WithMessage("lock");
            await wraps.Awaiting(w => w.StoreAsync(_key.Id, Store(true))).Should().ThrowAsync<InvalidOperationException>().WithMessage("lock");
        }

        _steps.Should().Equal("lock");
    }

    [Fact]
    public async Task AReleaseThatFails_IsReportedAndNotThrown()
    {
        await using (var wraps = Wraps(failures: ["release"]))
        {
            await wraps.StoreAsync(_key.Id, Store(true));
        }

        _steps.Should().Equal("lock", "read", "store", "release", "reported release");
    }

    private RecoveryKeyWraps Wraps(RecoveryKeySettings? key = null, params List<string> failures)
    {
        return new RecoveryKeyWraps(
            () => { Step("lock", failures); return Task.FromResult<IDistributedLockHandle>(new Handle(() => Step("release", failures))); },
            () => { Step("read", failures); return Task.FromResult(key ?? _key); },
            e => _steps.Add($"reported {e.Message}"));
    }

    private Func<Task<bool>> Store(bool stored) => () => { _steps.Add("store"); return Task.FromResult(stored); };

    /// <summary>A step, which fails the first time when <paramref name="failures"/> names it.</summary>
    private void Step(string name, List<string> failures)
    {
        _steps.Add(name);
        if (failures.Remove(name))
        {
            throw new InvalidOperationException(name);
        }
    }

    private sealed class Handle(Action release) : IDistributedLockHandle
    {
        public ValueTask ReleaseAsync()
        {
            release();

            return ValueTask.CompletedTask;
        }

        public void Release() => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ReleaseAsync();

        public void Dispose() => throw new NotSupportedException();
    }
}
