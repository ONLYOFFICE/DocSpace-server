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
/// <see cref="EntryManager.OrderedPrefix"/>: the listing sorts each group of entries only up to the end of the
/// requested page. The prefix has to be the start of the full order, and the saving rests on LINQ selecting the
/// prefix of an ordered sequence without sorting the rest, which the last test shows.
/// </summary>
public class EntryManagerOrderedPrefixTests
{
    private const int EntryCount = 2000;

    // tiesLeft: the comparer rates entries with one title equal, so the stable order of the source decides.
    [Theory]
    [InlineData(1, false)]
    [InlineData(25, false)]
    [InlineData(EntryCount - 1, false)]
    [InlineData(EntryCount, false)]
    [InlineData(EntryCount + 500, false)]
    [InlineData(1, true)]
    [InlineData(25, true)]
    [InlineData(EntryCount - 1, true)]
    public void OrderedPrefix_WithLimit_ReturnsTheStartOfTheFullOrder(int limit, bool tiesLeft)
    {
        var entries = Entries();
        IComparer<FileEntry> Comparer() => tiesLeft ? TitleOnly() : TitleThenId(new Counter());
        // the full order is sorted whole first, then cut
        var expected = entries.OrderBy(r => r, Comparer()).ToList().Take(limit).Select(IdOf).ToList();

        var actual = EntryManager.OrderedPrefix(entries, Comparer(), limit).Select(IdOf).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(Math.Min(limit, EntryCount));
    }

    [Fact]
    public void OrderedPrefix_WithoutLimit_ReturnsEveryEntryInOrder()
    {
        var entries = Entries();
        var expected = entries.OrderBy(r => r, TitleThenId(new Counter())).ToList().Select(IdOf).ToList();

        var actual = EntryManager.OrderedPrefix(entries, TitleThenId(new Counter()), 0).Select(IdOf).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(EntryCount);
    }

    [Fact]
    public void OrderByThenTake_ComparesLessThanHalfOfWhatAFullSortDoes()
    {
        var entries = Entries();
        var full = new Counter();
        var prefix = new Counter();

        _ = entries.OrderBy(r => r, TitleThenId(full)).ToList();
        _ = EntryManager.OrderedPrefix(entries, TitleThenId(prefix), 25).ToList();

        full.Value.Should().BeGreaterThan(0);
        prefix.Value.Should().BeLessThan(full.Value / 2, "Take on an ordered sequence selects the page without sorting the rest");
    }

    // Titles repeat (40 distinct ones), so the order of most pairs is decided by the id, as in the listing.
    private static List<FileEntry> Entries()
    {
        var random = new Random(7);

        return Enumerable.Range(1, EntryCount)
            .Select(id => (FileEntry)new Folder<int>(null) { Id = id, Title = "room " + random.Next(40) })
            .OrderBy(_ => random.Next())
            .ToList();
    }

    private static int IdOf(FileEntry entry) => ((FileEntry<int>)entry).Id;

    private static IComparer<FileEntry> TitleThenId(Counter counter)
    {
        return Comparer<FileEntry>.Create((x, y) =>
        {
            counter.Value++;
            var byTitle = string.CompareOrdinal(x.Title, y.Title);

            return byTitle != 0 ? byTitle : IdOf(x).CompareTo(IdOf(y));
        });
    }

    private static IComparer<FileEntry> TitleOnly()
    {
        return Comparer<FileEntry>.Create((x, y) => string.CompareOrdinal(x.Title, y.Title));
    }

    private sealed class Counter
    {
        public long Value { get; set; }
    }
}
