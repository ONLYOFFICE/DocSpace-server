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
/// The one read of what is new that the sections of a start page share after
/// <see cref="FileMarker.ShareSectionsNewTags"/>. Without that call, and for a folder that is not among the sections,
/// each listing reads for itself.
/// </summary>
public class FileMarkerSharedSectionsTests
{
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly List<int> _reads = [];
    private readonly List<int[]> _sharedReads = [];
    private readonly FileMarker _marker;

    public FileMarkerSharedSectionsTests()
    {
        var tagDao = StubProxy<ITagDao<int>>.Create(new()
        {
            [nameof(ITagDao<>.GetNewTagsAsync)] = args =>
            {
                // three arguments read what is new in a folder, two look up the mark of one entry
                if (args!.Length == 3)
                {
                    _reads.Add(((FileEntry<int>)args[1]!).Id);
                }

                return AsyncEnumerable.Empty<Tag>();
            },
            [nameof(ITagDao<>.GetNewTagsOfFoldersAsync)] = args =>
            {
                var ids = ((IReadOnlyCollection<Folder<int>>)args![1]!).Select(r => r.Id).ToArray();
                _sharedReads.Add(ids);

                return Task.FromResult(ids.ToDictionary(r => r, _ => new List<Tag>()));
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
    public async Task ListingsOfSharedSections_MakeOneReadOfAllOfThem()
    {
        _marker.ShareSectionsNewTags([Folder(5, FolderType.USER), Folder(7, FolderType.VirtualRooms), Folder(8, FolderType.Forms)]);

        await _marker.SetTagsNewAsync(Folder(7, FolderType.VirtualRooms), []);
        await _marker.SetTagsNewAsync(Folder(7, FolderType.VirtualRooms), []);
        await _marker.SetTagsNewAsync(Folder(5, FolderType.USER), []);

        _sharedReads.Should().ContainSingle().Which.Should().Equal(5, 7);
        _reads.Should().BeEmpty();
    }

    [Fact]
    public void SectionsShared_NoneListed_NothingIsRead()
    {
        _marker.ShareSectionsNewTags([Folder(5, FolderType.USER), Folder(7, FolderType.VirtualRooms)]);

        _sharedReads.Should().BeEmpty();
    }

    [Fact]
    public async Task ListingOfFolderThatIsNotAmongTheShared_ReadsForItself()
    {
        _marker.ShareSectionsNewTags([Folder(7, FolderType.VirtualRooms), Folder(8, FolderType.Forms)]);

        await _marker.SetTagsNewAsync(Folder(5, FolderType.USER), []);

        _reads.Should().Equal(5);
        _sharedReads.Should().BeEmpty();
    }

    [Fact]
    public async Task ListingOfSharedWithMe_ReadsForItself()
    {
        _marker.ShareSectionsNewTags([Folder(4, FolderType.SHARE), Folder(7, FolderType.VirtualRooms)]);

        await _marker.SetTagsNewAsync(Folder(4, FolderType.SHARE), []);

        _reads.Should().Equal(4);
        _sharedReads.Should().BeEmpty();
    }

    [Fact]
    public async Task ListingsOfSectionsNotShared_ReadEachTime()
    {
        await _marker.SetTagsNewAsync(Folder(7, FolderType.VirtualRooms), []);
        await _marker.SetTagsNewAsync(Folder(7, FolderType.VirtualRooms), []);

        _reads.Should().Equal(7, 7);
    }

    private static Folder<int> Folder(int id, FolderType type)
    {
        return new Folder<int>(null) { Id = id, FolderType = type };
    }
}
