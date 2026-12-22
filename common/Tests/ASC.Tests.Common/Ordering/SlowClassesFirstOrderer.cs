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
/// Starts the collections of several classes and the classes marked <see cref="SlowClassAttribute"/> first, and everything
/// else after them, each group in a random order. A suite turns it on with
/// <c>[assembly: TestCollectionOrderer(typeof(SlowClassesFirstOrderer))]</c>.
/// </summary>
/// <remarks>
/// The order within each of the two groups stays random on purpose, so a test that only passes after another one still
/// shows up. The seed of that order is written to the error output; <c>DOCSPACE_TEST_COLLECTION_SEED</c> set to it repeats
/// the order of a failed run. Collections that disable parallelization run after all the others, whatever this returns.
/// </remarks>
public sealed class SlowClassesFirstOrderer : ITestCollectionOrderer
{
    // How xUnit names the collection it makes for a class that names none: "Test collection for <class> (id: ...)".
    private const string ClassCollectionPrefix = "Test collection for ";

    public const string SeedVariable = "DOCSPACE_TEST_COLLECTION_SEED";

    private static readonly Lazy<HashSet<string>> _slowClasses = new(() =>
    [
        .. AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => assembly.GetName().Name is { } name && name.StartsWith("ASC.", StringComparison.Ordinal) && name.EndsWith("Tests", StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsDefined(typeof(SlowClassAttribute), inherit: false))
            .Select(type => type.FullName!)
    ]);

    public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(IReadOnlyCollection<TTestCollection> testCollections)
        where TTestCollection : ITestCollection
    {
        var seed = int.TryParse(Environment.GetEnvironmentVariable(SeedVariable), out var configured) ? configured : Random.Shared.Next();
        Console.Error.WriteLine($"The collections start in the order of {SeedVariable}={seed}");

        return Order(testCollections, collection => collection.TestCollectionDisplayName, _slowClasses.Value, seed);
    }

    /// <summary>The collections that start first, then the others, each group shuffled by the seed.</summary>
    public static IReadOnlyCollection<T> Order<T>(IReadOnlyCollection<T> collections, Func<T, string> displayName, IReadOnlySet<string> slowClasses, int seed)
    {
        var shuffled = collections.ToArray();
        new Random(seed).Shuffle(shuffled);

        return [.. shuffled.OrderByDescending(collection => StartsFirst(displayName(collection), slowClasses))];
    }

    /// <summary>Whether the collection of this display name belongs to the group that starts first.</summary>
    public static bool StartsFirst(string displayName, IReadOnlySet<string> slowClasses)
    {
        if (!displayName.StartsWith(ClassCollectionPrefix, StringComparison.Ordinal))
        {
            return true;
        }

        var end = displayName.IndexOf(" (id:", StringComparison.Ordinal);
        var className = end < 0 ? displayName[ClassCollectionPrefix.Length..] : displayName[ClassCollectionPrefix.Length..end];

        return slowClasses.Contains(className);
    }
}
