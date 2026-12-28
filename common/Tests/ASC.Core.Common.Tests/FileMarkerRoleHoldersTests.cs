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
/// Who a new entry of a room is announced to by <see cref="FileMarker.MarkAsNewAsync{T}"/>: a PDF of a virtual data
/// room goes to the holders of its roles, everything else to the readers found later. The kind of the entry is known
/// from the entry itself, so only a PDF costs the read of its room. A DAO member a test does not name fails the call.
/// </summary>
public sealed class FileMarkerRoleHoldersTests : IDisposable
{
    private const int RoomId = 5;
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _roleHolder = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly FusionCache _cache = new(new FusionCacheOptions());
    private readonly System.Threading.Channels.Channel<FileMarkerTask> _queued = System.Threading.Channels.Channel.CreateUnbounded<FileMarkerTask>();

    public void Dispose()
    {
        _cache.Dispose();
    }

    [Fact]
    public async Task MarkAsNew_PdfOfAVirtualDataRoom_GoesToTheOtherRoleHolders()
    {
        var marker = Marker(FolderType.VirtualDataRoom);

        await marker.MarkAsNewAsync(File("Contract.pdf"));

        (await _queued.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).UserIDs.Should().Equal(_roleHolder);
    }

    [Fact]
    public async Task MarkAsNew_PdfOfAnotherRoom_IsLeftToTheReaders()
    {
        var marker = Marker(FolderType.CustomRoom);

        await marker.MarkAsNewAsync(File("Contract.pdf"));

        (await _queued.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).UserIDs.Should().BeEmpty();
    }

    [Fact]
    public async Task MarkAsNew_FileThatIsNoPdf_IsLeftToTheReadersWithoutAnyRead()
    {
        var marker = Marker(null);

        await marker.MarkAsNewAsync(File("Contract.docx"));

        (await _queued.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).UserIDs.Should().BeEmpty();
    }

    [Fact]
    public async Task MarkAsNew_FolderWithTheIdOfAPdf_IsLeftToTheReaders()
    {
        // files and folders are numbered apart: the PDF with the id of the folder is another entry
        var marker = Marker(FolderType.VirtualDataRoom);

        await marker.MarkAsNewAsync(new Folder<int>(null) { Id = 7, ParentId = RoomId, FolderType = FolderType.DEFAULT, RootFolderType = FolderType.VirtualRooms });

        (await _queued.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).UserIDs.Should().BeEmpty();
    }

    private static File<int> File(string title)
    {
        return new File<int>(null) { Id = 7, ParentId = RoomId, Title = title, RootFolderType = FolderType.VirtualRooms };
    }

    /// <param name="roomType">The type of the room of the entry; null when nothing may be read.</param>
    private FileMarker Marker(FolderType? roomType)
    {
        Dictionary<string, Func<object?[]?, object?>> folderAnswers = [];
        Dictionary<string, Func<object?[]?, object?>> fileAnswers = [];

        if (roomType.HasValue)
        {
            folderAnswers[nameof(IFolderDao<>.GetParentFoldersAsync)] = _ => new[] { new Folder<int>(null) { Id = RoomId, FolderType = roomType.Value } }.ToAsyncEnumerable();
            fileAnswers[nameof(IFileDao<>.GetFileAsync)] = _ => Task.FromResult(File("Contract.pdf"));
            fileAnswers[nameof(IFileDao<>.GetFormRoles)] = _ => new[] { new FormRole { UserId = _account }, new FormRole { UserId = _roleHolder } }.ToAsyncEnumerable();
        }

        var folderDao = StubProxy<IFolderDao<int>>.Create(folderAnswers);
        var fileDao = StubProxy<IFileDao<int>>.Create(fileAnswers);
        var daoFactory = StubProxy<IDaoFactory>.Create(new()
        {
            [nameof(IDaoFactory.GetFolderDao)] = _ => folderDao,
            [nameof(IDaoFactory.GetFileDao)] = _ => fileDao
        });

        var queue = new ASC.Common.Threading.DistributedTaskQueue<FileMarkerTask>(
            _queued.Writer,
            new MemoryCacheNotify<DistributedTaskCancelation>(),
            _cache,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ASC.Common.Threading.DistributedTaskQueue<FileMarkerTask>>.Instance,
            new InMemoryLockProvider(), new())
        {
            Name = "marker-test"
        };

        var services = new ServiceCollection()
            .AddTransient(_ => new FileMarkerTask())
            .AddSingleton(new FileMarkerQueue(new SingleQueueFactory(queue)))
            .BuildServiceProvider();

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal"));

        var securityContext = new SecurityContext(null!, null!, null!, TestAccount.SignIn(_account), null!, null!, null!, null!, null!, null!);

        return new FileMarker(tenantManager, null!, daoFactory, null!, null!, securityContext, services, null!, null!, null!, null!, null!, null!);
    }

    /// <summary>Gives the queue of the test; a proxy cannot stand for a generic method with a constraint.</summary>
    private sealed class SingleQueueFactory(object queue) : ASC.Common.Threading.IDistributedTaskQueueFactory
    {
        public ASC.Common.Threading.DistributedTaskQueue<T> CreateQueue<T>() where T : ASC.Common.Threading.DistributedTask
        {
            return (ASC.Common.Threading.DistributedTaskQueue<T>)queue;
        }
    }
}
