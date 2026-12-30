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
/// The folders one scope has read by their ids. A folder stays as read until the scope ends, and an id whose read
/// found no folder stays without one.
/// </summary>
/// <remarks>
/// The sections of a start page and the entries of a page are built side by side, so several callers may keep an
/// answer for one id at once: the answer kept first stays, and every caller gets that one.
/// </remarks>
internal sealed class FolderByIdMemo
{
    private readonly ConcurrentDictionary<int, Folder<int>> _folders = new();

    /// <summary>The answer the scope keeps for <paramref name="folderId"/>: a folder, or null when the read found none.</summary>
    public bool TryGet(int folderId, out Folder<int> folder)
    {
        return _folders.TryGetValue(folderId, out folder);
    }

    /// <summary>
    /// Keeps <paramref name="folder"/> as the answer for <paramref name="folderId"/> unless the scope has one, and
    /// returns the answer the scope keeps.
    /// </summary>
    public Folder<int> Keep(int folderId, Folder<int> folder)
    {
        return _folders.GetOrAdd(folderId, folder);
    }

    /// <summary>
    /// Reads the folders of <paramref name="folderIds"/> the scope has no answer for with one call of
    /// <paramref name="readMany"/> and keeps the ones it returns. A single such id is left to the read of its own,
    /// which costs the same, and so is an id the answer has no folder for.
    /// </summary>
    /// <returns>The folders this call kept.</returns>
    public async Task<List<Folder<int>>> PrefetchAsync(IEnumerable<int> folderIds, Func<IReadOnlyCollection<int>, IAsyncEnumerable<Folder<int>>> readMany)
    {
        var missing = folderIds.Where(id => id > 0 && !_folders.ContainsKey(id)).Distinct().ToList();
        var kept = new List<Folder<int>>(missing.Count);

        if (missing.Count < 2)
        {
            return kept;
        }

        await foreach (var folder in readMany(missing))
        {
            // a folder a caller has read meanwhile stays: every caller of the scope works with one object
            if (folder != null && _folders.TryAdd(folder.Id, folder))
            {
                kept.Add(folder);
            }
        }

        return kept;
    }
}
