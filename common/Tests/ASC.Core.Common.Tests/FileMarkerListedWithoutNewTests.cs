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
/// The lookup of a listed folder's own "new" mark that <see cref="FileMarker.RemoveMarkAsNewAsync{T}"/> leaves out
/// right after <see cref="FileMarker.SetTagsNewAsync{T}"/> found nothing new in that folder. It is left out once, for
/// that folder object and that account; anything else is looked up, so no mark is taken for absent unread.
/// </summary>
public class FileMarkerListedWithoutNewTests
{
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _otherAccount = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly List<(Guid Account, object EntryId)> _lookups = [];
    private readonly FileMarker _marker;

    public FileMarkerListedWithoutNewTests()
    {
        var tagDao = StubProxy<ITagDao<int>>.Create(new()
        {
            [nameof(ITagDao<>.GetNewTagsAsync)] = args =>
            {
                // three arguments read what is new in a folder, two look up the mark of one entry
                if (args!.Length == 2)
                {
                    _lookups.Add(((Guid)args[0]!, ((FileEntry<int>)args[1]!).Id));
                }

                return AsyncEnumerable.Empty<Tag>();
            }
        });

        var daoFactory = StubProxy<IDaoFactory>.Create(new()
        {
            [nameof(IDaoFactory.GetTagDao)] = _ => tagDao,
            [nameof(IDaoFactory.GetFolderDao)] = _ => null
        });

        var securityContext = new SecurityContext(null!, null!, null!, TestAccount.SignIn(_account), null!, null!, null!, null!, null!, null!);

        _marker = new FileMarker(null!, null!, daoFactory, null!, null!, securityContext, null!, null!, null!, null!, null!, null!, null!);
    }

    [Fact]
    public async Task RemoveMarkAsNew_FolderNotListedBefore_IsLookedUp()
    {
        await _marker.RemoveMarkAsNewAsync(Folder(7));

        _lookups.Should().Equal((_account, 7));
    }

    [Fact]
    public async Task RemoveMarkAsNew_AfterAListingWithNothingNew_LeavesOneLookupOutAndMakesTheNext()
    {
        var folder = Folder(7);
        await _marker.SetTagsNewAsync(folder, []);

        await _marker.RemoveMarkAsNewAsync(folder);
        _lookups.Should().BeEmpty();

        await _marker.RemoveMarkAsNewAsync(folder);
        _lookups.Should().Equal((_account, 7));
    }

    [Fact]
    public async Task RemoveMarkAsNew_OfAnotherFolder_IsLookedUp()
    {
        await _marker.SetTagsNewAsync(Folder(7), []);

        await _marker.RemoveMarkAsNewAsync(Folder(8));

        _lookups.Should().Equal((_account, 8));
    }

    [Fact]
    public async Task RemoveMarkAsNew_ForAnotherAccount_IsLookedUp()
    {
        var folder = Folder(7);
        await _marker.SetTagsNewAsync(folder, []);

        await _marker.RemoveMarkAsNewAsync(folder, _otherAccount);

        _lookups.Should().Equal((_otherAccount, 7));
    }

    private static Folder<int> Folder(int id)
    {
        return new Folder<int>(null) { Id = id, FolderType = FolderType.DEFAULT };
    }
}
