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

using ASC.Files.Core.Services.WCFService.FileOperations;
using ASC.Webhooks.Core.EF.Model;

namespace ASC.Web.Files.Services.WCFService.FileOperations;

[ProtoContract]
public record FileDeleteOperationData<T> : FileOperationData<T>
{
    [ProtoMember(7)]
    public bool IgnoreException { get; set; }

    [ProtoMember(8)]
    public bool Immediately { get; set; }

    [ProtoMember(9)]
    public bool IsEmptyTrash { get; set; }

    [ProtoMember(10)]
    public IEnumerable<int> FilesVersions { get; set; }

    public FileDeleteOperationData()
    {

    }

    public FileDeleteOperationData(
        IEnumerable<T> folders,
        IEnumerable<T> files,
        IEnumerable<int> versions,
        int tenantId,
        Guid userId,
        IDictionary<string, string> headers,
        ExternalSessionSnapshot sessionSnapshot,
        bool holdResult = true,
        bool ignoreException = false,
        bool immediately = false,
        bool isEmptyTrash = false) : base(folders, files, tenantId, userId, headers, sessionSnapshot, holdResult)
    {
        IgnoreException = ignoreException;
        Immediately = immediately;
        IsEmptyTrash = isEmptyTrash;
        FilesVersions = versions;
    }
}

[Transient]
public class FileDeleteOperation : ComposeFileOperation<FileDeleteOperationData<string>, FileDeleteOperationData<int>>
{
    public FileDeleteOperation() { }

    public FileDeleteOperation(IServiceProvider serviceProvider) : base(serviceProvider) { }

    public override FileOperationType FileOperationType { get; set; } = FileOperationType.Delete;

    public override Task RunJob(CancellationToken cancellationToken)
    {
        DaoOperation = new FileDeleteOperation<int>(_serviceProvider, Data);
        ThirdPartyOperation = new FileDeleteOperation<string>(_serviceProvider, ThirdPartyData);

        return base.RunJob(cancellationToken);
    }
}

internal class FileDeleteOperation<T> : FileOperation<FileDeleteOperationData<T>, T>
{
    private const int DeleteBatchSize = 100;

    private int _trashId;
    private readonly bool _ignoreException;
    private readonly bool _immediately;
    private readonly bool _isEmptyTrash;
    private readonly Dictionary<string, StringValues> _headers;
    private readonly IEnumerable<int> _filesVersions;

    public override FileOperationType FileOperationType { get; set; } = FileOperationType.Delete;

    public FileDeleteOperation(IServiceProvider serviceProvider, FileDeleteOperationData<T> fileOperationData)
    : base(serviceProvider, fileOperationData)
    {
        _ignoreException = fileOperationData.IgnoreException;
        _immediately = fileOperationData.Immediately;
        _headers = fileOperationData.Headers?.ToDictionary(x => x.Key, x => new StringValues(x.Value));
        _isEmptyTrash = fileOperationData.IsEmptyTrash;
        _filesVersions = fileOperationData.FilesVersions;
    }

    protected override int InitTotalProgressSteps()
    {
        if (_filesVersions != null && _filesVersions.Any() && Files.Count > 0)
        {
            return _filesVersions.Count();
        }

        return base.InitTotalProgressSteps();
    }

    protected override async Task DoJob(AsyncServiceScope serviceScope)
    {
        var folderDao = serviceScope.ServiceProvider.GetService<IFolderDao<int>>();
        var filesMessageService = serviceScope.ServiceProvider.GetService<FilesMessageService>();
        var tenantManager = serviceScope.ServiceProvider.GetService<TenantManager>();

        await tenantManager.SetCurrentTenantAsync(CurrentTenantId);

        var externalShare = serviceScope.ServiceProvider.GetRequiredService<ExternalShare>();
        externalShare.Initialize(SessionSnapshot);
        _trashId = await folderDao.GetFolderIDTrashAsync(true);

        Folder<T> root = null;
        if (0 < Folders.Count)
        {
            root = await FolderDao.GetRootFolderAsync(Folders[0]);
        }
        else if (0 < Files.Count)
        {
            root = await FolderDao.GetRootFolderByFileAsync(Files[0]);
        }
        if (root != null)
        {
            Result += $"folder_{root.Id}{SplitChar}";
        }

        if (_filesVersions != null && _filesVersions.Any() && Files.Count > 0)
        {
            await DeleteFileVersionAsync(Files.FirstOrDefault(), _filesVersions, serviceScope);
        }
        else
        {
            if (_isEmptyTrash)
            {
                await DeleteFilesAsync(Files, serviceScope, true);
                await DeleteFoldersAsync(Folders, serviceScope, true);

                var trash = await folderDao.GetFolderAsync(_trashId);
                await filesMessageService.SendAsync(MessageAction.TrashEmptied, trash, _headers);
            }
            else
            {
                await DeleteFilesAsync(Files, serviceScope, true);
                await DeleteFoldersAsync(Folders, serviceScope, true);
            }
        }
    }

    private async Task DeleteFoldersAsync(IEnumerable<T> folderIds, IServiceScope scope, bool isNeedSendActions = false, bool checkPermissions = true)
    {
        var scopeClass = scope.ServiceProvider.GetService<FileDeleteOperationScope>();
        var socketManager = scope.ServiceProvider.GetService<SocketManager>();
        var webhookManager = scope.ServiceProvider.GetService<WebhookManager>();
        var fileSharing = scope.ServiceProvider.GetService<FileSharing>();
        var authContext = scope.ServiceProvider.GetService<AuthContext>();
        var notifyClient = scope.ServiceProvider.GetService<NotifyClient>();
        var permissionsManager = scope.ServiceProvider.GetService<DeletePermissionsCheck<T>>();
        var tenantQuotaFeatureStatHelper = scope.ServiceProvider.GetService<TenantQuotaFeatureStatHelper>();
        var quotaSocketManager = scope.ServiceProvider.GetService<QuotaSocketManager>();

        var (fileMarker, filesMessageService, roomLogoManager) = scopeClass;
        roomLogoManager.EnableAudit = false;

        var webhookTrigger = WebhookTrigger.All;
        IEnumerable<DbWebhooksConfig> webhookConfigs = null;
        Func<Task> publishWebhook = null;

        foreach (var folderId in folderIds)
        {
            CancellationToken.ThrowIfCancellationRequested();

            // Intentional re-read: must use current folder state at execution time (TOCTOU mitigation).
            // Pre-check was done before enqueue, but permissions/locks/existence may have changed.
            var folder = await FolderDao.GetFolderAsync(folderId);
            var isRoom = folder.IsRoom;

            var canDelete = await FilesSecurity.CanDeleteAsync(folder);
            checkPermissions = isRoom ? !canDelete : checkPermissions;

            T canCalculate = default;

            var errorMsg = await permissionsManager.CheckFolderPermissionsAsync(
                [folder], _immediately, checkPermissions, !_ignoreException);

            if (errorMsg == null && !_ignoreException)
            {
                // one blocked file (e.g. open for editing) fails the whole folder up front,
                // so the subtree is not left half-deleted; lenient flows keep the old behavior
                errorMsg = await permissionsManager.CheckSubtreeFilesPermissionsAsync(folder, checkPermissions);
            }

            if (errorMsg != null)
            {
                if (!_ignoreException && checkPermissions && !canDelete)
                {
                    canCalculate = FolderDao.CanCalculateSubitems(folderId) ? default : folderId;
                }

                Err = errorMsg;
            }
            else
            {
                canCalculate = FolderDao.CanCalculateSubitems(folderId) ? default : folderId;
                await fileMarker.RemoveMarkAsNewForAllAsync(folder);

                if (folder.ProviderEntry && (folder.Id.Equals(folder.RootId) || isRoom))
                {
                    if (ProviderDao != null)
                    {
                        List<AceWrapper> aces = null;

                        if (folder.RootFolderType is FolderType.VirtualRooms or FolderType.Archive)
                        {
                            var providerInfo = await ProviderDao.GetProviderInfoAsync(folder.ProviderId);
                            if (providerInfo.FolderId != null)
                            {
                                await roomLogoManager.DeleteAsync(providerInfo.FolderId, checkPermissions);
                            }

                            aces = await fileSharing.GetSharedInfoAsync(folder);
                        }

                        if (isNeedSendActions)
                        {
                            webhookTrigger = isRoom
                                ? folder.FolderType.RoomDeletedWebhook()
                                : WebhookTrigger.FolderDeleted;
                            publishWebhook = await webhookManager.TryPrepareAsync(webhookTrigger, folder);
                        }

                        await socketManager.DeleteFolder(folder, action: async () => await ProviderDao.RemoveProviderInfoAsync(folder.ProviderId));

                        if (isRoom)
                        {
                            await notifyClient.SendRoomRemovedAsync(folder, aces, authContext.CurrentAccount.ID);
                        }

                        if (isNeedSendActions)
                        {
                            var action = isRoom
                                ? folder.FolderType.RoomDeletedAction()
                                : MessageAction.ThirdPartyDeleted;

                            await filesMessageService.SendAsync(action, folder, _headers, folder.Id.ToString(), folder.ProviderKey);
                            await publishWebhook();

                            if (isRoom && folder.RootFolderType is FolderType.VirtualRooms or FolderType.Archive)
                            {
                                var (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountRoomFeature, int>();
                                _ = quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
                            }
                        }
                    }

                    ProcessedFolder(folderId);
                }
                else
                {
                    var immediately = _immediately || !FolderDao.UseTrashForRemoveAsync(folder);
                    var projectRoomIds = immediately ? await GetProjectRoomIdsAsync(scope, folder) : null;
                    if (immediately && FolderDao.UseRecursiveOperation(folder.Id, default(T)))
                    {
                        // fast path: the whole subtree is checked and cleaned at once, folder rows are
                        // then removed by the single DeleteFolderAsync cascade below; per-folder recursion
                        // stays as a fallback for mixed/restricted subtrees
                        List<Folder<T>> deletedSubtree = null;

                        // built before the content goes: the entry is re-read for the payload, and after the subtree
                        // delete it would describe an emptied folder (no files, its counters already lowered).
                        // Published only if the folder itself is deleted below
                        if (isNeedSendActions)
                        {
                            webhookTrigger = isRoom
                                ? folder.FolderType.RoomDeletedWebhook()
                                : WebhookTrigger.FolderDeleted;
                            publishWebhook = await webhookManager.TryPrepareAsync(webhookTrigger, folder);
                        }

                        if (folder.Id is int && (_immediately || folder.RootFolderType == FolderType.TRASH))
                        {
                            deletedSubtree = await TryDeleteSubtreeContentAsync(folder, scope, checkPermissions);
                        }

                        if (deletedSubtree == null)
                        {
                            var files = await FileDao.GetFilesAsync(folder.Id).ToListAsync();
                            await DeleteFilesAsync(files, scope, checkPermissions: checkPermissions);

                            var folders = await FolderDao.GetFoldersAsync(folder.Id).ToListAsync();
                            await DeleteFoldersAsync(folders.Select(f => f.Id).ToList(), scope, checkPermissions: checkPermissions);
                        }

                        if (deletedSubtree != null || await FolderDao.IsEmptyAsync(folder.Id))
                        {
                            var aces = new List<AceWrapper>();

                            if (isRoom)
                            {
                                await roomLogoManager.DeleteAsync(folder.Id, checkPermissions);
                                aces = await fileSharing.GetSharedInfoAsync(folder);
                            }

                            // the counter of a form filling room is kept on the Forms root folder, not on the VirtualRooms root;
                            // the Forms root is resolved before the room is deleted so that the counter transfer
                            // performed on its lazy creation still sees the room
                            var counterFolderId = isRoom && folder.RootFolderType == FolderType.VirtualRooms && folder.FolderType == FolderType.FillingFormsRoom
                                ? await FolderDao.GetFolderIDFormsAsync(true)
                                : folder.ParentId;

                            // socket events only for the operation's top-level folders: nested ones
                            // (reached via recursion) are not shown on the client by themselves
                            if (Folders.Contains(folderId))
                            {
                                await socketManager.DeleteFolder(folder, action: async () => await FolderDao.DeleteFolderAsync(folder.Id));
                            }
                            else
                            {
                                await FolderDao.DeleteFolderAsync(folder.Id);
                            }

                            if (deletedSubtree != null)
                            {
                                // the cascade above has removed the subfolder rows —
                                // only now their progress may be reported (no per-subfolder
                                // socket events: nested items are not shown on the client)
                                foreach (var subfolder in deletedSubtree)
                                {
                                    ProcessedFolder(subfolder.Id);
                                    await ProgressStep(FolderDao.CanCalculateSubitems(subfolder.Id) ? default : subfolder.Id);
                                }
                            }

                            if (isRoom && folder.RootFolderType == FolderType.VirtualRooms)
                            {
                                await FolderDao.ChangeTreeFolderSizeAsync(counterFolderId, -folder.Counter);
                            }

                            if (isNeedSendActions)
                            {
                                if (isRoom)
                                {
                                    await notifyClient.SendRoomRemovedAsync(folder, aces, authContext.CurrentAccount.ID);
                                    await filesMessageService.SendAsync(
                                        folder.FolderType.RoomDeletedAction(),
                                        folder,
                                        _headers,
                                        folder.Title);
                                }
                                else
                                {
                                    await filesMessageService.SendAsync(MessageAction.FolderDeleted, folder, _headers, folder.Title);
                                }

                                await publishWebhook();

                                if (isRoom && folder.RootFolderType is FolderType.VirtualRooms or FolderType.Archive)
                                {
                                    var (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountRoomFeature, int>();
                                    _ = quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
                                }
                            }

                            await NotifyProjectRoomsUpdatedAsync(scope, projectRoomIds);

                            ProcessedFolder(folderId);
                        }
                    }
                    else
                    {
                        var files = await FileDao.GetFilesAsync(folder.Id, new OrderBy(SortedByType.AZ, true), FilterType.FilesOnly, false, Guid.Empty, string.Empty, null, false, withSubfolders: true).ToListAsync();

                        if (folder.FolderType is FolderType.FormFillingFolderInProgress or FolderType.FormFillingFolderDone)
                        {
                            await FolderDao.ChangeFolderTypeAsync(folder, FolderType.DEFAULT);
                            var tasks = files.Select(async file =>
                            {
                                await LinkDao.DeleteAllLinkAsync(file.Id);
                                await FileDao.SaveProperties(file.Id, null);
                            });

                            await Task.WhenAll(tasks);
                        }

                        if (folder.ParentRoomType == FolderType.VirtualDataRoom)
                        {
                            var tasks = files.Where(file => file.IsPdf).Select(async file =>
                            {
                                await FileDao.SaveProperties(file.Id, null);
                                await FileDao.DeleteFormRolesAsync(file.Id);
                            });

                            await Task.WhenAll(tasks);
                        }

                        errorMsg = await permissionsManager.CheckFolderFilesPermissionsAsync(files, checkPermissions);
                        if (!_ignoreException && errorMsg != null)
                        {
                            Err = errorMsg;
                        }
                        else
                        {
                            if (immediately)
                            {
                                var aces = new List<AceWrapper>();

                                if (isRoom)
                                {
                                    var room = await roomLogoManager.DeleteAsync(folder.Id, checkPermissions);
                                    await socketManager.UpdateFolderAsync(room);
                                    aces = await fileSharing.GetSharedInfoAsync(folder);
                                }

                                if (isNeedSendActions)
                                {
                                    webhookTrigger = isRoom
                                        ? folder.FolderType.RoomDeletedWebhook()
                                        : WebhookTrigger.FolderDeleted;
                                    publishWebhook = await webhookManager.TryPrepareAsync(webhookTrigger, folder);
                                }

                                // the counter of a form filling room is kept on the Forms root folder, not on the VirtualRooms root;
                                // the Forms root is resolved before the room is deleted so that the counter transfer
                                // performed on its lazy creation still sees the room
                                var counterFolderId = isRoom && folder.RootFolderType == FolderType.VirtualRooms && folder.FolderType == FolderType.FillingFormsRoom
                                    ? await FolderDao.GetFolderIDFormsAsync(true)
                                    : folder.ParentId;

                                // socket events only for the operation's top-level folders: nested ones
                                // (reached via recursion) are not shown on the client by themselves
                                if (Folders.Contains(folderId))
                                {
                                    await socketManager.DeleteFolder(folder, action: async () => await FolderDao.DeleteFolderAsync(folder.Id));
                                }
                                else
                                {
                                    await FolderDao.DeleteFolderAsync(folder.Id);
                                }

                                if (isRoom && folder.RootFolderType == FolderType.VirtualRooms)
                                {
                                    await FolderDao.ChangeTreeFolderSizeAsync(counterFolderId, -folder.Counter);
                                }

                                if (isNeedSendActions)
                                {
                                    if (isRoom)
                                    {
                                        await notifyClient.SendRoomRemovedAsync(folder, aces, authContext.CurrentAccount.ID);
                                        await filesMessageService.SendAsync(
                                            folder.FolderType.RoomDeletedAction(),
                                            folder,
                                            _headers,
                                            folder.Title);
                                    }
                                    else
                                    {
                                        await filesMessageService.SendAsync(MessageAction.FolderDeleted, folder, _headers, folder.Title);
                                    }

                                    await publishWebhook();

                                    if (isRoom && folder.RootFolderType is FolderType.VirtualRooms or FolderType.Archive)
                                    {
                                        var (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountRoomFeature, int>();
                                        _ = quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
                                    }
                                }

                                await NotifyProjectRoomsUpdatedAsync(scope, projectRoomIds);
                            }
                            else
                            {
                                if (isNeedSendActions)
                                {
                                    webhookTrigger = WebhookTrigger.FolderTrashed;
                                    webhookConfigs = await webhookManager.TryGetWebhookConfigsAsync(webhookTrigger, folder);
                                }

                                await socketManager.DeleteFolder(folder, action: async () => await FolderDao.MoveFolderAsync(folder.Id, _trashId, CancellationToken));

                                if (isNeedSendActions)
                                {
                                    await filesMessageService.SendAsync(MessageAction.FolderMovedToTrash, folder, _headers, folder.Title);
                                    await webhookManager.PublishAsync(webhookTrigger, webhookConfigs, folder);

                                    if (isRoom && folder.RootFolderType is FolderType.VirtualRooms or FolderType.Archive)
                                    {
                                        var (name, value) = await tenantQuotaFeatureStatHelper.GetStatAsync<CountRoomFeature, int>();
                                        _ = quotaSocketManager.ChangeQuotaUsedValueAsync(name, value);
                                    }
                                }
                            }

                            ProcessedFolder(folderId);
                        }
                    }
                }
            }

            await ProgressStep(canCalculate);
        }
    }

    private async Task<List<int>> GetProjectRoomIdsAsync(IServiceScope scope, Folder<T> folder)
    {
        if (folder is not Folder<int> { FolderType: FolderType.AiProjectRoom } project)
        {
            return null;
        }

        return await scope.ServiceProvider.GetService<AiProjectRoomDao>().GetRoomIdsAsync(CurrentTenantId, project.Id);
    }

    private async Task NotifyProjectRoomsUpdatedAsync(IServiceScope scope, List<int> roomIds)
    {
        if (roomIds is not { Count: > 0 })
        {
            return;
        }

        var socketManager = scope.ServiceProvider.GetService<SocketManager>();
        var folderDao = scope.ServiceProvider.GetService<IFolderDao<int>>();

        foreach (var roomId in roomIds)
        {
            try
            {
                var room = await folderDao.GetFolderAsync(roomId);
                if (room != null)
                {
                    await socketManager.UpdateFolderAsync(room);
                }
            }
            catch (Exception e)
            {
                Logger.WarningRoomUpdateEventNotSent(e, roomId);
            }
        }
    }

    // Deletes the content of the folder subtree without per-folder recursion: bulk permission check,
    // batched deletion of all subtree files, then per-subfolder new-marker cleanup. The folder rows
    // themselves are removed by the DeleteFolderAsync cascade on the root, so the returned subfolders
    // get their progress reported by the caller only after that cascade succeeds. No socket events are
    // sent for them: nested items are not displayed anywhere on the client by themselves.
    // Returns null when the subtree cannot be handled this way (restricted/hidden items, providers,
    // permission errors, files left behind) — the caller then falls back to the per-folder recursion.
    private async Task<List<Folder<T>>> TryDeleteSubtreeContentAsync(Folder<T> folder, IServiceScope scope, bool checkPermissions)
    {
        var permissionsManager = scope.ServiceProvider.GetService<DeletePermissionsCheck<T>>();
        var daoFactory = scope.ServiceProvider.GetService<IDaoFactory>();
        var scopeClass = scope.ServiceProvider.GetService<FileDeleteOperationScope>();
        var (fileMarker, _, _) = scopeClass;

        var subfolders = await FolderDao.GetFoldersAsync(folder.Id, null, FilterType.FoldersOnly, false, Guid.Empty, string.Empty, withSubfolders: true).ToListAsync();

        if (subfolders.Count == 0)
        {
            // flat folder: the regular path already deletes its files in batches
            return null;
        }

        if (subfolders.Exists(f => f.ProviderEntry || f.IsRoom))
        {
            return null;
        }

        var subtreeFilesCount = await FileDao.GetFilesCountAsync(folder.Id, FilterType.FilesOnly, false, Guid.Empty, string.Empty, null, false, withSubfolders: true);

        // the queries above hide entries the current user is restricted from, while the folder cascade
        // would still remove them; the unfiltered count detects such entries and rejects the fast path
        if (await FolderDao.GetItemsCountAsync(folder.Id) != subfolders.Count + subtreeFilesCount)
        {
            return null;
        }

        var errorMsg = await permissionsManager.CheckFolderPermissionsAsync(subfolders, _immediately, checkPermissions, !_ignoreException);
        if (errorMsg != null)
        {
            return null;
        }

        // files are deleted page by page instead of materializing the whole subtree;
        // always the first page — deletion shifts the remaining files to the front.
        // A page that fails to shrink means some files cannot be deleted — give up,
        // the final count check below rejects the fast path then
        var previousCount = subtreeFilesCount;

        while (true)
        {
            var page = await FileDao.GetFilesAsync(folder.Id, new OrderBy(SortedByType.AZ, true), FilterType.FilesOnly, false, Guid.Empty, string.Empty, null, false, withSubfolders: true, count: DeleteBatchSize)
                .Select(f => f.Id)
                .ToListAsync();

            if (page.Count == 0)
            {
                break;
            }

            await DeleteFilesAsync(page, scope, checkPermissions: checkPermissions);

            if (page.Count < DeleteBatchSize)
            {
                // a short page held every file the listing returns: a file that could not be deleted, or one that
                // arrived meanwhile, is found by the count that decides below whether the cascade may run
                break;
            }

            var remaining = await FileDao.GetFilesCountAsync(folder.Id, FilterType.FilesOnly, false, Guid.Empty, string.Empty, null, false, withSubfolders: true);
            if (remaining >= previousCount)
            {
                break;
            }

            previousCount = remaining;
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var newTags = await tagDao.GetTagsAsync([TagType.New], subfolders).ToListAsync();
        var subfoldersById = subfolders.ToDictionary(f => f.Id.ToString());

        foreach (var tagGroup in newTags.Where(t => t.EntryId != null).GroupBy(t => t.EntryId.ToString()))
        {
            if (!subfoldersById.TryGetValue(tagGroup.Key, out var subfolder))
            {
                continue;
            }

            foreach (var owner in tagGroup.Select(t => t.Owner).Distinct())
            {
                await fileMarker.RemoveMarkAsNewAsync(subfolder, owner);
            }
        }

        // every subtree file must be gone before the cascade removes the folder rows;
        // checked last to keep the race window with concurrent uploads minimal
        if (await FolderDao.GetItemsCountAsync(folder.Id) != subfolders.Count)
        {
            return null;
        }

        return subfolders;
    }

    private async Task DeleteFilesAsync(IEnumerable<T> fileIds, IServiceScope scope, bool isNeedSendActions = false, bool checkPermissions = true)
    {
        var scopeClass = scope.ServiceProvider.GetService<FileDeleteOperationScope>();
        var socketManager = scope.ServiceProvider.GetService<SocketManager>();
        var webhookManager = scope.ServiceProvider.GetService<WebhookManager>();
        var security = scope.ServiceProvider.GetService<DeletePermissionsCheck<T>>();
        var daoFactory = scope.ServiceProvider.GetService<IDaoFactory>();

        var (fileMarker, filesMessageService, _) = scopeClass;

        var toDeleteImmediately = new List<File<T>>();
        var toTrash = new TrashBatch<T>(DeleteBatchSize, files => TrashCollectedAsync(files, scope, daoFactory, isNeedSendActions));

        var ids = fileIds as IReadOnlyCollection<T> ?? fileIds?.ToList() ?? [];
        if (ids.Count == 0)
        {
            return;
        }

        // Intentional re-read: must use current file state at execution time (TOCTOU mitigation).
        // Pre-check was done before enqueue, but permissions/locks/existence may have changed.
        // The re-read and the permission checks are batched: one query for the whole set instead
        // of several per file.
        var filesById = new Dictionary<T, File<T>>(ids.Count);
        await foreach (var loaded in FileDao.GetFilesAsync(ids))
        {
            filesById.TryAdd(loaded.Id, loaded);
        }

        var loadedFiles = filesById.Values.ToList();
        var errors = await security.CheckFilesPermissionsAsync(loadedFiles, checkPermissions);

        // New-markers: one tag query for the whole set; per-owner removal runs only for
        // files that actually have them and will actually be processed
        var processable = loadedFiles
            .Where(f => !errors.TryGetValue(f.Id, out var e) || (_ignoreException && e != FilesCommonResource.ErrorMessage_FileNotFound))
            .ToList();

        if (processable.Count > 0)
        {
            var tagDao = daoFactory.GetTagDao<T>();
            var newTags = await tagDao.GetTagsAsync([TagType.New], processable).ToListAsync();
            var processableById = processable.ToDictionary(f => f.Id.ToString());

            foreach (var tagGroup in newTags.Where(t => t.EntryId != null && t.EntryType == FileEntryType.File).GroupBy(t => t.EntryId.ToString()))
            {
                if (!processableById.TryGetValue(tagGroup.Key, out var taggedFile))
                {
                    continue;
                }

                foreach (var owner in tagGroup.Select(t => t.Owner).Distinct())
                {
                    await fileMarker.RemoveMarkAsNewAsync(taggedFile, owner);
                }
            }
        }

        foreach (var fileId in ids)
        {
            CancellationToken.ThrowIfCancellationRequested();

            filesById.TryGetValue(fileId, out var file);
            var errorMsg = file == null ? FilesCommonResource.ErrorMessage_FileNotFound : errors.GetValueOrDefault(file.Id);

            if (errorMsg == FilesCommonResource.ErrorMessage_FileNotFound)
            {
                Err = errorMsg;
            }
            else if (!_ignoreException && errorMsg != null)
            {
                Err = errorMsg;
            }
            else
            {
                if (!_immediately && FileDao.UseTrashForRemove(file))
                {
                    if (ids.Count > 1 && CanTrashInBatch(file))
                    {
                        // a file listed twice goes to the trash once
                        if (!await toTrash.AddAsync(file))
                        {
                            await ProgressStep(fileId: fileId);
                        }

                        continue;
                    }

                    // the files collected before it go first: a failure of this one finds them in the trash
                    await toTrash.AloneAsync(() => TrashFileAsync(file, scope, isNeedSendActions));
                }
                else
                {
                    // links, properties, form roles and tag links are removed by the batched delete
                    toDeleteImmediately.Add(file);
                    continue;
                }

                ProcessedFile(fileId);
            }

            await ProgressStep(fileId: FolderDao.CanCalculateSubitems(fileId) ? default : fileId);
        }

        // the files still collected go to the trash first: a failure of a delete for good finds them moved, and a
        // cancelled operation deletes no further part
        await toTrash.EndAsync(toDeleteImmediately.Chunk(DeleteBatchSize), chunk => DeleteFileBatchAsync(chunk, scope, isNeedSendActions), CancellationToken);
    }

    /// <summary>
    /// Sends the files a <see cref="TrashBatch{T}"/> hands over to the trash: together by section, and one by one those
    /// the batch does not take or leaves out.
    /// </summary>
    private async Task TrashCollectedAsync(IReadOnlyList<File<T>> files, IServiceScope scope, IDaoFactory daoFactory, bool isNeedSendActions)
    {
        CancellationToken.ThrowIfCancellationRequested();

        // a file of My documents that somebody opened by a link has a tag for each of them, removed by the regular path
        var ownFiles = files.Where(f => f.RootFolderType == FolderType.USER).ToList();
        var openedByLink = ownFiles.Count == 0
            ? []
            : await daoFactory.GetTagDao<T>().GetTagsAsync([TagType.RecentByLink], ownFiles)
                .Where(t => t.EntryType == FileEntryType.File && t.EntryId != null)
                .Select(t => t.EntryId.ToString())
                .ToHashSetAsync();

        // the files the batch does not take, and those it leaves for the regular path
        var oneByOne = files.Where(f => openedByLink.Contains(f.Id.ToString())).Select(f => f.Id).ToHashSet();

        foreach (var bySection in files.Where(f => !openedByLink.Contains(f.Id.ToString())).GroupBy(f => f.RootFolderType))
        {
            var (moved, left, notFound) = await TrashFileBatchAsync(bySection.ToList(), bySection.Key == FolderType.VirtualRooms, scope, isNeedSendActions);

            oneByOne.UnionWith(left);

            // counted at once: a cancellation further on must not leave a file that is in the trash out of the result
            foreach (var fileId in moved)
            {
                ProcessedFile(fileId);
                await ProgressStep(fileId: fileId);
            }

            // no longer where the operation was allowed to delete it: reported like a file of the list that does not exist
            foreach (var fileId in notFound)
            {
                Err = FilesCommonResource.ErrorMessage_FileNotFound;
                await ProgressStep(fileId: fileId);
            }

            // a cancellation that came while the move ran ends the operation here, with its files counted
            CancellationToken.ThrowIfCancellationRequested();
        }

        foreach (var file in files.Where(f => oneByOne.Contains(f.Id)))
        {
            CancellationToken.ThrowIfCancellationRequested();
            await TrashFileAsync(file, scope, isNeedSendActions);

            ProcessedFile(file.Id);
            await ProgressStep(fileId: file.Id);
        }
    }

    // the batch covers files of the caller's own My documents and of the rooms: no skill, no vectors and no form roles to change
    private bool CanTrashInBatch(File<T> file)
    {
        return typeof(T) == typeof(int) &&
               (file.RootFolderType == FolderType.VirtualRooms ||
                file.RootFolderType == FolderType.USER && file.RootCreateBy == CurrentUserId) &&
               !file.IsPdf &&
               !file.Encrypted &&
               !file.ProviderEntry;
    }

    private async Task TrashFileAsync(File<T> file, IServiceScope scope, bool isNeedSendActions)
    {
        var socketManager = scope.ServiceProvider.GetService<SocketManager>();
        var webhookManager = scope.ServiceProvider.GetService<WebhookManager>();
        var filesMessageService = scope.ServiceProvider.GetService<FilesMessageService>();

        var webhookTrigger = WebhookTrigger.All;
        IEnumerable<DbWebhooksConfig> webhookConfigs = null;

        await LinkDao.DeleteAllLinkAsync(file.Id);
        await FileDao.SaveProperties(file.Id, null);
        if (file.IsPdf)
        {
            await FileDao.DeleteFormRolesAsync(file.Id);
        }

        try
        {
            if (isNeedSendActions)
            {
                webhookTrigger = WebhookTrigger.FileTrashed;
                webhookConfigs = await webhookManager.TryGetWebhookConfigsAsync(webhookTrigger, file);
            }

            await socketManager.DeleteFileAsync(file, action: async () => await FileDao.MoveFileAsync(file.Id, _trashId, file.RootFolderType == FolderType.USER));

            if (file.Id is int trashedFormFileId)
            {
                var factoryIndexerForm = scope.ServiceProvider.GetService<FactoryIndexerForm>();
                await factoryIndexerForm.DeleteAsync(r => r.Where(s => s.Id, trashedFormFileId));
            }

            if (isNeedSendActions)
            {
                await filesMessageService.SendAsync(MessageAction.FileMovedToTrash, file, _headers, file.Title);
                await webhookManager.PublishAsync(webhookTrigger, webhookConfigs, file);
            }

            if (file.ThumbnailStatus == Thumbnail.Waiting)
            {
                file.ThumbnailStatus = Thumbnail.NotRequired;
                await FileDao.SetThumbnailStatusAsync(file, Thumbnail.NotRequired);
            }
        }
        catch (Exception ex)
        {
            Err = ex.Message;
            Logger.ErrorWithException(ex);
        }
    }

    /// <summary>
    /// Moves files of one section to the trash with one transaction for all of them. Returns the ids that are in the
    /// trash, the ids that go the regular way and the ids that are not found. The move answers for the files it moved.
    /// Where the others are is read again (<see cref="TrashBatch{T}.LocateAsync"/>): the files the move left out
    /// (somebody moved one of the batch in the meantime, a file of a form filling room), and all of them when the
    /// move failed after it began, since it may have taken effect (its answer was lost). A file that cannot be read
    /// again is in none of the answers, since nobody knows where it is: the operation reports the failure and leaves
    /// that file alone. The cancellation of the operation is not thrown from here once the move began: the caller
    /// looks at the token after it counted the files.
    /// </summary>
    private async Task<(HashSet<T> Moved, HashSet<T> OneByOne, HashSet<T> NotFound)> TrashFileBatchAsync(IReadOnlyCollection<File<T>> files, bool fromRooms, IServiceScope scope, bool isNeedSendActions)
    {
        if (files.Count == 0)
        {
            return ([], [], []);
        }

        var socketManager = scope.ServiceProvider.GetService<SocketManager>();
        var webhookManager = scope.ServiceProvider.GetService<WebhookManager>();
        var filesMessageService = scope.ServiceProvider.GetService<FilesMessageService>();

        // both are resolved from the access rights that the move below removes
        var webhookConfigs = new Dictionary<T, IEnumerable<DbWebhooksConfig>>();
        var socketRecipients = new Dictionary<T, (IEnumerable<Guid> Users, IEnumerable<Guid> SharedUsers)>();
        var anyWebhooks = isNeedSendActions && await webhookManager.HasEntitledSubscribersAsync(WebhookTrigger.FileTrashed);

        var fileIds = files.Select(f => f.Id).ToList();
        var trashId = (T)(object)_trashId;

        HashSet<T> trashed = [];
        Exception moveFailure = null;
        var moveBegan = false;

        try
        {
            foreach (var file in files)
            {
                if (anyWebhooks)
                {
                    webhookConfigs[file.Id] = await webhookManager.TryGetWebhookConfigsAsync(WebhookTrigger.FileTrashed, file);
                }

                socketRecipients[file.Id] = await socketManager.GetDeleteRecipientsAsync(file);
            }

            moveBegan = true;
            trashed = (await FileDao.MoveFilesToTrashAsync(fileIds, trashId, files.Select(f => f.ParentId), fromRooms)).ToHashSet();
        }
        catch (Exception ex) when (moveBegan || ex is not OperationCanceledException || !CancellationToken.IsCancellationRequested)
        {
            // Before the move began only the cancellation of this operation ends it here; one a dependency throws by
            // itself is a failure like the others. After that every failure is followed by the read below, the
            // cancellation of the operation too: the files may be in the trash already.
            if (ex is not OperationCanceledException || !CancellationToken.IsCancellationRequested)
            {
                Logger.ErrorWithException(ex);
            }

            if (!moveBegan)
            {
                // nothing was written: these files go one by one, so a single one does not block the rest
                return ([], [.. fileIds], []);
            }

            moveFailure = ex;
        }

        HashSet<T> oneByOne = [];
        HashSet<T> notFound = [];

        var unanswered = files.Where(f => !trashed.Contains(f.Id)).ToDictionary(f => f.Id, f => f.ParentId);
        if (unanswered.Count > 0)
        {
            Exception readFailure = null;

            var located = await TrashBatch<T>.LocateAsync(unanswered,
                async () => await FileDao.GetFilesAsync(unanswered.Keys).ToDictionaryAsync(f => f.Id, f => f.ParentId),
                trashId,
                e =>
                {
                    readFailure = e;
                    Logger.ErrorWithException(e);
                });

            if (located.Unknown.Count > 0)
            {
                Err = (moveFailure ?? readFailure).Message;
            }

            oneByOne = located.OneByOne;
            notFound = located.NotFound;

            if (located.InTrash.Count > 0)
            {
                trashed.UnionWith(located.InTrash);

                try
                {
                    // the move publishes the event of the files it answers for; these it did not answer for
                    await FileDao.PublishMovedToTrashAsync(located.InTrash);
                }
                catch (Exception e)
                {
                    Logger.ErrorWithException(e);
                }
            }
        }

        foreach (var file in files.Where(f => trashed.Contains(f.Id)))
        {
            // the file is in the trash already: what follows cannot send it there again, and each effect fails on its own
            var (users, sharedUsers) = socketRecipients[file.Id];
            List<Func<Task>> notifications = [() => socketManager.DeleteFileAsync(file, users: users, sharedUsers: sharedUsers)];

            if (isNeedSendActions && webhookConfigs.TryGetValue(file.Id, out var configs))
            {
                notifications.Add(() => webhookManager.PublishAsync(WebhookTrigger.FileTrashed, configs, file));
            }

            var auditFailure = await StoredChangeEffects.RunAsync(
                isNeedSendActions ? async () => await filesMessageService.SendAsync(MessageAction.FileMovedToTrash, file, _headers, file.Title) : null,
                notifications,
                e => Logger.ErrorWithException(e));

            if (auditFailure != null)
            {
                // as for a file that goes to the trash by itself: the operation reports the record it could not write
                Err = auditFailure.Message;
            }

            if (file.ThumbnailStatus == Thumbnail.Waiting)
            {
                // No thumbnail is made for a file of the trash. The statement that moved the rows has taken the waiting
                // status off them (TrashedFilesQueriesTests), so only the object in memory follows.
                file.ThumbnailStatus = Thumbnail.NotRequired;
            }
        }

        return (trashed, oneByOne, notFound);
    }

    private async Task DeleteFileBatchAsync(IReadOnlyCollection<File<T>> files, IServiceScope scope, bool isNeedSendActions)
    {
        var socketManager = scope.ServiceProvider.GetService<SocketManager>();
        var webhookManager = scope.ServiceProvider.GetService<WebhookManager>();
        var filesMessageService = scope.ServiceProvider.GetService<FilesMessageService>();
        var daoFactory = scope.ServiceProvider.GetService<IDaoFactory>();
        var folderDao = scope.ServiceProvider.GetService<IFolderDao<int>>();

        var tagDao = daoFactory.GetTagDao<T>();
        var fromRoomFileIds = await tagDao.GetTagsAsync([TagType.FromRoom], files)
            .Where(t => t.EntryType == FileEntryType.File && t.EntryId != null)
            .Select(t => t.EntryId.ToString())
            .ToHashSetAsync();

        Guid GetQuotaOwner(File<T> file) =>
            fromRoomFileIds.Contains(file.Id.ToString()) ? ASC.Core.Configuration.Constants.CoreSystem.ID : file.GetFileQuotaOwner();

        var hasHeaders = _headers is { Count: > 0 };
        var publishByFile = new Dictionary<T, Func<Task>>();

        // asked once per batch, not per file: a portal whose file.deleted subscriptions all belong to creators who may no
        // longer receive the event pays no entry read and no access check per file. A failure drops only the webhook
        if (((hasHeaders && isNeedSendActions) || !hasHeaders) && await webhookManager.HasEntitledSubscribersAsync(WebhookTrigger.FileDeleted))
        {
            // the tags and the trash origins of the payloads, one query each for the batch instead of per file
            await webhookManager.PrefetchAsync(WebhookTrigger.FileDeleted, files);

            foreach (var file in files)
            {
                publishByFile[file.Id] = await webhookManager.TryPrepareAsync(WebhookTrigger.FileDeleted, file);
            }
        }

        // socket events are sent only for the operation's top-level files: nested items are not
        // displayed anywhere on the client by themselves, their subtree disappears with the root.
        // Recipients are resolved from security records that the deletion below removes,
        // so they are captured up front (the old per-file path did the same by
        // wrapping the deletion into the socket call)
        var socketRecipients = new Dictionary<T, (IEnumerable<Guid> Users, IEnumerable<Guid> SharedUsers)>();

        foreach (var file in files.Where(f => FileIds.Contains(f.Id)))
        {
            socketRecipients[file.Id] = await socketManager.GetDeleteRecipientsAsync(file);
        }

        if (typeof(T) != typeof(int))
        {
            // third-party daos delete files one by one and do not touch these tables
            foreach (var file in files)
            {
                await LinkDao.DeleteAllLinkAsync(file.Id);
                await FileDao.SaveProperties(file.Id, null);
                if (file.IsPdf)
                {
                    await FileDao.DeleteFormRolesAsync(file.Id);
                }
            }
        }

        var deleted = new List<File<T>>(files.Count);

        try
        {
            // events are reported only for files this batch actually deleted: ids removed
            // by a concurrent flow in the meantime must not produce duplicate notifications
            var actuallyDeleted = (await FileDao.DeleteFilesAsync(files.Select(f => KeyValuePair.Create(f.Id, GetQuotaOwner(f))))).ToHashSet();
            deleted.AddRange(files.Where(f => actuallyDeleted.Contains(f.Id)));
        }
        catch (Exception ex)
        {
            // the deletion transaction has failed and rolled back (post-commit follow-ups
            // are best-effort inside the dao and do not throw); retry one by one so a single
            // problematic file does not block the rest, and report only files that really failed
            Logger.ErrorWithException(ex);

            foreach (var file in files)
            {
                try
                {
                    await FileDao.DeleteFileAsync(file.Id, GetQuotaOwner(file));
                    deleted.Add(file);
                }
                catch (Exception e)
                {
                    Err = e.Message;
                    Logger.ErrorWithException(e);
                }
            }
        }

        long archiveSize = 0, trashSize = 0;
        var userParentSizes = new Dictionary<int, long>();

        foreach (var file in deleted)
        {
            // the rows are already committed as deleted, so the size accounting must
            // not be lost even if a notification below throws
            switch (file.RootFolderType)
            {
                case FolderType.Archive:
                    archiveSize += file.ContentLength;
                    break;
                case FolderType.TRASH:
                    trashSize += file.ContentLength;
                    break;
                case FolderType.USER when file.ParentId is int userParentId:
                    // hard delete from My Documents: nothing else on this path decrements the
                    // USER tree counter (soft delete moves the size to trash instead)
                    userParentSizes[userParentId] = userParentSizes.GetValueOrDefault(userParentId) + file.ContentLength;
                    break;
            }

            // The file is deleted already: the audit record goes first and each notification fails on its own, so a
            // failure for one file takes neither the other effects of the file nor the rest of the batch and the chunks
            // after it. A failure is logged; the operation ends without an error for it, as it did before.
            List<Func<Task>> notifications = [];

            if (socketRecipients.TryGetValue(file.Id, out var recipients))
            {
                notifications.Add(() => socketManager.DeleteFileAsync(file, users: recipients.Users, sharedUsers: recipients.SharedUsers));
            }

            Func<Task> audit = null;

            if (!hasHeaders || isNeedSendActions)
            {
                audit = hasHeaders
                    ? async () => await filesMessageService.SendAsync(MessageAction.FileDeleted, file, _headers, file.Title)
                    : async () => await filesMessageService.SendAsync(MessageAction.FileDeleted, file, MessageInitiator.AutoCleanUp, file.Title);

                if (publishByFile.TryGetValue(file.Id, out var publishWebhook))
                {
                    notifications.Add(publishWebhook);
                }
            }

            await StoredChangeEffects.RunAsync(audit, notifications, e => Logger.ErrorWithException(e));
        }

        try
        {
            if (archiveSize != 0)
            {
                var archiveId = await folderDao.GetFolderIDArchive(false);
                await folderDao.ChangeTreeFolderSizeAsync(archiveId, -archiveSize);
            }

            if (trashSize != 0)
            {
                await folderDao.ChangeTreeFolderSizeAsync(_trashId, -trashSize);
            }

            foreach (var (parentId, size) in userParentSizes)
            {
                await folderDao.ChangeTreeFolderSizeAsync(parentId, -size);
            }
        }
        catch (Exception e)
        {
            Logger.ErrorWithException(e);
        }

        foreach (var file in files)
        {
            ProcessedFile(file.Id);
            await ProgressStep(fileId: FolderDao.CanCalculateSubitems(file.Id) ? default : file.Id);
        }
    }

    private async Task DeleteFileVersionAsync(T fileId, IEnumerable<int> versions, AsyncServiceScope scope)
    {
        var socketManager = scope.ServiceProvider.GetService<SocketManager>();
        var webhookManager = scope.ServiceProvider.GetService<WebhookManager>();
        var filesMessageService = scope.ServiceProvider.GetService<FilesMessageService>();
        var permissionManager = scope.ServiceProvider.GetService<DeletePermissionsCheck<T>>();

        var file = await FileDao.GetFileAsync(fileId);

        var errorMsg = await permissionManager.CheckVersionPermissionsAsync(file);
        if ((errorMsg == FilesCommonResource.ErrorMessage_FileNotFound) || (errorMsg == FilesCommonResource.ErrorMessage_SecurityException))
        {
            Err = errorMsg;
        }
        else
        {
            foreach (var v in versions)
            {
                CancellationToken.ThrowIfCancellationRequested();

                if (file.Version == v)
                {
                    Err = FilesCommonResource.ErrorMessage_SecurityException_FileVersion;
                }
                else if (!_ignoreException && errorMsg != null)
                {
                    Err = errorMsg;
                }
                else
                {
                    try
                    {
                        await FileDao.DeleteFileVersionAsync(file, v);
                        await socketManager.UpdateFileAsync(file);

                        if (_headers is { Count: > 0 })
                        {
                            await filesMessageService.SendAsync(MessageAction.FileVersionRemoved, file, _headers, file.Title, v.ToString());
                            await webhookManager.PublishAsync(WebhookTrigger.FileUpdated, file);
                        }
                    }
                    catch (Exception ex)
                    {
                        Err = ex.Message;
                        Logger.ErrorWithException(ex);
                    }

                    Process++;
                    Result += $"file_{fileId}{SplitChar}";
                }

                await ProgressStep();
            }
        }
    }
}

[Scope]
public record FileDeleteOperationScope(
    FileMarker FileMarker,
    FilesMessageService FilesMessageService,
    RoomLogoManager RoomLogoManager);

/// <summary>
/// The files of a delete operation that go to the trash together. They are collected in the order of the list and
/// handed over when as many wait as the batch holds, before a file that goes by itself, and at the end of the list.
/// So a failure of a file that goes by itself finds the files before it in the trash, as when each file was sent
/// there in its turn; a cancellation between two files of the list leaves those collected since the last hand-over
/// where they were, and one that comes after a hand-over leaves there the files of it that go by themselves and whose
/// turn had not come. At the end of the list they are handed over before the first file is deleted for good.
/// </summary>
internal sealed class TrashBatch<T>(int size, Func<IReadOnlyList<File<T>>, Task> moveAsync)
{
    private readonly List<File<T>> _waiting = [];
    private readonly HashSet<T> _taken = [];

    /// <summary>
    /// Takes the file, and hands the files that wait over when the batch is full. False for a file taken before,
    /// also one already handed over: a file listed twice goes to the trash once.
    /// </summary>
    public async Task<bool> AddAsync(File<T> file)
    {
        if (!_taken.Add(file.Id))
        {
            return false;
        }

        _waiting.Add(file);

        if (_waiting.Count >= size)
        {
            await MoveAsync();
        }

        return true;
    }

    /// <summary>Runs the work of a file that goes by itself, after the files that wait were handed over.</summary>
    public async Task AloneAsync(Func<Task> aloneAsync)
    {
        await MoveAsync();
        await aloneAsync();
    }

    /// <summary>Hands the files that wait over. They wait no longer, whatever the hand-over ends with.</summary>
    public async Task MoveAsync()
    {
        if (_waiting.Count == 0)
        {
            return;
        }

        var files = _waiting.ToList();
        _waiting.Clear();

        await moveAsync(files);
    }

    /// <summary>
    /// Ends the list: hands the files that wait over, then runs the deletes for good part by part. A failure of a
    /// delete so finds the files that waited in the trash, and the cancellation of the operation, looked at before
    /// each part, leaves the parts after it undeleted.
    /// </summary>
    public async Task EndAsync<TPart>(IEnumerable<TPart> deletes, Func<TPart, Task> deleteAsync, CancellationToken cancellationToken)
    {
        await MoveAsync();

        foreach (var part in deletes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await deleteAsync(part);
        }
    }

    /// <summary>
    /// Says where files are that a move of several files to the trash did not answer for: the files it left out, or
    /// all of them when it failed after it began, since nobody knows then whether it took effect. The folder of each
    /// file is read again. A file that is in the trash now is not sent there a second time. A file still in the folder
    /// it was listed in goes by itself. A file in another folder, and a file the read does not return, is not where
    /// the operation was allowed to delete it and is not found. When the read fails as well, where the files are stays
    /// unknown, and none of them is moved.
    /// </summary>
    /// <param name="listedIn">The folder each file was listed in, by the id of the file: the rights were checked there.</param>
    /// <param name="foldersNowAsync">Reads the folder of each file that still exists, by the id of the file.</param>
    /// <param name="trashId">The trash the move went to.</param>
    /// <param name="failed">Reports the failure of the read, usually to the log.</param>
    internal static async Task<TrashAttemptOutcome<T>> LocateAsync(IReadOnlyDictionary<T, T> listedIn, Func<Task<Dictionary<T, T>>> foldersNowAsync, T trashId, Action<Exception> failed)
    {
        Dictionary<T, T> foldersNow;

        try
        {
            foldersNow = await foldersNowAsync();
        }
        catch (Exception e)
        {
            failed(e);

            return new TrashAttemptOutcome<T>([], [], [], [.. listedIn.Keys]);
        }

        var outcome = new TrashAttemptOutcome<T>([], [], [], []);

        foreach (var (id, listedFolder) in listedIn)
        {
            if (!foldersNow.TryGetValue(id, out var folder))
            {
                outcome.NotFound.Add(id);
            }
            else if (EqualityComparer<T>.Default.Equals(folder, trashId))
            {
                outcome.InTrash.Add(id);
            }
            else if (EqualityComparer<T>.Default.Equals(folder, listedFolder))
            {
                outcome.OneByOne.Add(id);
            }
            else
            {
                outcome.NotFound.Add(id);
            }
        }

        return outcome;
    }
}

/// <summary>Where the files are that a move to the trash did not answer for, read again after it.</summary>
/// <param name="InTrash">In the trash: the move, or somebody else, has sent them there.</param>
/// <param name="OneByOne">Still in the folder they were listed in: they go to the trash by themselves.</param>
/// <param name="NotFound">In another folder, or gone: they are left alone and reported as not found.</param>
/// <param name="Unknown">Not known, because the read failed: they are left alone.</param>
internal sealed record TrashAttemptOutcome<T>(HashSet<T> InTrash, HashSet<T> OneByOne, HashSet<T> NotFound, HashSet<T> Unknown);
