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
/// The size that the transaction of a file's row has added to its folders. A scope left before
/// <see cref="Complete"/> takes the size back, so a save that does not store the content leaves the counters as a
/// save that had not added it.
/// </summary>
/// <param name="changeSize">Adds a size, which may be negative, to a folder and the folders above it.</param>
/// <param name="logger">Gets the failure of taking the size back: the failure of the save is the one to reach the caller.</param>
internal sealed class CountedFolderSize(Func<int, long, Task> changeSize, ILogger logger) : IAsyncDisposable
{
    private int _folderId;
    private long _size;

    /// <summary>
    /// Whether the transaction has added the size, so the write after the content is stored has to be left out.
    /// </summary>
    public bool Counted { get; private set; }

    public void Count(int folderId, long size)
    {
        _folderId = folderId;
        _size = size;
        Counted = true;
    }

    public void Complete()
    {
        _size = 0;
    }

    public async ValueTask DisposeAsync()
    {
        var size = _size;
        if (size == 0)
        {
            return;
        }

        _size = 0;

        try
        {
            await changeSize(_folderId, -size);
        }
        catch (Exception e)
        {
            logger.ErrorWithException(e);
        }
    }
}
