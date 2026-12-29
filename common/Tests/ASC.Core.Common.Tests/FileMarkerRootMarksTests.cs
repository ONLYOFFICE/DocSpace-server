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
/// The "new" mark of a listed folder itself, as <see cref="FileMarker.GetRootFoldersIdMarkedAsNewAsync{T}"/> answers
/// it: a count that is not kept is looked up from the marks, whatever the request knows about the account.
/// <see cref="FileMarker.PrefetchRootFoldersMarkedAsNewAsync{T}"/> looks the marks of several folders up with one
/// read, and an account that owns no linked "new" tag gets its zeros from an answer read at that moment.
/// </summary>
public sealed class FileMarkerRootMarksTests : IAsyncDisposable
{
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly ServiceProvider _provider;
    private readonly FileMarker _marker;
    private readonly List<int[]> _markLookups = [];
    private readonly List<Tag> _marks = [];
    private readonly List<bool> _ownerLookups = [];
    private bool _ownsNewTag = true;
    private int _folderReads;

    public FileMarkerRootMarksTests()
    {
        var tagDao = StubProxy<ITagDao<int>>.Create(new()
        {
            [nameof(ITagDao<>.OwnsNewTagAsync)] = args =>
            {
                args![0].Should().Be(_account);
                _ownerLookups.Add((bool)args[1]!);

                return Task.FromResult(_ownsNewTag);
            },
            [nameof(ITagDao<>.GetNewTagsAsync)] = args =>
            {
                args![0].Should().Be(_account);

                var ids = args[1] switch
                {
                    FileEntry<int> entry => new[] { entry.Id },
                    IEnumerable<FileEntry<int>> entries => entries.Select(e => e.Id).ToArray(),
                    _ => throw new NotSupportedException("the marks are looked up by the entries")
                };

                _markLookups.Add(ids);

                return _marks.Where(m => ids.Contains((int)m.EntryId)).ToAsyncEnumerable();
            }
        });

        var folderDao = StubProxy<IFolderDao<int>>.Create(new()
        {
            [nameof(IFolderDao<>.GetFolderAsync)] = args =>
            {
                _folderReads++;

                return Task.FromResult(Folder((int)args![0]!));
            }
        });

        var daoFactory = StubProxy<IDaoFactory>.Create(new()
        {
            [nameof(IDaoFactory.GetTagDao)] = _ => tagDao,
            [nameof(IDaoFactory.GetCacheFolderDao)] = _ => folderDao
        });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);
        _provider = services.BuildServiceProvider();

        var securityContext = new SecurityContext(null!, null!, null!, TestAccount.SignIn(_account), null!, null!, null!, null!, null!, null!);
        var cache = new FileMarkerCache(_provider.GetRequiredService<IFusionCacheProvider>());

        _marker = new FileMarker(null!, null!, daoFactory, null!, null!, securityContext, null!, null!, null!, cache, null!, null!, null!);
    }

    public ValueTask DisposeAsync()
    {
        return _provider.DisposeAsync();
    }

    [Fact]
    public async Task RootMark_CountNotKept_IsLookedUpWhateverTheRequestKnowsAboutTheAccount()
    {
        // what a request has kept from before the first mark of the account was made
        _ownsNewTag = false;
        _marks.Add(Mark(FileEntryType.Folder, 7, 3));

        (await _marker.GetRootFoldersIdMarkedAsNewAsync(7)).Should().Be(3);

        _ownerLookups.Should().BeEmpty("the count goes into a cache that outlives the request");
        _folderReads.Should().Be(1);
    }

    [Fact]
    public async Task RootMark_AccountWithALinkedNewTag_IsTheCountOfTheMarkOnThatFolder()
    {
        _marks.Add(Mark(FileEntryType.File, 7, 9));
        _marks.Add(Mark(FileEntryType.Folder, 7, 4));

        (await _marker.GetRootFoldersIdMarkedAsNewAsync(7)).Should().Be(4);
        (await _marker.GetRootFoldersIdMarkedAsNewAsync(7)).Should().Be(4);

        _markLookups.Should().ContainSingle("the count is kept after the first lookup").Which.Should().Equal(7);
    }

    [Fact]
    public async Task Prefetch_AccountWithoutALinkedNewTag_KeepsZerosWithoutALookupOfTheMarks()
    {
        _ownsNewTag = false;

        await _marker.PrefetchRootFoldersMarkedAsNewAsync<int>([Folder(1), Folder(2), Folder(3)]);

        (await _marker.GetRootFoldersIdMarkedAsNewAsync(1)).Should().Be(0);
        (await _marker.GetRootFoldersIdMarkedAsNewAsync(2)).Should().Be(0);
        (await _marker.GetRootFoldersIdMarkedAsNewAsync(3)).Should().Be(0);
        _markLookups.Should().BeEmpty();
        _ownerLookups.Should().Equal([true], "the zeros outlive the request, so the answer is read now, once for the three");
    }

    [Fact]
    public async Task Prefetch_AccountWithALinkedNewTag_LooksTheMarksOfAllFoldersUpOnce()
    {
        _marks.Add(Mark(FileEntryType.Folder, 2, 5));
        _marks.Add(Mark(FileEntryType.File, 3, 9));

        await _marker.PrefetchRootFoldersMarkedAsNewAsync<int>([Folder(1), Folder(2), Folder(3)]);

        _markLookups.Should().ContainSingle().Which.Should().Equal(1, 2, 3);
        (await _marker.GetRootFoldersIdMarkedAsNewAsync(1)).Should().Be(0);
        (await _marker.GetRootFoldersIdMarkedAsNewAsync(2)).Should().Be(5);
        (await _marker.GetRootFoldersIdMarkedAsNewAsync(3)).Should().Be(0, "the mark with that id is on a file");
        _markLookups.Should().ContainSingle();
    }

    [Fact]
    public async Task Prefetch_FolderWhoseCountIsKept_IsNotLookedUpAgain()
    {
        _marks.Add(Mark(FileEntryType.Folder, 1, 2));
        await _marker.GetRootFoldersIdMarkedAsNewAsync(1);
        _markLookups.Clear();
        _marks.Clear();

        await _marker.PrefetchRootFoldersMarkedAsNewAsync<int>([Folder(1), Folder(2), Folder(3)]);

        _markLookups.Should().ContainSingle().Which.Should().Equal(2, 3);
        (await _marker.GetRootFoldersIdMarkedAsNewAsync(1)).Should().Be(2);
    }

    [Fact]
    public async Task Prefetch_OneFolderWithoutAKeptCount_IsLeftToItsOwnLookup()
    {
        await _marker.PrefetchRootFoldersMarkedAsNewAsync<int>([Folder(1)]);

        _markLookups.Should().BeEmpty();
        _ownerLookups.Should().BeEmpty();
    }

    private static Folder<int> Folder(int id)
    {
        return new Folder<int>(null) { Id = id, FolderType = FolderType.DEFAULT };
    }

    private static Tag Mark(FileEntryType entryType, int entryId, int count)
    {
        return new Tag { Name = "new", Type = TagType.New, Owner = _account, EntryType = entryType, EntryId = entryId, Count = count };
    }
}
