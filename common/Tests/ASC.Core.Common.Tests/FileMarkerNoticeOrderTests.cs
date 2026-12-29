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
/// The notice of a "new" mark carries the count of the folder, so the notices a process sends for a portal are queued in the
/// order of its writes: after the write and before the lock that orders the writes is released.
/// </summary>
public class FileMarkerNoticeOrderTests
{
    private const int TenantId = 1;

    /// <summary>The marker asks for the tags of internal and of third-party entries; one stub answers for both.</summary>
    public interface ITagDaos : ITagDao<int>, ITagDao<string>;

    [Fact]
    public async Task ExecMarkFileAsNew_TheNotice_IsQueuedUnderTheLockOfThePortal()
    {
        var sockets = Channel.CreateUnbounded<SocketData>();
        var queuedAtWrite = new List<int>();
        var queuedAtRelease = new List<int>();
        var file = new File<int>(null) { Id = 7, ParentId = 5, Title = "Notice.docx", RootFolderType = FolderType.DEFAULT };

        var handle = StubProxy<IDistributedLockHandle>.Create(new()
        {
            [nameof(IAsyncDisposable.DisposeAsync)] = _ =>
            {
                queuedAtRelease.Add(sockets.Reader.Count);

                return ValueTask.CompletedTask;
            }
        });
        var locks = StubProxy<IDistributedLockProvider>.Create(new()
        {
            [nameof(IDistributedLockProvider.TryAcquireLockAsync)] = _ => Task.FromResult(handle)
        });
        var fileDao = StubProxy<IFileDao<int>>.Create(new() { [nameof(IFileDao<>.GetFileAsync)] = _ => Task.FromResult(file) });
        var folderDao = StubProxy<IFolderDao<int>>.Create(new() { [nameof(IFolderDao<>.GetParentFoldersAsync)] = _ => AsyncEnumerable.Empty<Folder<int>>() });
        var tagDao = StubProxy<ITagDaos>.Create(new()
        {
            [nameof(ITagDao<>.GetNewTagsAsync)] = _ => AsyncEnumerable.Empty<Tag>(),
            [nameof(ITagDao<>.SaveTagsAsync)] = args =>
            {
                queuedAtWrite.Add(sockets.Reader.Count);

                return Task.FromResult((IEnumerable<Tag>)args![0]!);
            }
        });
        var daoFactory = StubProxy<IDaoFactory>.Create(new()
        {
            [nameof(IDaoFactory.GetFileDao)] = _ => fileDao,
            [nameof(IDaoFactory.GetFolderDao)] = _ => folderDao,
            [nameof(IDaoFactory.GetTagDao)] = _ => tagDao
        });

        var tenants = StubProxy<ITenantService>.Create(new() { [nameof(ITenantService.GetTenantAsync)] = _ => Task.FromResult(new Tenant(TenantId, "portal")) });
        var tenantManager = new TenantManager(tenants, null!, null!, null!, null!, null!, null!);
        var marker = new FileMarker(tenantManager, null!, daoFactory, null!, null!, null!, null!, null!, null!, null!, locks, null!, null!);
        var socketManager = new ASC.Web.Files.Utils.SocketManager(tenantManager, sockets.Writer, null!, null!, null!, null!, null!, null!);

        await marker.ExecMarkFileAsNewAsync(
            new FileMarkerTask { TenantId = TenantId, FileEntryId = file.Id, FileEntryType = FileEntryType.File, UserIDs = [Guid.NewGuid()], CurrentAccountId = ASC.Core.Configuration.Constants.Guest.ID },
            socketManager,
            TestContext.Current.CancellationToken);

        queuedAtWrite.Should().Equal(0);
        queuedAtRelease.Should().Equal(1);
        sockets.Reader.TryRead(out var notice).Should().BeTrue();
        notice!.Method.Should().Be("mark-as-new-file");
    }
}
