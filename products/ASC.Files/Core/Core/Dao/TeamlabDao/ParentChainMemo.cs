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

namespace ASC.Files.Core.Data;

/// <summary>
/// The chains of parents read in one scope, by the id of the folder a chain ends with. A chain goes from the root
/// down to that folder, so the chain of each ancestor is its beginning; a caller chooses whether the beginnings are
/// kept with the chain.
/// </summary>
/// <remarks>
/// A chain is kept as the task that reads it: the entries of a page are mapped side by side, and callers that ask
/// about one folder at the same moment wait for one query instead of each sending its own. A read that failed is
/// not kept, so the next caller asks again. The lists, and the folders in them, are shared by every caller of the
/// scope, and a beginning kept for an ancestor holds the same folder objects as the chain it was cut from.
/// A write in the same scope does not reach what is kept: the memo has no call that drops a chain it has read, so a
/// chain stays as it was read until the scope ends.
/// </remarks>
internal sealed class ParentChainMemo
{
    private readonly ConcurrentDictionary<int, Lazy<Task<List<Folder<int>>>>> _chains = new();

    /// <summary>
    /// The chain of <paramref name="folderId"/>, read through <paramref name="read"/> when the scope has not read it
    /// yet. With <paramref name="keepBeginnings"/> a chain read here is kept for each ancestor in it as well.
    /// </summary>
    public Task<List<Folder<int>>> GetAsync(int folderId, Func<int, Task<List<Folder<int>>>> read, bool keepBeginnings = true)
    {
        return _chains.GetOrAdd(
            folderId,
            static (id, state) => new Lazy<Task<List<Folder<int>>>>(() => state.memo.ReadAsync(id, state.read, state.keepBeginnings)),
            (memo: this, read, keepBeginnings)).Value;
    }

    /// <summary>
    /// Reads the chains of <paramref name="folderIds"/> the scope has not read yet with one call of
    /// <paramref name="readMany"/> and keeps them, each with the chains of its ancestors when
    /// <paramref name="keepBeginnings"/> is set. A folder the answer has no chain for is kept with an empty one, which
    /// is what a read of it alone returns. One missing chain is left to the caller that asks for it: reading it here
    /// would save nothing.
    /// </summary>
    public async Task PrefetchAsync(IEnumerable<int> folderIds, Func<IReadOnlyCollection<int>, Task<Dictionary<int, List<Folder<int>>>>> readMany, bool keepBeginnings = true)
    {
        var missing = new List<int>();

        foreach (var folderId in folderIds)
        {
            if (folderId > 0 && !_chains.ContainsKey(folderId) && !missing.Contains(folderId))
            {
                missing.Add(folderId);
            }
        }

        if (missing.Count < 2)
        {
            return;
        }

        var chains = await readMany(missing);

        foreach (var folderId in missing)
        {
            var chain = chains.GetValueOrDefault(folderId) ?? [];

            _chains.TryAdd(folderId, new Lazy<Task<List<Folder<int>>>>(Task.FromResult(chain)));

            if (keepBeginnings)
            {
                KeepBeginnings(chain);
            }
        }
    }

    /// <summary>
    /// Keeps <paramref name="chain"/> as the chain of <paramref name="folderId"/> unless the scope has read or is
    /// reading one: for a caller that knows the chain without a query.
    /// </summary>
    public void KeepKnown(int folderId, List<Folder<int>> chain)
    {
        _chains.TryAdd(folderId, new Lazy<Task<List<Folder<int>>>>(Task.FromResult(chain)));
    }

    private async Task<List<Folder<int>>> ReadAsync(int folderId, Func<int, Task<List<Folder<int>>>> read, bool keepBeginnings)
    {
        List<Folder<int>> chain;

        try
        {
            chain = await read(folderId);
        }
        catch
        {
            _chains.TryRemove(folderId, out _);

            throw;
        }

        if (keepBeginnings)
        {
            KeepBeginnings(chain);
        }

        return chain;
    }

    private void KeepBeginnings(List<Folder<int>> chain)
    {
        for (var i = 0; i < chain.Count - 1; i++)
        {
            if (_chains.ContainsKey(chain[i].Id))
            {
                continue;
            }

            var beginning = chain.GetRange(0, i + 1);
            _chains.TryAdd(chain[i].Id, new Lazy<Task<List<Folder<int>>>>(Task.FromResult(beginning)));
        }
    }
}
