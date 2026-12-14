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
/// The file key write runs its reads and writes through <see cref="FileKeysStoreException.RunAsync{TResult}"/>: a
/// failure of the store becomes that exception, whatever its type, while a cancelled request and a lock that was not
/// acquired keep their own answers (503 for the lock, as the API answers it everywhere).
/// </summary>
public class FileKeysStoreExceptionTests
{
    [Fact]
    public async Task AResult_IsReturned()
    {
        (await FileKeysStoreException.RunAsync(() => Task.FromResult(7))).Should().Be(7);
    }

    [Fact]
    public async Task AFailureThatReadsAsARefusal_BecomesAStoreFailure()
    {
        var failure = new InvalidOperationException("An exception has been raised that is likely due to a transient failure.");

        var thrown = await FluentActions.Awaiting(() => FileKeysStoreException.RunAsync<int>(() => throw failure)).Should().ThrowAsync<FileKeysStoreException>();

        thrown.Which.InnerException.Should().BeSameAs(failure);
    }

    [Fact]
    public async Task ALockNotAcquired_PassesThrough()
    {
        var busy = new DistributedLockException(LockStatus.NotAcquired, "tenant_recovery_key", 30000);

        (await FluentActions.Awaiting(() => FileKeysStoreException.RunAsync<int>(() => throw busy)).Should().ThrowAsync<DistributedLockException>())
            .Which.Should().BeSameAs(busy);
    }

    [Fact]
    public async Task ACancellation_PassesThrough()
    {
        await FluentActions.Awaiting(() => FileKeysStoreException.RunAsync<int>(() => throw new OperationCanceledException()))
            .Should().ThrowExactlyAsync<OperationCanceledException>();
    }
}
