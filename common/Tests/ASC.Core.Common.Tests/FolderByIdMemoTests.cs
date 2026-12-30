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
/// The folders one request keeps by their ids (<c>FolderByIdMemo</c>, behind <c>CacheFolderDao.GetFolderAsync</c> and
/// <c>PrefetchFoldersAsync</c>): which of several folders one read brings, and which are left to a read of their own.
/// </summary>
public class FolderByIdMemoTests
{
    [Fact]
    public async Task Prefetch_SeveralFoldersNotReadYet_ReadsThemWithOneCallAndKeepsThem()
    {
        var memo = new FolderByIdMemo();
        var reads = new List<int[]>();

        var kept = await memo.PrefetchAsync([5, 6, 5, 0, -1], ids => ReadAsync(ids, reads));

        reads.Should().ContainSingle().Which.Should().Equal(5, 6);
        kept.Select(f => f.Id).Should().Equal(5, 6);
        memo.TryGet(5, out var five).Should().BeTrue();
        five.Should().BeSameAs(kept[0]);
        memo.TryGet(6, out var six).Should().BeTrue();
        six.Should().BeSameAs(kept[1]);
    }

    [Fact]
    public async Task Prefetch_FolderKeptAlready_IsNotReadAgainAndStaysTheSameObject()
    {
        var memo = new FolderByIdMemo();
        var known = memo.Keep(5, Folder(5));
        var reads = new List<int[]>();

        var kept = await memo.PrefetchAsync([5, 6, 7], ids => ReadAsync(ids, reads));

        reads.Should().ContainSingle().Which.Should().Equal(6, 7);
        kept.Select(f => f.Id).Should().Equal(6, 7);
        memo.TryGet(5, out var five).Should().BeTrue();
        five.Should().BeSameAs(known);
    }

    [Fact]
    public async Task Prefetch_OneFolderNotReadYet_IsLeftToTheReadOfItsOwn()
    {
        var memo = new FolderByIdMemo();
        memo.Keep(5, Folder(5));
        var reads = new List<int[]>();

        var kept = await memo.PrefetchAsync([5, 6], ids => ReadAsync(ids, reads));

        reads.Should().BeEmpty();
        kept.Should().BeEmpty();
        memo.TryGet(6, out _).Should().BeFalse();
    }

    [Fact]
    public async Task Prefetch_IdTheReadHasNoFolderFor_IsNotKept()
    {
        var memo = new FolderByIdMemo();

        var kept = await memo.PrefetchAsync([5, 6, 7], ids => ReadAsync(ids.Where(id => id != 7).ToList(), []));

        kept.Select(f => f.Id).Should().Equal(5, 6);
        memo.TryGet(7, out _).Should().BeFalse("the read of that folder alone decides whether it exists");
    }

    [Fact]
    public async Task Prefetch_FolderKeptWhileTheReadWasUnderWay_StaysTheOneKeptFirst()
    {
        var memo = new FolderByIdMemo();
        Folder<int> keptMeanwhile = null!;

        async IAsyncEnumerable<Folder<int>> Read(IReadOnlyCollection<int> ids)
        {
            await Task.Yield();
            keptMeanwhile = memo.Keep(5, Folder(5));

            foreach (var id in ids)
            {
                yield return Folder(id);
            }
        }

        var kept = await memo.PrefetchAsync([5, 6], Read);

        kept.Select(f => f.Id).Should().Equal(6);
        memo.TryGet(5, out var five).Should().BeTrue();
        five.Should().BeSameAs(keptMeanwhile);
    }

    [Fact]
    public void Keep_SecondAnswerForAFolder_GivesTheOneKeptFirst()
    {
        var memo = new FolderByIdMemo();
        var first = Folder(5);

        memo.Keep(5, first).Should().BeSameAs(first);
        memo.Keep(5, Folder(5)).Should().BeSameAs(first);
    }

    [Fact]
    public void Keep_NoFolder_IsKeptAsTheAnswer()
    {
        var memo = new FolderByIdMemo();

        memo.Keep(5, null).Should().BeNull();

        memo.TryGet(5, out var folder).Should().BeTrue();
        folder.Should().BeNull();
    }

    private static async IAsyncEnumerable<Folder<int>> ReadAsync(IReadOnlyCollection<int> ids, List<int[]> reads)
    {
        reads.Add(ids.ToArray());
        await Task.Yield();

        foreach (var id in ids)
        {
            yield return Folder(id);
        }
    }

    private static Folder<int> Folder(int id)
    {
        return new Folder<int>(null) { Id = id };
    }
}
