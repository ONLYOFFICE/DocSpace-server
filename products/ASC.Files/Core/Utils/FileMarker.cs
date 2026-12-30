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

namespace ASC.Web.Files.Utils;

[Singleton]
public class FileMarkerCache(IFusionCacheProvider cacheProvider)
{
    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();
    private readonly TimeSpan _cacheExpiration = TimeSpan.FromMinutes(10);

    public async Task<T> GetAsync<T>(string key) where T : class
    {
        return await _cache.GetOrDefaultAsync<T>(key);
    }

    public async Task Insert(string key, object value)
    {
        await _cache.SetAsync(key, value, _cacheExpiration);
    }

    public async Task RemoveAsync(string key)
    {
        await _cache.RemoveAndNotifyAsync(key);
    }
}

[Singleton(GenericArguments = [typeof(int)])]
[Singleton(GenericArguments = [typeof(string)])]
public class FileMarkerHelper<T>(IDistributedTaskQueueFactory queueFactory)
{
    private readonly DistributedTaskQueue<AsyncTaskData<T>> _tasks = queueFactory.CreateQueue<AsyncTaskData<T>>();

    internal async Task Add(AsyncTaskData<T> taskData)
    {
        await _tasks.EnqueueTask(taskData);
    }
}

[Scope]
public class FileMarker(
    TenantManager tenantManager,
    UserManager userManager,
    IDaoFactory daoFactory,
    GlobalFolder globalFolder,
    FileSecurity fileSecurity,
    SecurityContext authContext,
    IServiceProvider serviceProvider,
    FilesSettingsHelper filesSettingsHelper,
    RoomsNotificationSettingsHelper roomsNotificationSettingsHelper,
    FileMarkerCache fileMarkerCache,
    IDistributedLockProvider distributedLockProvider,
    EntryStatusManager entryStatusManager,
    ILogger<FileMarker> logger)
{
    private const string CacheKeyFormat = "MarkedAsNew/{0}/folder_{1}";
    private const string LockKey = "file_marker";

    // The folder for which SetTagsNewAsync has just found nothing new for the account. That read covers the folder's
    // own mark, so RemoveMarkAsNewAsync of the same folder object, which a listing calls next, does not look the mark
    // up again. A mark made between the two calls stays until the next listing, the one that shows what it marks.
    private ListedWithoutNew _listedWithoutNew;

    private sealed record ListedWithoutNew(object Folder, Guid Account);

    // What is new in the sections of a start page for one account, read once for all of them. Kept only after
    // ShareSectionsNewTags was called.
    private SharedNewTags _sectionsNewTags;

    private sealed record SharedNewTags(Guid Account, HashSet<int> FolderIds, Lazy<Task<Dictionary<int, List<Tag>>>> Tags, Lazy<Task<RoomKinds>> RoomKinds);

    // the ids of the rooms that belong to the Forms and the private rooms sections, as the marks hold them
    private sealed record RoomKinds(HashSet<string> Forms, HashSet<string> Private);

    internal async Task ExecMarkFileAsNewAsync<T>(AsyncTaskData<T> obj, SocketManager socketManager, CancellationToken cancellationToken)
    {
        await tenantManager.SetCurrentTenantAsync(obj.TenantId);

        if (obj.CurrentAccountId != ASC.Core.Configuration.Constants.Guest.ID)
        {
            await authContext.AuthenticateMeWithoutCookieAsync(obj.CurrentAccountId);
        }

        if (obj.FileEntryIds is { Count: > 0 })
        {
            await ExecMarkFilesAsNewAsync(obj, socketManager, cancellationToken);

            return;
        }

        FileEntry<T> fileEntry;

        if (obj.FileEntryType == FileEntryType.File)
        {
            fileEntry = await daoFactory.GetFileDao<T>().GetFileAsync(obj.FileEntryId);
        }
        else
        {
            fileEntry = await daoFactory.GetFolderDao<T>().GetFolderAsync(obj.FileEntryId);
        }

        var parentFolderId = fileEntry.FileEntryType == FileEntryType.File ? ((File<T>)fileEntry).ParentId : ((Folder<T>)fileEntry).Id;

        var parentFolders = await daoFactory.GetFolderDao<T>().GetParentFoldersAsync(parentFolderId).Reverse().ToListAsync();

        await ExecMarkAsNewAsync(fileEntry, parentFolders, obj.UserIDs, obj.CurrentAccountId, socketManager);
    }

    /// <summary>
    /// The task of <see cref="MarkFilesAsNewAsync"/>: its files are read <see cref="MarkFilesReadSize"/> at a time, and
    /// the folders above them once for each parent folder. Who gets a mark is then decided and written for each file on
    /// its own, as the task of one file does it. A file is marked as it was read: one deleted or moved after its part
    /// was read and before its turn is still marked from that state.
    /// </summary>
    private Task ExecMarkFilesAsNewAsync<T>(AsyncTaskData<T> obj, SocketManager socketManager, CancellationToken cancellationToken)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();
        var chains = new Dictionary<T, List<Folder<T>>>();

        return MarkInPartsAsync(obj.FileEntryIds, MarkFilesReadSize,
            async part => await fileDao.GetFilesAsync(part).ToDictionaryAsync(f => f.Id),
            async file =>
            {
                if (!chains.TryGetValue(file.ParentId, out var chain))
                {
                    chain = await folderDao.GetParentFoldersAsync(file.ParentId).Reverse().ToListAsync();
                    chains.Add(file.ParentId, chain);
                }

                // the lists are the file's own: the marking adds to both of them
                await ExecMarkAsNewAsync(file, [.. chain], [], obj.CurrentAccountId, socketManager);
            },
            e => logger.ErrorExecMarkFileAsNew(e),
            (left, inWork) => logger.WarningMarkFilesAsNewCancelled(left, obj.FileEntryIds.Count, inWork),
            cancellationToken);
    }

    /// <summary>
    /// Walks the files of a shared task part by part. A part that cannot be read costs the marks of its own files, and
    /// a file that cannot be marked costs its own mark: either failure is reported and the walk goes on. A file that
    /// the read of its part does not return (deleted before the read) gets no mark. Only the cancellation of the task
    /// ends the walk: it is looked at before each part and each file, and what a step throws once the task is
    /// cancelled reaches the caller, after <paramref name="cancelled"/> was told how many files had not had their turn
    /// and whether the marking of one file was interrupted (1 or 0): that file may have a part of its marks.
    /// A cancellation a dependency raises by itself, a timeout of a request for one, is a failure like the others.
    /// </summary>
    internal static async Task MarkInPartsAsync<T>(IReadOnlyList<T> fileIds, int partSize, Func<T[], Task<Dictionary<T, File<T>>>> readAsync,
        Func<File<T>, Task> markAsync, Action<Exception> failed, Action<int, int> cancelled, CancellationToken cancellationToken)
    {
        // the files whose turn is over: marked, failed, or not returned by the read of their part
        var done = 0;

        // 1 while a file is being marked
        var inWork = 0;

        try
        {
            foreach (var part in fileIds.Chunk(partSize))
            {
                cancellationToken.ThrowIfCancellationRequested();

                Dictionary<T, File<T>> files;

                try
                {
                    files = await readAsync(part);
                }
                catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                {
                    failed(e);
                    done += part.Length;

                    continue;
                }

                foreach (var fileId in part)
                {
                    if (!files.TryGetValue(fileId, out var file))
                    {
                        done++;

                        continue;
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    inWork = 1;

                    try
                    {
                        await markAsync(file);
                    }
                    catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                    {
                        failed(e);
                    }

                    inWork = 0;
                    done++;
                }
            }
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            cancelled(fileIds.Count - done - inWork, inWork);

            throw;
        }
    }

    private async Task ExecMarkAsNewAsync<T>(FileEntry<T> fileEntry, List<Folder<T>> parentFolders, List<Guid> userIDs, Guid currentAccountId, SocketManager socketManager)
    {
        var folderDao = daoFactory.GetFolderDao<T>();

        var userEntriesData = new Dictionary<Guid, Data>();

        if (fileEntry.RootFolderType == FolderType.BUNCH)
        {
            if (userIDs.Count == 0)
            {
                return;
            }

            var projectsFolder = await globalFolder.GetFolderProjectsAsync<T>(daoFactory);
            parentFolders.Add(await folderDao.GetFolderAsync(projectsFolder));

            var entries = new List<FileEntry> { fileEntry };
            entries = entries.Concat(parentFolders).ToList();

            var rootId = projectsFolder.ToString();

            foreach (var userId in userIDs)
            {
                if (userEntriesData.TryGetValue(userId, out var value))
                {
                    value.Entries.AddRange(entries);
                }
                else
                {
                    userEntriesData.Add(userId, new Data { Entries = entries, RootId = rootId });
                }
            }
        }
        else
        {
            var additionalSubjects = Array.Empty<Guid>();
            if (fileEntry.RootFolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiHub or FolderType.Forms or FolderType.PrivateRooms)
            {
                var room = parentFolders.Find(f => f.IsRoom);
                if (room.CreateBy != currentAccountId && DocSpaceHelper.AnnouncesEntriesToMembers(room.FolderType))
                {
                    additionalSubjects = [room.CreateBy];
                }
            }

            if (userIDs.Count == 0)
            {
                var parentFolder = parentFolders.FirstOrDefault();
                var guids = await fileSecurity.WhoCanReadAsync(fileEntry);
                if (parentFolder.FolderType != FolderType.FormFillingFolderDone && parentFolder.FolderType != FolderType.FormFillingFolderInProgress &&
                    parentFolder.FolderType != FolderType.FillingFormsRoom)
                {
                    userIDs = guids.Where(x => x != currentAccountId)
                        .ToList();
                }
                else
                {
                    var room = parentFolders.Find(f => f.IsRoom);

                    await foreach (var ace in fileSecurity.GetPureSharesAsync(room, guids))
                    {
                        if (ace.Share != FileShare.FillForms && ace.Subject != currentAccountId)
                        {
                            userIDs.Add(ace.Subject);
                        }
                    }
                }

                userIDs.AddRange(additionalSubjects);
            }

            if (userIDs.Count == 0 && additionalSubjects.Length == 0)
            {
                // no one to notify: the entry is visible to its creator only (e.g. a file in the
                // personal section), so the per-parent security walk and tag writes are pointless
                return;
            }

            if (fileEntry.ProviderEntry)
            {
                userIDs = await userIDs
                    .ToAsyncEnumerable()
                    .Where(async (u, _) => !await userManager.IsGuestAsync(u))
                    .ToListAsync();

                if (fileEntry.RootFolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiHub)
                {
                    var parents = new List<Folder<T>>();

                    foreach (var folder in parentFolders)
                    {
                        if (folder.IsRoom)
                        {
                            parents.Add(folder);
                            break;
                        }

                        parents.Add(folder);
                    }

                    parentFolders = parents;
                }
            }

            foreach (var parentFolder in parentFolders)
            {
                var whoCanRead = await fileSecurity.WhoCanReadAsync(parentFolder);
                var ids = whoCanRead
                    .Where(userId => userIDs.Contains(userId) && userId != currentAccountId)
                    .Concat(additionalSubjects);

                foreach (var id in ids)
                {
                    if (userEntriesData.TryGetValue(id, out var value))
                    {
                        value.Entries.Add(parentFolder);
                    }
                    else
                    {
                        userEntriesData.Add(id, new Data { Entries = [parentFolder] });
                    }
                }
            }

            switch (fileEntry.RootFolderType)
            {
                case FolderType.USER:
                    {
                        var folderDaoInt = daoFactory.GetFolderDao<int>();
                        var folderShare = await folderDaoInt.GetFolderAsync(await globalFolder.GetFolderShareAsync(daoFactory));

                        foreach (var id in userIDs)
                        {
                            var userFolderId = await folderDaoInt.GetFolderIDUserAsync(false, id);
                            if (Equals(userFolderId, 0))
                            {
                                continue;
                            }

                            Folder<int> rootFolder = null;
                            if (fileEntry.ProviderEntry)
                            {
                                rootFolder = fileEntry.RootCreateBy == id
                                    ? await folderDaoInt.GetFolderAsync(userFolderId)
                                    : folderShare;
                            }
                            else if (!Equals(fileEntry.RootId, userFolderId))
                            {
                                rootFolder = folderShare;
                            }
                            else
                            {
                                if (userEntriesData.TryGetValue(id, out var value1))
                                {
                                    value1.RootId = userFolderId.ToString();
                                }
                                else
                                {
                                    userEntriesData.Add(id, new Data { RootId = userFolderId.ToString() });
                                }
                            }

                            if (rootFolder == null)
                            {
                                continue;
                            }

                            if (userEntriesData.TryGetValue(id, out var value))
                            {
                                value.Entries.Add(rootFolder);
                                if (rootFolder == folderShare)
                                {
                                    value.RootId = rootFolder.Id.ToString();
                                }
                            }
                            else
                            {
                                userEntriesData.Add(id, new Data { Entries = [rootFolder], RootId = rootFolder.Id.ToString() });
                            }
                        }

                        break;
                    }
                case FolderType.COMMON:
                    {
                        var commonFolderId = await globalFolder.GetFolderCommonAsync(daoFactory);
                        var rootId = commonFolderId.ToString();

                        foreach (var id in userIDs)
                        {
                            if (userEntriesData.TryGetValue(id, out var value))
                            {
                                value.RootId = rootId;
                            }
                            else
                            {
                                userEntriesData.Add(id, new Data { RootId = rootId });
                            }
                        }

                        if (fileEntry.ProviderEntry)
                        {
                            var commonFolder = await folderDao.GetFolderAsync(await globalFolder.GetFolderCommonAsync<T>(daoFactory));

                            foreach (var id in userIDs)
                            {
                                if (userEntriesData.TryGetValue(id, out var value))
                                {
                                    value.Entries.Add(commonFolder);
                                }
                                else
                                {
                                    userEntriesData.Add(id, new Data { Entries = [commonFolder], RootId = rootId });
                                }
                            }
                        }
                        break;
                    }
                case FolderType.VirtualRooms:
                    {
                        var virtualRoomsFolderId = await globalFolder.GetFolderVirtualRoomsAsync(daoFactory);
                        var rootId = virtualRoomsFolderId.ToString();

                        foreach (var id in userIDs)
                        {
                            if (userEntriesData.TryGetValue(id, out var data))
                            {
                                data.RootId = rootId;
                            }
                            else
                            {
                                userEntriesData.Add(id, new Data { RootId = rootId });
                            }
                        }

                        if (fileEntry.ProviderEntry)
                        {
                            var virtualRoomsFolder = await daoFactory.GetFolderDao<int>().GetFolderAsync(virtualRoomsFolderId);

                            foreach (var id in userIDs)
                            {
                                if (userEntriesData.TryGetValue(id, out var value))
                                {
                                    value.Entries.Add(virtualRoomsFolder);
                                    value.RootId = rootId;
                                }
                                else
                                {
                                    userEntriesData.Add(id, new Data { Entries = [virtualRoomsFolder], RootId = rootId });
                                }
                            }
                        }

                        break;
                    }
                case FolderType.AiAgents:
                    {
                        var aiAgentFolderId = await globalFolder.GetFolderAiAgentsAsync(daoFactory);
                        var rootId = aiAgentFolderId.ToString();

                        foreach (var id in userIDs)
                        {
                            if (userEntriesData.TryGetValue(id, out var data))
                            {
                                data.RootId = rootId;
                            }
                            else
                            {
                                userEntriesData.Add(id, new Data { RootId = rootId });
                            }
                        }

                        break;
                    }
                case FolderType.AiHub:
                    {
                        var aiHubFolderId = await globalFolder.GetFolderAiHubAsync(daoFactory);
                        var rootId = aiHubFolderId.ToString();

                        foreach (var id in userIDs)
                        {
                            if (userEntriesData.TryGetValue(id, out var data))
                            {
                                data.RootId = rootId;
                            }
                            else
                            {
                                userEntriesData.Add(id, new Data { RootId = rootId });
                            }
                        }

                        break;
                    }
                case FolderType.Privacy:
                    {
                        foreach (var id in userIDs)
                        {
                            var privacyFolderId = await folderDao.GetFolderIDPrivacyAsync(false, id);
                            if (Equals(privacyFolderId, 0))
                            {
                                continue;
                            }

                            var rootFolder = await folderDao.GetFolderAsync(privacyFolderId);
                            if (rootFolder == null)
                            {
                                continue;
                            }

                            if (userEntriesData.TryGetValue(id, out var value))
                            {
                                value.Entries.Add(rootFolder);
                            }
                            else
                            {
                                userEntriesData.Add(id, new Data { Entries = [rootFolder], RootId = rootFolder.Id.ToString() });
                            }
                        }

                        break;
                    }
            }

            userIDs.ForEach(id =>
            {
                if (userEntriesData.TryGetValue(id, out var value))
                {
                    value.Entries.Add(fileEntry);
                }
                else
                {
                    userEntriesData.Add(id, new Data { Entries = [fileEntry] });
                }
            });
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var newTags = new List<Tag>();
        var updateTags = new List<Tag>();

        var tenantId = tenantManager.GetCurrentTenantId();

        if (userEntriesData.Count == 0)
        {
            return;
        }

        await using (await distributedLockProvider.TryAcquireLockAsync($"${LockKey}_{tenantId}", TimeSpan.FromMinutes(5)))
        {
            // the marks of all the users are read together: asked per user, a new file of a room cost two reads for every member
            var markedUsers = await tagDao.GetNewTagsAsync(userEntriesData.Keys, [fileEntry]).Select(t => t.Owner).ToHashSetAsync();
            var allEntries = userEntriesData.Values.SelectMany(d => d.Entries).ToList();
            var internalMarks = await GetMarksAsync(allEntries.OfType<FileEntry<int>>());
            var providerMarks = await GetMarksAsync(allEntries.OfType<FileEntry<string>>());

            foreach (var userId in userEntriesData.Keys)
            {
                if (markedUsers.Contains(userId))
                {
                    continue;
                }

                var data = userEntriesData[userId];

                var entries = data.Entries.Distinct().ToList();
                var rootId = data.RootId;

                AddNewTags(userId, entries.OfType<FileEntry<int>>().ToList(), internalMarks);
                AddNewTags(userId, entries.OfType<FileEntry<string>>().ToList(), providerMarks);

                if (string.IsNullOrEmpty(rootId))
                {
                    continue;
                }

                if (int.TryParse(rootId, out var id))
                {
                    await RemoveFromCacheAsync(id, userId);
                }
                else
                {
                    await RemoveFromCacheAsync(rootId, userId);
                }
            }

            // The entries go in before the counters that summarise them: a reader that catches the
            // gap must never see a positive counter with nothing behind it, because that is exactly
            // the state the news endpoints treat as stale and clean up.
            if (newTags.Count > 0)
            {
                await tagDao.SaveTagsAsync(newTags, currentAccountId);
            }

            if (updateTags.Count > 0)
            {
                await tagDao.IncrementNewTagsAsync(updateTags, currentAccountId);
            }

            // Under the lock too: the notice carries the count, and the marks of one portal are worked on by several
            // threads, so a notice sent after the lock could overtake the one of a later write. It is only queued here, in
            // the queue of this process: the notices of two processes still reach the clients in any order.
            await SendChangeNoticeAsync(updateTags.Concat(newTags).ToList(), socketManager);
        }

        return;

        async Task<ILookup<Guid, Tag>> GetMarksAsync<T1>(IEnumerable<FileEntry<T1>> entries)
        {
            var marks = new List<Tag>();
            var distinct = entries.Distinct().ToList();

            if (distinct.Count > 0)
            {
                marks = await daoFactory.GetTagDao<T1>().GetNewTagsAsync(userEntriesData.Keys, distinct).ToListAsync();
            }

            return marks.ToLookup(t => t.Owner);
        }

        void AddNewTags<T1>(Guid userId, List<FileEntry<T1>> entries, ILookup<Guid, Tag> marks)
        {
            // the marks are those of the entries of all the users, and a user may see only some of the folders
            var exist = marks[userId].Where(t => entries.Exists(e => e != null && t.EntryType == e.FileEntryType && t.EntryId.Equals(e.Id))).ToList();
            var update = exist.Where(t => t.EntryType == FileEntryType.Folder).ToList();
            update.ForEach(t => t.Count++);
            updateTags.AddRange(update);

            entries.ForEach(entry =>
            {
                if (entry != null && exist.TrueForAll(tag => tag != null && !(tag.EntryType == entry.FileEntryType && tag.EntryId.Equals(entry.Id))))
                {
                    newTags.Add(Tag.New(userId, entry));
                }
            });
        }
    }

    /// <summary>
    /// How many files one task of <see cref="MarkFilesAsNewAsync"/> marks. The task keeps the folders above each parent
    /// folder for its run, and its scope what the security checks keep (the groups of a user, the parent folders of an
    /// entry): a change of those made meanwhile is seen from the next task on. Who can read a file is read for each
    /// file.
    /// </summary>
    private const int MarkFilesBatchSize = 100;

    /// <summary>
    /// How many files the task reads at once, right before it marks them: the fewer, the less a file can change between
    /// its read and its mark.
    /// </summary>
    private const int MarkFilesReadSize = 10;

    /// <summary>
    /// Whether a file keeps the task of its own in <see cref="MarkFilesAsNewAsync"/>: its recipients come from the
    /// file itself (a form of a room, an entry of a project), or it is not a file of the internal storage.
    /// </summary>
    internal static bool IsMarkedOnItsOwn<T>(File<T> file)
    {
        return typeof(T) != typeof(int) || file.ProviderEntry || file.RootFolderType == FolderType.BUNCH ||
               (file.RootFolderType == FolderType.VirtualRooms && file.IsPdf);
    }

    /// <summary>
    /// Marks the files as new for those who can read them, as <see cref="MarkAsNewAsync"/> does for each of them, with
    /// one queued task for <see cref="MarkFilesBatchSize"/> files instead of one for each file. A file that
    /// <see cref="IsMarkedOnItsOwn"/> names keeps the task of its own; those are queued after the shared tasks, so a
    /// failure while the recipients of one of them are read does not take the marks of the other files away.
    /// </summary>
    public async ValueTask MarkFilesAsNewAsync<T>(IEnumerable<File<T>> files)
    {
        var fileIds = new List<T>();
        var onTheirOwn = new List<File<T>>();

        foreach (var file in files)
        {
            if (file == null)
            {
                continue;
            }

            if (IsMarkedOnItsOwn(file))
            {
                onTheirOwn.Add(file);

                continue;
            }

            fileIds.Add(file.Id);
        }

        if (fileIds.Count > 0)
        {
            var fileMarkerHelper = serviceProvider.GetService<FileMarkerHelper<T>>();

            foreach (var batch in fileIds.Chunk(MarkFilesBatchSize))
            {
                var taskData = serviceProvider.GetService<AsyncTaskData<T>>();

                taskData.TenantId = tenantManager.GetCurrentTenantId();
                taskData.CurrentAccountId = authContext.CurrentAccount.ID;
                taskData.FileEntryType = FileEntryType.File;
                taskData.FileEntryIds = [.. batch];
                taskData.UserIDs = [];

                await fileMarkerHelper.Add(taskData);
            }
        }

        foreach (var file in onTheirOwn)
        {
            await MarkAsNewAsync(file);
        }
    }

    public async ValueTask MarkAsNewAsync<T>(FileEntry<T> fileEntry, List<Guid> userIDs = null)
    {
        if (fileEntry == null)
        {
            return;
        }

        userIDs ??= [];

        var taskData = serviceProvider.GetService<AsyncTaskData<T>>();

        taskData.TenantId = tenantManager.GetCurrentTenantId();
        taskData.CurrentAccountId = authContext.CurrentAccount.ID;
        taskData.FileEntryId = fileEntry.Id;
        taskData.FileEntryType = fileEntry.FileEntryType;
        taskData.UserIDs = userIDs;

        if (fileEntry.RootFolderType == FolderType.BUNCH && userIDs.Count == 0)
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var path = await folderDao.GetBunchObjectIDAsync(fileEntry.RootId);

            var projectId = path.Split('/').Last();
            if (string.IsNullOrEmpty(projectId))
            {
                return;
            }

            var whoCanRead = await fileSecurity.WhoCanReadAsync(fileEntry);
            var projectTeam = whoCanRead.Where(x => x != authContext.CurrentAccount.ID).ToList();

            if (projectTeam.Count == 0)
            {
                return;
            }

            taskData.UserIDs = projectTeam;
        }
        if (fileEntry.RootFolderType == FolderType.VirtualRooms && userIDs.Count == 0 && fileEntry is File<T> { IsPdf: true } file)
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var fileDao = daoFactory.GetFileDao<T>();
            var room = await DocSpaceHelper.GetParentRoom(fileEntry, folderDao);

            if (room is { FolderType: FolderType.VirtualDataRoom })
            {
                var allRoleUserIds = await fileDao.GetFormRoles(file.Id).Where(r => r.UserId != authContext.CurrentAccount.ID).Select(r => r.UserId).ToListAsync();
                if (allRoleUserIds.Count > 0)
                {
                    taskData.UserIDs = allRoleUserIds;
                    var markerHelper = serviceProvider.GetService<FileMarkerHelper<T>>();
                    await markerHelper.Add(taskData);
                    return;
                }
            }
        }
        var fileMarkerHelper = serviceProvider.GetService<FileMarkerHelper<T>>();
        await fileMarkerHelper.Add(taskData);
    }

    public async ValueTask RemoveMarkAsNewAsync<T>(FileEntry<T> fileEntry, Guid userId = default)
    {
        if (fileEntry == null)
        {
            return;
        }

        userId = userId.Equals(Guid.Empty) ? authContext.CurrentAccount.ID : userId;

        var listedWithoutNew = _listedWithoutNew;
        if (listedWithoutNew != null && ReferenceEquals(listedWithoutNew.Folder, fileEntry) && listedWithoutNew.Account == userId)
        {
            _listedWithoutNew = null;

            return;
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var internalFolderDao = daoFactory.GetFolderDao<int>();
        var folderDao = daoFactory.GetFolderDao<T>();

        if (!await tagDao.GetNewTagsAsync(userId, fileEntry).AnyAsync())
        {
            return;
        }

        // The entry has a mark, so the account owns a linked "new" tag now, whatever the request read before the mark
        // was made. The reads below decide what is removed and what the notice of the section says: they start from
        // that answer.
        tagDao.NoteNewTagOwner(userId);

        T folderId;
        var valueNew = 0;
        var userFolderId = await internalFolderDao.GetFolderIDUserAsync(false, userId);
        var privacyFolderId = await internalFolderDao.GetFolderIDPrivacyAsync(false, userId);

        var removeTags = new List<Tag>();

        if (fileEntry.FileEntryType == FileEntryType.File)
        {
            folderId = ((File<T>)fileEntry).ParentId;

            removeTags.Add(Tag.New(userId, fileEntry));
            valueNew = 1;
        }
        else
        {
            folderId = fileEntry.Id;

            var listTags = await tagDao.GetNewTagsAsync(userId, (Folder<T>)fileEntry, true).ToListAsync();
            var fileTag = listTags.Find(tag => tag.EntryType == FileEntryType.Folder && tag.EntryId.Equals(fileEntry.Id));
            if (fileTag != null)
            {
                valueNew = fileTag.Count;
            }

            if (Equals(fileEntry.Id, userFolderId) || Equals(fileEntry.Id, await globalFolder.GetFolderCommonAsync(daoFactory)) ||
                Equals(fileEntry.Id, await globalFolder.GetFolderShareAsync(daoFactory)))
            {
                var folderTags = listTags.Where(tag => tag.EntryType == FileEntryType.Folder);

                foreach (var tag in folderTags)
                {
                    var folderEntry = await folderDao.GetFolderAsync((T)tag.EntryId);
                    if (folderEntry is { ProviderEntry: true })
                    {
                        listTags.Remove(tag);
                        listTags.AddRange(await tagDao.GetNewTagsAsync(userId, folderEntry, true).ToListAsync());
                    }
                }
            }

            removeTags.AddRange(listTags);
        }

        var parentFolders = await folderDao.GetParentFoldersAsync(folderId).Reverse().ToListAsync();

        var rootFolder = parentFolders.LastOrDefault();
        var rootFolderId = 0;
        var cacheFolderId = 0;
        if (rootFolder != null)
        {
            switch (rootFolder.RootFolderType)
            {
                case FolderType.VirtualRooms:
                    cacheFolderId = rootFolderId = await globalFolder.GetFolderVirtualRoomsAsync(daoFactory);
                    break;
                case FolderType.AiAgents:
                    cacheFolderId = rootFolderId = await globalFolder.GetFolderAiAgentsAsync(daoFactory);
                    break;
                case FolderType.AiHub:
                    cacheFolderId = rootFolderId = await globalFolder.GetFolderAiHubAsync(daoFactory);
                    break;
                case FolderType.BUNCH:
                    cacheFolderId = rootFolderId = await globalFolder.GetFolderProjectsAsync(daoFactory);
                    break;
                case FolderType.COMMON when rootFolder.ProviderEntry:
                    cacheFolderId = rootFolderId = await globalFolder.GetFolderCommonAsync(daoFactory);
                    break;
                case FolderType.COMMON:
                    cacheFolderId = await globalFolder.GetFolderCommonAsync(daoFactory);
                    break;
                case FolderType.USER when rootFolder.ProviderEntry && rootFolder.RootCreateBy == userId:
                    cacheFolderId = rootFolderId = userFolderId;
                    break;
                case FolderType.USER when (!rootFolder.ProviderEntry && !Equals(rootFolder.RootId, userFolderId))
                                          || (rootFolder.ProviderEntry && rootFolder.RootCreateBy != userId):
                    cacheFolderId = rootFolderId = await globalFolder.GetFolderShareAsync(daoFactory);
                    break;
                case FolderType.USER:
                    cacheFolderId = userFolderId;
                    break;
                case FolderType.Privacy:
                    {
                        if (!Equals(privacyFolderId, 0))
                        {
                            cacheFolderId = rootFolderId = privacyFolderId;
                        }

                        break;
                    }
                case FolderType.SHARE:
                    cacheFolderId = await globalFolder.GetFolderShareAsync(daoFactory);
                    break;
            }
        }

        var updateTags = new List<Tag>();

        if (!rootFolderId.Equals(0))
        {
            var internalRootFolder = await internalFolderDao.GetFolderAsync(rootFolderId);
            await UpdateRemoveTags(internalRootFolder, userId, valueNew, updateTags, removeTags);
        }

        await RemoveFromCacheAsync(cacheFolderId, userId);

        foreach (var parentFolder in parentFolders)
        {
            await UpdateRemoveTags(parentFolder, userId, valueNew, updateTags, removeTags);
        }

        if (updateTags.Count > 0 || removeTags.Count > 0)
        {
            // Detach the links, do not delete the tag rows. A "new" tag is one row per user, shared by
            // every entry that user has marked, and RemoveTagsAsync resolves it by (owner, name, type)
            // and deletes the row together with all of its links - so clearing one section's marks
            // cleared the user's marks everywhere.
            // One call for the counters and the links: this runs when a folder or a room is opened, and each
            // call waits for the lock every tag write of the portal takes.
            await tagDao.UpdateNewTagsAndRemoveLinksAsync(updateTags, removeTags);
        }

        var socketManager = serviceProvider.GetRequiredService<SocketManager>();

        var toRemove = removeTags.Select(r => new Tag(r.Name, r.Type, r.Owner) { EntryId = r.EntryId, EntryType = r.EntryType });

        await SendChangeNoticeAsync(updateTags.Concat(toRemove).ToList(), socketManager);
        await SendSectionNoticeAsync(parentFolders.Find(f => f.IsRoom), userId, socketManager);
    }

    private async Task UpdateRemoveTags<TFolder>(FileEntry<TFolder> folder, Guid userId, int valueNew, List<Tag> updateTags, List<Tag> removeTags)
    {
        var tagDao = daoFactory.GetTagDao<TFolder>();
        var newTags = tagDao.GetNewTagsAsync(userId, folder);
        var parentTag = await newTags.FirstOrDefaultAsync();

        if (parentTag != null)
        {
            parentTag.Count -= valueNew;

            if (parentTag.Count > 0)
            {
                updateTags.Add(parentTag);
            }
            else
            {
                removeTags.Add(parentTag);
            }
        }
    }

    /// <summary>
    /// Marks the room as new for the accounts just added to it, so that each of them finds it marked in the room list
    /// until they open it. Best effort: the members are already in the room, so a failure is logged and the room is
    /// left unmarked rather than failing the invitation.
    /// </summary>
    public async Task MarkRoomAsNewAsync<T>(Folder<T> room, IReadOnlyCollection<Guid> userIds)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        try
        {
            await daoFactory.GetTagDao<T>().SaveNewRoomMarksAsync(room, userIds);
        }
        catch (Exception e)
        {
            logger.WarningMarkRoomAsNew(room.Id.ToString(), e);
        }
    }

    /// <summary>
    /// Clears the new-room mark the account holds on the room once the account opens the room, and sends
    /// <c>update-folder</c> for the room to every open client of the account, which reads it again without the mark.
    /// Best effort: the room was read anyway, so a failure is logged and the mark stays.
    /// </summary>
    public async Task RemoveNewRoomMarkAsync<T>(Folder<T> room, Guid userId = default)
    {
        userId = userId == Guid.Empty ? authContext.CurrentAccount.ID : userId;

        try
        {
            var tagDao = daoFactory.GetTagDao<T>();
            var marks = await tagDao.GetTagsAsync(room.Id, FileEntryType.Folder, TagType.NewRoom, userId).ToListAsync();

            if (marks.Count == 0)
            {
                return;
            }

            await tagDao.RemoveTagLinksAsync(marks);

            room.NewRoom = false;

            var socketManager = serviceProvider.GetRequiredService<SocketManager>();
            await socketManager.UpdateFolderAsync(room, [userId]);
        }
        catch (Exception e)
        {
            logger.WarningRemoveNewRoomMark(room.Id.ToString(), e);
        }
    }

    /// <summary>
    /// The same as <see cref="RemoveNewRoomMarkAsync{T}"/> for a list of rooms: the marks are read and cleared together.
    /// </summary>
    public async Task RemoveNewRoomMarksAsync<T>(IReadOnlyCollection<Folder<T>> rooms, Guid userId)
    {
        if (rooms.Count == 0)
        {
            return;
        }

        try
        {
            var tagDao = daoFactory.GetTagDao<T>();
            var marks = await tagDao.GetMarksAsync(userId, [], [], [TagType.NewRoom], rooms).ToListAsync();

            if (marks.Count == 0)
            {
                return;
            }

            await tagDao.RemoveTagLinksAsync(marks);

            var marked = marks.Select(mark => mark.EntryId).ToHashSet();
            var socketManager = serviceProvider.GetRequiredService<SocketManager>();

            foreach (var room in rooms.Where(room => marked.Contains(room.Id)))
            {
                room.NewRoom = false;
                await socketManager.UpdateFolderAsync(room, [userId]);
            }
        }
        catch (Exception e)
        {
            logger.WarningRemoveNewRoomMark(string.Join(", ", rooms.Select(room => room.Id)), e);
        }
    }

    public async Task RemoveMarkAsNewForAllAsync<T>(FileEntry<T> fileEntry)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var tags = tagDao.GetTagsAsync(fileEntry.Id, fileEntry.FileEntryType == FileEntryType.File ? FileEntryType.File : FileEntryType.Folder, TagType.New);
        var userIDs = tags.Select(tag => tag.Owner).Distinct();

        await foreach (var userId in userIDs)
        {
            await RemoveMarkAsNewAsync(fileEntry, userId);
        }
    }


    /// <summary>
    /// Looks up the "new" marks the calling account has on the given section roots with one read and keeps the counts
    /// where <see cref="GetRootFoldersIdMarkedAsNewAsync{T}"/> looks for them, so that the sections of a start page do
    /// not look the mark of each root up by itself. A root whose count is kept already is not read, and an account
    /// that owns no linked "new" tag gets its zeros without the read of the marks. A listing that changes the count of
    /// its root drops the kept count, as it did, and reads it again.
    /// </summary>
    public async Task PrefetchRootFoldersMarkedAsNewAsync<T>(IReadOnlyCollection<Folder<T>> roots)
    {
        var missing = new List<Folder<T>>(roots.Count);

        foreach (var root in roots)
        {
            if (await GetCountFromCacheAsync(root.Id) == -1)
            {
                missing.Add(root);
            }
        }

        // the lookup of one root costs the same as this one
        if (missing.Count < 2)
        {
            return;
        }

        var account = authContext.CurrentAccount.ID;
        var tagDao = daoFactory.GetTagDao<T>();
        var counts = new Dictionary<T, int>(missing.Count);

        // The counts outlive the request, so they do not rest on what the request read before: whether the account
        // owns a tag is read here. An empty account id selects by no owner, and is looked up as one root is.
        if (account == Guid.Empty || await tagDao.OwnsNewTagAsync(account, readNow: true))
        {
            await foreach (var tag in tagDao.GetNewTagsAsync(account, missing))
            {
                // the first mark of a folder counts, as in the lookup of one root
                if (tag.EntryType == FileEntryType.Folder && tag.EntryId is T rootId)
                {
                    counts.TryAdd(rootId, tag.Count);
                }
            }
        }

        foreach (var root in missing)
        {
            await InsertToCache(root.Id, counts.GetValueOrDefault(root.Id));
        }
    }

    /// <summary>
    /// Lets the listings this request makes from here on share one read of what is new in the sections. The first
    /// listing that asks makes the read. A mark made after it shows at the next start page. The Rooms, Forms and private
    /// rooms sections all start from the rooms root and tell its rooms apart by their kind, which is read once too.
    /// "Shared with me" is not among them: what is new there is found by the owner of the entries, by reads of its own.
    /// </summary>
    /// <param name="sections">The section roots about to be listed.</param>
    public void ShareSectionsNewTags(IReadOnlyCollection<Folder<int>> sections)
    {
        // these sections show entries that lie elsewhere, so nothing is new directly in their roots
        var folders = sections
            .Where(r => r.FolderType is not (FolderType.SHARE or FolderType.Favorites or FolderType.Recent or FolderType.Forms or FolderType.PrivateRooms))
            .ToList();

        if (folders.Count == 0)
        {
            return;
        }

        var account = authContext.CurrentAccount.ID;
        var tags = new Lazy<Task<Dictionary<int, List<Tag>>>>(() => daoFactory.GetTagDao<int>().GetNewTagsOfFoldersAsync(account, folders));
        var roomsRoot = folders.Find(r => r.FolderType == FolderType.VirtualRooms);

        _sectionsNewTags = new SharedNewTags(account, folders.Select(r => r.Id).ToHashSet(), tags,
            new Lazy<Task<RoomKinds>>(async () => await ReadRoomKindsAsync(roomsRoot == null ? [] : (await tags.Value)[roomsRoot.Id])));
    }

    private SharedNewTags FindSharedNewTags<T>(Folder<T> folder, Guid account)
    {
        var shared = _sectionsNewTags;

        return shared != null && folder is Folder<int> { Id: var id } && shared.FolderIds.Contains(id) && account == shared.Account ? shared : null;
    }

    /// <summary>Which of the marked rooms belong to the Forms and to the private rooms sections.</summary>
    private async Task<RoomKinds> ReadRoomKindsAsync(List<Tag> tags)
    {
        var kinds = new RoomKinds([], []);
        var folderIds = tags
            .Where(t => t.EntryType == FileEntryType.Folder && int.TryParse(t.EntryId?.ToString(), out _))
            .Select(t => int.Parse(t.EntryId.ToString()))
            .Distinct()
            .ToList();

        if (folderIds.Count == 0)
        {
            return kinds;
        }

        await foreach (var room in daoFactory.GetFolderDao<int>().GetFoldersAsync(folderIds))
        {
            if (room.FolderType == FolderType.FillingFormsRoom)
            {
                kinds.Forms.Add(room.Id.ToString());
            }
            else if (room.SettingsPrivate)
            {
                kinds.Private.Add(room.Id.ToString());
            }
        }

        return kinds;
    }

    /// <summary>
    /// What is new directly in the folder and the mark of the folder itself. The tags are the caller's own copies: a
    /// listing corrects the count of the folder's mark in place.
    /// </summary>
    private async Task<List<Tag>> GetListingNewTagsAsync<T>(Folder<T> folder, Guid account)
    {
        var shared = FindSharedNewTags(folder, account);

        if (shared != null && folder is Folder<int> { Id: var id })
        {
            return (await shared.Tags.Value)[id].ConvertAll(tag => new Tag(tag.Name, tag.Type, tag.Owner, tag.Count)
            {
                EntryId = tag.EntryId,
                EntryType = tag.EntryType,
                Id = tag.Id,
                CreateOn = tag.CreateOn
            });
        }

        return await daoFactory.GetTagDao<T>().GetNewTagsAsync(account, folder, false).ToListAsync();
    }

    public async Task<int> GetRootFoldersIdMarkedAsNewAsync<T>(T rootId)
    {
        var fromCache = await GetCountFromCacheAsync(rootId);
        if (fromCache == -1)
        {
            var tagDao = daoFactory.GetTagDao<T>();
            // only the id of the folder is used, and the listing that asks has read the folder through this dao
            var folderDao = daoFactory.GetCacheFolderDao<T>();
            var requestTags = tagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, await folderDao.GetFolderAsync(rootId));
            var requestTag = await requestTags.FirstOrDefaultAsync(tag => tag.EntryType == FileEntryType.Folder && tag.EntryId.Equals(rootId));
            var count = requestTag?.Count ?? 0;
            await InsertToCache(rootId, count);

            return count;
        }

        if (fromCache > 0)
        {
            return fromCache;
        }

        return 0;
    }

    public async Task<Dictionary<DateTime, Dictionary<FileEntry, List<FileEntry>>>> GetRootGroupedNewItemsAsync(int rootId)
    {
        var root = await daoFactory.GetFolderDao<int>().GetFolderAsync(rootId);

        var (entryTagsProvider, entryTagsInternal) = await GetMarkedEntriesAsync(root);
        if (entryTagsProvider.Count == 0 && entryTagsInternal.Count == 0)
        {
            return [];
        }

        var treeInternal = MakeTree(entryTagsInternal);
        var treeProvider = MakeTree(entryTagsProvider);

        var groupedEntries = new Dictionary<DateTime, Dictionary<FileEntry, List<FileEntry>>>();

        var t1 = RemoveErrorEntriesAsync(treeInternal);
        var t2 = RemoveErrorEntriesAsync(treeProvider);

        await Task.WhenAll(t1, t2);

        GroupEntries(treeInternal);
        GroupEntries(treeProvider);

        return groupedEntries;

        async Task RemoveErrorEntriesAsync<TId>(Dictionary<string, FileEntry<TId>> entryTags)
        {
            foreach (var (path, entry) in entryTags)
            {
                if (string.IsNullOrEmpty(entry.Error))
                {
                    continue;
                }

                await RemoveMarkAsNewAsync(entry);
                entryTags.Remove(path);
            }
        }

        void GroupEntries<TId>(Dictionary<string, FileEntry<TId>> entriesTree)
        {
            var rooms = entriesTree
                .Where(x => x.Value is IFolder { IsRoom: true })
                .ToDictionary(x => x.Key, x => x.Value);

            foreach (var (path, entry) in entriesTree)
            {
                if (entry is IFolder { IsRoom: true })
                {
                    continue;
                }

                var roomPath = path.Split('/').FirstOrDefault();

                if (string.IsNullOrEmpty(roomPath) || !rooms.TryGetValue(roomPath, out var room))
                {
                    continue;
                }

                if (!groupedEntries.TryGetValue(entry.ModifiedOn.Date, out var roomEntries))
                {
                    roomEntries = new Dictionary<FileEntry, List<FileEntry>>();
                    groupedEntries[entry.ModifiedOn.Date] = roomEntries;
                }

                if (!roomEntries.TryGetValue(room, out var entries))
                {
                    entries = [];
                    roomEntries[room] = entries;
                }

                entries.Add(entry);
            }
        }
    }

    public async IAsyncEnumerable<FileEntry> MarkedItemsAsync<T>(Folder<T> folder)
    {
        var (entryTagsProvider, entryTagsInternal) = await GetMarkedEntriesAsync(folder);
        if (entryTagsProvider.Count == 0 && entryTagsInternal.Count == 0)
        {
            yield break;
        }

        await foreach (var r in GetResultAsync(entryTagsInternal))
        {
            yield return r;
        }

        await foreach (var r in GetResultAsync(entryTagsProvider))
        {
            yield return r;
        }

        yield break;

        async IAsyncEnumerable<FileEntry> GetResultAsync<TEntry>(Dictionary<FileEntry<TEntry>, Tag> entryTags)
        {
            foreach (var entryTag in entryTags)
            {
                if (!string.IsNullOrEmpty(entryTag.Key.Error))
                {
                    await RemoveMarkAsNewAsync(entryTag.Key);
                    continue;
                }

                if (entryTag.Value.Count > 0)
                {
                    yield return entryTag.Key;
                }
            }
        }
    }

    private async Task<(Dictionary<FileEntry<string>, Tag> entryTagsProvider, Dictionary<FileEntry<int>, Tag> entryTagsInternal)> GetMarkedEntriesAsync<T>(Folder<T> folder)
    {
        if (folder == null)
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanReadAsync(folder))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_ViewFolder);
        }

        if (folder.RootFolderType == FolderType.TRASH && !Equals(folder.Id, await globalFolder.GetFolderTrashAsync(daoFactory)))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_ViewTrashItem);
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var providerFolderDao = daoFactory.GetFolderDao<string>();
        var providerTagDao = daoFactory.GetTagDao<string>();
        var tags = await (tagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, folder, true) ?? AsyncEnumerable.Empty<Tag>()).ToListAsync();

        if (tags.Count == 0)
        {
            return ([], []);
        }

        if (Equals(folder.Id, await globalFolder.GetFolderMyAsync(daoFactory)) ||
            Equals(folder.Id, await globalFolder.GetFolderCommonAsync(daoFactory)) ||
            Equals(folder.Id, await globalFolder.GetFolderShareAsync(daoFactory)) ||
            Equals(folder.Id, await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)) ||
            Equals(folder.Id, await globalFolder.GetFolderAiAgentsAsync(daoFactory)) ||
            Equals(folder.Id, await globalFolder.GetFolderFormsAsync(daoFactory)) ||
            Equals(folder.Id, await globalFolder.GetFolderPrivateRoomsAsync(daoFactory)))
        {
            var folderTags = tags.Where(tag => tag.EntryType == FileEntryType.Folder && tag.EntryId is string);

            var providerFolderTags = new List<KeyValuePair<Tag, Folder<string>>>();

            foreach (var tag in folderTags)
            {
                var pair = new KeyValuePair<Tag, Folder<string>>(tag, await providerFolderDao.GetFolderAsync(tag.EntryId.ToString()));
                if (pair.Value is { ProviderEntry: true })
                {
                    providerFolderTags.Add(pair);
                }
            }

            providerFolderTags.Reverse();

            foreach (var providerFolderTag in providerFolderTags)
            {
                tags.AddRange(await providerTagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, providerFolderTag.Value, true).ToListAsync());
            }
        }

        tags = tags
            .Where(r => (r.EntryType == FileEntryType.Folder && !Equals(r.EntryId, folder.Id)) || r.EntryType == FileEntryType.File)
            .Distinct()
            .ToList();

        var enableThirdParty = await filesSettingsHelper.GetEnableThirdParty();
        List<Tag> tagsProvider = [];
        List<Tag> tagsInternal = [];

        foreach (var t in tags
                     .Where(r => (r.EntryType == FileEntryType.Folder && !Equals(r.EntryId, folder.Id)) || r.EntryType == FileEntryType.File)
                     .Distinct())
        {
            switch (t.EntryId)
            {
                case string:
                    {
                        if (enableThirdParty)
                        {
                            tagsProvider.Add(t);
                        }

                        break;
                    }
                case int:
                    tagsInternal.Add(t);
                    break;
            }
        }

        var entryTagsProvider = enableThirdParty
            ? await GetEntryTagsAsync<string>(tagsProvider)
            : [];


        var entryTagsInternal = await GetEntryTagsAsync<int>(tagsInternal);

        foreach (var entryTag in entryTagsInternal)
        {
            if (entryTag.Value.CreateOn.HasValue)
            {
                entryTag.Key.ModifiedOn = entryTag.Value.CreateOn.Value;
            }

            var parentEntry = entryTagsInternal.Keys
                .FirstOrDefault(entryCountTag => entryCountTag.FileEntryType == FileEntryType.Folder && Equals(entryCountTag.Id, entryTag.Key.ParentId));

            if (parentEntry != null)
            {
                entryTagsInternal[parentEntry].Count -= entryTag.Value.Count;
            }
        }

        foreach (var entryTag in entryTagsProvider)
        {
            if (entryTag.Value.CreateOn.HasValue)
            {
                entryTag.Key.ModifiedOn = entryTag.Value.CreateOn.Value;
            }

            if (int.TryParse(entryTag.Key.ParentId, out var fId))
            {
                var parentEntryInt = entryTagsInternal.Keys
                    .FirstOrDefault(entryCountTag => entryCountTag.FileEntryType == FileEntryType.Folder && Equals(entryCountTag.Id, fId));

                if (parentEntryInt != null)
                {
                    entryTagsInternal[parentEntryInt].Count -= entryTag.Value.Count;
                }

                continue;
            }

            var parentEntry = entryTagsProvider.Keys
                .FirstOrDefault(entryCountTag => entryCountTag.FileEntryType == FileEntryType.Folder && Equals(entryCountTag.Id, entryTag.Key.ParentId));

            if (parentEntry != null)
            {
                entryTagsProvider[parentEntry].Count -= entryTag.Value.Count;
            }
        }

        return (entryTagsProvider, entryTagsInternal);
    }

    private static Dictionary<string, FileEntry<TEntry>> MakeTree<TEntry>(Dictionary<FileEntry<TEntry>, Tag> entryTags)
    {
        var tree = new Dictionary<string, FileEntry<TEntry>>();
        var parentMap = entryTags.Keys
            .Where(e => e.FileEntryType == FileEntryType.Folder)
            .ToDictionary(e => e.Id, e => e.ParentId);

        foreach (var (entry, _) in entryTags)
        {
            var key = entry.Id.ToString()!;
            var parentId = entry.ParentId;

            while (parentId != null && parentMap.TryGetValue(parentId, out var grandParentId))
            {
                key = $"{parentId}/{key}";
                parentId = grandParentId;
            }

            tree[key] = entry;
        }

        return tree;
    }

    private async Task<Dictionary<FileEntry<T>, Tag>> GetEntryTagsAsync<T>(List<Tag> tags)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();
        var entryTags = new Dictionary<FileEntry<T>, Tag>();

        var filesTags = tags.Where(t => t.EntryType == FileEntryType.File).ToDictionary(t => (T)Convert.ChangeType(t.EntryId, typeof(T)));
        var foldersTags = tags.Where(t => t.EntryType == FileEntryType.Folder).ToDictionary(t => (T)Convert.ChangeType(t.EntryId, typeof(T)));

        var files = await fileDao.GetFilesAsync(filesTags.Keys).ToListAsync();
        var folders = await folderDao.GetFoldersAsync(foldersTags.Keys).ToListAsync();

        await entryStatusManager.SetFormInfoAsync(files);

        foreach (var file in files)
        {
            if (filesTags.TryGetValue(file.Id, out var tag))
            {
                entryTags[file] = tag;
            }
        }

        foreach (var folder in folders)
        {
            if (foldersTags.TryGetValue(folder.Id, out var tag))
            {
                entryTags[folder] = tag;
            }
        }

        return entryTags;
    }

    public async Task SetTagsNewAsync<T>(Folder<T> parent, IEnumerable<FileEntry> entries)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();

        // Forms and private rooms are virtual sections: their rooms physically live under VirtualRooms,
        // so their new-item tags must be read from the VirtualRooms root. Only the id and the type of that root are
        // used here, so it comes from the folders the scope has read: a start page lists the rooms root as well.
        var tagsSourceFolder = parent.FolderType is FolderType.Forms or FolderType.PrivateRooms
            ? await daoFactory.GetCacheFolderDao<T>().GetFolderAsync(IdConverter.Convert<T>(await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)))
            : parent;

        var account = authContext.CurrentAccount.ID;
        var totalTags = await GetListingNewTagsAsync(tagsSourceFolder, account);

        if (totalTags.Count <= 0)
        {
            // only a stored folder: the query of its "new" marks reads the mark of the folder itself too
            if (parent is Folder<int> && ReferenceEquals(tagsSourceFolder, parent))
            {
                _listedWithoutNew = new ListedWithoutNew(parent, account);
            }

            return;
        }

        totalTags = totalTags.Distinct().ToList();

        var shareFolder = await globalFolder.GetFolderShareAsync<T>(daoFactory);
        var parentFolderTag = Equals(shareFolder, parent.Id)
                                    ? await tagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, await folderDao.GetFolderAsync(shareFolder)).FirstOrDefaultAsync()
                                    : totalTags.Find(tag => tag.EntryType == FileEntryType.Folder && Equals(tag.EntryId, parent.Id));

        totalTags = totalTags.Where(e => !Equals(e, parentFolderTag)).ToList();

        foreach (var e in entries)
        {
            switch (e)
            {
                case FileEntry<int> entry:
                    SetTagNewForEntry(entry);
                    break;
                case FileEntry<string> thirdPartyEntry:
                    SetTagNewForEntry(thirdPartyEntry);
                    break;
            }
        }

        if (parent.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiHub or FolderType.Forms or FolderType.PrivateRooms)
        {
            var disabledRooms = await roomsNotificationSettingsHelper.GetDisabledRoomsForCurrentUserAsync();
            totalTags = totalTags.Where(e => !disabledRooms.Contains(e.EntryId.ToString())).ToList();
        }

        // FillingFormsRoom rooms physically live under VirtualRooms but are shown in the separate Forms
        // section, so their new-item counts must be attributed to Forms and excluded from the Rooms badge.
        // Private rooms are split off the same way.
        if (parent.FolderType is FolderType.VirtualRooms or FolderType.Forms or FolderType.PrivateRooms)
        {
            var shared = FindSharedNewTags(tagsSourceFolder, account);
            var (formRoomIds, privateRoomIds) = shared != null ? await shared.RoomKinds.Value : await ReadRoomKindsAsync(totalTags);

            totalTags = parent.FolderType switch
            {
                FolderType.Forms => totalTags.Where(t => t.EntryType == FileEntryType.Folder && formRoomIds.Contains(t.EntryId.ToString())).ToList(),
                FolderType.PrivateRooms => totalTags.Where(t => t.EntryType == FileEntryType.Folder && privateRoomIds.Contains(t.EntryId.ToString())).ToList(),
                _ => totalTags.Where(t => !(t.EntryType == FileEntryType.Folder && (formRoomIds.Contains(t.EntryId.ToString()) || privateRoomIds.Contains(t.EntryId.ToString())))).ToList()
            };
        }

        var countSubNew = 0;
        totalTags.ForEach(tag =>
        {
            countSubNew += tag.Count;
        });

        if (parentFolderTag == null)
        {
            parentFolderTag = Tag.New(authContext.CurrentAccount.ID, parent, 0);
            parentFolderTag.Id = -1;
        }
        else
        {
            ((IFolder)parent).NewForMe = parentFolderTag.Count;
        }

        // The anchor folders of Forms and private rooms hold no physical children, so their own new-tag is never returned by
        // the VirtualRooms-scoped query above. Surface the computed count directly so the section badge is shown.
        if (parent.FolderType is FolderType.Forms or FolderType.PrivateRooms)
        {
            ((IFolder)parent).NewForMe = countSubNew;
        }

        if (parent.FolderType != FolderType.VirtualRooms &&
            parent.RootFolderType == FolderType.VirtualRooms &&
            parent.FolderType != FolderType.AiAgents &&
            parent.RootFolderType != FolderType.AiAgents &&
            parent.ProviderEntry)
        {
            countSubNew = parentFolderTag.Count;
        }

        if (parent.FolderType is not (FolderType.Forms or FolderType.PrivateRooms) && parentFolderTag.Count != countSubNew)
        {
            if (parent.FolderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiHub)
            {
                // The stored count may still hold the rooms of Forms and private rooms, which this section does not show.
                ((IFolder)parent).NewForMe = countSubNew;
                parentFolderTag.Count = countSubNew;
                if (parentFolderTag.Id == -1)
                {
                    await tagDao.SaveTagsAsync(parentFolderTag);
                }
                else
                {
                    await tagDao.UpdateNewTags(parentFolderTag);
                }

                await RemoveFromCacheAsync(parent.Id);
            }
            else if (countSubNew > 0)
            {
                var diff = parentFolderTag.Count - countSubNew;

                parentFolderTag.Count -= diff;
                if (parentFolderTag.Id == -1)
                {
                    await tagDao.SaveTagsAsync(parentFolderTag);
                }
                else
                {
                    await tagDao.UpdateNewTags(parentFolderTag);
                }

                var cacheFolderId = parent.Id;
                var parentsList = await daoFactory.GetFolderDao<T>().GetParentFoldersAsync(parent.Id).Reverse().ToListAsync();
                parentsList.Remove(parent);

                if (parentsList.Count > 0)
                {
                    var rootFolder = parentsList.Last();
                    T rootFolderId = default;
                    cacheFolderId = rootFolder.Id;

                    if (rootFolder.RootFolderType == FolderType.BUNCH)
                    {
                        cacheFolderId = rootFolderId = await globalFolder.GetFolderProjectsAsync<T>(daoFactory);
                    }
                    else if (rootFolder.RootFolderType == FolderType.USER && !Equals(rootFolder.RootId, await globalFolder.GetFolderMyAsync(daoFactory)))
                    {
                        cacheFolderId = rootFolderId = shareFolder;
                    }
                    else if (rootFolder.RootFolderType == FolderType.VirtualRooms)
                    {
                        rootFolderId = IdConverter.Convert<T>(await globalFolder.GetFolderVirtualRoomsAsync(daoFactory));
                    }
                    else if (rootFolder.RootFolderType == FolderType.AiAgents)
                    {
                        rootFolderId = IdConverter.Convert<T>(await globalFolder.GetFolderAiAgentsAsync(daoFactory));
                    }
                    else if (rootFolder.RootFolderType == FolderType.AiHub)
                    {
                        rootFolderId = IdConverter.Convert<T>(await globalFolder.GetFolderAiHubAsync(daoFactory));
                    }

                    if (!Equals(rootFolderId, default(T)))
                    {
                        parentsList.Add(await daoFactory.GetFolderDao<T>().GetFolderAsync(rootFolderId));
                    }

                    foreach (var folderFromList in parentsList)
                    {
                        var parentTreeTag = await tagDao.GetNewTagsAsync(authContext.CurrentAccount.ID, folderFromList).FirstOrDefaultAsync();

                        if (parentTreeTag == null)
                        {
                            if (await fileSecurity.CanReadAsync(folderFromList))
                            {
                                await tagDao.SaveTagsAsync(Tag.New(authContext.CurrentAccount.ID, folderFromList, -diff));
                            }
                        }
                        else
                        {
                            parentTreeTag.Count -= diff;
                            await tagDao.UpdateNewTags(parentTreeTag);
                        }
                    }
                }

                await RemoveFromCacheAsync(cacheFolderId);
            }
            else
            {
                await RemoveMarkAsNewAsync(parent);
            }
        }

        return;

        void SetTagNewForEntry<TEntry>(FileEntry<TEntry> entry)
        {
            var curTag = totalTags.Find(tag => tag.EntryType == entry.FileEntryType && tag.EntryId.Equals(entry.Id));

            if (curTag == null)
            {
                return;
            }

            if (entry.FileEntryType == FileEntryType.Folder)
            {
                ((IFolder)entry).NewForMe = curTag.Count;
            }
            else
            {
                entry.IsNew = true;
            }
        }
    }

    public async Task MarkAsRecentByLink<T>(FileEntry<T> entry, Guid linkId)
    {
        var tagDao = daoFactory.GetTagDao<T>();
        var userId = authContext.CurrentAccount.ID;
        var linkIdString = linkId.ToString();

        var tags = await tagDao.GetTagsAsync(userId, [TagType.RecentByLink, TagType.Recent], [entry])
            .ToDictionaryAsync(k => k.Name);

        if (tags.Count > 0)
        {
            var toRemove = tags.Values.Where(t => t.Name != linkIdString);

            await tagDao.RemoveTagsAsync(entry, toRemove.Select(r=> r.Id).ToList());
        }

        var tag = Tag.RecentByLink(userId, linkId, entry);
        await tagDao.SaveTagsAsync(tag, userId);
    }

    private async Task InsertToCache(object folderId, int count)
    {
        var key = string.Format(CacheKeyFormat, authContext.CurrentAccount.ID, folderId);
        await fileMarkerCache.Insert(key, count.ToString());
    }

    private async Task<int> GetCountFromCacheAsync(object folderId)
    {
        var key = string.Format(CacheKeyFormat, authContext.CurrentAccount.ID, folderId);
        var count = await fileMarkerCache.GetAsync<string>(key);

        return count == null ? -1 : int.Parse(count);
    }

    private async Task RemoveFromCacheAsync<T>(T folderId)
    {
        await RemoveFromCacheAsync(folderId, authContext.CurrentAccount.ID);
    }

    private async Task RemoveFromCacheAsync<T>(T folderId, Guid userId)
    {
        if (Equals(folderId, null))
        {
            return;
        }

        var key = string.Format(CacheKeyFormat, userId, folderId);
        await fileMarkerCache.RemoveAsync(key);
    }

    private static async Task SendChangeNoticeAsync(IReadOnlyCollection<Tag> tags, SocketManager socketManager)
    {
        const int chunkSize = 1000;

        foreach (var chunk in tags.Where(t => t.EntryType == FileEntryType.File).Chunk(chunkSize))
        {
            await socketManager.ExecMarkAsNewFilesAsync(chunk);
        }

        foreach (var chunk in tags.Where(t => t.EntryType == FileEntryType.Folder).Chunk(chunkSize))
        {
            await socketManager.ExecMarkAsNewFoldersAsync(chunk);
        }
    }

    /// <summary>The section whose new-items badge counts the room, split as in <see cref="SetTagsNewAsync{T}"/>.</summary>
    private static FolderType RoomSection<T>(Folder<T> room)
    {
        if (room.FolderType == FolderType.FillingFormsRoom)
        {
            return FolderType.Forms;
        }

        return room.SettingsPrivate ? FolderType.PrivateRooms : FolderType.VirtualRooms;
    }

    /// <summary>The ids of the rooms among the folder tags that the Forms and the Private rooms badges count.</summary>
    private async Task<(HashSet<string> FormRoomIds, HashSet<string> PrivateRoomIds)> SplitSectionRoomsAsync(IEnumerable<Tag> tags)
    {
        var formRoomIds = new HashSet<string>();
        var privateRoomIds = new HashSet<string>();

        var roomIds = tags
            .Where(t => t.EntryType == FileEntryType.Folder && int.TryParse(t.EntryId?.ToString(), out _))
            .Select(t => int.Parse(t.EntryId.ToString()))
            .Distinct()
            .ToList();

        if (roomIds.Count == 0)
        {
            return (formRoomIds, privateRoomIds);
        }

        await foreach (var room in daoFactory.GetFolderDao<int>().GetFoldersAsync(roomIds))
        {
            switch (RoomSection(room))
            {
                case FolderType.Forms:
                    formRoomIds.Add(room.Id.ToString());
                    break;
                case FolderType.PrivateRooms:
                    privateRoomIds.Add(room.Id.ToString());
                    break;
            }
        }

        return (formRoomIds, privateRoomIds);
    }

    /// <summary>
    /// Forms and Private rooms have no tag of their own, and the VirtualRooms tag whose event used to refresh their
    /// badge can be gone while a room still has marks: clearing marks there sends the section root's event itself.
    /// </summary>
    private async Task SendSectionNoticeAsync<T>(Folder<T> room, Guid userId, SocketManager socketManager)
    {
        if (room == null)
        {
            return;
        }

        var section = RoomSection(room);
        if (section == FolderType.VirtualRooms)
        {
            return;
        }

        try
        {
            var sectionId = section == FolderType.Forms
                ? await globalFolder.GetFolderFormsAsync(daoFactory)
                : await globalFolder.GetFolderPrivateRoomsAsync(daoFactory);

            if (sectionId == 0)
            {
                return;
            }

            var count = await GetSectionNewCountAsync(userId, section);
            var tag = new Tag("new", TagType.New, userId, count) { EntryId = sectionId, EntryType = FileEntryType.Folder };

            await socketManager.ExecMarkAsNewFoldersAsync([tag]);
        }
        catch (Exception e)
        {
            logger.WarningSectionNotice(section, userId, e);
        }
    }

    /// <summary>The Forms or Private rooms badge of the user, counted as <see cref="SetTagsNewAsync{T}"/> counts it.</summary>
    private async Task<int> GetSectionNewCountAsync(Guid userId, FolderType section)
    {
        var virtualRooms = await daoFactory.GetFolderDao<int>().GetFolderAsync(await globalFolder.GetFolderVirtualRoomsAsync(daoFactory));
        if (virtualRooms == null)
        {
            return 0;
        }

        var disabledRooms = (await roomsNotificationSettingsHelper.GetDisabledRoomsAsync(userId)).ToHashSet();
        var tags = (await daoFactory.GetTagDao<int>().GetNewTagsAsync(userId, virtualRooms, false).ToListAsync())
            .Distinct()
            .Where(t => !disabledRooms.Contains(t.EntryId.ToString()))
            .ToList();

        var (formRoomIds, privateRoomIds) = await SplitSectionRoomsAsync(tags);
        var sectionRoomIds = section == FolderType.Forms ? formRoomIds : privateRoomIds;

        return tags
            .Where(t => t.EntryType == FileEntryType.Folder && sectionRoomIds.Contains(t.EntryId.ToString()))
            .Sum(t => t.Count);
    }

    private record Data
    {
        public List<FileEntry> Entries { get; init; } = [];
        public string RootId { get; set; }
    }
}

public static class FileMarkerQueueExtension
{
    /// <summary>
    /// How many "new" marks each of the two queues, of internal and of third-party entries, works on at once in one
    /// process, unless the configuration sets another number (<c>core:queue:AsyncTaskData`1:maxThreadsCount</c>). The
    /// marks of all portals go through these queues, and the writes of one portal still take turns, under its lock in
    /// <see cref="FileMarker"/>.
    /// </summary>
    public const int MaxThreadsCount = 5;

    /// <summary>
    /// The queues of the "new" marks, the same in every service that has them: in a process that hosts several
    /// services the last registration of a queue sets its options.
    /// </summary>
    public static void RegisterFileMarkerQueues(this IServiceCollection services)
    {
        services.RegisterQueue<AsyncTaskData<int>>(MaxThreadsCount);
        services.RegisterQueue<AsyncTaskData<string>>(MaxThreadsCount);
    }
}

[Transient(GenericArguments = [typeof(int)])]
[Transient(GenericArguments = [typeof(string)])]
public class AsyncTaskData<T> : DistributedTask
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<AsyncTaskData<T>> _logger;

    public AsyncTaskData()
    {

    }

    public AsyncTaskData(IServiceScopeFactory serviceScopeFactory, ILogger<AsyncTaskData<T>> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    public int TenantId { get; set; }
    public T FileEntryId { get; set; }

    /// <summary>
    /// The files of a task that marks several of them (<see cref="FileMarker.MarkFilesAsNewAsync"/>); empty in the task
    /// of one entry, which names it in <see cref="FileEntryId"/>.
    /// </summary>
    public List<T> FileEntryIds { get; set; }
    public FileEntryType FileEntryType { get; set; }
    public List<Guid> UserIDs { get; set; }
    public Guid CurrentAccountId { get; set; }

    // nothing asks for the state of a mark, and one is queued for every new entry
    protected override bool KeepsRecord => false;

    protected override async Task DoJob()
    {
        try
        {
            await using var scope = _serviceScopeFactory.CreateAsyncScope();
            var fileMarker = scope.ServiceProvider.GetService<FileMarker>();
            var socketManager = scope.ServiceProvider.GetService<SocketManager>();
            await fileMarker.ExecMarkFileAsNewAsync(this, socketManager, CancellationToken);
        }
        catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
        {
            // the task was cancelled: the files left get no mark, and that is no error; a task of several files has
            // logged how many they are
        }
        catch (Exception e)
        {
            _logger.ErrorExecMarkFileAsNew(e);
        }
    }
}
