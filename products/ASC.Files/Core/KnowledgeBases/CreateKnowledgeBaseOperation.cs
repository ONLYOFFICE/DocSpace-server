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

namespace ASC.Files.Core.KnowledgeBases;

/// <summary>
/// Creates a Knowledge room and copies into its root every file of a source room that
/// <see cref="KnowledgeBaseSourceReader"/> gives no skip reason, through the copy of files
/// (<see cref="FileMoveCopyOperation{T}"/>, run in the job). The room is created only when there is a file to copy.
/// When no file was copied or the job fails as a whole, the job takes back its copies and the room through the delete
/// of files (<see cref="FileDeleteOperation{T}"/>); a room that holds a file or a folder the job did not copy stays
/// with it, and <see cref="RoomId"/> keeps naming it. The copies of a chunk a cancellation stopped are not named, so
/// such a room stays too. A worker that stops in the middle of the job takes nothing back.
/// </summary>
[Transient]
public class CreateKnowledgeBaseOperation : DistributedTaskProgress
{
    /// <summary>
    /// How long the queue keeps the record of a job after its last publish, in seconds: the default minute of a queue.
    /// The queue keeps the record of a job that waits in it (<see cref="DistributedTaskWaitingTasks{T}"/>), and a
    /// running job publishes it every <see cref="ProgressInterval"/> whatever step it is in, its rollback included. A
    /// record older than this is taken for the record of a dead job (<see cref="KnowledgeBaseWorker.IsLive"/>).
    /// </summary>
    public const int TimeUntilUnregisterInSeconds = 60;

    /// <summary>
    /// How often the job publishes its record while it runs, and at most as often after a file it read, copied or
    /// deleted: well under <see cref="TimeUntilUnregisterInSeconds"/>.
    /// </summary>
    public static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How many files one copy of files takes: the copy names its copies only when it ends, so the rollback knows the
    /// copies of every chunk that ran to its end, and the cost of a copy, which grows with the square of its list, stays
    /// bounded.
    /// </summary>
    public const int CopyChunkSize = 100;

    private const double CopyStart = 5;
    private const double CopyShare = 90;

    private readonly IServiceProvider _serviceProvider;
    private DateTime _lastPublished;
    private string _title;
    private IDictionary<string, string> _headers;

    public CreateKnowledgeBaseOperation()
    {
    }

    public CreateKnowledgeBaseOperation(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public int TenantId { get; set; }

    /// <summary>
    /// The user who started the job. Public so it survives the trip through the distributed queue: the status is
    /// shown only to the caller who started it.
    /// </summary>
    public Guid UserId { get; set; }

    public int SourceRoomId { get; set; }

    /// <summary>
    /// The start this record belongs to. The record of an account keeps its id from start to start, so the event that
    /// hands a job to a worker names its start, and a late event of an earlier start runs nothing.
    /// </summary>
    public string StartId { get; set; }

    /// <summary>When the caller started the job.</summary>
    public DateTime RequestedOn { get; set; }

    /// <summary>
    /// The created Knowledge room, or -1 while there is none. A failed job that deleted its room has -1 again; one
    /// that kept it (it could not delete it, or the room holds a folder or a file the job did not copy) keeps the id. A
    /// create that failed after it saved the room leaves -1: the job does not learn of that room.
    /// </summary>
    public int RoomId { get; set; }

    public int CopiedCount { get; set; }

    public int SkippedCount { get; set; }

    /// <summary>Why the job stopped; null while it runs and after a successful one.</summary>
    [JsonIgnore]
    public string Error => string.IsNullOrEmpty(_exeption) ? null : _exeption;

    public void Init(int tenantId, Guid userId, int sourceRoomId, string title, IDictionary<string, string> headers)
    {
        TenantId = tenantId;
        UserId = userId;
        SourceRoomId = sourceRoomId;
        RoomId = -1;
        _title = title;
        _headers = headers;
    }

    /// <summary>
    /// The ids a copy of files reports in its result (<c>file_{id}:</c>), in its order. A copy that ran to its end
    /// reports its copies; one that stopped in the middle reports the source files it had copied, so the rollback
    /// takes only the ids it finds in the room (<see cref="PlanRollback"/>).
    /// </summary>
    public static List<int> ParseCopiedIds(string result)
    {
        if (string.IsNullOrEmpty(result))
        {
            return [];
        }

        const string filePrefix = "file_";

        return result.Split(FileOperation.SplitChar, StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part.StartsWith(filePrefix, StringComparison.Ordinal))
            .Select(part => int.TryParse(part.AsSpan(filePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id > 0)
            .ToList();
    }

    /// <summary>
    /// What a rollback takes back: the reported copies that are files of the room, and whether the room holds
    /// something else, a folder or a file that is not among them. Such a room is not deleted; only those copies are.
    /// A reported id that is not a file of the room is never deleted.
    /// </summary>
    public static (List<int> Copies, bool HoldsForeignContent) PlanRollback(IReadOnlyCollection<int> roomFileIds, IReadOnlyCollection<int> reportedIds, bool hasFolders)
    {
        var copies = reportedIds.Where(roomFileIds.Contains).Distinct().ToList();

        return (copies, hasFolders || roomFileIds.Any(id => !copies.Contains(id)));
    }

    protected override async Task DoJob()
    {
        // the job authenticates as its caller: in a context of its own, as a file operation does, so the principal of
        // the context every job of the worker shares is left alone
        CustomSynchronizationContext.CreateContext();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetService<ILogger<CreateKnowledgeBaseOperation>>();

        // ends when the job ends, rollback included, not when the job is cancelled: the heartbeat and the record of
        // a job that takes its work back stay alive while it does
        using var running = new CancellationTokenSource();

        try
        {
            var heartbeat = await TakeHeartbeatAsync(scope.ServiceProvider, running.Token, logger);
            if (heartbeat == null)
            {
                return;
            }

            var keepAlive = KeepRecordAliveAsync(logger, running.Token);

            try
            {
                await RunAsync(scope.ServiceProvider, logger);
            }
            finally
            {
                await running.CancelAsync();
                await keepAlive;

                try
                {
                    await heartbeat.DisposeAsync();
                }
                catch (Exception ex)
                {
                    // the key ends by its timeout; the result of the job is the one the caller reads
                    logger.WarningCanNotReleaseHeartbeat(ex, SourceRoomId);
                }
            }
        }
        catch (Exception ex)
        {
            logger.ErrorCreateKnowledgeBase(ex, SourceRoomId);
            Exception ??= ex;
        }
        finally
        {
            // not published here: the queue publishes the record of the ended job, and the record of the account is
            // replaced only once it says the job ended
            IsCompleted = true;
        }
    }

    /// <summary>
    /// Takes the heartbeat key of the account, or returns null with the error of the job set when another job of the
    /// account holds it: a start does not publish while one does, so this happens only to a job whose worker stalled
    /// past the heartbeat timeout and whose record was replaced. Any other failure to take the key is thrown.
    /// </summary>
    private async Task<IHeartBeat> TakeHeartbeatAsync(IServiceProvider serviceProvider, CancellationToken running, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            return await serviceProvider.GetService<IHeartBeatFactory>().CreateAsync(
                KnowledgeBaseWorker.GetHeartbeatKey(TenantId, UserId),
                KnowledgeBaseWorker.HeartbeatTimeout,
                KnowledgeBaseWorker.HeartbeatPulse,
                running);
        }
        catch (HeartBeatExistsException)
        {
            logger.WarningAnotherJobOfTheAccountRuns(Id, SourceRoomId);
            Exception = new InvalidOperationException(FilesCommonResource.ErrorMessage_KnowledgeBaseJobStopped);

            return null;
        }
    }

    /// <summary>
    /// Publishes the record every <see cref="ProgressInterval"/> while the job runs, whatever step it is in, so that the
    /// queue, which drops a record not published for <see cref="TimeUntilUnregisterInSeconds"/> and cancels its job,
    /// never takes a working job for a dead one. A failed publish is logged by <see cref="PublishProgressAsync"/>.
    /// </summary>
    private async Task KeepRecordAliveAsync(ILogger<CreateKnowledgeBaseOperation> logger, CancellationToken running)
    {
        using var timer = new PeriodicTimer(ProgressInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(running))
            {
                await PublishProgressAsync(logger);
            }
        }
        catch (OperationCanceledException) when (running.IsCancellationRequested)
        {
            // the job ended
        }
    }

    private async Task RunAsync(IServiceProvider serviceProvider, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        var tenantManager = serviceProvider.GetService<TenantManager>();
        var securityContext = serviceProvider.GetService<SecurityContext>();
        var fileStorageService = serviceProvider.GetService<FileStorageService>();
        var reader = serviceProvider.GetService<KnowledgeBaseSourceReader>();

        var headers = _headers is { Count: > 0 }
            ? _headers.ToDictionary(x => x.Key, x => new StringValues(x.Value))
            : null;
        List<int> copiedIds = [];
        Folder<int> room = null;

        try
        {
            Percentage = 0;
            await PublishProgressAsync(logger);

            await tenantManager.SetCurrentTenantAsync(TenantId);
            await securityContext.AuthenticateMeWithoutCookieAsync(UserId);

            // the error the caller reads is in the caller's language, as that of a file operation
            var culture = (await serviceProvider.GetService<UserManager>().GetUsersAsync(UserId))?.GetCulture();
            if (culture != null)
            {
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
            }

            var source = await reader.GetSourceRoomAsync(SourceRoomId);
            var eligible = new List<int>();
            var readable = 0;

            await foreach (var file in reader.ReadAsync(source, CancellationToken))
            {
                readable++;

                if (file.Reason == KnowledgeBaseSkipReason.None)
                {
                    eligible.Add(file.File.Id);
                }

                await PublishProgressAsync(logger, onlyIfDue: true);
            }

            SkippedCount = readable - eligible.Count;

            if (eligible.Count == 0)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_KnowledgeBaseNoEligibleFiles);
            }

            // the room is returned once it is saved: a failure of an announcement of it is logged by the create
            room = await fileStorageService.CreateRoomAsync(_title, RoomType.KnowledgeRoom, false, null, null, null, null, null, null, null, null, null, headers: headers);
            RoomId = room.Id;
            Percentage = CopyStart;
            await PublishProgressAsync(logger);

            (CopiedCount, copiedIds, var copyError) = await CopyAsync(eligible, room, logger);
            SkippedCount += eligible.Count - CopiedCount;

            CancellationToken.ThrowIfCancellationRequested();

            if (CopiedCount == 0)
            {
                // the copy names the refusal of the last file it tried, a full quota for one
                throw new InvalidOperationException(string.IsNullOrEmpty(copyError) ? FilesCommonResource.ErrorMessage_KnowledgeBaseNothingCopied : copyError);
            }

            Percentage = 100;
        }
        catch (Exception ex)
        {
            logger.ErrorCreateKnowledgeBase(ex, SourceRoomId);
            Exception = ex;

            if (room != null && await RollbackAsync(serviceProvider, room, copiedIds, logger))
            {
                RoomId = -1;
            }
        }
    }

    /// <summary>
    /// Copies the files into the root of the room as a copy of files does, with its checks of each file when it is
    /// copied, its free names, its audit records, webhooks and socket events, <see cref="CopyChunkSize"/> files per
    /// copy, and returns the number of copies, the ids of the copies of the chunks that ran to their end and the refusal
    /// of the last file refused. A copy names its copies only when it ends (<see cref="ParseCopiedIds"/>), so the copies
    /// of a chunk the job's cancellation stopped are counted but not named. A file the copy refuses is not counted;
    /// a chunk whose general check refuses its first file goes on without it (<see cref="RefusedBeforeCopying"/>).
    /// </summary>
    private async Task<(int Copied, List<int> CopiedIds, string Error)> CopyAsync(List<int> fileIds, Folder<int> room, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        var copied = 0;
        var handled = 0;
        List<int> copiedIds = [];
        string error = null;

        foreach (var chunk in fileIds.Chunk(CopyChunkSize))
        {
            var remaining = chunk.ToList();

            while (remaining.Count > 0 && !CancellationToken.IsCancellationRequested)
            {
                var copy = await CopyChunkAsync(remaining, room, copied, handled, fileIds.Count, logger);

                if (!string.IsNullOrEmpty(copy.Err))
                {
                    error = copy.Err;
                }

                if (CancellationToken.IsCancellationRequested)
                {
                    return (copied + copy.Process, copiedIds, error);
                }

                if (RefusedBeforeCopying(copy.Progress, copy.Err))
                {
                    remaining.RemoveAt(0);
                    handled++;

                    continue;
                }

                var ids = ParseCopiedIds(copy.Result);
                copiedIds.AddRange(ids);
                copied += ids.Count;
                handled += remaining.Count;

                break;
            }
        }

        return (copied, copiedIds, error);
    }

    /// <summary>
    /// Whether a copy of files stopped at its general check, which looks only at the first file of the list and the
    /// destination: it has an error and made no step, while the check of each file makes a step for a file it refuses.
    /// </summary>
    public static bool RefusedBeforeCopying(int progress, string error)
    {
        return progress <= 0 && !string.IsNullOrEmpty(error);
    }

    private async Task<FileMoveCopyOperation<int>> CopyChunkAsync(List<int> fileIds, Folder<int> room, int copiedBefore, int handledBefore, int total, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        var data = new FileMoveCopyOperationData<int>(
            [],
            fileIds,
            TenantId,
            UserId,
            JsonSerializer.SerializeToElement(room.Id),
            true,
            FileConflictResolveType.Duplicate,
            false,
            true,
            _headers ?? new Dictionary<string, string>());

        var copy = new FileMoveCopyOperation<int>(_serviceProvider, data);

        copy.Publication = async _ =>
        {
            CopiedCount = copiedBefore + copy.Process;
            Percentage = CopyStart + CopyShare * (handledBefore + copy.Process) / total;
            await PublishProgressAsync(logger, onlyIfDue: true);
        };

        await copy.RunJob(CancellationToken);

        return copy;
    }

    /// <summary>
    /// Takes back what the job made and says whether the room is gone. A room that holds only the job's copies is
    /// deleted as a delete of a room deletes it, with its announcements; a room that holds a file or a folder someone
    /// else added keeps it, and only the job's copies are deleted, as a delete of files does. The rollback runs to its
    /// end whatever the token of the job says. A failure is logged: the error of the job is the one the caller reads.
    /// </summary>
    private async Task<bool> RollbackAsync(IServiceProvider serviceProvider, Folder<int> room, List<int> reportedIds, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        var daoFactory = serviceProvider.GetService<IDaoFactory>();
        var folderDao = daoFactory.GetFolderDao<int>();
        List<int> copiedIds;
        bool keepRoom;

        try
        {
            var roomFileIds = await daoFactory.GetFileDao<int>().GetFilesAsync(room.Id).ToListAsync();
            var hasFolders = await folderDao.GetFoldersAsync(room.Id).AnyAsync();
            (copiedIds, keepRoom) = PlanRollback(roomFileIds, reportedIds, hasFolders);
        }
        catch (Exception ex)
        {
            // the room may hold files the job does not know of, so it is kept
            logger.ErrorRollbackKnowledgeBaseContent(ex, room.Id);

            return false;
        }

        if (keepRoom)
        {
            logger.WarningRollbackKeepsForeignContent(room.Id);

            if (copiedIds.Count == 0)
            {
                return false;
            }
        }

        var data = new FileDeleteOperationData<int>(
            keepRoom ? [] : [room.Id],
            keepRoom ? copiedIds : [],
            null,
            TenantId,
            UserId,
            _headers,
            null,
            immediately: true);

        var delete = new FileDeleteOperation<int>(_serviceProvider, data)
        {
            Publication = async _ => await PublishProgressAsync(logger, onlyIfDue: true)
        };

        await delete.RunJob(CancellationToken.None);

        if (!string.IsNullOrEmpty(delete.Err))
        {
            logger.ErrorRollbackKnowledgeBase(room.Id, delete.Err);
        }

        if (keepRoom)
        {
            return false;
        }

        try
        {
            return await folderDao.GetFolderAsync(room.Id) == null;
        }
        catch (Exception ex)
        {
            logger.ErrorReadKnowledgeBaseForRollback(ex, room.Id);

            return false;
        }
    }

    /// <summary>
    /// Publishes the record of the job. The record is what the status shows, not what the job does: a failure to
    /// write it is logged and the job goes on. <paramref name="onlyIfDue"/> publishes only when
    /// <see cref="ProgressInterval"/> passed since the last publish.
    /// </summary>
    private async Task PublishProgressAsync(ILogger<CreateKnowledgeBaseOperation> logger, bool onlyIfDue = false)
    {
        if (onlyIfDue && DateTime.UtcNow - _lastPublished < ProgressInterval)
        {
            return;
        }

        try
        {
            await PublishChanges();
            _lastPublished = DateTime.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotPublishProgress(ex, SourceRoomId);
        }
    }
}
