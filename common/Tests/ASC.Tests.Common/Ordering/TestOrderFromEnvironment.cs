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

namespace ASC.Tests.Common.Ordering;

/// <summary>
/// Runs the test methods of each class, and the cases of each method, in the order the
/// <c>DOCSPACE_TEST_CASE_ORDER</c> variable names: <c>reverse</c>, or <c>shuffle:&lt;seed&gt;</c> for a random order
/// that the seed repeats. Unset, the order is the one xUnit made. A suite turns it on with both
/// <c>[assembly: TestMethodOrderer(typeof(TestOrderFromEnvironment))]</c> and
/// <c>[assembly: TestCaseOrderer(typeof(TestOrderFromEnvironment))]</c>: xUnit orders the methods of a class with the
/// first and the rows of a theory with the second.
/// </summary>
/// <remarks>
/// For the classes whose tests share a portal: a test that passes only after another one, or only before it, fails in
/// one of these orders.
/// </remarks>
public sealed class TestOrderFromEnvironment : ITestMethodOrderer, ITestCaseOrderer
{
    public const string Variable = "DOCSPACE_TEST_CASE_ORDER";

    public IReadOnlyCollection<TTestMethod?> OrderTestMethods<TTestMethod>(IReadOnlyCollection<TTestMethod?> testMethods)
        where TTestMethod : notnull, ITestMethod
    {
        return Order(testMethods, Environment.GetEnvironmentVariable(Variable));
    }

    public IReadOnlyCollection<TTestCase> OrderTestCases<TTestCase>(IReadOnlyCollection<TTestCase> testCases)
        where TTestCase : notnull, ITestCase
    {
        return Order(testCases, Environment.GetEnvironmentVariable(Variable));
    }

    /// <summary>The cases in the order <paramref name="order"/> names; an order it does not know changes nothing.</summary>
    public static IReadOnlyCollection<T> Order<T>(IReadOnlyCollection<T> cases, string? order)
    {
        if (string.Equals(order, "reverse", StringComparison.OrdinalIgnoreCase))
        {
            return [.. cases.Reverse()];
        }

        const string shuffle = "shuffle:";

        if (order != null && order.StartsWith(shuffle, StringComparison.OrdinalIgnoreCase) && int.TryParse(order[shuffle.Length..], out var seed))
        {
            var shuffled = cases.ToArray();
            new Random(seed).Shuffle(shuffled);

            return shuffled;
        }

        return cases;
    }
}
