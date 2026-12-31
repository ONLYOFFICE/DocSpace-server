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
public class FileMarkerSharedSectionsTests : IAsyncDisposable
{
    // GlobalFolder keeps the roots of a portal in static fields by the id of the portal, so the class has an id of its own
    private const int Portal = 40417;
    private const int ShareRoot = 4;
    private const int MyDocuments = 5;
    private const int RoomsRoot = 7;
    private const int FormsRoot = 8;
    private const int ArchiveRoot = 9;
    private const int Subfolder = 51;
    private const int Room = 71;
    private const int FormRoom = 72;

    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _otherAccount = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly List<int> _reads = [];
    private readonly List<Guid> _readers = [];
    private readonly List<int[]> _sharedReads = [];
    private readonly List<int[]> _roomReads = [];
    private readonly List<(int Id, object EntryId, int Count)> _saved = [];
    private readonly List<(int Id, object EntryId, int Count)> _updated = [];

    /// <summary>What the shared read answers for a section; nothing for a section that is not here.</summary>
    private readonly Dictionary<int, List<Tag>> _marks = [];
    private readonly List<Folder<int>> _rooms = [Folder(Room, FolderType.CustomRoom), Folder(FormRoom, FolderType.FillingFormsRoom)];
    private readonly DefaultHttpContext _request = new();
    private readonly ServiceProvider _provider;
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
                    _readers.Add((Guid)args[0]!);
                    _reads.Add(((FileEntry<int>)args[1]!).Id);
                }

                return AsyncEnumerable.Empty<Tag>();
            },
            [nameof(ITagDao<>.GetNewTagsOfFoldersAsync)] = args =>
            {
                var ids = ((IReadOnlyCollection<Folder<int>>)args![1]!).Select(r => r.Id).ToArray();
                _sharedReads.Add(ids);

                return Task.FromResult(ids.ToDictionary(r => r, r => _marks.GetValueOrDefault(r) ?? []));
            },
            [nameof(ITagDao<>.SaveTagsAsync)] = args =>
            {
                var tag = (Tag)args![0]!;
                _saved.Add((tag.Id, tag.EntryId, tag.Count));

                return Task.FromResult<IEnumerable<Tag>>([tag]);
            },
            [nameof(ITagDao<>.UpdateNewTags)] = args =>
            {
                var tag = (Tag)args![0]!;
                _updated.Add((tag.Id, tag.EntryId, tag.Count));

                return Task.CompletedTask;
            }
        });

        var folderDao = StubProxy<IFolderDao<int>>.Create(new()
        {
            [nameof(IFolderDao<>.GetFolderIDShareAsync)] = _ => Task.FromResult(ShareRoot),
            [nameof(IFolderDao<>.GetFolderIDVirtualRooms)] = _ => Task.FromResult(RoomsRoot),
            [nameof(IFolderDao<>.GetFolderAsync)] = args => Task.FromResult(Folder((int)args![0]!, (int)args[0]! == RoomsRoot ? FolderType.VirtualRooms : FolderType.DEFAULT)),
            [nameof(IFolderDao<>.GetParentFoldersAsync)] = args => new[] { Folder((int)args![0]!, FolderType.DEFAULT) }.ToAsyncEnumerable(),
            [nameof(IFolderDao<>.GetFoldersAsync)] = args =>
            {
                var ids = ((IEnumerable<int>)args![0]!).ToArray();
                _roomReads.Add(ids);

                return _rooms.Where(r => ids.Contains(r.Id)).ToAsyncEnumerable();
            }
        });

        var daoFactory = StubProxy<IDaoFactory>.Create(new()
        {
            [nameof(IDaoFactory.GetTagDao)] = _ => tagDao,
            [nameof(IDaoFactory.GetFolderDao)] = _ => folderDao,
            [nameof(IDaoFactory.GetCacheFolderDao)] = _ => folderDao
        });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);
        services.AddHybridCache((IConnectionMultiplexer)null!);
        _provider = services.BuildServiceProvider();

        TestAccount.SignIn(_request, _account);
        var authContext = new AuthContext(new HttpContextAccessor { HttpContext = _request });
        var securityContext = new SecurityContext(null!, null!, null!, authContext, null!, null!, null!, null!, null!, null!);

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(Portal, "portal"));

        // nobody is a guest: the caller is not the outsider, for whom "Shared with me" has no root
        var userService = StubProxy<IUserService>.Create(new()
        {
            [nameof(IUserService.GetUserGroupRefsAsync)] = _ => Task.FromResult<IDictionary<string, UserGroupRef>>(new Dictionary<string, UserGroupRef>())
        });
        var users = new UserManager(userService, tenantManager, null!, null!, null!, null!, null!,
            new ASC.Core.Users.Constants(new ConfigurationBuilder().Build()), null!, null!, null!, null!, null!, null!, null!);
        var globalFolder = new GlobalFolder(null!, null!, authContext, tenantManager, users, null!, null!, null!);

        // no room is muted, for either account; the settings are found in the cache, without a database
        var settingsCache = _provider.GetRequiredService<IFusionCache>();
        foreach (var account in new[] { _account, _otherAccount })
        {
            settingsCache.Set($"{RoomsNotificationSettings.ID}{Portal}{account}", new RoomsNotificationSettings { DisabledRooms = [] }, options => options.SetDuration(TimeSpan.FromMinutes(5)));
        }

        var roomsNotifications = new RoomsNotificationSettingsHelper(new SettingsManager(_provider, NullLogger<SettingsManager>.Instance, authContext, tenantManager, null!, settingsCache));
        var markerCache = new FileMarkerCache(_provider.GetRequiredService<IFusionCacheProvider>());

        _marker = new FileMarker(tenantManager, null!, daoFactory, globalFolder, null!, securityContext, null!, null!, roomsNotifications, markerCache, null!, null!, null!);
    }

    public ValueTask DisposeAsync()
    {
        return _provider.DisposeAsync();
    }

    [Fact]
    public async Task ListingsOfSharedSections_MakeOneReadOfAllOfThem()
    {
        _marker.ShareSectionsNewTags([Folder(MyDocuments, FolderType.USER), Folder(RoomsRoot, FolderType.VirtualRooms), Folder(FormsRoot, FolderType.Forms)]);

        await _marker.SetTagsNewAsync(Folder(RoomsRoot, FolderType.VirtualRooms), []);
        await _marker.SetTagsNewAsync(Folder(RoomsRoot, FolderType.VirtualRooms), []);
        await _marker.SetTagsNewAsync(Folder(MyDocuments, FolderType.USER), []);

        _sharedReads.Should().ContainSingle().Which.Should().Equal(MyDocuments, RoomsRoot);
        _reads.Should().BeEmpty();
    }

    [Fact]
    public void SectionsShared_NoneListed_NothingIsRead()
    {
        _marker.ShareSectionsNewTags([Folder(MyDocuments, FolderType.USER), Folder(RoomsRoot, FolderType.VirtualRooms)]);

        _sharedReads.Should().BeEmpty();
    }

    [Fact]
    public async Task ListingOfFolderThatIsNotAmongTheShared_ReadsForItself()
    {
        _marker.ShareSectionsNewTags([Folder(RoomsRoot, FolderType.VirtualRooms), Folder(FormsRoot, FolderType.Forms)]);

        await _marker.SetTagsNewAsync(Folder(MyDocuments, FolderType.USER), []);

        _reads.Should().Equal(MyDocuments);
        _sharedReads.Should().BeEmpty();
    }

    [Fact]
    public async Task ListingOfSharedWithMe_ReadsForItself()
    {
        _marker.ShareSectionsNewTags([Folder(ShareRoot, FolderType.SHARE), Folder(RoomsRoot, FolderType.VirtualRooms)]);

        await _marker.SetTagsNewAsync(Folder(ShareRoot, FolderType.SHARE), []);

        _reads.Should().Equal(ShareRoot);
        _sharedReads.Should().BeEmpty();
    }

    [Fact]
    public async Task ListingsOfSectionsNotShared_ReadEachTime()
    {
        await _marker.SetTagsNewAsync(Folder(RoomsRoot, FolderType.VirtualRooms), []);
        await _marker.SetTagsNewAsync(Folder(RoomsRoot, FolderType.VirtualRooms), []);

        _reads.Should().Equal(RoomsRoot, RoomsRoot);
    }

    /// <summary>
    /// A listing corrects the count of the section's mark in the tags it was given. The tags are its own copies: the
    /// next listing of the request starts from the marks as they were read, and the marks of the read are not changed.
    /// </summary>
    [Fact]
    public async Task ListingsOfSharedSection_GetTheirOwnCopies_OneCorrectsACount_TheOtherStartsFromTheMarksAsRead()
    {
        var own = Mark(1, MyDocuments, 3);
        _marks[MyDocuments] = [own, Mark(2, Subfolder, 1)];
        _marker.ShareSectionsNewTags([Folder(MyDocuments, FolderType.USER), Folder(RoomsRoot, FolderType.VirtualRooms)]);
        var first = Folder(MyDocuments, FolderType.USER);
        var second = Folder(MyDocuments, FolderType.USER);

        await _marker.SetTagsNewAsync(first, [Folder(Subfolder, FolderType.DEFAULT)]);

        // the section's mark counted three, one is new in the section: the listing wrote the count it found
        _updated.Should().Equal((1, MyDocuments, 1));

        await _marker.SetTagsNewAsync(second, [Folder(Subfolder, FolderType.DEFAULT)]);

        own.Count.Should().Be(3);
        first.NewForMe.Should().Be(3);
        second.NewForMe.Should().Be(3);
        _updated.Should().Equal((1, MyDocuments, 1), (1, MyDocuments, 1));
        _sharedReads.Should().ContainSingle();
    }

    /// <summary>
    /// A section outside Rooms, AI agents and the AI hub reports what its own mark counts, and that mark comes with the
    /// shared read: here it counts three although two are new directly in the section.
    /// </summary>
    [Theory]
    [InlineData(MyDocuments, FolderType.USER)]
    [InlineData(ArchiveRoot, FolderType.Archive)]
    public async Task ListingOfSectionOutsideRooms_ReportsTheCountOfItsOwnMarkInTheSharedRead(int sectionId, FolderType sectionType)
    {
        _marks[sectionId] = [Mark(1, sectionId, 3), Mark(2, Subfolder, 2)];
        _marker.ShareSectionsNewTags([Folder(sectionId, sectionType), Folder(RoomsRoot, FolderType.VirtualRooms)]);
        var section = Folder(sectionId, sectionType);
        var subfolder = Folder(Subfolder, FolderType.DEFAULT);

        await _marker.SetTagsNewAsync(section, [subfolder]);

        section.NewForMe.Should().Be(3);
        subfolder.NewForMe.Should().Be(2);
        _saved.Should().BeEmpty("the section has its mark");
        _reads.Should().BeEmpty();
    }

    /// <summary>
    /// Without the section's own mark in the shared read the section reports nothing new, here with two new in a
    /// folder of it, and the listing writes a mark for the section with that count.
    /// </summary>
    [Theory]
    [InlineData(MyDocuments, FolderType.USER)]
    [InlineData(ArchiveRoot, FolderType.Archive)]
    public async Task ListingOfSectionOutsideRooms_WithoutItsOwnMarkInTheSharedRead_ReportsNothingNew(int sectionId, FolderType sectionType)
    {
        _marks[sectionId] = [Mark(2, Subfolder, 2)];
        _marker.ShareSectionsNewTags([Folder(sectionId, sectionType), Folder(RoomsRoot, FolderType.VirtualRooms)]);
        var section = Folder(sectionId, sectionType);
        var subfolder = Folder(Subfolder, FolderType.DEFAULT);

        await _marker.SetTagsNewAsync(section, [subfolder]);

        section.NewForMe.Should().Be(0);
        subfolder.NewForMe.Should().Be(2);
        _saved.Should().Equal((-1, sectionId, 2));
    }

    /// <summary>
    /// Rooms and Forms start from the marks of the rooms root and tell its rooms apart by their kind: the kinds of the
    /// marked rooms are read once for the listings of the request.
    /// </summary>
    [Fact]
    public async Task ListingsOfRoomsAndForms_ReadTheKindsOfTheMarkedRoomsOnce()
    {
        _marks[RoomsRoot] = [Mark(1, RoomsRoot, 2), Mark(2, Room, 2), Mark(3, FormRoom, 1)];
        _marker.ShareSectionsNewTags([Folder(MyDocuments, FolderType.USER), Folder(RoomsRoot, FolderType.VirtualRooms), Folder(FormsRoot, FolderType.Forms)]);
        var rooms = Folder(RoomsRoot, FolderType.VirtualRooms);
        var roomsAgain = Folder(RoomsRoot, FolderType.VirtualRooms);
        var forms = Folder(FormsRoot, FolderType.Forms);

        await _marker.SetTagsNewAsync(rooms, []);
        await _marker.SetTagsNewAsync(roomsAgain, []);
        await _marker.SetTagsNewAsync(forms, []);

        _roomReads.Should().ContainSingle().Which.Should().BeEquivalentTo([RoomsRoot, Room, FormRoom]);
        rooms.NewForMe.Should().Be(2);
        roomsAgain.NewForMe.Should().Be(2);
        forms.NewForMe.Should().Be(1);
        _sharedReads.Should().ContainSingle();
        _saved.Should().BeEmpty();
        _updated.Should().BeEmpty();
    }

    /// <summary>The shared read was made for one account: a listing another account of the scope makes reads for itself.</summary>
    [Fact]
    public async Task ListingByAnotherAccountOfTheScope_TakesNothingFromTheSharedRead()
    {
        _marks[MyDocuments] = [Mark(1, MyDocuments, 3), Mark(2, Subfolder, 3)];
        _marker.ShareSectionsNewTags([Folder(MyDocuments, FolderType.USER), Folder(RoomsRoot, FolderType.VirtualRooms)]);
        var section = Folder(MyDocuments, FolderType.USER);

        TestAccount.SignIn(_request, _otherAccount);
        await _marker.SetTagsNewAsync(section, [Folder(Subfolder, FolderType.DEFAULT)]);

        _sharedReads.Should().BeEmpty();
        _reads.Should().Equal(MyDocuments);
        _readers.Should().Equal(_otherAccount);
        section.NewForMe.Should().Be(0);
    }

    private static Tag Mark(int id, int folderId, int count)
    {
        return new Tag("new", TagType.New, _account, count) { Id = id, EntryId = folderId, EntryType = FileEntryType.Folder };
    }

    private static Folder<int> Folder(int id, FolderType type)
    {
        return new Folder<int>(null) { Id = id, FolderType = type };
    }
}
