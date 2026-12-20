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

using Microsoft.AspNetCore.Http.Extensions;

namespace ASC.Web.Files.Utils;

[Singleton]
public class FileConverterQueue(IFusionCache hybridCache, IDistributedLockProvider distributedLockProvider, ILogger<FileConverterQueue> logger)
{
    private const string Cache_key_prefix = "asc_file_converter_queue_";

    public async Task AddAsync<T>(
        File<T> file,
                        string password,
        string outputType,
                        int tenantId,
                        IAccount account,
                        bool deleteAfter,
                        string url,
                        string serverRootPath,
                        bool updateIfExist,
                        IDictionary<string, string> headers)
    {
        var cacheKey = GetCacheKey<T>();

        await using (await distributedLockProvider.TryAcquireLockAsync(GetLockKey(cacheKey)))
        {
            var tasks = await LoadForUpdateAsync(cacheKey);
            var task = FindLast(tasks, file);

            if (task != null)
            {
                if (task.Progress != 100)
                {
                    return;
                }

                tasks.RemoveAll(x => IsSameEntry(x, task));
            }

            var queueResult = new FileConverterOperationResult
            {
                Source = JsonSerializer.Serialize(new { id = file.Id, version = file.Version, updateIfExist }),
                OperationType = FileOperationType.Convert,
                Error = string.Empty,
                Progress = 0,
                Result = string.Empty,
                Processed = "",
                Id = string.Empty,
                TenantId = tenantId,
                Account = account.ID,
                Delete = deleteAfter,
                StartDateTime = DateTime.UtcNow,
                Url = url,
                Password = password,
                ServerRootPath = serverRootPath,
                Headers = headers,
                OutputType = outputType
            };

            tasks.Add(queueResult);

            await SaveToCacheAsync(tasks, cacheKey);
        }
    }

    private async Task DequeueAsync(FileConverterOperationResult val, string cacheKey)
    {
        await using (await TakeLockOrNoneAsync(cacheKey))
        {
            var tasks = await LoadForUpdateAsync(cacheKey);

            if (tasks.RemoveAll(x => IsSameEntry(x, val)) > 0)
            {
                await SaveToCacheAsync(tasks, cacheKey);
            }
        }
    }

    private async Task<FileConverterOperationResult> PeekTask<T>(File<T> file, string cacheKey)
    {
        return FindLast(await LoadFromCacheAsync(cacheKey), file);
    }

    private static FileConverterOperationResult FindLast<T>(List<FileConverterOperationResult> tasks, File<T> file)
    {
        return tasks.LastOrDefault(x =>
                {
                    var fileId = JsonDocument.Parse(x.Source).RootElement.GetProperty("id").Deserialize<T>();
                    return string.Compare(file.Id?.ToString(), fileId.ToString(), StringComparison.OrdinalIgnoreCase) == 0;
                });
    }

    internal async Task<bool> IsConverting<T>(File<T> file, string cacheKey)
    {
        var result = await PeekTask(file, cacheKey);

        return result != null && result.Progress != 100 && string.IsNullOrEmpty(result.Error);
    }


    public async Task<IEnumerable<FileConverterOperationResult>> GetAllTaskAsync<T>()
    {
        var cacheKey = GetCacheKey<T>();
        var queueTasks = await LoadFromCacheAsync(cacheKey);

        queueTasks = await DeleteOrphanCacheItemAsync(queueTasks, cacheKey);

        return queueTasks;
    }

    /// <summary>
    /// Saves what a pass of the converter did. The pass takes seconds, and requests keep changing the list meanwhile,
    /// so the pass does not save its own copy: under the lock of the queue, the list as it is stored now takes the
    /// entries of the pass (see <see cref="Merge"/>). A pass has already stored its converted files when it gets
    /// here, and a pass whose state is not saved is run again and stores them a second time: when the lock cannot be
    /// taken, the state is saved without it, as it was before the lock existed.
    /// </summary>
    /// <param name="loaded">The entries the pass started with.</param>
    /// <param name="kept">Those of them the pass keeps, in the state it left them in.</param>
    public async Task SaveChangesAsync<T>(IReadOnlyCollection<FileConverterOperationResult> loaded, IReadOnlyCollection<FileConverterOperationResult> kept)
    {
        var cacheKey = GetCacheKey<T>();

        await using (await TakeLockOrNoneAsync(cacheKey))
        {
            await SaveToCacheAsync(Merge(await LoadForUpdateAsync(cacheKey), loaded, kept), cacheKey);
        }
    }

    // 1 from a lock that was not given until the next one that is; the queues of both id types share it
    private int _lockRefused;

    /// <summary>
    /// The lock of the queue, or none when it is not given or cannot be asked for (Redis does not answer): the pass of the converter, the read of a finished
    /// status and the removal of finished entries nobody read then write the queue without it rather than fail, as they
    /// did before the queue had a lock. The refusal is logged as a warning when it starts and at debug level after
    /// that, until a lock is given again: the converter passes once a second, and more often while it converts.
    /// </summary>
    private async Task<IDistributedLockHandle> TakeLockOrNoneAsync(string cacheKey)
    {
        try
        {
            var handle = await distributedLockProvider.TryAcquireLockAsync(GetLockKey(cacheKey));
            Volatile.Write(ref _lockRefused, 0);

            return handle;
        }
        catch (Exception e)
        {
            if (Interlocked.Exchange(ref _lockRefused, 1) == 0)
            {
                logger.WarningConverterQueueSavedWithoutLock(cacheKey, e);
            }
            else
            {
                logger.DebugConverterQueueStillWithoutLock(cacheKey);
            }

            return null;
        }
    }

    /// <summary>
    /// The stored list after a pass: an entry the pass started with is in the state the pass left it in, or gone when
    /// the pass dropped it; an entry added during the pass stays as it is; an entry the pass started with that is no
    /// longer stored (its result was handed out, or a new request for the file replaced it) is not brought back.
    /// </summary>
    internal static List<FileConverterOperationResult> Merge(
        IEnumerable<FileConverterOperationResult> stored,
        IReadOnlyCollection<FileConverterOperationResult> loaded,
        IReadOnlyCollection<FileConverterOperationResult> kept)
    {
        List<FileConverterOperationResult> result = [];

        foreach (var entry in stored)
        {
            if (!loaded.Any(x => IsSameEntry(x, entry)))
            {
                result.Add(entry);

                continue;
            }

            var left = kept.FirstOrDefault(x => IsSameEntry(x, entry));

            if (left != null)
            {
                result.Add(left);
            }
        }

        return result;
    }

    /// <summary>
    /// One request for a conversion: the same file and version of the same portal, asked at the same moment. A later
    /// request for the same file is another entry.
    /// </summary>
    internal static bool IsSameEntry(FileConverterOperationResult x, FileConverterOperationResult y)
    {
        return x.TenantId == y.TenantId && x.StartDateTime == y.StartDateTime && string.Equals(x.Source, y.Source, StringComparison.Ordinal);
    }


    public async Task<FileConverterOperationResult> GetStatusAsync<T>(KeyValuePair<File<T>, bool> pair, FileSecurity fileSecurity)
    {
        var cacheKey = GetCacheKey<T>();
        var file = pair.Key;
        var operation = await PeekTask(file, cacheKey);

        if (operation != null && (pair.Value || await fileSecurity.CanReadAsync(file)))
        {
            if (operation.Progress == 100)
            {
                await DequeueAsync(operation, cacheKey);
            }

            return operation;
        }

        return null;
    }


    public async Task<string> FileJsonSerializerAsync<T>(EntryStatusManager entryManager, File<T> file, string folderTitle)
    {
        if (file == null)
        {
            return string.Empty;
        }

        await entryManager.SetFileStatusAsync(file);

        var options = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            IgnoreReadOnlyProperties = true,
            WriteIndented = false
        };

        return JsonSerializer.Serialize(
            new FileJsonSerializerData<T>
            {
                Id = file.Id,
                Title = file.Title,
                Version = file.Version,
                FolderID = file.ParentId,
                FolderTitle = folderTitle ?? "",
                FileJson = JsonSerializer.Serialize(file, options)
            }, options);
    }

    private bool IsOrphanCacheItem(FileConverterOperationResult x)
    {
        return !string.IsNullOrEmpty(x.Processed)
                           && (x.Progress == 100 && DateTime.UtcNow - x.StopDateTime > TimeSpan.FromMinutes(1) ||
                               DateTime.UtcNow - x.StopDateTime > TimeSpan.FromMinutes(10));
    }

    private async Task<List<FileConverterOperationResult>> DeleteOrphanCacheItemAsync(List<FileConverterOperationResult> queueTasks, string cacheKey)
    {
        if (!queueTasks.Exists(IsOrphanCacheItem))
        {
            return queueTasks;
        }

        await using (await TakeLockOrNoneAsync(cacheKey))
        {
            var tasks = await LoadForUpdateAsync(cacheKey);

            if (tasks.RemoveAll(IsOrphanCacheItem) > 0)
            {
                await SaveToCacheAsync(tasks, cacheKey);
            }

            return tasks;
        }
    }

    private async Task SaveToCacheAsync(List<FileConverterOperationResult> queueTasks, string cacheKey)
    {
        // An empty queue is stored as an empty list, not removed: LoadForUpdateAsync takes "no entry on the distributed
        // level" for "no answer" and falls back on the copy in the memory of the process, which on a process that lags
        // still holds the entries another process has finished.
        await hybridCache.SetAsync(cacheKey, queueTasks, TimeSpan.FromMinutes(15));
    }

    internal static string GetCacheKey<T>()
    {
        return $"{Cache_key_prefix}_{typeof(T).Name}".ToLowerInvariant();
    }

    private async Task<List<FileConverterOperationResult>> LoadFromCacheAsync(string cacheKey)
    {
        return await hybridCache.GetOrDefaultAsync<List<FileConverterOperationResult>>(cacheKey) ?? [];
    }

    /// <summary>
    /// A copy of the list for a caller that holds the lock of the queue and is about to save a changed list: read from
    /// the distributed level when the cache has one, since the copy in the memory of this process lags behind a list
    /// another process has just saved until its notification arrives. When that level gives no answer (no entry
    /// there, or it could not be read) the copy in memory stands in, as it did before this read existed.
    /// </summary>
    private async Task<List<FileConverterOperationResult>> LoadForUpdateAsync(string cacheKey)
    {
        if (!hybridCache.HasDistributedCache)
        {
            return [.. await LoadFromCacheAsync(cacheKey)];
        }

        return [.. await hybridCache.GetOrDefaultAsync<List<FileConverterOperationResult>>(cacheKey, setupAction: ReadDistributedLevel) ?? await LoadFromCacheAsync(cacheKey)];
    }

    private static void ReadDistributedLevel(FusionCacheEntryOptions options)
    {
        options.SetSkipMemoryCacheRead(true);
    }

    private static string GetLockKey(string cacheKey)
    {
        return $"lock_{cacheKey}";
    }
}

public class FileJsonSerializerData<T>
{
    public T Id { get; set; }
    public string Title { get; set; }
    public int Version { get; set; }
    public T FolderID { get; set; }
    public string FolderTitle { get; set; }
    public string FileJson { get; set; }
}

[Scope]
public class FileConverter(
    FileUtility fileUtility,
    FilesLinkUtility filesLinkUtility,
    IDaoFactory daoFactory,
    PathProvider pathProvider,
    FileSecurity fileSecurity,
    FileMarker fileMarker,
    TenantManager tenantManager,
    AuthContext authContext,
    LockerManager lockerManager,
    FilesSettingsHelper filesSettingsHelper,
    GlobalFolderHelper globalFolderHelper,
    FilesMessageService filesMessageService,
    DocumentServiceHelper documentServiceHelper,
    DocumentServiceConnector documentServiceConnector,
    FileTrackerHelper fileTracker,
    BaseCommonLinkUtility baseCommonLinkUtility,
    EntryStatusManager entryStatusManager,
    IServiceProvider serviceProvider,
    IHttpClientFactory clientFactory,
    SocketManager socketManager,
    FileConverterQueue fileConverterQueue,
    TempStream tempStream,
    IHttpContextAccessor httpContextAccessor,
    WebhookManager webhookManager,
    NotifyClient notifyClient,
    ILogger<FileConverter> logger)
{
    public bool EnableAsUploaded => fileUtility.ExtsMustConvert.Count > 0 && !string.IsNullOrEmpty(filesLinkUtility.DocServiceConverterUrl);

    public bool MustConvert<T>(File<T> file)
    {
        if (file == null)
        {
            return false;
        }

        var ext = FileUtility.GetFileExtension(file.Title);

        return fileUtility.ExtsMustConvert.Contains(ext);
    }

    private Dictionary<string, string> GetHttpHeaders()
    {
        var request = httpContextAccessor?.HttpContext?.Request;

        return MessageSettings.GetHttpHeaders(request)?
            .ToDictionary(x => x.Key, x => x.Value.ToString());
    }

    public async Task<bool> EnableConvertAsync<T>(File<T> file, string toExtension, bool watermarkEnabled)
    {
        if (file == null || string.IsNullOrEmpty(toExtension))
        {
            return false;
        }

        if (file.Encrypted)
        {
            return false;
        }

        // the lists below hold extensions with the dot, while the API takes `outputType` without one ("pdf"): such a
        // value never matched, and the conversion silently fell back to the internal format
        toExtension = "." + toExtension.Trim('.').ToLowerInvariant();

        var fileExtension = file.ConvertedExtension;
        if (fileExtension.Trim('.').Equals(toExtension.Trim('.'), StringComparison.OrdinalIgnoreCase))
        {
            return watermarkEnabled && FileUtility.WatermarkedDocumentExt.Equals(fileExtension, StringComparison.OrdinalIgnoreCase);
        }

        fileExtension = FileUtility.GetFileExtension(file.Title);
        if (fileUtility.InternalExtension.ContainsValue(toExtension))
        {
            return true;
        }

        var extsConvertibleAsync = await fileUtility.GetExtsConvertibleAsync();
        return extsConvertibleAsync.ContainsKey(fileExtension) && extsConvertibleAsync[fileExtension].Contains(toExtension);
    }

    public Task<Stream> ExecAsync<T>(File<T> file)
    {
        return ExecAsync(file, fileUtility.GetInternalExtension(file.Title));
    }

    public async Task<Stream> ExecAsync<T>(File<T> file, string toExtension, string password = null, bool toForm = false, ThumbnailData thumbnail = null, SpreadsheetLayout spreadsheetLayout = null)
    {
        Options options = null;
        if (file.RootFolderType is FolderType.VirtualRooms or FolderType.AiHub or FolderType.Archive)
        {
            var folderDao = daoFactory.GetFolderDao<T>();
            var room = await DocSpaceHelper.GetParentRoom(file, folderDao);
            options = documentServiceHelper.GetOptions(room);
        }

        if (!await EnableConvertAsync(file, toExtension, options?.WatermarkOnDraw != null))
        {
            var fileDao = daoFactory.GetFileDao<T>();
            return await fileDao.GetFileStreamAsync(file);
        }

        var fileUri = pathProvider.GetFileStreamUrl(file);
        fileUri = documentServiceConnector.ReplaceCommunityAddress(fileUri);

        var docKey = await documentServiceHelper.GetDocKeyAsync(file, options?.GetMD5Hash());

        var uriTuple = await documentServiceConnector.GetConvertedUriAsync(fileUri, file.ConvertedExtension, toExtension, docKey, password, CultureInfo.CurrentUICulture.Name, thumbnail, spreadsheetLayout, options, false, toForm);
        var convertUri = uriTuple.ConvertedDocumentUri;
        using var request = new HttpRequestMessage();
        request.RequestUri = new Uri(convertUri);

        var httpClient = clientFactory.CreateClient(nameof(DocumentService));

        var response = await SendToDocServiceAsync(httpClient, request);

        return await ResponseStream.FromUpstreamMessageAsync(response, DocServiceReadFailed);
    }

    public async Task<FileOperationResult> ExecSynchronouslyAsync<T>(File<T> file, bool updateIfExist, string outputType)
    {
        if (!await fileSecurity.CanReadAsync(file))
        {
            if (file == null)
            {
                throw new ArgumentNullException(nameof(file), FilesCommonResource.ErrorMessage_FileNotFound);
            }
        }

        var fileUri = pathProvider.GetFileStreamUrl(file);
        var fileExtension = file.ConvertedExtension;
        var toExtension = fileUtility.GetInternalConvertExtension(file.Title);
        if (!string.IsNullOrEmpty(outputType) && await EnableConvertAsync(file, outputType, false))
        {
            toExtension = outputType;
        }

        var docKey = await documentServiceHelper.GetDocKeyAsync(file);

        fileUri = documentServiceConnector.ReplaceCommunityAddress(fileUri);

        var (_, convertUri, convertType) = await documentServiceConnector.GetConvertedUriAsync(fileUri, fileExtension, toExtension, docKey, null, CultureInfo.CurrentUICulture.Name, null, null, null, false, false);

        var operationResult = new FileConverterOperationResult
        {
            Source = JsonSerializer.Serialize(new { id = file.Id, version = file.Version, updateIfExist }),
            OperationType = FileOperationType.Convert,
            Error = string.Empty,
            Progress = 0,
            Result = string.Empty,
            Processed = "",
            Id = string.Empty,
            TenantId = tenantManager.GetCurrentTenantId(),
            Account = authContext.CurrentAccount.ID,
            Delete = false,
            StartDateTime = DateTime.UtcNow,
            Url = httpContextAccessor?.HttpContext?.Request.GetDisplayUrl(),
            Password = null,
            ServerRootPath = baseCommonLinkUtility.ServerRootPath,
            Headers = GetHttpHeaders()
        };

        var operationResultError = string.Empty;

        var newFile = await SaveConvertedFileAsync(file, convertUri, convertType, updateIfExist);
        if (newFile != null)
        {
            await socketManager.CreateFileAsync(file);
            var folderDao = daoFactory.GetFolderDao<T>();
            var folder = await folderDao.GetFolderAsync(newFile.ParentId);
            var folderTitle = await fileSecurity.CanReadAsync(folder) ? folder.Title : null;
            operationResult.Result = await fileConverterQueue.FileJsonSerializerAsync(entryStatusManager, newFile, folderTitle);
        }

        operationResult.Progress = 100;
        operationResult.StopDateTime = DateTime.UtcNow;
        operationResult.Processed = "1";

        if (!string.IsNullOrEmpty(operationResultError))
        {
            operationResult.Error = operationResultError;
        }

        return operationResult;
    }

    public async Task ExecAsynchronouslyAsync<T>(File<T> file, bool deleteAfter, bool updateIfExist, string password = null, string outputType = null)
    {
        if (!MustConvert(file))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_NotSupportedFormat);
        }
        if (!string.IsNullOrEmpty(file.ConvertedType) || fileUtility.InternalExtension.ContainsValue(FileUtility.GetFileExtension(file.Title)))
        {
            return;
        }

        await fileMarker.RemoveMarkAsNewAsync(file);

        await fileConverterQueue.AddAsync(
            file,
            password,
            outputType,
            tenantManager.GetCurrentTenant().Id,
            authContext.CurrentAccount,
            deleteAfter,
            httpContextAccessor?.HttpContext?.Request.GetDisplayUrl(),
            baseCommonLinkUtility.ServerRootPath,
            updateIfExist,
            GetHttpHeaders());
    }

    public async Task<bool> IsConverting<T>(File<T> file)
    {
        if (!MustConvert(file) || !string.IsNullOrEmpty(file.ConvertedType))
        {
            return false;
        }

        return await fileConverterQueue.IsConverting(file, FileConverterQueue.GetCacheKey<T>());
    }

    public async IAsyncEnumerable<FileOperationResult> GetStatusAsync<T>(IEnumerable<KeyValuePair<File<T>, bool>> filesPair)
    {
        foreach (var pair in filesPair)
        {
            var r = await fileConverterQueue.GetStatusAsync(pair, fileSecurity);

            if (r != null)
            {
                yield return r;
            }
        }
    }

    public async Task<File<T>> SaveConvertedFileAsync<T>(File<T> file, string convertedFileUrl, string convertedFileType, bool updateIfExist)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        var folderDao = daoFactory.GetFolderDao<T>();
        File<T> newFile = null;
        var markAsTemplate = false;
        var isNewFile = false;
        var newFileTitle = FileUtility.ReplaceFileExtension(file.Title, convertedFileType);

        if (!await filesSettingsHelper.GetStoreOriginalFiles() && await fileSecurity.CanEditAsync(file))
        {
            newFile = (File<T>)file.Clone();
            newFile.Version++;
            markAsTemplate = FileUtility.ExtsTemplate.Contains(FileUtility.GetFileExtension(file.Title), StringComparer.CurrentCultureIgnoreCase)
                          && fileUtility.ExtsWebTemplate.Contains(FileUtility.GetFileExtension(newFileTitle), StringComparer.CurrentCultureIgnoreCase);
        }
        else
        {
            var folderId = await globalFolderHelper.GetFolderMyAsync<T>();

            var parent = await folderDao.GetFolderAsync(file.ParentId);
            if (parent != null
                && await fileSecurity.CanCreateAsync(parent))
            {
                folderId = parent.Id;
            }

            if (Equals(folderId, 0))
            {
                throw new SecurityException(FilesCommonResource.ErrorMessage_FolderNotFound);
            }

            if (updateIfExist && (parent != null && !folderId.Equals(parent.Id) || !file.ProviderEntry))
            {
                newFile = await fileDao.GetFileAsync(folderId, newFileTitle);
                if (newFile != null && await fileSecurity.CanEditAsync(newFile) && !await lockerManager.FileLockedForMeAsync(newFile.Id) && !await fileTracker.IsEditingAsync(newFile.Id))
                {
                    newFile.Version++;
                    newFile.VersionGroup++;
                }
                else
                {
                    newFile = null;
                }
            }

            if (newFile == null)
            {
                newFile = serviceProvider.GetService<File<T>>();
                newFile.ParentId = folderId;
                isNewFile = true;
            }
        }

        newFile.Title = newFileTitle;
        newFile.ConvertedType = null;
        newFile.Comment = string.Format(FilesCommonResource.CommentConvert, file.Title);
        newFile.ThumbnailStatus = Thumbnail.Waiting;

        using var request = new HttpRequestMessage();
        request.RequestUri = new Uri(convertedFileUrl);

        var httpClient = clientFactory.CreateClient(nameof(DocumentService));

        using var response = await SendToDocServiceAsync(httpClient, request);
        await using var convertedFileStream = await ResponseStream.FromUpstreamMessageAsync(response, DocServiceReadFailed);
        newFile.ContentLength = convertedFileStream.Length;
        newFile = await fileDao.SaveFileAsync(newFile, convertedFileStream);

        await NotifyConvertedFileAsync(newFile, isNewFile);

        await filesMessageService.SendAsync(MessageAction.FileConverted, newFile, MessageInitiator.DocsService, newFile.Title);

        var linkDao = daoFactory.GetLinkDao<T>();
        await linkDao.DeleteAllLinkAsync(file.Id);

        await fileMarker.MarkAsNewAsync(newFile);

        var tagDao = daoFactory.GetTagDao<T>();
        var tags = await tagDao.GetTagsAsync(file.Id, FileEntryType.File, TagType.System).ToListAsync();
        if (tags.Count > 0)
        {
            tags.ForEach(r => r.EntryId = newFile.Id);
            await tagDao.SaveTagsAsync(tags);
        }

        if (markAsTemplate)
        {
            await tagDao.SaveTagsAsync(Tag.Template(authContext.CurrentAccount.ID, newFile));
        }

        return newFile;
    }

    private async Task<(File<T> NewFile, bool IsNewFile)> PrepareConvertedFileAsync<T>(Folder<T> folder, string convertedFileType, string title, bool updateIfExist)
    {
        var fileDao = daoFactory.GetFileDao<T>();
        File<T> newFile = null;
        var isNewFile = false;
        var newFileTitle = FileUtility.ReplaceFileExtension(title, convertedFileType);

        await CheckCanSaveIntoAsync(folder);

        if (updateIfExist)
        {
            newFile = await fileDao.GetFileAsync(folder.Id, newFileTitle);
            if (newFile != null && await fileSecurity.CanEditAsync(newFile) && !await lockerManager.FileLockedForMeAsync(newFile.Id) && !await fileTracker.IsEditingAsync(newFile.Id))
            {
                newFile.Version++;
                newFile.VersionGroup++;
            }
            else
            {
                newFile = null;
            }
        }

        if (newFile == null)
        {
            newFile = serviceProvider.GetService<File<T>>();
            newFile.ParentId = folder.Id;
            isNewFile = true;
        }

        newFile.Title = await fileDao.GetAvailableTitleAsync(newFileTitle, folder.Id);
        newFile.ConvertedType = null;
        newFile.ThumbnailStatus = Thumbnail.Waiting;

        return (newFile, isNewFile);
    }

    private async Task CheckCanSaveIntoAsync<T>(Folder<T> folder)
    {
        if (Equals(folder.Id, 0))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (DocSpaceHelper.IsRoomsSectionRoot(folder.FolderType) || !await fileSecurity.CanCreateAsync(folder))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_Create);
        }
    }

    // with the headers of the request the audit names its user; without them it records the document service
    public async Task<File<T>> SaveConvertedFileAsync<T>(Folder<T> folder, string convertedFileUrl, string convertedFileType, string title, bool updateIfExist,
        IDictionary<string, StringValues> headers = null, MessageAction action = MessageAction.FileConverted)
    {
        var (newFile, isNewFile) = await PrepareConvertedFileAsync(folder, convertedFileType, title, updateIfExist);

        using var request = new HttpRequestMessage();
        request.RequestUri = new Uri(convertedFileUrl);

        var httpClient = clientFactory.CreateClient(nameof(DocumentService));

        using var response = await SendToDocServiceAsync(httpClient, request);
        await using var convertedFileStream = await ResponseStream.FromUpstreamMessageAsync(response, DocServiceReadFailed);

        return await StoreConvertedFileAsync(newFile, isNewFile, convertedFileStream, headers, action);
    }

    /// <summary>
    /// Fetches the converted copy from the address the document service gave. A failed send, an answer with an error
    /// and a body that breaks off were plain exceptions, a 500; they are failures of the document service, a 502, as
    /// for the conversion itself. Only these steps are: the save of the copy, its audit and its marks keep their own
    /// statuses. No token is passed, so a cancelled send is the client's timeout. The message of the failure names the
    /// internal address of the document service: it stays inside.
    /// </summary>
    private static async Task<HttpResponseMessage> SendToDocServiceAsync(HttpClient httpClient, HttpRequestMessage request)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw DocServiceReadFailed(e);
        }

        if (!response.IsSuccessStatusCode)
        {
            var statusCode = response.StatusCode;
            response.Dispose();

            throw new CustomHttpException(HttpStatusCode.BadGateway, $"{FilesCommonResource.ErrorMessage_DocServiceException} {statusCode}");
        }

        return response;
    }

    private static CustomHttpException DocServiceReadFailed(Exception e)
    {
        return new CustomHttpException(HttpStatusCode.BadGateway, FilesCommonResource.ErrorMessage_DocServiceException, e);
    }

    /// <summary>
    /// Saves content the caller already holds, for a conversion whose answer is the document itself instead of an
    /// address to download it from.
    /// </summary>
    public async Task<File<T>> SaveConvertedFileAsync<T>(Folder<T> folder, Stream convertedFileStream, string convertedFileType, string title, bool updateIfExist,
        IDictionary<string, StringValues> headers = null)
    {
        var (newFile, isNewFile) = await PrepareConvertedFileAsync(folder, convertedFileType, title, updateIfExist);

        return await StoreConvertedFileAsync(newFile, isNewFile, convertedFileStream, headers);
    }

    private async Task<File<T>> StoreConvertedFileAsync<T>(File<T> newFile, bool isNewFile, Stream convertedFileStream, IDictionary<string, StringValues> headers,
        MessageAction action = MessageAction.FileConverted)
    {
        newFile.ContentLength = convertedFileStream.Length;
        newFile = await daoFactory.GetFileDao<T>().SaveFileAsync(newFile, convertedFileStream);

        await NotifyConvertedFileAsync(newFile, isNewFile);

        if (headers != null)
        {
            await filesMessageService.SendAsync(action, newFile, headers, newFile.Title);
        }
        else
        {
            await filesMessageService.SendAsync(action, newFile, MessageInitiator.DocsService, newFile.Title);
        }

        await fileMarker.MarkAsNewAsync(newFile);

        return newFile;
    }

    /// <summary>
    /// Tells the open clients about a converted file that is saved. Best effort: a failure of the socket service once
    /// the file is stored used to fail the conversion as well; it is logged instead.
    /// </summary>
    private async Task NotifyConvertedFileAsync<T>(File<T> newFile, bool isNewFile)
    {
        try
        {
            if (!isNewFile)
            {
                await socketManager.UpdateFileAsync(newFile);
            }
            else
            {
                await socketManager.CreateFileAsync(newFile);
            }
        }
        catch (Exception e)
        {
            logger.WarningConvertedFileNotice($"{newFile.Id}", e);
        }
    }

    /// <summary>
    /// Announces a file the docs API created, as a file created in the portal is announced: the webhook, and the
    /// notice to the room it was created in.
    /// </summary>
    public async Task AnnounceCreatedFileAsync<T>(File<T> file, Folder<T> folder)
    {
        await webhookManager.PublishAsync(WebhookTrigger.FileCreated, file);

        var room = await daoFactory.GetFolderDao<T>().GetParentFoldersAsync(folder.Id).FirstOrDefaultAsync(f => f.IsRoom);
        if (room == null || DocSpaceHelper.FormsFillingSystemFolders.Contains(folder.FolderType))
        {
            return;
        }

        var userIds = (await fileSecurity.WhoCanReadAsync(room, true)).ToList();
        if (room.CreateBy != authContext.CurrentAccount.ID)
        {
            userIds.Add(room.CreateBy);
        }

        await notifyClient.SendDocumentCreatedInRoom(room, userIds, file, authContext.CurrentAccount.ID);
    }

    /// <summary>
    /// Converts a file the portal holds by uploading its content to the document service, instead of publishing the
    /// source and handing over an address for it to fetch, and saves the result into <paramref name="folder"/>. The
    /// conversion parameters are the ones the document service defines, except for the format, the name and the
    /// caching key, which are read off the file.
    /// </summary>
    public async Task<File<T>> ConvertFromFileAsync<T>(File<T> file, Folder<T> folder, ConvertFromFileBody body, IDictionary<string, StringValues> headers)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(body);

        // before the source is read and the document service does any work
        await CheckCanSaveIntoAsync(folder);

        if (await DocSpaceHelper.IsConversionForbiddenAsync(folder, daoFactory.GetCacheFolderDao<T>()))
        {
            throw new InvalidOperationException("A converted file cannot be saved into a private room or a room with a watermark");
        }

        if (!await fileSecurity.CanCopyAsync(file))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException_CopyFile);
        }

        if (await DocSpaceHelper.IsConversionForbiddenAsync(file, daoFactory.GetCacheFolderDao<T>()))
        {
            throw new InvalidOperationException("A file in a private room or in a room with a watermark cannot be converted");
        }

        // The format, the name and the caching key belong to the file, not to the request, so they are always taken
        // from it: a caller-supplied key would serve a stale result out of the document service cache.
        if (string.IsNullOrEmpty(body.OutputType))
        {
            throw new ArgumentException("Extension for conversion is not known", nameof(body));
        }

        body.FileType = FileUtility.GetFileExtension(file.Title).TrimStart('.');
        body.Title = file.Title;
        body.Key = await documentServiceHelper.GetDocKeyAsync(file, body.GetMD5Hash());

        var toExtension = "." + body.OutputType.Trim('.');

        if (!await EnableConvertAsync(file, toExtension, false))
        {
            throw new ArgumentException($"A {FileUtility.GetFileExtension(file.Title)} file cannot be converted to {toExtension}", nameof(body));
        }

        await using var source = await daoFactory.GetFileDao<T>().GetFileStreamAsync(file);

        // The document service client retries a failed POST, and a retry can only replay the upload when the stream
        // can seek back to where it started.
        var (buffered, isBufferOwned) = await tempStream.TryGetBufferedAsync(source);

        try
        {
            await using var converted = await documentServiceConnector.GetConvertedFileAsync(buffered, body.Title, body);

            // The source is kept, so the result goes in beside it under a free title rather than replacing anything.
            var result = await SaveConvertedFileAsync(folder, converted, body.OutputType, body.Title, updateIfExist: false, headers);
            await AnnounceCreatedFileAsync(result, folder);

            return result;
        }
        finally
        {
            if (isBufferOwned)
            {
                await buffered.DisposeAsync();
            }
        }
    }
}
