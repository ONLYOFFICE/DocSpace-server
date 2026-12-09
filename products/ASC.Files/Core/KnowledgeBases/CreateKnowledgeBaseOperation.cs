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
/// <see cref="KnowledgeBaseSourceReader"/> gives no skip reason. The room is created only when there is a file to
/// copy, and is deleted again when no file was copied or the job fails as a whole.
/// </summary>
[Transient]
public class CreateKnowledgeBaseOperation : DistributedTaskProgress
{
    private const double CopyStart = 5;
    private const double CopyShare = 90;

    private readonly IServiceProvider _serviceProvider;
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

    /// <summary>The created Knowledge room, or -1 while there is none.</summary>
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

        var headers = _headers is { Count: > 0 }
            ? _headers.ToDictionary(x => x.Key, x => new StringValues(x.Value))
            : null;
        var copiedIds = new List<int>();
        Folder<int> room = null;

        try
        {
            Percentage = 0;
            await PublishChanges();

            await tenantManager.SetCurrentTenantAsync(TenantId);
            await securityContext.AuthenticateMeWithoutCookieAsync(UserId);

            var source = await reader.GetSourceRoomAsync(SourceRoomId);
            var files = await reader.ReadAsync(source.Id).ToListAsync(CancellationToken);
            var eligible = files.Where(f => f.Reason == KnowledgeBaseSkipReason.None).Select(f => f.File).ToList();
            SkippedCount = files.Count - eligible.Count;

            if (eligible.Count == 0)
            {
                throw new InvalidOperationException(FilesCommonResource.ErrorMessage_KnowledgeBaseNoEligibleFiles);
            }

            room = await fileStorageService.CreateRoomAsync(_title, RoomType.KnowledgeRoom, false, null, null, null, null, null, null, null, null, null);
            RoomId = room.Id;
            await RecordRoomCreatedAsync(scope.ServiceProvider, room, headers, logger);
            Percentage = CopyStart;
            await PublishChanges();

            var roomParents = await folderDao.GetParentFoldersAsync(room.Id).ToListAsync(CancellationToken);
            var sourceFolders = new Dictionary<int, Folder<int>> { [source.Id] = source };
            var done = 0;

            foreach (var file in eligible)
            {
                CancellationToken.ThrowIfCancellationRequested();

                var copy = await CopyAsync(fileDao, file, room, logger);
                if (copy == null)
                {
                    SkippedCount++;
                }
                else
                {
                    CopiedCount++;
                    copiedIds.Add(copy.Id);

                    if (!sourceFolders.TryGetValue(file.ParentId, out var sourceFolder))
                    {
                        sourceFolder = await folderDao.GetFolderAsync(file.ParentId);
                        sourceFolders.Add(file.ParentId, sourceFolder);
                    }

                    await AnnounceCopyAsync(scope.ServiceProvider, copy, sourceFolder, room, roomParents, headers, logger);
                }

                done++;
                Percentage = CopyStart + CopyShare * done / eligible.Count;
                await PublishChanges();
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

            if (room != null)
            {
                await RollbackAsync(scope.ServiceProvider, room, copiedIds, headers, logger);
                RoomId = -1;
            }
        }
        finally
        {
            IsCompleted = true;
            await PublishChanges();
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
    /// already made, so a failure here is logged and does not make the file a skipped one.
    /// </summary>
    private static async Task AnnounceCopyAsync(
        IServiceProvider serviceProvider,
        File<int> copy,
        Folder<int> sourceFolder,
        Folder<int> room,
        List<Folder<int>> roomParents,
        IDictionary<string, StringValues> headers,
        ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            await serviceProvider.GetService<FilesMessageService>().SendCopyMessageAsync(copy, sourceFolder, room, roomParents, false, headers, [copy.Title, sourceFolder.Title, room.Title, room.Id.ToString()]);
            await serviceProvider.GetService<WebhookManager>().PublishAsync(WebhookTrigger.FileCopied, copy);
            await serviceProvider.GetService<SocketManager>().CreateFileAsync(copy);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.WarningCanNotAnnounceCopy(ex, copy.Id);
        }
    }

    /// <summary>
    /// Takes back what the job made: the copies first, so that their storage and quota are released, then the room,
    /// announced as a deleted room is. A failure here is logged: the error of the job is the one the caller reads.
    /// </summary>
    private static async Task RollbackAsync(
        IServiceProvider serviceProvider,
        Folder<int> room,
        List<int> copiedIds,
        IDictionary<string, StringValues> headers,
        ILogger<CreateKnowledgeBaseOperation> logger)
    {
        try
        {
            var daoFactory = serviceProvider.GetService<IDaoFactory>();
            var fileDao = daoFactory.GetFileDao<int>();
            var folderDao = daoFactory.GetFolderDao<int>();

            foreach (var fileId in copiedIds)
            {
                await fileDao.DeleteFileAsync(fileId);
            }

            var publishWebhook = await serviceProvider.GetService<WebhookManager>().TryPrepareAsync(room.FolderType.RoomDeletedWebhook(), room);

            await serviceProvider.GetService<SocketManager>().DeleteFolder(room, action: async () => await folderDao.DeleteFolderAsync(room.Id));
            await serviceProvider.GetService<FilesMessageService>().SendAsync(room.FolderType.RoomDeletedAction(), room, headers, room.Title);
            await publishWebhook();
        }
        catch (Exception ex)
        {
            logger.ErrorRollbackKnowledgeBase(ex, room.Id);
        }
    }
}
