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

namespace ASC.Web.Files.Services.WCFService.FileOperations;

[JsonPolymorphic(UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToNearestAncestor)]
[JsonDerivedType(typeof(FileDownloadOperation))]
public abstract class FileOperation : DistributedTaskProgress
{
    protected readonly IServiceProvider _serviceProvider;
    public const string SplitChar = ":";
    public Guid Owner { get; set; }
    public abstract FileOperationType FileOperationType { get; set; }
    public string Err { get; set; }

    /// <summary>
    /// The out-of-space refusal of a connected storage that the first such item of the operation met. Unlike
    /// <see cref="Err"/>, which follows the item the operation is on, it stays until the operation ends.
    /// </summary>
    [JsonIgnore]
    public string StorageFullErr { get; protected set; }

    public int Process { get; set; }

    public string Src { get; set; }
    public int Progress { get; set; }

    /// <summary>
    /// What the operation reports: the handled entries, or the address of an archive. The entries added by
    /// <see cref="AddToResult"/> join it when it is read, so that an operation on many entries does not copy the whole
    /// text for each of them.
    /// </summary>
    public string Result
    {
        get
        {
            lock (_resultTail)
            {
                if (_resultTail.Length > 0)
                {
                    _result += _resultTail.ToString();
                    _resultTail.Clear();
                }

                return _result;
            }
        }
        set
        {
            lock (_resultTail)
            {
                _result = value;
                _resultTail.Clear();
            }
        }
    }

    private string _result;
    private readonly StringBuilder _resultTail = new();

    public bool Finish { get; set; }
    public bool Hold { get; set; }

    protected readonly IPrincipal _principal;
    protected string _culture;

    protected int _processed;
    public int Total { get; set; }

    // progress publications go to the distributed cache and re-serialize the whole task;
    // per-item publishing makes large operations O(N^2), so intermediate ones are rate-limited
    private const int PublishIntervalMs = 300;
    private long _lastPublishedAt;

    public FileOperation()
    {

    }

    protected FileOperation(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _principal = serviceProvider.GetService<IHttpContextAccessor>()?.HttpContext?.User ?? CustomSynchronizationContext.CurrentContext.CurrentPrincipal;
        _culture = CultureInfo.CurrentCulture.Name;

        if (_principal is { Identity: IAccount { IsAuthenticated: true } account })
        {
            Owner = account.ID;
        }
        else
        {
            var externalShare = serviceProvider.GetRequiredService<ExternalShare>();
            Owner = externalShare.GetSessionId();
        }

        Src = "";
        Progress = 0;
        Result = "";
        Err = "";
        Process = 0;
        Finish = false;
    }

    protected void AddToResult(string entry)
    {
        lock (_resultTail)
        {
            _resultTail.Append(entry).Append(SplitChar);
        }
    }

    protected void IncrementProgress()
    {
        _processed++;
        var progress = Total != 0 ? 100 * _processed / Total : 0;
        Progress = progress < 100 ? progress : 100;
    }

    protected async Task PublishChangesThrottled()
    {
        if (Environment.TickCount64 - _lastPublishedAt < PublishIntervalMs)
        {
            return;
        }

        _lastPublishedAt = Environment.TickCount64;
        await PublishChanges();
    }

    protected abstract Task DoJob(AsyncServiceScope serviceScope);
}

public abstract class ComposeFileOperation<T1, T2> : FileOperation
    where T1 : FileOperationData<string>
    where T2 : FileOperationData<int>
{
    public ComposeFileOperation()
    {

    }

    protected ComposeFileOperation(IServiceProvider serviceProvider) : base(serviceProvider)
    {
    }

    protected FileOperation<T1, string> ThirdPartyOperation { get; set; }
    protected FileOperation<T2, int> DaoOperation { get; set; }

    protected T1 ThirdPartyData { get; set; }
    protected T2 Data { get; set; }


    public void Init(bool holdResult)
    {
        Hold = holdResult;
    }

    public virtual void Init(T2 data, T1 thirdPartyData, string taskId)
    {
        Data = data;
        ThirdPartyData = thirdPartyData;
        Id = taskId;

        // the owner must come from the event payload, not from the ambient principal:
        // the operation is constructed on a worker thread where the principal can already
        // belong to another concurrently handled event, and a wrong owner hides the
        // operation from its client in GetOperationResults
        Owner = data.UserId != ASC.Core.Configuration.Constants.Guest.ID
            ? data.UserId
            : data.SessionSnapshot?.SessionId ?? Guid.Empty;

        Init(data.HoldResult);
    }

    // the token both parts run with: a cancelled operation reports the cancellation (ThirdPartyStorageQuota.OperationError)
    private CancellationToken _cancellationToken;

    public override async Task RunJob(CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;

        var daoOperation = DaoOperation.Files.Count != 0 || DaoOperation.Folders.Count != 0;
        var thirdPartyOperation = ThirdPartyOperation.Files.Count != 0 || ThirdPartyOperation.Folders.Count != 0;

        DaoOperation.Finish = !daoOperation;
        ThirdPartyOperation.Finish = !thirdPartyOperation;

        if (daoOperation)
        {
            DaoOperation.Publication = PublishChanges;
            await DaoOperation.RunJob(cancellationToken);
        }

        if (thirdPartyOperation)
        {
            ThirdPartyOperation.Publication = PublishChanges;
            await ThirdPartyOperation.RunJob(cancellationToken);
        }
    }

    protected virtual async Task PublishChanges(DistributedTask task)
    {
        var thirdpartyTask = ThirdPartyOperation;
        var daoTask = DaoOperation;

        var error = ThirdPartyStorageQuota.OperationError(
            _cancellationToken.IsCancellationRequested, thirdpartyTask.StorageFullErr, thirdpartyTask.Err, daoTask.StorageFullErr, daoTask.Err);

        if (error != null)
        {
            Err = error;
        }

        var status1 = thirdpartyTask.Result;
        var status2 = daoTask.Result;

        if (!string.IsNullOrEmpty(status1))
        {
            Result = status1;
        }
        else if (!string.IsNullOrEmpty(status2))
        {
            Result = status2;
        }

        var finished1 = thirdpartyTask.Finish;
        var finished2 = daoTask.Finish;

        if (finished1 && finished2)
        {
            Finish = true;
        }

        Process = thirdpartyTask.Process + daoTask.Process;

        var progress = 0;

        if (ThirdPartyOperation.Total != 0)
        {
            progress += thirdpartyTask.Progress;
        }

        if (DaoOperation.Total != 0)
        {
            progress += daoTask.Progress;
        }

        if (ThirdPartyOperation.Total != 0 && DaoOperation.Total != 0)
        {
            progress /= 2;
        }

        Progress = progress < 100 ? progress : 100;
        await PublishChanges();
    }

    protected override Task DoJob(AsyncServiceScope serviceScope)
    {
        throw new NotImplementedException();
    }
}

[ProtoContract]
[ProtoInclude(100, typeof(FileDeleteOperationData<string>))]
[ProtoInclude(101, typeof(FileDeleteOperationData<int>))]
[ProtoInclude(102, typeof(FileMoveCopyOperationData<int>))]
[ProtoInclude(103, typeof(FileMoveCopyOperationData<string>))]
[ProtoInclude(104, typeof(FileMarkAsReadOperationData<int>))]
[ProtoInclude(105, typeof(FileMarkAsReadOperationData<string>))]
[ProtoInclude(106, typeof(FileDownloadOperationData<int>))]
[ProtoInclude(107, typeof(FileDownloadOperationData<string>))]
[ProtoInclude(108, typeof(FileBuilderOperationData<int>))]
[ProtoInclude(109, typeof(FileBuilderOperationData<string>))]
public record FileOperationData<T>
{
    [ProtoMember(1)]
    public IEnumerable<T> Folders { get; set; }

    [ProtoMember(2)]
    public IEnumerable<T> Files { get; set; }

    [ProtoMember(3)]
    public int TenantId { get; set; }

    [ProtoMember(4)]
    public IDictionary<string, string> Headers { get; set; } = new Dictionary<string, string>();

    [ProtoMember(5)]
    public ExternalSessionSnapshot SessionSnapshot { get; set; }

    [ProtoMember(6)]
    public bool HoldResult { get; set; }

    [ProtoMember(7)]
    public Guid UserId { get; set; }

    public FileOperationData()
    {

    }

    public FileOperationData(IEnumerable<T> folders, IEnumerable<T> files, int tenantId, Guid userId, IDictionary<string, string> headers, ExternalSessionSnapshot sessionSnapshot, bool holdResult = true)
    {
        Folders = folders;
        Files = files;
        TenantId = tenantId;
        Headers = headers;
        SessionSnapshot = sessionSnapshot;
        HoldResult = holdResult;
        UserId = userId;
    }
}

public abstract class FileOperation<T, TId> : FileOperation where T : FileOperationData<TId>
{
    protected Guid CurrentUserId { get; }
    protected int CurrentTenantId { get; }
    protected FileSecurity FilesSecurity { get; private set; }
    protected IFolderDao<TId> FolderDao { get; private set; }
    protected IFileDao<TId> FileDao { get; private set; }
    protected ITagDao<TId> TagDao { get; private set; }
    protected ILinkDao<TId> LinkDao { get; private set; }
    protected IProviderDao ProviderDao { get; private set; }
    protected IRoomGroupDao<TId> RoomGroupDao { get; private set; }
    protected ILogger Logger { get; private set; }
    protected internal List<TId> Folders { get; }
    protected internal List<TId> Files { get; }
    protected HashSet<TId> FolderIds => field ??= Folders.ToHashSet();
    protected HashSet<TId> FileIds => field ??= Files.ToHashSet();
    protected IDictionary<string, StringValues> Headers { get; } = new Dictionary<string, StringValues>();
    protected ExternalSessionSnapshot SessionSnapshot { get; }

    protected FileOperation(IServiceProvider serviceProvider, T fileOperationData) : base(serviceProvider)
    {
        Files = fileOperationData.Files?.ToList() ?? [];
        Folders = fileOperationData.Folders?.ToList() ?? [];
        Hold = fileOperationData.HoldResult;
        CurrentUserId = fileOperationData.UserId;
        CurrentTenantId = fileOperationData.TenantId;
        Headers = fileOperationData.Headers?.ToDictionary(x => x.Key, x => new StringValues(x.Value));
        SessionSnapshot = fileOperationData.SessionSnapshot;

        using var scope = _serviceProvider.CreateScope();
        var tenantManager = scope.ServiceProvider.GetService<TenantManager>();
        tenantManager.SetCurrentTenantAsync(CurrentTenantId).Wait();

        var externalShare = scope.ServiceProvider.GetRequiredService<ExternalShare>();
        externalShare.Initialize(SessionSnapshot);

        var daoFactory = scope.ServiceProvider.GetService<IDaoFactory>();
        FolderDao = daoFactory.GetFolderDao<TId>();

        Total = InitTotalProgressSteps();
        Src = string.Join(SplitChar, Folders.Select(f => "folder_" + f).Concat(Files.Select(f => "file_" + f)).ToArray());
    }

    public override async Task RunJob(CancellationToken cancellationToken)
    {
        try
        {
            CancellationToken = cancellationToken;

            // the queue worker inherits a context shared by every job of the process, so the job
            // needs its own one before it publishes a principal: otherwise concurrent operations
            // overwrite each other's principal
            CustomSynchronizationContext.CreateContext();
            CustomSynchronizationContext.CurrentContext.CurrentPrincipal = _principal;

            // authenticates the operation's own user over the freshly created context
            await using var scope = await CreateScopeAsync();
            var scopeClass = scope.ServiceProvider.GetService<FileOperationScope>();
            var (daoFactory, fileSecurity, logger) = scopeClass;

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(_culture);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(_culture);

            FolderDao = daoFactory.GetFolderDao<TId>();
            FileDao = daoFactory.GetFileDao<TId>();
            TagDao = daoFactory.GetTagDao<TId>();
            LinkDao = daoFactory.GetLinkDao<TId>();
            ProviderDao = daoFactory.ProviderDao;
            FilesSecurity = fileSecurity;

            Logger = logger;

            cancellationToken.ThrowIfCancellationRequested();

            await DoJob(scope);
        }
        catch (Exception e) when (e is AuthorizingException or FileNotFoundException or DirectoryNotFoundException)
        {
            Err = FilesCommonResource.ErrorMessage_SecurityException;
            Logger.ErrorWithException(new SecurityException(Err, e));
        }
        catch (OperationCanceledException e) when (cancellationToken.IsCancellationRequested)
        {
            // a cancel that lands before the first entry is processed used to end with an empty error, as if the
            // operation had finished; the half-way cancel reports the same text from the per-entry handlers
            Err = e.Message;
        }
        catch (AggregateException ae)
        {
            ae.Flatten().Handle(e => e is TaskCanceledException or OperationCanceledException);
        }
        catch (Exception error)
        {
            Logger.ErrorWithException(error);
        }
        finally
        {
            try
            {
                Finish = true;
                await PublishChanges();
            }
            catch
            {
                /* ignore */
            }
        }
    }

    public async Task<AsyncServiceScope> CreateScopeAsync()
    {
        var scope = _serviceProvider.CreateAsyncScope();

        var tenantManager = scope.ServiceProvider.GetRequiredService<TenantManager>();
        await tenantManager.SetCurrentTenantAsync(CurrentTenantId);
        _culture = CultureInfo.CurrentCulture.Name;

        var securityContext = scope.ServiceProvider.GetRequiredService<SecurityContext>();
        if (CurrentUserId != ASC.Core.Configuration.Constants.Guest.ID)
        {
            await securityContext.AuthenticateMeWithoutCookieAsync(CurrentTenantId, CurrentUserId);

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager>();
            var u = await userManager.GetUsersAsync(CurrentUserId);
            var culture = u?.GetCulture();
            if (culture != null)
            {
                _culture = culture.Name;
            }
        }
        else if (SessionSnapshot.SessionId != Guid.Empty)
        {
            var authManager = scope.ServiceProvider.GetRequiredService<AuthManager>();
            var account = await authManager.GetAccountByIDAsync(CurrentTenantId, CurrentUserId);
            await securityContext.AuthenticateMeWithoutCookieAsync(account, session: SessionSnapshot.SessionId);
        }

        var externalShare = scope.ServiceProvider.GetRequiredService<ExternalShare>();
        externalShare.Initialize(SessionSnapshot);

        return scope;
    }

    protected virtual int InitTotalProgressSteps()
    {
        var count = Files.Count;
        Folders.ForEach(f => count += 1 + (FolderDao.CanCalculateSubitems(f) ? FolderDao.GetItemsCountAsync(f).Result : 0));

        return count;
    }

    protected async Task ProgressStep(TId folderId = default, TId fileId = default)
    {
        if (Equals(folderId, default(TId)) && Equals(fileId, default(TId))
            || !Equals(folderId, default(TId)) && FolderIds.Contains(folderId)
            || !Equals(fileId, default(TId)) && FileIds.Contains(fileId))
        {
            IncrementProgress();
            await PublishChangesThrottled();
        }
    }

    protected bool ProcessedFolder(TId folderId)
    {
        Process++;
        if (FolderIds.Contains(folderId))
        {
            AddToResult($"folder_{folderId}");

            return true;
        }

        return false;
    }

    protected bool ProcessedFile(TId fileId)
    {
        Process++;
        if (FileIds.Contains(fileId))
        {
            AddToResult($"file_{fileId}");

            return true;
        }

        return false;
    }
}

[Scope]
public record FileOperationScope(
    IDaoFactory DaoFactory,
    FileSecurity FileSecurity,
    ILogger<FileOperationScope> Options);
