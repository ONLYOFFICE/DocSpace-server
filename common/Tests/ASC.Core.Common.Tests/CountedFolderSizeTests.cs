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
/// The save of a file adds the size of its content to the folders in the transaction of its row, before the
/// content is stored. These tests pin what happens to that size when the save ends either way.
/// </summary>
public class CountedFolderSizeTests
{
    private readonly List<(int FolderId, long Size)> _changes = [];

    [Fact]
    public async Task Dispose_ContentWasNotStored_TakesTheSizeBackFromTheSameFolder()
    {
        await using (var counted = Create())
        {
            counted.Count(folderId: 7, size: 1024);
        }

        _changes.Should().Equal((7, -1024L));
    }

    [Fact]
    public async Task Dispose_ContentWasStored_LeavesTheSize()
    {
        await using (var counted = Create())
        {
            counted.Count(folderId: 7, size: 1024);
            counted.Complete();

            counted.Counted.Should().BeTrue("the write after the content is stored is left out for a counted size");
        }

        _changes.Should().BeEmpty();
    }

    [Fact]
    public async Task Dispose_NothingWasCounted_ChangesNothing()
    {
        await using (var counted = Create())
        {
            counted.Counted.Should().BeFalse();
        }

        _changes.Should().BeEmpty();
    }

    [Fact]
    public async Task Dispose_CalledTwice_TakesTheSizeBackOnce()
    {
        var counted = Create();
        counted.Count(folderId: 7, size: 1024);

        await counted.DisposeAsync();
        await counted.DisposeAsync();

        _changes.Should().HaveCount(1);
    }

    [Fact]
    public async Task Dispose_TakingTheSizeBackFails_DoesNotThrow()
    {
        var counted = new CountedFolderSize((_, _) => throw new InvalidOperationException("no database"), NullLogger.Instance);
        counted.Count(folderId: 7, size: 1024);

        var dispose = async () => await counted.DisposeAsync();

        await dispose.Should().NotThrowAsync("the failure of the save itself is the one the caller has to see");
    }

    private CountedFolderSize Create()
    {
        return new CountedFolderSize((folderId, size) =>
        {
            _changes.Add((folderId, size));
            return Task.CompletedTask;
        }, NullLogger.Instance);
    }
}
