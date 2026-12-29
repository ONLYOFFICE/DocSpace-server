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

namespace ASC.Web.Files.Services.WCFService.FileOperations;

[Singleton(GenericArguments = [typeof(FileDeleteOperation)])]
[Singleton(GenericArguments = [typeof(FileMoveCopyOperation)])]
[Singleton(GenericArguments = [typeof(FileMarkAsReadOperation)])]
[Singleton(GenericArguments = [typeof(FileDuplicateOperation)])]
[Singleton(GenericArguments = [typeof(FileDownloadOperation)])]
[Singleton(GenericArguments = [typeof(FileBuilderOperation)])]
public class FileOperationsManagerHolder<T> : IDisposable where T : FileOperation
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IDistributedLockProvider _distributedLockProvider;
    private readonly DistributedTaskQueue<T> _tasks;
    private readonly SemaphoreSlim _busyCheckLock = new(1, 1);

    public FileOperationsManagerHolder(IDistributedTaskQueueFactory queueFactory, NotifyConfiguration notifyConfiguration, IServiceProvider serviceProvider, IDistributedLockProvider distributedLockProvider)
    {
        _serviceProvider = serviceProvider;
        _distributedLockProvider = distributedLockProvider;
        _tasks = queueFactory.CreateQueue<T>();
        notifyConfiguration.Configure();
    }

    public void Dispose()
    {
        _busyCheckLock?.Dispose();
    }

    /// <summary>
    /// The operations of <paramref name="userId"/>, or the one named by <paramref name="id"/>. Without an id, one that
    /// has finished is not returned again once a call of this method has returned it, also when the caller of that
    /// call left it out of its answer (a start or a read by kind keeps its own kind); two calls at the same moment
    /// can both return it. By its id it is there on every read until the record is removed, by the cleaner of the
    /// queue or by a cancel, as the answer with the result may not reach the client. One that is not to be reported
    /// (<see cref="FileOperation.Hold"/> is false) is removed by the first read after its final status.
    /// </summary>
    public async Task<List<FileOperationResult>> GetOperationResults(Guid userId, string id = null)
    {
        List<T> operations = [.. await GetUserOperations(userId, id)];

        // the marks of all the finished ones are read before the loop, not one in each turn of it
        var reported = await _tasks.GetReported(operations.Where(o => o.Hold && HasFinished(o)).Select(o => o.Id));
        List<string> reportedNow = [];
        List<FileOperationResult> results = [];

        foreach (var o in operations)
        {
            if (o.Status > DistributedTaskStatus.Running)
            {
                o.Progress = 100;

                if (!o.Hold)
                {
                    await _tasks.DequeueTask(o.Id);
                    continue;
                }
            }

            // decided as the answer says "finished", not by the final status alone: the job sets its own end first,
            // the queue writes the final status after it, and a read between the two already tells the caller the end
            if (o.Hold && HasFinished(o))
            {
                if (!reported.Contains(o.Id))
                {
                    reportedNow.Add(o.Id);
                }
                else if (string.IsNullOrEmpty(id))
                {
                    continue;
                }
            }

            if (o.Hold || o.Progress != 100)
            {
                results.Add(new FileOperationResult
                {
                    Id = o.Id,
                    OperationType = o.FileOperationType,
                    Source = o.Src,
                    Progress = o.Progress,
                    Processed = Convert.ToString(o.Process),
                    Result = o.Result,
                    Error = ErrorOf(o.Status, o.Err),
                    Finished = HasFinished(o),
                    Status = o.Status
                });
            }
        }

        await _tasks.MarkReported(reportedNow);

        return results;
    }

    private static bool HasFinished(T operation)
    {
        return operation.Finish || operation.Status > DistributedTaskStatus.Running;
    }

    /// <summary>
    /// The error an operation reports. A job that was cancelled or threw may have ended before it set one (a download
    /// that is being packed), and an empty error reads as a success: it is the only thing that tells one.
    /// </summary>
    internal static string ErrorOf(DistributedTaskStatus status, string error)
    {
        if (!string.IsNullOrEmpty(error))
        {
            return error;
        }

        return status switch
        {
            DistributedTaskStatus.Canceled => new OperationCanceledException().Message,
            DistributedTaskStatus.Failted => FilesCommonResource.ErrorMessage_OperationFailed,
            _ => error
        };
    }

    public async Task<List<FileOperationResult>> CancelOperations(Guid userId, string id = null)
    {
        HashSet<string> stopping = [];

        foreach (var o in await GetUserOperations(userId, id))
        {
            if (KeepsRecordWhenCancelled(o.Status))
            {
                await _tasks.CancelTask(o.Id);
                stopping.Add(o.Id);
            }
            else
            {
                await _tasks.DequeueTask(o.Id);
            }
        }

        return LeftAfterCancel(await GetOperationResults(userId), stopping);
    }

    /// <summary>
    /// The answer of a cancel: the caller's operations without those just told to stop that their worker has not
    /// ended yet. Their record stays until the worker ends them, and the answer did not list such an operation while
    /// a cancel removed the record. One the worker has already ended is listed, unless a read already reported it;
    /// so is one whose job has set its own end while the final status is not written yet, as the read that built
    /// <paramref name="results"/> has marked it as reported.
    /// </summary>
    internal static List<FileOperationResult> LeftAfterCancel(List<FileOperationResult> results, IReadOnlySet<string> stopping)
    {
        results.RemoveAll(r => stopping.Contains(r.Id) && KeepsRecordWhenCancelled(r.Status) && !r.Finished);

        return results;
    }

    /// <summary>
    /// Whether a cancel leaves the record of an operation in this state for its worker to end. An operation that has
    /// not ended keeps it: the worker that runs it writes the cancelled state over the record, and a client reads
    /// the end there. An operation no worker thread has taken yet is run with a cancelled token, at once
    /// or when it is enqueued, and writes that state the same way (<see cref="DistributedTaskQueue{T}.CancelTask"/>). An operation that has ended has nothing left to write, and its record is removed by the cancel.
    /// </summary>
    internal static bool KeepsRecordWhenCancelled(DistributedTaskStatus status)
    {
        return status <= DistributedTaskStatus.Running;
    }

    /// <summary>
    /// The operations of <paramref name="userId"/> in this queue: all of them, or the one named by <paramref name="id"/>.
    /// A named operation is read by its own record: the listing reads the record of every task of the queue, of every
    /// portal, and a client that waits for an operation asks for it by id on every poll.
    /// </summary>
    private async Task<IEnumerable<T>> GetUserOperations(Guid userId, string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return (await _tasks.GetAllTasks()).Where(t => t.Owner == userId);
        }

        var task = await _tasks.PeekTask(id);

        return task != null && task.Id == id && task.Owner == userId ? [task] : [];
    }

    public async Task Enqueue(T task)
    {
        await _tasks.EnqueueTask(task);
    }

    public async Task<string> Publish(T task)
    {
        return await _tasks.PublishTask(task);
    }

    /// <summary>
    /// Refuses a new operation while one of the same type started by <paramref name="userId"/> is queued or running.
    /// The check alone is not enough: two requests can both pass it before either publishes its task, on one node or
    /// on two. So it is made under a distributed lock per owner and type, and the caller holds the returned lock until
    /// its task is published.
    /// </summary>
    public async Task<IAsyncDisposable> LockAndCheckRunning(Guid userId, FileOperationType fileOperationType, string error)
    {
        // an anonymous caller without a session has no identity of its own, and one lock would make all of them wait
        if (userId == Guid.Empty)
        {
            await CheckRunning(userId, fileOperationType, error);
            return null;
        }

        IDistributedLockHandle handle;
        try
        {
            handle = await _distributedLockProvider.TryAcquireFairLockAsync($"file_operation_start_{fileOperationType}_{userId}");
        }
        catch (DistributedLockException)
        {
            // another start of this owner still holds the lock, so its operation is about to run
            throw new InvalidOperationException(error);
        }

        try
        {
            await CheckRunning(userId, fileOperationType, error);
        }
        catch
        {
            await handle.DisposeAsync();
            throw;
        }

        return handle;
    }

    private async Task CheckRunning(Guid userId, FileOperationType fileOperationType, string error)
    {
        var operations = (await _tasks.GetAllTasks())
            .Where(t => t.Owner == userId)
            .Where(t => t.FileOperationType == fileOperationType);

        foreach (var o in operations.Where(o => o.Status <= DistributedTaskStatus.Running))
        {
            if (CountsAsRunning(o.Status, await _tasks.IsCancelRequested(o.Id)))
            {
                throw new InvalidOperationException(error);
            }
        }
    }

    /// <summary>
    /// Whether an operation of the caller stands in the way of a new one of its type. One that has not ended does,
    /// unless the caller cancelled it: a cancel leaves the record for the worker to end, the record says "running"
    /// until then, and with a worker that is gone it says so until the cleaner removes it. Before the record was
    /// left in place a cancel removed it, and the next start was let through.
    /// </summary>
    internal static bool CountsAsRunning(DistributedTaskStatus status, bool cancelRequested)
    {
        return status <= DistributedTaskStatus.Running && !cancelRequested;
    }

    public async Task<bool> IsTooBusy()
    {
        await _busyCheckLock.WaitAsync();
        try
        {
            var instanceTasks = await _tasks.GetAllTasks(DistributedTaskQueue<T>.INSTANCE_ID);

            // finished tasks stay in the queue after their end, so counting them would report a busy
            // instance while nothing is actually running
            return _tasks.MaxThreadsCount < instanceTasks.Count(t => t.Status <= DistributedTaskStatus.Running);
        }
        finally
        {
            _busyCheckLock.Release();
        }
    }

    internal T GetService()
    {
        return _serviceProvider.GetService<T>();
    }
}

public static class FileOperationsManager
{
    public static (List<int>, List<string>) GetIds(IEnumerable<JsonElement> items)
    {
        var (resultInt, resultString) = (new List<int>(), new List<string>());

        if(items == null)
        {
            return (resultInt, resultString);
        }

        foreach (var item in items)
        {
            switch (item.ValueKind)
            {
                case JsonValueKind.Number:
                    resultInt.Add(ReadInt32Id(item));
                    break;
                case JsonValueKind.String:
                    {
                        var val = item.GetString();
                        if (int.TryParse(val, out var i))
                        {
                            resultInt.Add(i);
                        }
                        else
                        {
                            resultString.Add(val);
                        }

                        break;
                    }
            }
        }

        return (resultInt, resultString);
    }

    public static (List<FilesDownloadOperationItem<int>>, List<FilesDownloadOperationItem<string>>) GetIds(IEnumerable<FilesDownloadOperationItem<JsonElement>> items)
    {
        var (resultInt, resultString) = (new List<FilesDownloadOperationItem<int>>(), new List<FilesDownloadOperationItem<string>>());
        
        if(items == null)
        {
            return (resultInt, resultString);
        }
        
        foreach (var item in items)
        {
            if (item.Id.ValueKind == JsonValueKind.Number)
            {
                resultInt.Add(new FilesDownloadOperationItem<int>(ReadInt32Id(item.Id), item.Ext, item.Password));
            }
            else if (item.Id.ValueKind == JsonValueKind.String)
            {
                var val = item.Id.GetString();
                if (int.TryParse(val, out var i))
                {
                    resultInt.Add(new FilesDownloadOperationItem<int>(i, item.Ext, item.Password));
                }
                else
                {
                    resultString.Add(new FilesDownloadOperationItem<string>(val, item.Ext, item.Password));
                }
            }
            else if (item.Id.ValueKind == JsonValueKind.Object)
            {
                // GetProperty threw a KeyNotFoundException - a 500 - for an object without "key" or "value".
                if (!item.Id.TryGetProperty("key", out var key) || !item.Id.TryGetProperty("value", out var value))
                {
                    throw new ArgumentException($"An ID object must have \"key\" and \"value\": {item.Id.GetRawText()}");
                }

                var val = value.GetString();
                var password = "";
                if (item.Id.TryGetProperty("password", out var p))
                {
                    password = p.GetString();
                }

                if (key.ValueKind == JsonValueKind.Number)
                {
                    resultInt.Add(new FilesDownloadOperationItem<int>(ReadInt32Id(key), val, password));
                }
                else
                {
                    resultString.Add(new FilesDownloadOperationItem<string>(key.GetString(), val, password));
                }
            }
        }

        return (resultInt, resultString);
    }

    /// <summary>
    /// Reads an ID sent as a JSON number. GetInt32 threw a FormatException - a 500 - for a number that is not a
    /// 32-bit integer (a fraction, an exponent, a value out of range), which can name no file, folder or room.
    /// Used by the batch operations, copyas and file templates. Other readers of an ID as a JsonElement (the text to
    /// .docx conversion, the AI tools, the product entry point) still call GetInt32.
    /// </summary>
    public static int ReadInt32Id(JsonElement id)
    {
        if (!id.TryGetInt32(out var value))
        {
            throw new ArgumentException($"Invalid ID: {id.GetRawText()}");
        }

        return value;
    }
}

public interface IFileOperationsManager
{
    Task<List<FileOperationResult>> GetOperationResults(string id = null);
    Task<List<FileOperationResult>> CancelOperations(string id = null);
}

public abstract class FileOperationsManager<T>(
    IHttpContextAccessor httpContextAccessor,
    IEventBus eventBus,
    AuthContext authContext,
    FileOperationsManagerHolder<T> fileOperationsManagerHolder,
    ExternalShare externalShare,
    IServiceProvider serviceProvider) : IFileOperationsManager where T : FileOperation
{
    protected readonly IEventBus _eventBus = eventBus;
    protected readonly AuthContext _authContext = authContext;
    protected readonly FileOperationsManagerHolder<T> _fileOperationsManagerHolder = fileOperationsManagerHolder;
    protected readonly ExternalShare _externalShare = externalShare;
    protected readonly IServiceProvider _serviceProvider = serviceProvider;

    public async Task<List<FileOperationResult>> GetOperationResults(string id = null)
    {
        return await _fileOperationsManagerHolder.GetOperationResults(await GetUserIdAsync(), id);
    }

    public async Task<List<FileOperationResult>> CancelOperations(string id = null)
    {
        return await _fileOperationsManagerHolder.CancelOperations(await GetUserIdAsync(), id);
    }

    public async Task<bool> IsTooBusy()
    {
        return await _fileOperationsManagerHolder.IsTooBusy();
    }

    public async Task Enqueue<T1, T2>(string taskId, T1 thirdPartyData, T2 data)
        where T1 : FileOperationData<string>
        where T2 : FileOperationData<int>
    {
        var operation = _fileOperationsManagerHolder.GetService();
        (operation as ComposeFileOperation<T1, T2>)?.Init(data, thirdPartyData, taskId);
        await _fileOperationsManagerHolder.Enqueue(operation);
    }


    protected async Task<Guid> GetUserIdAsync()
    {
        return _authContext.IsAuthenticated ? _authContext.CurrentAccount.ID : await _externalShare.GetSessionIdAsync();
    }

    protected Dictionary<string, string> GetHttpHeaders()
    {
        var request = httpContextAccessor?.HttpContext?.Request;
        var headers = MessageSettings.GetHttpHeaders(request);

        return headers == null
            ? new Dictionary<string, string>()
            : headers.ToDictionary(x => x.Key, x => x.Value.ToString());
    }
}

[Scope(typeof(FileOperationsManager<FileMarkAsReadOperation>))]
public class FileMarkAsReadOperationsManager(
    IHttpContextAccessor httpContextAccessor,
    IEventBus eventBus,
    AuthContext authContext,
    TenantManager tenantManager,
    FileOperationsManagerHolder<FileMarkAsReadOperation> fileOperationsManagerHolder,
    ExternalShare externalShare,
    IServiceProvider serviceProvider) : FileOperationsManager<FileMarkAsReadOperation>(httpContextAccessor, eventBus, authContext, fileOperationsManagerHolder, externalShare, serviceProvider)
{
    public async Task<string> Publish(List<JsonElement> folderIds, List<JsonElement> fileIds)
    {
        if ((folderIds == null || folderIds.Count == 0) && (fileIds == null || fileIds.Count == 0))
        {
            return null;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;
        var sessionSnapshot = await _externalShare.TakeSessionSnapshotAsync();

        var (folderIntIds, folderStringIds) = FileOperationsManager.GetIds(folderIds);
        var (fileIntIds, fileStringIds) = FileOperationsManager.GetIds(fileIds);
        if (folderIntIds.Count == 0 && folderStringIds.Count == 0 && fileIntIds.Count == 0 && fileStringIds.Count == 0)
        {
            return null;
        }

        var op = _serviceProvider.GetService<FileMarkAsReadOperation>();
        op.Init(true);
        var taskId = await _fileOperationsManagerHolder.Publish(op);

        var data = new FileMarkAsReadOperationData<int>(folderIntIds, fileIntIds, tenantId, userId, GetHttpHeaders(), sessionSnapshot);
        var thirdPartyData = new FileMarkAsReadOperationData<string>(folderStringIds, fileStringIds, tenantId, userId, GetHttpHeaders(), sessionSnapshot);

        await _eventBus.PublishAsync(new MarkAsReadIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            TaskId = taskId,
            Data = data,
            ThirdPartyData = thirdPartyData
        });

        return taskId;
    }
}

[Scope(typeof(FileOperationsManager<FileBuilderOperation>))]
public class FileBuilderOperationsManager(
    IHttpContextAccessor httpContextAccessor,
    IEventBus eventBus,
    AuthContext authContext,
    TenantManager tenantManager,
    FileOperationsManagerHolder<FileBuilderOperation> fileOperationsManagerHolder,
    ExternalShare externalShare,
    IServiceProvider serviceProvider) : FileOperationsManager<FileBuilderOperation>(httpContextAccessor, eventBus, authContext, fileOperationsManagerHolder, externalShare, serviceProvider)
{
    public async Task<string> Publish(string script, int? folderId, Dictionary<string, FileBuilderOutputData> outputs, JsonElement? argument, string baseUri)
    {
        var (fileIds, folderIds) = DocumentBuilderScriptRunner.GetEntries(script, folderId, outputs);

        return await PublishAsync((tenantId, userId, headers, sessionSnapshot) =>
            new FileBuilderOperationData<int>(folderIds, fileIds, script, folderId, outputs, argument?.GetRawText(), baseUri, tenantId, userId, headers, sessionSnapshot));
    }

    /// <summary>
    /// Queues the fill of a form with field values, and its submission when asked, on the same queue as the scripts: a
    /// caller runs one at a time.
    /// </summary>
    public async Task<string> PublishFormFilling(int fileId, Dictionary<string, string> fields, bool submit, string baseUri)
    {
        var argument = DocumentBuilderFormFiller.SerializeFields(fields);

        return await PublishAsync((tenantId, userId, headers, sessionSnapshot) =>
            new FileBuilderOperationData<int>([], [fileId], null, null, null, argument, baseUri, tenantId, userId, headers, sessionSnapshot)
            {
                FormId = fileId,
                Submit = submit
            });
    }

    private async Task<string> PublishAsync(Func<int, Guid, IDictionary<string, string>, ExternalSessionSnapshot, FileBuilderOperationData<int>> createData)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;
        var sessionSnapshot = await _externalShare.TakeSessionSnapshotAsync();

        await using var startLock = await _fileOperationsManagerHolder.LockAndCheckRunning(userId, FileOperationType.Build, "A document builder script or form fill of yours is already queued or running; wait until it finishes");

        var data = createData(tenantId, userId, GetHttpHeaders(), sessionSnapshot);
        var thirdPartyData = new FileBuilderOperationData<string>([], [], null, null, null, null, null, tenantId, userId, GetHttpHeaders(), sessionSnapshot);

        var permissionsCheck = _serviceProvider.GetService<BuilderPermissionsCheck<int>>();
        await permissionsCheck.RunPermissionCheckAsync(data);

        var permissionsCheckThirdParty = _serviceProvider.GetService<BuilderPermissionsCheck<string>>();
        await permissionsCheckThirdParty.RunPermissionCheckAsync(thirdPartyData);

        var op = _serviceProvider.GetService<FileBuilderOperation>();
        op.Init(true);
        var taskId = await _fileOperationsManagerHolder.Publish(op);

        await _eventBus.PublishAsync(new FileBuilderIntegrationEvent(userId, tenantId)
        {
            TaskId = taskId,
            Data = data,
            ThirdPartyData = thirdPartyData
        });

        return taskId;
    }
}

[Scope(typeof(FileOperationsManager<FileDownloadOperation>))]
public class FileDownloadOperationsManager(
    IHttpContextAccessor httpContextAccessor,
    IEventBus eventBus,
    AuthContext authContext,
    TenantManager tenantManager,
    FileOperationsManagerHolder<FileDownloadOperation> fileOperationsManagerHolder,
    ExternalShare externalShare,
    IServiceProvider serviceProvider) : FileOperationsManager<FileDownloadOperation>(httpContextAccessor, eventBus, authContext, fileOperationsManagerHolder, externalShare, serviceProvider)
{
    public async Task<string> Publish(List<JsonElement> folders, List<FilesDownloadOperationItem<JsonElement>> files, string baseUri)
    {
        // The endpoint is [AllowAnonymous] for link-based download sessions; a caller with neither
        // a session nor a link key must get 401 instead of the 404 the empty security filter produces.
        if (!_authContext.IsAuthenticated && await _externalShare.GetLinkIdAsync() == Guid.Empty)
        {
            throw new AuthenticationException();
        }

        // the target format becomes part of the file name, and for a single file the name becomes the storage path
        // of the result (bug 85075): only a bare extension is accepted, never a path. The check reads the items as
        // GetIds returns them, because an id sent as an object carries its own `value` there
        var (fileIntIds, fileStringIds) = FileOperationsManager.GetIds(files);
        if (fileIntIds.Any(f => !FileUtility.IsAllowedTargetFormat(f.Ext)) || fileStringIds.Any(f => !FileUtility.IsAllowedTargetFormat(f.Ext)))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_NotSupportedFormat, "fileConvertIds");
        }

        await using var startLock = await _fileOperationsManagerHolder.LockAndCheckRunning(await GetUserIdAsync(), FileOperationType.Download, FilesCommonResource.ErrorMessage_ManyDownloads);
        if ((folders == null || folders.Count == 0) && (files == null || files.Count == 0))
        {
            return null;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;
        var sessionSnapshot = await _externalShare.TakeSessionSnapshotAsync();

        var (folderIntIds, folderStringIds) = FileOperationsManager.GetIds(folders);
        if (folderIntIds.Count == 0 && folderStringIds.Count == 0 && fileIntIds.Count == 0 && fileStringIds.Count == 0)
        {
            return null;
        }
        
        var data = new FileDownloadOperationData<int>(folderIntIds, fileIntIds, tenantId, userId, GetHttpHeaders(), sessionSnapshot, baseUri);
        var thirdPartyData = new FileDownloadOperationData<string>(folderStringIds, fileStringIds, tenantId, userId, GetHttpHeaders(), sessionSnapshot, baseUri);

        var permissionsCheck = _serviceProvider.GetService<DownloadPermissionsCheck<int>>();
        await permissionsCheck.RunPermissionCheckAsync(data);
        
        var permissionsCheckThirdParty = _serviceProvider.GetService<DownloadPermissionsCheck<string>>();
        await permissionsCheckThirdParty.RunPermissionCheckAsync(thirdPartyData);
        
        var op = _serviceProvider.GetService<FileDownloadOperation>();
        op.Init(true);
        var taskId = await _fileOperationsManagerHolder.Publish(op);
        
        await _eventBus.PublishAsync(new BulkDownloadIntegrationEvent(await GetUserIdAsync(), tenantId)
        {
            TaskId = taskId,
            Data = data,
            ThirdPartyData = thirdPartyData
        });

        return taskId;
    }
}

[Scope(typeof(FileOperationsManager<FileMoveCopyOperation>))]
public class FileMoveCopyOperationsManager(
    IHttpContextAccessor httpContextAccessor,
    IEventBus eventBus,
    AuthContext authContext,
    TenantManager tenantManager,
    FileOperationsManagerHolder<FileMoveCopyOperation> fileOperationsManagerHolder,
    ExternalShare externalShare,
    IServiceProvider serviceProvider, 
    CopyPermissionsCheck<int> dataPermissionChecker, 
    CopyPermissionsCheck<string> thirdPartyDataPermissionChecker) 
    : FileOperationsManager<FileMoveCopyOperation>(httpContextAccessor, eventBus, authContext, fileOperationsManagerHolder, externalShare, serviceProvider)
{
    public async Task<string> Publish(
        List<JsonElement> folderIds,
        List<JsonElement> fileIds,
        JsonElement destFolderId,
        bool copy,
        FileConflictResolveType resolveType,
        bool holdResult,
        bool toFillOut,
        bool content = false)
    {

        if ((folderIds == null || folderIds.Count == 0) && (fileIds == null || fileIds.Count == 0))
        {
            return null;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;
        var sessionSnapshot = await _externalShare.TakeSessionSnapshotAsync();

        var (folderIntIds, folderStringIds) = FileOperationsManager.GetIds(folderIds);
        var (fileIntIds, fileStringIds) = FileOperationsManager.GetIds(fileIds);
        if (folderIntIds.Count == 0 && folderStringIds.Count == 0 && fileIntIds.Count == 0 && fileStringIds.Count == 0)
        {
            return null;
        }

        if (content)
        {
            await GetContent(folderIntIds, fileIntIds);
            await GetContent(folderStringIds, fileStringIds);
        }
        
        var data = new FileMoveCopyOperationData<int>(folderIntIds, fileIntIds, tenantId, userId, destFolderId, copy, resolveType, toFillOut, holdResult, GetHttpHeaders(), sessionSnapshot);
        var thirdPartyData = new FileMoveCopyOperationData<string>(folderStringIds, fileStringIds, tenantId, userId, destFolderId, copy, resolveType, toFillOut, holdResult, GetHttpHeaders(), sessionSnapshot);

        var dataTask = dataPermissionChecker.RunPermissionCheckAsync(data);
        var thirdPartyDataTask = thirdPartyDataPermissionChecker.RunPermissionCheckAsync(thirdPartyData);
        await Task.WhenAll(dataTask, thirdPartyDataTask);
        
        var op = _serviceProvider.GetService<FileMoveCopyOperation>();
        op.Init(holdResult, copy);
        var taskId = await _fileOperationsManagerHolder.Publish(op);
        
        await _eventBus.PublishAsync(new MoveOrCopyIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            TaskId = taskId,
            Data = data,
            ThirdPartyData = thirdPartyData
        });

        return taskId;

        async Task GetContent<T1>(List<T1> folderForContentIds, List<T1> fileForContentIds)
        {
            var copyFolderIds = folderForContentIds.ToList();
            folderForContentIds.Clear();

            using var scope = _serviceProvider.CreateScope();

            var scopedTenantManager = scope.ServiceProvider.GetService<TenantManager>();
            scopedTenantManager.SetCurrentTenant(new Tenant(tenantId, string.Empty));
            var daoFactory = scope.ServiceProvider.GetService<IDaoFactory>();
            var fileDao = daoFactory.GetFileDao<T1>();
            var folderDao = daoFactory.GetFolderDao<T1>();

            foreach (var folderId in copyFolderIds)
            {
                folderForContentIds.AddRange(await folderDao.GetFoldersAsync(folderId).Select(r => r.Id).ToListAsync());
                fileForContentIds.AddRange(await fileDao.GetFilesAsync(folderId).ToListAsync());
            }
        }
    }
}


[Scope(typeof(FileOperationsManager<FileDuplicateOperation>))]
public class FileDuplicateOperationsManager(
    IHttpContextAccessor httpContextAccessor,
    IEventBus eventBus,
    AuthContext authContext,
    TenantManager tenantManager,
    FileOperationsManagerHolder<FileDuplicateOperation> fileOperationsManagerHolder,
    ExternalShare externalShare,
    IServiceProvider serviceProvider,
    CopyPermissionsCheck<int> dataPermissionChecker, 
    CopyPermissionsCheck<string> thirdPartyDataPermissionChecker) 
    : FileOperationsManager<FileDuplicateOperation>(httpContextAccessor, eventBus, authContext, fileOperationsManagerHolder, externalShare, serviceProvider)
{
    public async Task<string> Publish(
        List<JsonElement> folderIds,
        List<JsonElement> fileIds)
    {
        if ((folderIds == null || folderIds.Count == 0) && (fileIds == null || fileIds.Count == 0))
        {
            return null;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;
        var sessionSnapshot = await _externalShare.TakeSessionSnapshotAsync();

        var (folderIntIds, folderStringIds) = FileOperationsManager.GetIds(folderIds);
        var (fileIntIds, fileStringIds) = FileOperationsManager.GetIds(fileIds);
        if (folderIntIds.Count == 0 && folderStringIds.Count == 0 && fileIntIds.Count == 0 && fileStringIds.Count == 0)
        {
            return null;
        }
        
        var data = new FileOperationData<int>(folderIntIds, fileIntIds, tenantId, userId, GetHttpHeaders(), sessionSnapshot);
        var thirdPartyData = new FileOperationData<string>(folderStringIds, fileStringIds, tenantId, userId, GetHttpHeaders(), sessionSnapshot);

        var dataTask = dataPermissionChecker.RunPermissionCheckAsync(data);
        var thirdPartyDataTask = thirdPartyDataPermissionChecker.RunPermissionCheckAsync(thirdPartyData);
        
        await Task.WhenAll(dataTask, thirdPartyDataTask);
        
        var op = _serviceProvider.GetService<FileDuplicateOperation>();
        op.Init(true);
        var taskId = await _fileOperationsManagerHolder.Publish(op);
        
        await _eventBus.PublishAsync(new DuplicateIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
        {
            TaskId = taskId,
            Data = data,
            ThirdPartyData = thirdPartyData
        });

        return taskId;
    }
}

[Scope(typeof(FileOperationsManager<FileDeleteOperation>))]
public class FileDeleteOperationsManager(
    IHttpContextAccessor httpContextAccessor,
    IEventBus eventBus,
    AuthContext authContext,
    TenantManager tenantManager,
    FileOperationsManagerHolder<FileDeleteOperation> fileOperationsManagerHolder,
    ExternalShare externalShare,
    IServiceProvider serviceProvider) 
    : FileOperationsManager<FileDeleteOperation>(httpContextAccessor, eventBus, authContext, fileOperationsManagerHolder, externalShare, serviceProvider)
{
    public Task<string> Publish<T>(
        List<T> folders,
        List<T> files,
        bool ignoreException,
        bool holdResult,
        bool immediately,
        bool isEmptyTrash = false,
        List<int> versions = null)
    {
        if ((folders == null || folders.Count == 0) && (files == null || files.Count == 0))
        {
            return Task.FromResult<string>(null);
        }

        var folderIds = (folders.OfType<int>().ToList(), folders.OfType<string>().ToList());
        var fileIds = (files.OfType<int>().ToList(), files.OfType<string>().ToList());

        return Publish(folderIds, fileIds, ignoreException, holdResult, immediately, isEmptyTrash, versions);
    }

    public Task<string> Publish(
        List<JsonElement> folders,
        List<JsonElement> files,
        bool ignoreException,
        bool holdResult,
        bool immediately,
        bool isEmptyTrash = false,
        List<int> versions = null)
    {
        if ((folders == null || folders.Count == 0) && (files == null || files.Count == 0))
        {
            return Task.FromResult<string>(null);
        }

        var folderIds = FileOperationsManager.GetIds(folders);
        var fileIds = FileOperationsManager.GetIds(files);

        return Publish(folderIds, fileIds, ignoreException, holdResult, immediately, isEmptyTrash, versions);
    }

    private async Task<string> Publish(
        (List<int>, List<string>) folders,
        (List<int>, List<string>) files,
        bool ignoreException,
        bool holdResult,
        bool immediately,
        bool isEmptyTrash = false,
        List<int> versions = null)
    {
        if (folders.Item1.Count == 0 && folders.Item2.Count == 0 && files.Item1.Count == 0 && files.Item2.Count == 0)
        {
            return null;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = _authContext.CurrentAccount.ID;
        var sessionSnapshot = await _externalShare.TakeSessionSnapshotAsync();

        var data = new FileDeleteOperationData<int>(folders.Item1, files.Item1, versions, tenantId, userId, GetHttpHeaders(), sessionSnapshot, holdResult, ignoreException, immediately, isEmptyTrash);
        var thirdPartyData = new FileDeleteOperationData<string>(folders.Item2, files.Item2, versions, tenantId, userId, GetHttpHeaders(), sessionSnapshot, holdResult, ignoreException, immediately, isEmptyTrash);
        
        var permissionsCheckInternal = _serviceProvider.GetService<DeletePermissionsCheck<int>>();
        var permissionsCheckThirdParty = _serviceProvider.GetService<DeletePermissionsCheck<string>>();

        // Intentional pre-check (fail-fast): validate permissions before enqueueing background delete.
        // We still re-fetch/re-check inside FileDeleteOperation.DoJob to mitigate TOCTOU
        // (state/permissions/locks can change between enqueue time and execution time).
        var internalPermissionCheckTask = permissionsCheckInternal.RunPermissionCheckAsync(data);
        var thirdPartyPermissionCheckTask = permissionsCheckThirdParty.RunPermissionCheckAsync(thirdPartyData);
        
        await Task.WhenAll(internalPermissionCheckTask, thirdPartyPermissionCheckTask);
        
        var op = _serviceProvider.GetService<FileDeleteOperation>();
        op.Init(holdResult);
        var taskId = await _fileOperationsManagerHolder.Publish(op);

        IntegrationEvent toPublish;
        if (isEmptyTrash)   
        {
            toPublish = new EmptyTrashIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
            {
                TaskId = taskId,
                Data = data,
                ThirdPartyData = thirdPartyData
            };
        }
        else
        {
            toPublish = new DeleteIntegrationEvent(_authContext.CurrentAccount.ID, tenantId)
            {
                TaskId = taskId,
                Data = data,
                ThirdPartyData = thirdPartyData
            };
        }

        await _eventBus.PublishAsync(toPublish);

        return taskId;
    }
}
