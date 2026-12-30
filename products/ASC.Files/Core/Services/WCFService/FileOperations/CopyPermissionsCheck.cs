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

namespace ASC.Files.Core.Services.WCFService.FileOperations;

[Scope(GenericArguments = [typeof(int)])]
[Scope(GenericArguments = [typeof(string)])]
public class CopyPermissionsCheck<T>(IDaoFactory daoFactory, PermissionCheckStarter<T, int> intPermissionManager, PermissionCheckStarter<T, string> stringPermissionManager)
    : IPermissionsChecker<FileMoveCopyOperationData<T>, T>,  IPermissionsChecker<FileOperationData<T>, T>
{
    private readonly IFileDao<T> _fileDao = daoFactory.GetCacheFileDao<T>();
    private readonly IFolderDao<T> _folderDao = daoFactory.GetCacheFolderDao<T>();

    public async Task RunPermissionCheckAsync(FileOperationData<T> data)
    {
        var folders = data.Folders?.ToList() ?? [];
        foreach (var id in folders)
        {
            var folder = await _folderDao.GetFolderAsync(id);

            if (folder == null)
            {
                throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
            }

            var copyOperationData = new FileMoveCopyOperationData<T>([id], [], data.TenantId, data.UserId, JsonSerializer.SerializeToElement(folder.ParentId), true, FileConflictResolveType.Duplicate, false, true, data.Headers, data.SessionSnapshot);

            await RunPermissionCheckAsync(copyOperationData);
        }

        var files = data.Files?.ToList() ?? [];
        foreach (var id in files)
        {
            var file = await _fileDao.GetFileAsync(id);

            if (file == null)
            {
                throw new FileNotFoundException(FilesCommonResource.ErrorMessage_FileNotFound);
            }

            var copyOperationData = new FileMoveCopyOperationData<T>([], [id], data.TenantId, data.UserId, JsonSerializer.SerializeToElement(file.ParentId), true, FileConflictResolveType.Duplicate, false, true, data.Headers, data.SessionSnapshot);

            await RunPermissionCheckAsync(copyOperationData);
        }
    }

    public async Task RunPermissionCheckAsync(FileMoveCopyOperationData<T> data)
    {
        if (!DestFolderIdRouteHelper.TryGetIntId(data.DestFolderId, out var i, out var s))
        {
            await stringPermissionManager.CheckCopyDataAsync(data, s);
        }
        else
        {
            await intPermissionManager.CheckCopyDataAsync(data, i);
        }
    }
}

[Scope(GenericArguments = [typeof(int), typeof(int)])]
[Scope(GenericArguments = [typeof(int), typeof(string)])]
[Scope(GenericArguments = [typeof(string), typeof(int)])]
[Scope(GenericArguments = [typeof(string), typeof(string)])]
public class PermissionCheckStarter<T, TTo>(
    IDaoFactory daoFactory,
    IFileDao<TTo> ttoFileDao,
    IFolderDao<TTo> ttoFolderDao,
    FileSecurity security,
    LockerManager lockerManager,
    FileTrackerHelper fileTracker,
    FileUtility fileUtility,
    SettingsManager settingsManager,
    UserManager userManager,
    TenantManager tenantManager,
    IQuotaService quotaService,
    Global global,
    VectorizationGlobalSettings vectorizationSettings)
{
    private const int CheckBatchSize = 500;

    private readonly IFileDao<T> _fileDao = daoFactory.GetCacheFileDao<T>();
    private readonly IFolderDao<T> _folderDao = daoFactory.GetCacheFolderDao<T>();

    public async Task CheckCopyDataAsync(FileMoveCopyOperationData<T> data, TTo tto)
    {
        var copy = data.Copy;
        var fileIds = data.Files?.ToList() ?? [];
        var folderIds = data.Folders?.ToList() ?? [];

        var toFolder = await ttoFolderDao.GetFolderAsync(tto);

        await CheckGeneralPermissionsAsync(fileIds, folderIds, toFolder, copy, true);

        var resolveType = data.ResolveType;

        foreach (var folderId in folderIds)
        {
            var folder = await _folderDao.GetFolderAsync(folderId);
            await CheckFoldersPermissionsAsync(folder, toFolder, copy, resolveType, true);
        }

        var toFolderParents = await ttoFolderDao.GetParentFoldersAsync(toFolder.Id).ToListAsync();

        foreach (var ids in fileIds.Chunk(CheckBatchSize))
        {
            var files = new Dictionary<T, File<T>>(ids.Length);
            await foreach (var file in _fileDao.GetFilesAsync(ids))
            {
                files.TryAdd(file.Id, file);
            }

            // in the order of the request: the answer names what is wrong with the first refused file
            foreach (var id in ids)
            {
                // a third-party storage may spell the id of a file it returns in another way than the request
                var file = files.GetValueOrDefault(id) ?? await _fileDao.GetFileAsync(id);
                await CheckFilesPermissionsAsync(file, toFolder, toFolderParents, copy, resolveType, true);
            }
        }
    }

    public async Task<string> CheckGeneralPermissionsAsync(
        List<T> files,
        List<T> folders,
        Folder<TTo> toFolder,
        bool copy,
        bool check = false)
    {
        string errorMsg = null;

        if (toFolder == null)
        {
            errorMsg = FilesCommonResource.ErrorMessage_FolderNotFound;
            if (check)
            {
                throw new ItemNotFoundException(errorMsg);
            }

            return errorMsg;
        }

        var parentFolders = await ttoFolderDao.GetParentFoldersAsync(toFolder.Id).ToListAsync();

        var attachToProject = copy && folders.Count == 0 && toFolder.FolderType == FolderType.AiProjectRoom && await security.CanUseAiAsync(toFolder);

        if (!attachToProject && toFolder.FolderType != FolderType.VirtualRooms && toFolder.FolderType != FolderType.Archive && !await security.CanCreateAsync(toFolder))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_Create;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (parentFolders.Exists(parent => folders.Exists(r => r.ToString() == parent.Id.ToString())))
        {
            errorMsg = FilesCommonResource.ErrorMessage_FolderCopyError;
            if (check)
            {
                throw new InvalidOperationException(errorMsg);
            }

            return errorMsg;
        }

        if (!copy && parentFolders.Exists(parent => parent.FolderType == FolderType.FillingFormsRoom))
        {
            var fromRoomId = default(T);
            var toRoom = parentFolders.FirstOrDefault(parent => parent.FolderType == FolderType.FillingFormsRoom);

            FileEntry<T> fileEntry = folders.Count > 0 ? await _folderDao.GetFolderAsync(folders.FirstOrDefault()) :
                files.Count > 1 ? await _fileDao.GetFileAsync(files.FirstOrDefault()) : null;

            if (fileEntry != null)
            {
                (fromRoomId, _, _) = await _folderDao.GetParentRoomInfoFromFileEntryAsync(fileEntry);
            }

            if (int.TryParse(fromRoomId?.ToString(), out var frId) &&
                int.TryParse(toRoom.Id.ToString(), out var trId) &&
                trId != frId)
            {
                if (folders.Count > 0)
                {
                    errorMsg = FilesCommonResource.ErrorMessage_FolderMoveFormFillingError;
                    if (check)
                    {
                        throw new InvalidOperationException(errorMsg);
                    }

                    return errorMsg;
                }

                if (files.Count > 1)
                {
                    errorMsg = FilesCommonResource.ErrorMessage_FilesMoveFormFillingError;
                    if (check)
                    {
                        throw new InvalidOperationException(errorMsg);
                    }

                    return errorMsg;
                }
            }
        }

        var isRoom = false;

        if (0 < folders.Count)
        {
            var firstFolder = await _folderDao.GetFolderAsync(folders[0]);

            if (firstFolder == null)
            {
                errorMsg = FilesCommonResource.ErrorMessage_FolderNotFound;
                if (check)
                {
                    throw new ItemNotFoundException(errorMsg);
                }

                return errorMsg;
            }

            isRoom = firstFolder.IsRoom;

            if (copy && !await security.CanCopyAsync(firstFolder))
            {
                errorMsg = FilesCommonResource.ErrorMessage_SecurityException_CopyFolder;
                if (check)
                {
                    throw new SecurityException(errorMsg);
                }

                return errorMsg;
            }

            if (!copy && !await security.CanMoveAsync(firstFolder))
            {
                if (isRoom)
                {
                    errorMsg = toFolder.FolderType == FolderType.Archive
                        ? FilesCommonResource.ErrorMessage_SecurityException_ArchiveRoom
                        : FilesCommonResource.ErrorMessage_SecurityException_UnarchiveRoom;

                    if (check)
                    {
                        throw new SecurityException(errorMsg);
                    }

                    return errorMsg;

                }

                errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFolder;
                if (check)
                {
                    throw new SecurityException(errorMsg);
                }

                return errorMsg;
            }
        }

        if (0 < files.Count)
        {
            var firstFile = await _fileDao.GetFileAsync(files[0]);

            if (firstFile == null)
            {
                errorMsg = FilesCommonResource.ErrorMessage_FileNotFound;
                if (check)
                {
                    throw new FileNotFoundException(errorMsg);
                }

                return errorMsg;
            }

            if (copy && !await security.CanCopyAsync(firstFile))
            {
                errorMsg = FilesCommonResource.ErrorMessage_SecurityException_CopyFile;
                if (check)
                {
                    throw new SecurityException(errorMsg);
                }

                return errorMsg;
            }

            if (!copy && !await security.CanMoveAsync(firstFile))
            {
                errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFile;
                if (check)
                {
                    throw new SecurityException(errorMsg);
                }

                return errorMsg;
            }
        }

        if (copy && !attachToProject && !(isRoom && toFolder.FolderType is FolderType.VirtualRooms or FolderType.AiHub) && !await security.CanCopyToAsync(toFolder))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_CopyToFolder;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (!copy && !await security.CanMoveToAsync(toFolder))
        {
            errorMsg = toFolder.FolderType switch
            {
                FolderType.VirtualRooms => FilesCommonResource.ErrorMessage_SecurityException_UnarchiveRoom,
                FolderType.Archive => FilesCommonResource.ErrorMessage_SecurityException_UnarchiveRoom,
                _ => FilesCommonResource.ErrorMessage_SecurityException_MoveToFolder
            };

            return check ? throw new SecurityException(errorMsg) : errorMsg;
        }

        return null;
    }

    public async Task<string> CheckFoldersPermissionsAsync(
        Folder<T> folder,
        Folder<TTo> toFolder,
        bool copy,
        FileConflictResolveType resolveType,
        bool check = false)
    {
        string errorMsg;

        if (folder == null)
        {
            errorMsg = FilesCommonResource.ErrorMessage_FolderNotFound;
            if (check)
            {
                throw new ItemNotFoundException(errorMsg);
            }

            return errorMsg;
        }

        var (rId, _, _) = await _folderDao.GetParentRoomInfoFromFileEntryAsync(folder);
        var parentRoomId = rId.ToString();
        var parentFolders = await ttoFolderDao.GetParentFoldersAsync(toFolder.Id).ToListAsync();

        var isRoom = folder.IsRoom;
        var canMoveOrCopy = (copy && await security.CanCopyAsync(folder)) || (!copy && await security.CanMoveAsync(folder));
        var checkPermissions = !isRoom || !canMoveOrCopy;

        var canUseRoomQuota = true;
        var canUseUserQuota = true;
        long roomQuotaLimit = 0;
        long userQuotaLimit = 0;

        var toFolderRoom = parentFolders.FirstOrDefault(f => f.IsRoom);

        if (!isRoom &&
            toFolderRoom is { ProviderEntry: false } &&
            !string.Equals(parentRoomId, toFolderRoom.Id.ToString()))
        {
            TenantEntityQuotaSettings quotaSettings = toFolderRoom.FolderType.IsAiHubRoom()
               ? await settingsManager.LoadAsync<TenantAiAgentQuotaSettings>()
               : await settingsManager.LoadAsync<TenantRoomQuotaSettings>();
            if (quotaSettings.EnableQuota)
            {
                roomQuotaLimit = toFolderRoom.SettingsQuota == TenantEntityQuotaSettings.DefaultQuotaValue ? quotaSettings.DefaultQuota : toFolderRoom.SettingsQuota;
                if (roomQuotaLimit != TenantEntityQuotaSettings.NoQuota)
                {
                    if (roomQuotaLimit - toFolderRoom.Counter < folder.Counter)
                    {
                        canUseRoomQuota = false;
                    }
                }
            }
        }

        if (!isRoom &&
            toFolderRoom == null &&
            int.TryParse(parentRoomId, out var curRId) && curRId != -1 &&
            toFolder.FolderType is FolderType.USER or FolderType.DEFAULT)
        {
            var tenantId = tenantManager.GetCurrentTenantId();
            var quotaUserSettings = await settingsManager.LoadAsync<TenantUserQuotaSettings>();
            if (quotaUserSettings.EnableQuota)
            {
                var user = await userManager.GetUsersAsync(toFolder.RootCreateBy);
                var userQuotaData = await settingsManager.LoadAsync<UserQuotaSettings>(user);
                userQuotaLimit = userQuotaData.UserQuota == userQuotaData.GetDefault().UserQuota ? quotaUserSettings.DefaultQuota : userQuotaData.UserQuota;
                var userUsedSpace = Math.Max(0, (await quotaService.FindUserQuotaRowsAsync(tenantId, user.Id)).Where(r => !string.IsNullOrEmpty(r.Tag) && !string.Equals(r.Tag, Guid.Empty.ToString())).Sum(r => r.Counter));
                if (userQuotaLimit != TenantEntityQuotaSettings.NoQuota)
                {
                    if (userQuotaLimit - userUsedSpace < folder.Counter)
                    {
                        canUseUserQuota = false;
                    }
                }
            }
        }

        if (copy && checkPermissions && !canMoveOrCopy)
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_CopyFolder;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (!copy && checkPermissions && !canMoveOrCopy)
        {
            if (isRoom)
            {
                errorMsg = toFolder.FolderType == FolderType.Archive
                    ? FilesCommonResource.ErrorMessage_SecurityException_ArchiveRoom
                    : FilesCommonResource.ErrorMessage_SecurityException_UnarchiveRoom;

                if (check)
                {
                    throw new SecurityException(errorMsg);
                }

                return errorMsg;
            }

            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFolder;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (!isRoom && (toFolder.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiProjectRoom or FolderType.AiHub or FolderType.Forms or FolderType.PrivateRooms or FolderType.Knowledge or FolderType.KnowledgeRoom or FolderType.InstructionsRoom || toFolder.RootFolderType == FolderType.Archive))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFolder;
            return check ? throw new SecurityException(errorMsg) : errorMsg;
        }

        // a room of the AI rooms root is never archived and never leaves its root: the only
        // operation that lands it anywhere is a duplicate into the same root
        if (isRoom && folder.RootFolderType == FolderType.AiHub && (!copy || toFolder.FolderType != FolderType.AiHub))
        {
            errorMsg = toFolder.FolderType == FolderType.Archive
                ? FilesCommonResource.ErrorMessage_SecurityException_ArchiveRoom
                : FilesCommonResource.ErrorMessage_SecurityException_MoveFolder;
            return check ? throw new SecurityException(errorMsg) : errorMsg;
        }

        if (isRoom && folder.RootFolderType != FolderType.AiHub && toFolder.FolderType != FolderType.VirtualRooms && toFolder.FolderType != FolderType.Archive)
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_UnarchiveRoom;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        // Only a room carries the private flag, so a folder is judged by the rooms around it: it stays
        // inside its private room, and an open folder does not enter one.
        if (!isRoom && !await CompliesPrivateRoomRulesAsync(copy, folder, parentFolders))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFolder;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (checkPermissions && folder.RootFolderType != FolderType.TRASH && !await security.CanDownloadAsync(folder))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (folder.RootFolderType == FolderType.Privacy
            && (copy || toFolder.RootFolderType != FolderType.Privacy))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFolder;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (!canUseRoomQuota)
        {
            errorMsg = FileSizeComment.GetRoomFreeSpaceException(roomQuotaLimit, toFolderRoom.FolderType is FolderType.AiProjectRoom).Message;
            if (check)
            {
                throw new InvalidOperationException(errorMsg);
            }

            return errorMsg;
        }

        if (!canUseUserQuota)
        {
            errorMsg = FileSizeComment.GetUserFreeSpaceException(userQuotaLimit).Message;
            if (check)
            {
                throw new InvalidOperationException(errorMsg);
            }

            return errorMsg;
        }

        if (!check || (Equals(folder.ParentId ?? default, toFolder.Id) && resolveType != FileConflictResolveType.Duplicate))
        {
            return null;
        }

        var conflictFolder = folder.RootFolderType == FolderType.Privacy || isRoom ||
                                     (!Equals(folder.ParentId ?? default, toFolder.Id) && resolveType == FileConflictResolveType.Duplicate)
                    ? null
                    : await ttoFolderDao.GetFolderAsync(folder.Title, toFolder.Id);

        if (copy || conflictFolder != null)
        {
            if (toFolder.ProviderId == folder.ProviderId && _folderDao.UseRecursiveOperation(folder.Id, toFolder.Id))
            {
                if (!copy && !await security.CanMoveAsync(folder))
                {
                    throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_MoveFolder);
                }
            }
            else if (conflictFolder != null && resolveType != FileConflictResolveType.Overwrite && !copy && !await security.CanMoveAsync(folder))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_MoveFolder);
            }
        }
        else if (checkPermissions && !await security.CanMoveAsync(folder))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_MoveFolder);
        }

        // a copy only reads the source, so a file someone is editing inside the folder must not
        // block it - the same rule CheckFilesPermissionsAsync applies to a single file
        if (copy)
        {
            return null;
        }

        // streamed: the subtree can be arbitrarily large and is only needed for this check
        errorMsg = await CheckFilesSecurityPermissionsAsync(
            _fileDao.GetFilesAsync(folder.Id, new OrderBy(SortedByType.AZ, true), FilterType.FilesOnly, false, Guid.Empty, string.Empty, null, false, withSubfolders: true), false);
        if (errorMsg != null)
        {
            throw new SecurityException(errorMsg);
        }

        return null;
    }

    public async Task<string> CheckFilesPermissionsAsync(
        File<T> file,
        Folder<TTo> toFolder,
        bool copy,
        FileConflictResolveType resolveType,
        bool check = false)
    {
        return await CheckFilesPermissionsAsync(file, toFolder, null, copy, resolveType, check);
    }

    public async Task<string> CheckFilesPermissionsAsync(
        File<T> file,
        Folder<TTo> toFolder,
        List<Folder<TTo>> toFolderParents,
        bool copy,
        FileConflictResolveType resolveType,
        bool check = false)
    {
        // the destination does not change between the files of one operation,
        // so the caller may pass its parent chain once
        var parentFolders = toFolderParents ?? await ttoFolderDao.GetParentFoldersAsync(toFolder.Id).ToListAsync();

        string errorMsg = null;

        if (file == null)
        {
            errorMsg = FilesCommonResource.ErrorMessage_FileNotFound;
            if (check)
            {
                throw new FileNotFoundException(errorMsg);
            }

            return errorMsg;
        }

        var toProject = toFolder.FolderType == FolderType.AiProjectRoom;

        if (toFolder.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiHub or FolderType.Forms or FolderType.PrivateRooms || (toProject && !copy) || toFolder.RootFolderType == FolderType.Archive)
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFile;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (copy && !await security.CanCopyAsync(file))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_CopyFile;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (!copy && !await security.CanMoveAsync(file))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFile;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (file.RootFolderType != FolderType.TRASH && !await security.CanDownloadAsync(file))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (!await CompliesPrivateRoomRulesAsync(copy, file, parentFolders))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFile;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (file.RootFolderType == FolderType.Privacy
            && (copy || toFolder.RootFolderType != FolderType.Privacy))
        {
            errorMsg = FilesCommonResource.ErrorMessage_SecurityException_MoveFile;
            if (check)
            {
                throw new SecurityException(errorMsg);
            }

            return errorMsg;
        }

        if (global.EnableUploadFilter &&
            !fileUtility.ExtsUploadable.Contains(FileUtility.GetFileExtension(file.Title)))
        {
            errorMsg = FilesCommonResource.ErrorMessage_NotSupportedFormat;
            if (check)
            {
                throw new NotSupportedException(errorMsg);
            }

            return errorMsg;
        }

        var toKnowledgeBase = toFolder.FolderType is FolderType.Knowledge || parentFolders.Exists(f => f.FolderType == FolderType.KnowledgeRoom);
        switch (toKnowledgeBase ? vectorizationSettings.GetKnowledgeRefusal(file.Title, file.ContentLength) : KnowledgeBaseSkipReason.None)
        {
            case KnowledgeBaseSkipReason.UnsupportedFormat:
                errorMsg = FilesCommonResource.ErrorMessage_NotSupportedFormat;
                return check ? throw new NotSupportedException(errorMsg) : errorMsg;
            case KnowledgeBaseSkipReason.TooLarge:
                errorMsg = FileSizeComment.GetFileSizeExceptionString(vectorizationSettings.MaxContentLength);
                return check ? throw new InvalidOperationException(errorMsg) : errorMsg;
        }

        if (toProject &&
            FileUtility.GetFileTypeByFileName(file.Title) != FileType.Image &&
            !vectorizationSettings.IsSupportedContentExtraction(file.Title))
        {
            errorMsg = FilesCommonResource.ErrorMessage_NotSupportedFormat;
            return check ? throw new NotSupportedException(errorMsg) : errorMsg;
        }

        if (!check)
        {
            return null;
        }

        if (toFolder.RootFolderType == FolderType.VirtualRooms &&
            parentFolders.Any(folder => folder.FolderType == FolderType.FillingFormsRoom) &&
            !file.IsPdf)
        {
            throw new InvalidOperationException(copy ? FilesCommonResource.ErrorMessage_UploadToFormRoom : FilesCommonResource.ErrorMessage_MoveToFormRoom);
        }

        var conflict = resolveType == FileConflictResolveType.Duplicate ||
                               file.RootFolderType == FolderType.Privacy ||
                               file.Encrypted ||
                               toKnowledgeBase ||
                               toProject
                    ? null
                    : await ttoFileDao.GetFileAsync(toFolder.Id, file.Title);

        errorMsg = await CheckFilesSecurityPermissionsAsync([file]);

        if (conflict == null || conflict.Category != file.Category)
        {
            if (!copy && errorMsg != null)
            {
                throw new SecurityException(errorMsg);
            }
        }
        else if (resolveType == FileConflictResolveType.Overwrite)
        {
            if (!await security.CanEditAsync(conflict) && !await security.CanFillFormsAsync(conflict))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_SecurityException);
            }

            if (await lockerManager.FileLockedForMeAsync(conflict.Id))
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_LockedFile);
            }

            if (await fileTracker.IsEditingAsync(conflict.Id, false))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_UpdateEditingFile);
            }

            if (!copy && !Equals(file.ParentId.ToString(), toFolder.Id.ToString()) && errorMsg != null)
            {
                throw new SecurityException(errorMsg);
            }
        }

        return null;
    }

    public async Task<string> CheckFilesSecurityPermissionsAsync(IEnumerable<File<T>> files, bool checkPermissions = true)
    {
        foreach (var file in files)
        {
            var errorMsg = await CheckFileSecurityPermissionsAsync(file, checkPermissions);
            if (errorMsg != null)
            {
                return errorMsg;
            }
        }

        return null;
    }

    // streaming variant: does not require materializing the whole set (used for folder
    // subtrees) and stops the query on the first error
    public async Task<string> CheckFilesSecurityPermissionsAsync(IAsyncEnumerable<File<T>> files, bool checkPermissions = true)
    {
        await foreach (var file in files)
        {
            var errorMsg = await CheckFileSecurityPermissionsAsync(file, checkPermissions);
            if (errorMsg != null)
            {
                return errorMsg;
            }
        }

        return null;
    }

    private async Task<string> CheckFileSecurityPermissionsAsync(File<T> file, bool checkPermissions)
    {
        if (checkPermissions && !await security.CanMoveAsync(file))
        {
            return FilesCommonResource.ErrorMessage_SecurityException_MoveFile;
        }

        if (checkPermissions && await lockerManager.FileLockedForMeAsync(file.Id))
        {
            return FilesCommonResource.ErrorMessage_LockedFile;
        }

        if (await fileTracker.IsEditingAsync(file.Id, false))
        {
            return FilesCommonResource.ErrorMessage_SecurityException_UpdateEditingFile;
        }

        return null;
    }

    private async Task<bool> CompliesPrivateRoomRulesAsync(bool copy, FileEntry<T> entry, IEnumerable<Folder<TTo>> toFolderParents)
    {
        var entryParentRoom = await _folderDao.GetParentFoldersAsync(entry.ParentId).FirstOrDefaultAsync(f => f.SettingsPrivate && f.IsRoom);

        var toFolderParentRoom = toFolderParents.FirstOrDefault(f => f.SettingsPrivate && f.IsRoom);

        if (entryParentRoom == null)
        {
            if (toFolderParentRoom == null)
            {
                return true;
            }

            return false;
        }

        if (toFolderParentRoom == null)
        {
            return false;
        }

        return entryParentRoom.Id.Equals(toFolderParentRoom.Id) && !copy;
    }
}
