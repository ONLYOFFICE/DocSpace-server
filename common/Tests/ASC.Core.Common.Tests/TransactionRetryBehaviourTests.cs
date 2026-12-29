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
/// What the execution strategy of the database contexts does with a transaction whose commit fails
/// (<c>EnableRetryOnFailure</c> with the values of <c>BaseDbContext</c>): it runs the whole delegate again when the
/// failure is one the provider takes for transient, a commit that timed out among them, and nothing tells it whether
/// that commit took effect. <c>FileDao.MoveFilesToTrashAsync</c> rests on it: its second attempt looks at where the
/// files of the first one are (<see cref="FileDao.MovedByAttemptBefore"/>).
/// </summary>
public class TransactionRetryBehaviourTests
{
    [Fact]
    public async Task ExecuteAsync_CommitTimesOut_TheWholeTransactionIsRunAgain()
    {
        var commit = new FailingCommit(new TimeoutException("the commit gave no answer"));
        var attempts = 0;

        await RunAsync(commit, () => attempts++);

        attempts.Should().Be(2);
        commit.Calls.Should().Be(2);
    }

    [Fact]
    public async Task ExecuteAsync_CommitFailsWithAnErrorThatIsNotTransient_IsNotRunAgain()
    {
        var commit = new FailingCommit(new InvalidOperationException("the transaction is broken"));
        var attempts = 0;

        var run = () => RunAsync(commit, () => attempts++);

        await run.Should().ThrowAsync<InvalidOperationException>();
        attempts.Should().Be(1);
    }

    // as the product code does it: the strategy of one context runs a delegate that opens a context and a transaction of its own
    private static async Task RunAsync(FailingCommit commit, Action attempt)
    {
        var options = RecordedFilesCommand.RetryingOptions(commit).Options;
        await using var outer = new FilesDbContext(options);

        await outer.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            attempt();

            await using var context = new FilesDbContext(options);
            await using var transaction = await context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        });
    }

    /// <summary>The first commit fails with the given exception, as when its answer does not come; the next ones pass.</summary>
    private sealed class FailingCommit(Exception failure) : DbTransactionInterceptor
    {
        public int Calls { get; private set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            return ++Calls == 1 ? throw failure : new ValueTask<InterceptionResult>(result);
        }
    }
}
