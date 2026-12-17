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
/// Behaviour of the runtime that product code rests on, shown on the runtime itself: what the awaited
/// <see cref="Parallel.ForEachAsync{TSource}(IEnumerable{TSource}, ParallelOptions, Func{TSource, CancellationToken, ValueTask})"/>
/// throws (the sections of <c>GET files/@root</c> are built by it), and what a task started under
/// <see cref="ExecutionContext.SuppressFlow"/> sees of the request (the background work after a sign-in).
/// </summary>
public class LibraryBehaviourTests
{
    [Fact]
    public async Task ParallelForEachAsync_OneBodyFails_TheAwaitThrowsThatException()
    {
        // Act
        var act = () => Parallel.ForEachAsync(Enumerable.Range(0, 4),
            new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = TestContext.Current.CancellationToken },
            async (i, _) =>
            {
                await Task.Yield();

                if (i == 2)
                {
                    throw new FileNotFoundException("section " + i);
                }
            });

        // Assert: the exception of the body, not an AggregateException around it
        (await act.Should().ThrowExactlyAsync<FileNotFoundException>()).WithMessage("section 2");
    }

    [Fact]
    public async Task ParallelForEachAsync_TwoBodiesFail_TheAwaitThrowsOneOfTheirExceptions()
    {
        // Arrange: both bodies are running before either fails
        var bothStarted = new CountdownEvent(2);

        // Act
        var act = () => Parallel.ForEachAsync(Enumerable.Range(0, 2),
            new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = TestContext.Current.CancellationToken },
            async (i, _) =>
            {
                bothStarted.Signal();
                await Task.Run(() => bothStarted.Wait(TimeSpan.FromSeconds(10)), TestContext.Current.CancellationToken);

                throw i == 0 ? new FileNotFoundException("first") : new UnauthorizedAccessException("second");
            });

        // Assert
        var thrown = await Record.ExceptionAsync(act);
        thrown.Should().Match<Exception>(e => e is FileNotFoundException || e is UnauthorizedAccessException);
    }

    [Fact]
    public async Task ParallelForEachAsync_TokenCancelledDuringABody_StartsNoFurtherBodyAndThrowsCancellation()
    {
        // Arrange
        using var givenUp = new CancellationTokenSource();
        var started = new ConcurrentBag<int>();

        // Act
        var act = () => Parallel.ForEachAsync(Enumerable.Range(0, 5),
            new ParallelOptions { MaxDegreeOfParallelism = 1, CancellationToken = givenUp.Token },
            async (i, _) =>
            {
                started.Add(i);
                await givenUp.CancelAsync();
            });

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        started.Should().Equal(0);
    }

    [Fact]
    public async Task SuppressFlow_TaskStartedUnderIt_SeesNoHttpContext()
    {
        // Arrange
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        Task<HttpContext?> suppressed;

        // Act
        using (ExecutionContext.SuppressFlow())
        {
            suppressed = Task.Run<HttpContext?>(() => accessor.HttpContext, TestContext.Current.CancellationToken);
        }

        var flowed = Task.Run<HttpContext?>(() => accessor.HttpContext, TestContext.Current.CancellationToken);

        // Assert
        (await suppressed).Should().BeNull();
        (await flowed).Should().BeSameAs(accessor.HttpContext);
    }
}
