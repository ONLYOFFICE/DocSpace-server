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
/// The chains of parents one request keeps (<c>ParentChainMemo</c>, behind <c>CacheFolderDao.GetParentFoldersAsync</c>):
/// which questions are answered without a read, and what a failed read leaves.
/// </summary>
public class ParentChainMemoTests
{
    [Fact]
    public async Task GetAsync_SameFolderAskedAgain_IsReadOnce()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();

        var first = await memo.GetAsync(19, id => ReadAsync(id, reads));
        var second = await memo.GetAsync(19, id => ReadAsync(id, reads));

        reads.Should().Equal(19);
        second.Should().BeSameAs(first);
    }

    [Fact]
    public async Task GetAsync_SameFolderAskedWhileItIsBeingRead_IsReadOnce()
    {
        var memo = new ParentChainMemo();
        var reads = 0;
        var answer = new TaskCompletionSource<List<Folder<int>>>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<List<Folder<int>>> Read(int id)
        {
            Interlocked.Increment(ref reads);

            return answer.Task;
        }

        var first = memo.GetAsync(19, Read);
        var second = memo.GetAsync(19, Read);
        answer.SetResult(Chain(1, 2, 19));

        (await second).Should().BeSameAs(await first);
        reads.Should().Be(1);
    }

    [Fact]
    public async Task GetAsync_AncestorAskedAfterItsDescendant_IsNotReadAndIsTheBeginningOfTheChain()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        await memo.GetAsync(19, id => ReadAsync(id, reads));

        var ofRoom = await memo.GetAsync(2, id => ReadAsync(id, reads));
        var ofParent = await memo.GetAsync(18, id => ReadAsync(id, reads));

        reads.Should().Equal(19);
        ofRoom.Select(f => f.Id).Should().Equal(1, 2);
        ofParent.Select(f => f.Id).Should().Equal(1, 2, 17, 18);
    }

    [Fact]
    public async Task GetAsync_DescendantAskedAfterItsAncestor_IsRead()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        await memo.GetAsync(18, id => ReadAsync(id, reads));

        var chain = await memo.GetAsync(19, id => ReadAsync(id, reads));

        reads.Should().Equal(18, 19);
        chain.Select(f => f.Id).Should().Equal(1, 2, 17, 18, 19);
    }

    [Fact]
    public async Task GetAsync_ReadFailed_TheNextCallerReadsAgain()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();

        var failed = () => memo.GetAsync(19, _ => Task.FromException<List<Folder<int>>>(new InvalidOperationException("no connection")));
        await failed.Should().ThrowAsync<InvalidOperationException>();

        var chain = await memo.GetAsync(19, id => ReadAsync(id, reads));

        reads.Should().Equal(19);
        chain.Select(f => f.Id).Should().Equal(1, 2, 17, 18, 19);
    }

    [Fact]
    public async Task GetAsync_FolderWithoutStoredChain_KeepsTheEmptyAnswer()
    {
        var memo = new ParentChainMemo();
        var reads = 0;

        Task<List<Folder<int>>> Read(int id)
        {
            reads++;

            return Task.FromResult(new List<Folder<int>>());
        }

        (await memo.GetAsync(404, Read)).Should().BeEmpty();
        (await memo.GetAsync(404, Read)).Should().BeEmpty();

        reads.Should().Be(1);
    }

    [Fact]
    public async Task PrefetchAsync_SeveralUnreadFolders_AreReadWithOneCallAndThenAnsweredWithoutARead()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        var readsOfMany = new List<int[]>();

        await memo.PrefetchAsync([17, 20, 17, 0, -1], ids => ReadManyAsync(ids, readsOfMany));

        var ofNested = await memo.GetAsync(17, id => ReadAsync(id, reads));
        var ofSibling = await memo.GetAsync(20, id => ReadAsync(id, reads));

        readsOfMany.Should().ContainSingle().Which.Should().Equal(17, 20);
        reads.Should().BeEmpty();
        ofNested.Select(f => f.Id).Should().Equal(1, 2, 17);
        ofSibling.Select(f => f.Id).Should().Equal(1, 2, 20);
    }

    [Fact]
    public async Task PrefetchAsync_AncestorOfAReadChain_IsAnsweredWithoutARead()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        await memo.PrefetchAsync([19, 20], ids => ReadManyAsync(ids, []));

        var ofAncestor = await memo.GetAsync(18, id => ReadAsync(id, reads));

        reads.Should().BeEmpty();
        ofAncestor.Select(f => f.Id).Should().Equal(1, 2, 17, 18);
    }

    [Fact]
    public async Task PrefetchAsync_OneUnreadFolder_IsLeftToTheCallerThatAsksForIt()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        var readsOfMany = new List<int[]>();
        await memo.GetAsync(18, id => ReadAsync(id, reads));

        await memo.PrefetchAsync([19], ids => ReadManyAsync(ids, readsOfMany));
        await memo.PrefetchAsync([2, 17, 18, 19], ids => ReadManyAsync(ids, readsOfMany));

        readsOfMany.Should().BeEmpty();

        await memo.GetAsync(19, id => ReadAsync(id, reads));

        reads.Should().Equal(18, 19);
    }

    [Fact]
    public async Task PrefetchAsync_ChainAlreadyRead_IsNotReadAgainAndStaysTheSameList()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        var readsOfMany = new List<int[]>();
        var before = await memo.GetAsync(19, id => ReadAsync(id, reads));

        await memo.PrefetchAsync([19, 20, 21], ids => ReadManyAsync(ids, readsOfMany));

        var after = await memo.GetAsync(19, id => ReadAsync(id, reads));

        readsOfMany.Should().ContainSingle().Which.Should().Equal(20, 21);
        reads.Should().Equal(19);
        after.Should().BeSameAs(before);
    }

    [Fact]
    public async Task PrefetchAsync_FolderTheAnswerHasNoChainFor_IsKeptWithAnEmptyChain()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        await memo.PrefetchAsync([17, 404], ids => ReadManyAsync(ids, []));

        var chain = await memo.GetAsync(404, id => ReadAsync(id, reads));

        reads.Should().BeEmpty();
        chain.Should().BeEmpty();
    }

    [Fact]
    public async Task PrefetchAsync_ReadFailed_KeepsNothing()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();

        var failed = () => memo.PrefetchAsync([17, 20], _ => Task.FromException<Dictionary<int, List<Folder<int>>>>(new InvalidOperationException("no connection")));
        await failed.Should().ThrowAsync<InvalidOperationException>();

        var chain = await memo.GetAsync(17, id => ReadAsync(id, reads));

        reads.Should().Equal(17);
        chain.Select(f => f.Id).Should().Equal(1, 2, 17);
    }

    [Fact]
    public async Task GetAsync_BeginningKeptForAnAncestor_HoldsTheFoldersOfTheChainItWasCutFrom()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        var ofNested = await memo.GetAsync(19, id => ReadAsync(id, reads));

        var ofParent = await memo.GetAsync(18, id => ReadAsync(id, reads));

        ofParent.Should().NotBeSameAs(ofNested);
        ofParent.Should().HaveCount(4);

        for (var i = 0; i < ofParent.Count; i++)
        {
            ofParent[i].Should().BeSameAs(ofNested[i]);
        }
    }

    [Fact]
    public async Task GetAsync_WithoutKeepingBeginnings_AnAncestorAskedAfterItsDescendantIsRead()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        await memo.GetAsync(19, id => ReadAsync(id, reads), keepBeginnings: false);

        var ofParent = await memo.GetAsync(18, id => ReadAsync(id, reads), keepBeginnings: false);
        await memo.GetAsync(19, id => ReadAsync(id, reads), keepBeginnings: false);

        reads.Should().Equal(19, 18);
        ofParent.Select(f => f.Id).Should().Equal(1, 2, 17, 18);
    }

    [Fact]
    public async Task PrefetchAsync_WithoutKeepingBeginnings_AnAncestorOfAReadChainIsRead()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        await memo.PrefetchAsync([19, 20], ids => ReadManyAsync(ids, []), keepBeginnings: false);

        await memo.GetAsync(18, id => ReadAsync(id, reads), keepBeginnings: false);
        await memo.GetAsync(19, id => ReadAsync(id, reads), keepBeginnings: false);

        reads.Should().Equal(18);
    }

    [Fact]
    public async Task KeepKnown_FolderNotReadYet_IsAnsweredWithoutARead()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        var known = Chain(1);

        memo.KeepKnown(1, known);

        (await memo.GetAsync(1, id => ReadAsync(id, reads))).Should().BeSameAs(known);
        reads.Should().BeEmpty();
    }

    [Fact]
    public async Task KeepKnown_ChainAlreadyRead_StaysAsRead()
    {
        var memo = new ParentChainMemo();
        var reads = new List<int>();
        var read = await memo.GetAsync(1, id => ReadAsync(id, reads));

        memo.KeepKnown(1, Chain(1));

        (await memo.GetAsync(1, id => ReadAsync(id, reads))).Should().BeSameAs(read);
        reads.Should().Equal(1);
    }

    /// <summary>The stored tree of the tests: 1 (root) - 2 (room) - 17 - 18 - 19, and 20 and 21 next to 17.</summary>
    private static Task<List<Folder<int>>> ReadAsync(int folderId, List<int> reads)
    {
        reads.Add(folderId);

        return Task.FromResult(StoredChain(folderId));
    }

    /// <summary>The answer of one read for several folders: a folder that is not stored (404) has no chain in it.</summary>
    private static Task<Dictionary<int, List<Folder<int>>>> ReadManyAsync(IReadOnlyCollection<int> folderIds, List<int[]> reads)
    {
        reads.Add([.. folderIds]);

        return Task.FromResult(folderIds.Where(id => id != 404).ToDictionary(id => id, StoredChain));
    }

    private static List<Folder<int>> StoredChain(int folderId)
    {
        int[] path = [1, 2, 17, 18, 19];

        return folderId is 20 or 21 ? Chain(1, 2, folderId) : Chain(path[..(Array.IndexOf(path, folderId) + 1)]);
    }

    private static List<Folder<int>> Chain(params int[] ids)
    {
        return ids.Select(id => new Folder<int>(null) { Id = id }).ToList();
    }
}
