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
/// A file directly in the Knowledge room, with what tells a copy of the job from a file someone else put there. The
/// time it was saved (<c>CreateOn</c>) is the portal's time, as the file DAO reads it.
/// </summary>
public record KnowledgeBaseRoomFile(int Id, string Comment, long ContentLength, DateTime CreateOn);

/// <summary>A copy that failed: the length of its source file and the portal's time before and after the copy call.</summary>
public record KnowledgeBaseFailedCopy(long SourceLength, DateTime From, DateTime To);

/// <summary>
/// Creates a Knowledge room and copies into its root every file of a source room that
/// <see cref="KnowledgeBaseSourceReader"/> gives no skip reason. The room is created only when there is a file to
/// copy. When no file was copied or the job fails as a whole, the job deletes its copies and the room again; a room it
/// could not delete or read, or one that holds a file or a folder the job did not make, stays, and <see cref="RoomId"/>
/// keeps naming it. A worker that stops in the middle of the job takes nothing back.
/// </summary>
[Transient]
public class CreateKnowledgeBaseOperation : DistributedTaskProgress
{
    /// <summary>
    /// How long the queue keeps the record of a job after its last publish, in seconds: one hour. The record is not
    /// published while the job waits in the queue, and the status is read from it after the job ends. A job whose
    /// record the queue dropped while it waited ends with an error when its turn comes
    /// (<see cref="KnowledgeBaseJobStart.Dropped"/>).
    /// </summary>
    public const int TimeUntilUnregisterInSeconds = 60 * 60;

    private const double CopyStart = 5;
    private const double CopyShare = 90;

    private readonly IServiceProvider _serviceProvider;
    private DateTime _lastPublished;
    private bool _recordGone;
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
    /// When the caller started the job. The status shows the job of the latest start, whichever record was published
    /// last; a record written before this property existed has <see cref="DateTime.MinValue"/>.
    /// </summary>
    public DateTime RequestedOn { get; set; }

    /// <summary>
    /// The created Knowledge room, or -1 while there is none. A failed job that deleted its room has -1 again; one
    /// that kept it (it could not delete it, or the room holds what someone else put there) keeps the id.
    /// </summary>
    public int RoomId { get; set; }

    public int CopiedCount { get; set; }

    public int SkippedCount { get; set; }

    /// <summary>Why the job stopped; null while it runs and after a successful one.</summary>
    [JsonIgnore]
    public string Error => string.IsNullOrEmpty(_exeption) ? null : _exeption;

    /// <summary>
    /// A copy of the record that says the job stopped: ended, with the error of the record or
    /// <paramref name="error"/>. The record itself is not changed.
    /// </summary>
    public CreateKnowledgeBaseOperation AsStopped(string error)
    {
        return new CreateKnowledgeBaseOperation
        {
            Id = Id,
            InstanceId = InstanceId,
            LastModifiedOn = LastModifiedOn,
            Status = DistributedTaskStatus.Failted,
            TenantId = TenantId,
            UserId = UserId,
            SourceRoomId = SourceRoomId,
            RequestedOn = RequestedOn,
            RoomId = RoomId,
            CopiedCount = CopiedCount,
            SkippedCount = SkippedCount,
            Percentage = Percentage,
            IsCompleted = true,
            _exeption = string.IsNullOrEmpty(_exeption) ? error : _exeption
        };
    }

    public void Init(int tenantId, Guid userId, int sourceRoomId, string title, IDictionary<string, string> headers)
    {
        TenantId = tenantId;
        UserId = userId;
        SourceRoomId = sourceRoomId;
        RoomId = -1;
        _title = title;
        _headers = headers;
    }

    protected override async Task DoJob()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var tenantManager = scope.ServiceProvider.GetService<TenantManager>();
        var securityContext = scope.ServiceProvider.GetService<SecurityContext>();
        var fileStorageService = scope.ServiceProvider.GetService<FileStorageService>();
        var reader = scope.ServiceProvider.GetService<KnowledgeBaseSourceReader>();
        var logger = scope.ServiceProvider.GetService<ILogger<CreateKnowledgeBaseOperation>>();
        var daoFactory = scope.ServiceProvider.GetService<IDaoFactory>();
        var folderDao = daoFactory.GetFolderDao<int>();
        var fileDao = daoFactory.GetFileDao<int>();
        var tenantUtil = scope.ServiceProvider.GetService<TenantUtil>();

        var headers = _headers is { Count: > 0 }
            ? _headers.ToDictionary(x => x.Key, x => new StringValues(x.Value))
            : null;
        var worker = scope.ServiceProvider.GetService<KnowledgeBaseWorker>();
        var copiedIds = new List<int>();
        var unresolvedCopies = new List<KnowledgeBaseFailedCopy>();
        Folder<int> room = null;

        var start = await DecideStartAsync(worker, logger);
        if (start != KnowledgeBaseJobStart.Run)
        {
            logger.WarningJobWithoutRecord(Id, SourceRoomId, start);

            if (start == KnowledgeBaseJobStart.Replaced)
            {
                // the caller waits for the later job: the queue publishes the record of every job that ends, so this
                // one is given to no account
                UserId = Guid.Empty;
            }
            else
            {
                // nothing replaced it, so the caller still waits for it: its record comes back with the error
                Exception = new InvalidOperationException(FilesCommonResource.ErrorMessage_KnowledgeBaseJobStopped);
            }

            IsCompleted = true;

            return;
        }

        try
        {
            Percentage = 0;
            await PublishProgressAsync(worker, logger);

            await tenantManager.SetCurrentTenantAsync(TenantId);
            await securityContext.AuthenticateMeWithoutCookieAsync(UserId);

            var source = await reader.GetSourceRoomAsync(SourceRoomId);
            var files = new List<KnowledgeBaseSourceFile>();

            await foreach (var file in reader.ReadAsync(source.Id, CancellationToken))
            {
                files.Add(file);
                await PublishProgressAsync(worker, logger, onlyIfDue: true);
            }

            var eligible = files.Where(f => f.Reason == KnowledgeBaseSkipReason.None).Select(f => f.File).ToList();
            SkippedCount = files.Count - eligible.Count;

            if (eligible.Count == 0)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_KnowledgeBaseNoEligibleFiles);
            }

            // a later start may have replaced the job while it read the room: it creates no room then
            await PublishProgressAsync(worker, logger);

            try
            {
                room = await fileStorageService.CreateRoomAsync(_title, RoomType.KnowledgeRoom, false, null, null, null, null, null, null, null, null, null, onSaved: id => RoomId = id);
            }
            catch (Exception ex) when (RoomId != -1 && ex is not OperationCanceledException)
            {
                // the room is saved: what failed is a step after it, and the job goes on with the room as it is stored
                logger.WarningCanNotAnnounceRoom(ex, RoomId);
                room = await folderDao.GetFolderAsync(RoomId) ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
            }

            await RecordRoomCreatedAsync(scope.ServiceProvider, room, headers, logger);
            Percentage = CopyStart;
            await PublishProgressAsync(worker, logger);

            var roomParents = await folderDao.GetParentFoldersAsync(room.Id).ToListAsync(CancellationToken);
            var sourceFolders = new Dictionary<int, Folder<int>> { [source.Id] = source };
            var done = 0;

            foreach (var file in eligible)
            {
                CancellationToken.ThrowIfCancellationRequested();

                var copyFrom = tenantUtil.DateTimeNow();
                var copy = await CopyAsync(fileDao, file, room, logger);

                if (copy == null)
                {
                    // a copy can fail after its file is saved (an event of the new file is not published): that file
                    // is in the room, so it is a copy, not a skipped file
                    // a second on each side: the stored time has no fraction and may be rounded either way
                    var failedCopy = new KnowledgeBaseFailedCopy(file.ContentLength, copyFrom.AddSeconds(-1), tenantUtil.DateTimeNow().AddSeconds(1));
                    (copy, var roomRead) = await FindSavedCopyAsync(fileDao, room, copiedIds, file.Id, failedCopy, logger);

                    if (!roomRead)
                    {
                        // the rollback looks for the file of this copy again
                        unresolvedCopies.Add(failedCopy);
                    }
                }

                if (copy == null)
                {
                    SkippedCount++;
                }
                else
                {
                    CopiedCount++;
                    copiedIds.Add(copy.Id);

                    await AnnounceCopyAsync(scope.ServiceProvider, folderDao, copy, sourceFolders, file.ParentId, room, roomParents, headers, logger);
                }

                done++;
                Percentage = CopyStart + CopyShare * done / eligible.Count;
                await PublishProgressAsync(worker, logger);
            }

            if (CopiedCount == 0)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_KnowledgeBaseNothingCopied);
            }

            Percentage = 100;
        }
        catch (Exception ex)
        {
            logger.ErrorCreateKnowledgeBase(ex, SourceRoomId);
            Exception = ex;

            // a room saved by a create that failed afterwards is known by its id only
            room ??= await TryReadRoomAsync(folderDao, logger);

            if (room != null && await RollbackAsync(scope.ServiceProvider, room, copiedIds, unresolvedCopies, headers, logger, () => PublishProgressAsync(worker, logger, onlyIfDue: true, fenced: false)))
            {
                RoomId = -1;
            }
        }
        finally
        {
            IsCompleted = true;

            if (_recordGone)
            {
                // a later start removed the record: the queue publishes the record of every job that ends, so this one
                // is given to no account, as a replaced job that never ran is
                UserId = Guid.Empty;
            }
            else
            {
                await PublishProgressAsync(worker, logger, fenced: false);
            }
        }
    }

    /// <summary>
    /// Whether the job runs, by <see cref="KnowledgeBaseWorker.DecideStart"/>. When the queue cannot be read the answer
    /// is unknown, and the job runs: it acts only after its record is read again on the first publish.
    /// </summary>
    private async Task<KnowledgeBaseJobStart> DecideStartAsync(KnowledgeBaseWorker worker, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            return await worker.DecideStartAsync(this);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotReadRecord(ex, Id);

            return KnowledgeBaseJobStart.Run;
        }
    }

    /// <summary>The room the job saved, read by its id, or null when there is none or it cannot be read.</summary>
    private async Task<Folder<int>> TryReadRoomAsync(IFolderDao<int> folderDao, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        if (RoomId == -1)
        {
            return null;
        }

        try
        {
            return await folderDao.GetFolderAsync(RoomId);
        }
        catch (Exception ex)
        {
            logger.ErrorReadKnowledgeBaseForRollback(ex, RoomId);

            return null;
        }
    }

    /// <summary>
    /// The files of the room that failed copies of the job saved: a file the job has not recorded as its copy, that the
    /// copy call marks as a copy (<paramref name="copyComment"/>), with the length of the source file and saved while
    /// one of <paramref name="failedCopies"/> ran. Anything else in the room was put there by someone else (the room is
    /// shown to its creator as soon as it is saved), and the job neither counts it nor deletes it.
    /// </summary>
    public static List<int> SavedByFailedCopies(
        IEnumerable<KnowledgeBaseRoomFile> roomFiles,
        IReadOnlyCollection<int> copiedIds,
        IReadOnlyCollection<KnowledgeBaseFailedCopy> failedCopies,
        string copyComment)
    {
        return roomFiles
            .Where(f => !copiedIds.Contains(f.Id) &&
                        f.Comment == copyComment &&
                        failedCopies.Any(c => f.ContentLength == c.SourceLength && f.CreateOn >= c.From && f.CreateOn <= c.To))
            .Select(f => f.Id)
            .ToList();
    }

    /// <summary>
    /// What a rollback takes back: the job's copies, and the files failed copies of the job saved that it did not find
    /// then. The room goes too only when nothing else is in it: a file or a folder someone else put there keeps it.
    /// </summary>
    public static (List<int> ToDelete, bool KeepRoom) PlanRollback(
        IReadOnlyCollection<KnowledgeBaseRoomFile> roomFiles,
        IReadOnlyCollection<int> copiedIds,
        IReadOnlyCollection<KnowledgeBaseFailedCopy> unresolvedCopies,
        string copyComment,
        bool hasFolders)
    {
        var toDelete = copiedIds.Union(SavedByFailedCopies(roomFiles, copiedIds, unresolvedCopies, copyComment)).ToList();
        var keepRoom = hasFolders || roomFiles.Any(f => !toDelete.Contains(f.Id));

        return (toDelete, keepRoom);
    }

    /// <summary>
    /// The file a failed copy left in the room, or null when it left none, and whether the room could be read: when it
    /// could not, the rollback looks for that file again.
    /// </summary>
    private static async Task<(File<int> Copy, bool RoomRead)> FindSavedCopyAsync(
        IFileDao<int> fileDao,
        Folder<int> room,
        List<int> copiedIds,
        int sourceFileId,
        KnowledgeBaseFailedCopy failedCopy,
        ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            var saved = SavedByFailedCopies(await ReadRoomFilesAsync(fileDao, room), copiedIds, [failedCopy], FilesCommonResource.CommentCopy);
            if (saved.Count == 0)
            {
                return (null, true);
            }

            logger.WarningCopySavedByFailedCopy(sourceFileId, saved[^1], room.Id);

            return (await fileDao.GetFileAsync(saved[^1]), true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotReadRoomAfterFailedCopy(ex, sourceFileId, room.Id);

            return (null, false);
        }
    }

    /// <summary>The files directly in the room, as the rollback and the search for a saved copy compare them.</summary>
    private static async Task<List<KnowledgeBaseRoomFile>> ReadRoomFilesAsync(IFileDao<int> fileDao, Folder<int> room)
    {
        return await fileDao.GetFilesAsync(room.Id, null, FilterType.None, false, Guid.Empty, string.Empty, null, false)
            .Select(f => new KnowledgeBaseRoomFile(f.Id, f.Comment, f.ContentLength, f.CreateOn))
            .ToListAsync();
    }

    /// <summary>
    /// Publishes the record of the job. The record is what the status shows, not what the job does: a failure to
    /// write it is logged and the job goes on, and the queue publishes the record once more when the job ends.
    /// <paramref name="onlyIfDue"/> publishes only when <see cref="KnowledgeBaseWorker.HeartbeatInterval"/> passed since
    /// the last publish. A <paramref name="fenced"/> publish first checks that the record is still there: a later
    /// start removes it, and a publish would write it back, so the job stops instead and publishes nothing more. When
    /// the record cannot be read the job goes on.
    /// </summary>
    private async Task PublishProgressAsync(KnowledgeBaseWorker worker, ILogger<CreateKnowledgeBaseOperation> logger, bool onlyIfDue = false, bool fenced = true)
    {
        if (_recordGone || (onlyIfDue && DateTime.UtcNow - _lastPublished < KnowledgeBaseWorker.HeartbeatInterval))
        {
            return;
        }

        if (fenced)
        {
            bool hasRecord;

            try
            {
                hasRecord = await worker.HasRecordAsync(Id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.WarningCanNotReadRecord(ex, Id);
                hasRecord = true;
            }

            if (!hasRecord)
            {
                _recordGone = true;
                logger.WarningJobReplaced(Id, SourceRoomId);

                throw new OperationCanceledException(FilesCommonResource.ErrorMessage_KnowledgeBaseJobStopped);
            }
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

    /// <summary>
    /// The audit record of the created room. <c>FileStorageService.CreateRoomAsync</c> takes the headers of the
    /// current request for it, and a job has no request, so the record is written here with the headers of the
    /// request that started the job. The room is already made, so a failure is logged and the job goes on.
    /// </summary>
    private static async Task RecordRoomCreatedAsync(
        IServiceProvider serviceProvider,
        Folder<int> room,
        IDictionary<string, StringValues> headers,
        ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            await serviceProvider.GetService<FilesMessageService>().SendAsync(room.FolderType.RoomCreatedAction(), room, headers, room.Title);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotRecordRoomCreated(ex, room.Id);
        }
    }

    /// <summary>The copy, or null when the file is gone or its copy fails: such a file is skipped, the job goes on.</summary>
    private static async Task<File<int>> CopyAsync(IFileDao<int> fileDao, File<int> file, Folder<int> room, ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            return await fileDao.CopyFileAsync(file.Id, room.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotCopyFile(ex, file.Id);

            return null;
        }
    }

    /// <summary>
    /// The audit record, the webhook and the socket event of a copied file, as a file copy produces them. The copy is
    /// already made, so a failure of one of them is logged, leaves the other two alone and does not make the file a
    /// skipped one.
    /// </summary>
    private static async Task AnnounceCopyAsync(
        IServiceProvider serviceProvider,
        IFolderDao<int> folderDao,
        File<int> copy,
        Dictionary<int, Folder<int>> sourceFolders,
        int sourceFolderId,
        Folder<int> room,
        List<Folder<int>> roomParents,
        IDictionary<string, StringValues> headers,
        ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            if (!sourceFolders.TryGetValue(sourceFolderId, out var sourceFolder))
            {
                sourceFolder = await folderDao.GetFolderAsync(sourceFolderId);
                sourceFolders.Add(sourceFolderId, sourceFolder);
            }

            await serviceProvider.GetService<FilesMessageService>().SendCopyMessageAsync(copy, sourceFolder, room, roomParents, false, headers, [copy.Title, sourceFolder.Title, room.Title, room.Id.ToString(CultureInfo.InvariantCulture)]);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotRecordCopy(ex, copy.Id);
        }

        try
        {
            await serviceProvider.GetService<WebhookManager>().PublishAsync(WebhookTrigger.FileCopied, copy);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotPublishCopyWebhook(ex, copy.Id);
        }

        try
        {
            await serviceProvider.GetService<SocketManager>().CreateFileAsync(copy);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotSendCopyEvent(ex, copy.Id);
        }
    }

    /// <summary>
    /// Deletes a copy of the job with the announcements of a deleted file: the socket event, whose recipients are read
    /// before the file goes, the audit record and the <c>file.deleted</c> webhook, whose payload is built before it
    /// goes. A failure of the delete reaches the caller; a failure of an announcement is logged and leaves the others
    /// alone.
    /// </summary>
    private static async Task DeleteCopyAsync(
        IServiceProvider serviceProvider,
        IFileDao<int> fileDao,
        File<int> copy,
        IDictionary<string, StringValues> headers,
        ILogger<CreateKnowledgeBaseOperation> logger)
    {
        Func<Task> publishWebhook = null;

        try
        {
            publishWebhook = await serviceProvider.GetService<WebhookManager>().TryPrepareAsync(WebhookTrigger.FileDeleted, copy);
        }
        catch (Exception ex)
        {
            logger.WarningCanNotPrepareCopyDeletedAnnouncement(ex, copy.Id);
        }

        var deleted = false;

        try
        {
            await serviceProvider.GetService<SocketManager>().DeleteFileAsync(copy, action: async () =>
            {
                await fileDao.DeleteFileAsync(copy.Id);
                deleted = true;
            });
        }
        catch (Exception ex)
        {
            logger.WarningCanNotAnnounceCopyDeleted(ex, copy.Id);
        }

        if (!deleted)
        {
            // the delete did not run or failed under the event: it is tried once without the event
            await fileDao.DeleteFileAsync(copy.Id);
        }

        try
        {
            await serviceProvider.GetService<FilesMessageService>().SendAsync(MessageAction.FileDeleted, copy, headers, copy.Title);
        }
        catch (Exception ex)
        {
            logger.WarningCanNotAnnounceCopyDeleted(ex, copy.Id);
        }

        if (publishWebhook != null)
        {
            try
            {
                await publishWebhook();
            }
            catch (Exception ex)
            {
                logger.WarningCanNotAnnounceCopyDeleted(ex, copy.Id);
            }
        }
    }

    /// <summary>
    /// Takes back what the job made and says whether the room is gone. The job's copies go first, so that their
    /// storage and quota are released. The room is kept while one of them could not be deleted, while the room could
    /// not be read, and while it holds a file or a folder the job did not make. Each deleted copy is announced as a
    /// deleted file is (<see cref="DeleteCopyAsync"/>), and the deleted room as a deleted room is, each announcement on
    /// its own. A failure here is logged: the error of the job is the one the caller reads.
    /// </summary>
    private static async Task<bool> RollbackAsync(
        IServiceProvider serviceProvider,
        Folder<int> room,
        List<int> copiedIds,
        IReadOnlyCollection<KnowledgeBaseFailedCopy> unresolvedCopies,
        IDictionary<string, StringValues> headers,
        ILogger<CreateKnowledgeBaseOperation> logger,
        Func<Task> heartbeat)
    {
        var daoFactory = serviceProvider.GetService<IDaoFactory>();
        var fileDao = daoFactory.GetFileDao<int>();
        var folderDao = daoFactory.GetFolderDao<int>();
        var copiesDeleted = true;
        List<int> toDelete;
        bool keepRoom;

        try
        {
            var roomFiles = await ReadRoomFilesAsync(fileDao, room);
            var hasFolders = await folderDao.GetFoldersAsync(room.Id).AnyAsync();
            (toDelete, keepRoom) = PlanRollback(roomFiles, copiedIds, unresolvedCopies, FilesCommonResource.CommentCopy, hasFolders);
        }
        catch (Exception ex)
        {
            // the room may hold files the job does not know of, so it is kept
            logger.ErrorRollbackKnowledgeBaseContent(ex, room.Id);

            return false;
        }

        // each copy was announced as a copied file, so each deletion is announced as a deleted file is: the room may stay
        // (it holds what someone else added, or another copy is not deleted), and its clients then still show the copy
        Dictionary<int, File<int>> copies = null;

        try
        {
            copies = await fileDao.GetFilesAsync(toDelete).ToDictionaryAsync(f => f.Id);
        }
        catch (Exception ex)
        {
            logger.WarningCanNotReadCopiesForRollback(ex, room.Id);
        }

        foreach (var fileId in toDelete)
        {
            try
            {
                if (copies != null && copies.TryGetValue(fileId, out var copy))
                {
                    await DeleteCopyAsync(serviceProvider, fileDao, copy, headers, logger);
                }
                else
                {
                    await fileDao.DeleteFileAsync(fileId);
                }
            }
            catch (Exception ex)
            {
                copiesDeleted = false;
                logger.ErrorRollbackKnowledgeBaseCopy(ex, fileId, room.Id);
            }

            await heartbeat();
        }

        if (!copiesDeleted)
        {
            return false;
        }

        if (keepRoom)
        {
            logger.WarningRollbackKeepsForeignContent(room.Id);

            return false;
        }

        Func<Task> publishWebhook = null;

        try
        {
            publishWebhook = await serviceProvider.GetService<WebhookManager>().TryPrepareAsync(room.FolderType.RoomDeletedWebhook(), room);
        }
        catch (Exception ex)
        {
            logger.WarningCanNotPrepareRollbackAnnouncement(ex, room.Id);
        }

        var deleted = false;

        try
        {
            // the socket event of a delete needs its recipients read before the room goes, so it wraps the delete
            await serviceProvider.GetService<SocketManager>().DeleteFolder(room, action: async () =>
            {
                await folderDao.DeleteFolderAsync(room.Id);
                deleted = true;
            });
        }
        catch (Exception ex)
        {
            logger.WarningCanNotPrepareRollbackAnnouncement(ex, room.Id);
        }

        if (!deleted)
        {
            try
            {
                // the delete did not run or failed under the event: it is tried once without the event
                await folderDao.DeleteFolderAsync(room.Id);
                deleted = true;
            }
            catch (Exception ex)
            {
                logger.ErrorRollbackKnowledgeBase(ex, room.Id);

                return false;
            }
        }

        try
        {
            await serviceProvider.GetService<FilesMessageService>().SendAsync(room.FolderType.RoomDeletedAction(), room, headers, room.Title);
        }
        catch (Exception ex)
        {
            logger.WarningCanNotAnnounceRollback(ex, room.Id);
        }

        if (publishWebhook != null)
        {
            try
            {
                await publishWebhook();
            }
            catch (Exception ex)
            {
                logger.WarningCanNotAnnounceRollback(ex, room.Id);
            }
        }

        return true;
    }
}
