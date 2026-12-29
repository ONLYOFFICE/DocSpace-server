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

using ASC.MessagingSystem.EF.Context;

namespace ASC.Files.Core.Core.History;

[Scope]
public class HistoryService(
    IDbContextFactory<MessagesContext> dbContextFactory,
    TenantManager tenantManager,
    IDaoFactory daoFactory,
    UserManager userManager,
    AuditEventMapper auditEventMapper)
{
    public static HashSet<MessageAction> TrackedActions => [
        MessageAction.FileCreated,
        MessageAction.FileKeysSet,
        MessageAction.FileUploaded,
        MessageAction.FileUploadedWithOverwriting,
        MessageAction.UserFileUpdated,
        MessageAction.FileRenamed,
        MessageAction.FileMoved,
        MessageAction.FileMovedWithOverwriting,
        MessageAction.FileMovedToTrash,
        MessageAction.FileCopied,
        MessageAction.FileCopiedWithOverwriting,
        MessageAction.FileVersionRemoved,
        MessageAction.FileDeleted,
        MessageAction.FileConverted,
        MessageAction.FileRestoreVersion,
        MessageAction.FileIndexChanged,
        MessageAction.FileLocked,
        MessageAction.FileUnlocked,
        MessageAction.FileCustomFilterEnabled,
        MessageAction.FileCustomFilterDisabled,
        MessageAction.FolderCreated,
        MessageAction.FolderRenamed,
        MessageAction.FolderMoved,
        MessageAction.FolderMovedWithOverwriting,
        MessageAction.FolderCopied,
        MessageAction.FolderCopiedWithOverwriting,
        MessageAction.FolderMovedToTrash,
        MessageAction.FolderDeleted,
        MessageAction.FolderIndexChanged,
        MessageAction.FolderIndexReordered,
        MessageAction.RoomCreateUser,
        MessageAction.RoomUpdateAccessForUser,
        MessageAction.RoomRemoveUser,
        MessageAction.RoomChangeOwner,
        MessageAction.RoomGroupAdded,
        MessageAction.RoomUpdateAccessForGroup,
        MessageAction.RoomGroupRemove,
        MessageAction.RoomCreated,
        MessageAction.RoomCopied,
        MessageAction.RoomRenamed,
        MessageAction.AddedRoomTags,
        MessageAction.DeletedRoomTags,
        MessageAction.RoomLogoCreated,
        MessageAction.RoomLogoDeleted,
        MessageAction.RoomExternalLinkCreated,
        MessageAction.RoomExternalLinkRenamed,
        MessageAction.RoomExternalLinkDeleted,
        MessageAction.RoomExternalLinkRevoked,
        MessageAction.FormSubmit,
        MessageAction.FormOpenedForFilling,
        MessageAction.RoomIndexingEnabled,
        MessageAction.RoomIndexingDisabled,
        MessageAction.RoomLifeTimeSet,
        MessageAction.RoomLifeTimeDisabled,
        MessageAction.RoomArchived,
        MessageAction.RoomUnarchived,
        MessageAction.RoomDenyDownloadEnabled,
        MessageAction.RoomDenyDownloadDisabled,
        MessageAction.RoomWatermarkSet,
        MessageAction.RoomWatermarkDisabled,
        MessageAction.RoomColorChanged,
        MessageAction.RoomCoverChanged,
        MessageAction.RoomIndexExportSaved,
        MessageAction.RoomInviteResend,
        MessageAction.FormStartedToFill,
        MessageAction.FormPartiallyFilled,
        MessageAction.FormCompletelyFilled,
        MessageAction.FormStopped,
        MessageAction.AgentCreated,
        MessageAction.AgentRenamed,
        MessageAction.SkillSetCreated,
        MessageAction.SkillSetRenamed,
        MessageAction.SkillSetCopied,
        MessageAction.KnowledgeBaseCreated,
        MessageAction.KnowledgeBaseCopied,
        MessageAction.KnowledgeBaseRenamed,
        MessageAction.KnowledgeWebsiteAdded,
        MessageAction.KnowledgeWebsiteDeleted,
        MessageAction.FileSavedButUserQuotaExceeded,
        MessageAction.FileNotSavedDueToUserQuota,
        MessageAction.FileSavedButRoomQuotaExceeded,
        MessageAction.FileNotSavedDueToRoomQuota
    ];

    private static readonly FrozenDictionary<int, Func<string>> _reportActionTexts = new Dictionary<int, Func<string>>
    {
        { (int)MessageAction.KnowledgeWebsiteAdded, () => FilesCommonResource.KnowledgeWebsiteAddedReportText },
        { (int)MessageAction.KnowledgeWebsiteDeleted, () => FilesCommonResource.KnowledgeWebsiteDeletedReportText }
    }.ToFrozenDictionary();

    private static HashSet<int> FilterFolderActions => [
        (int)MessageAction.FolderCreated,
        (int)MessageAction.FolderMovedWithOverwriting,
        (int)MessageAction.FolderMovedToTrash,
        (int)MessageAction.FolderRenamed
    ];

    private static HashSet<int> FilterFileActions => [
        (int)MessageAction.FileCopied,
        (int)MessageAction.FileUploaded,
        (int)MessageAction.FileMoved,
        (int)MessageAction.FileRenamed,
        (int)MessageAction.FormSubmit,
        (int)MessageAction.FormOpenedForFilling,
        (int)MessageAction.FormStartedToFill,
        (int)MessageAction.FormPartiallyFilled,
        (int)MessageAction.FormCompletelyFilled,
        (int)MessageAction.FormStopped
    ];

    public async IAsyncEnumerable<Tuple<DbAuditEvent, DbFilesAuditReference>> GetHistoryAsync(
        FileEntry<int> entry,
        int offset,
        int count,
        bool needFiltering,
        List<int> filterFolderIds,
        List<int> filterFilesIds,
        DateTime? fromDate,
        DateTime? toDate)
    {
        await using var messageDbContext = await dbContextFactory.CreateDbContextAsync();
        var tenantId = tenantManager.GetCurrentTenantId();

        var events = needFiltering
            ? messageDbContext.GetFilteredAuditEventsByReferences(tenantId, entry.Id, (byte)entry.FileEntryType, offset, count, filterFolderIds, filterFilesIds, FilterFolderActions, FilterFileActions, fromDate, toDate)
            : messageDbContext.GetAuditEventsByReferences(tenantId, entry.Id, (byte)entry.FileEntryType, offset, count, fromDate, toDate);

        await foreach (var e in events)
        {
            yield return e;
        }
    }

    public async Task<int> GetHistoryCountAsync(
        int entryId,
        FileEntryType entryType,
        bool needFiltering,
        List<int> filterFolderIds,
        List<int> filterFilesIds,
        DateTime? fromDate,
        DateTime? toDate)
    {
        await using var messageDbContext = await dbContextFactory.CreateDbContextAsync();
        var tenantId = tenantManager.GetCurrentTenantId();

        if (needFiltering)
        {
            return await messageDbContext.GetFilteredAuditEventsByReferencesTotalCount(tenantId, entryId, (byte)entryType, filterFolderIds, filterFilesIds, FilterFolderActions, FilterFileActions, fromDate, toDate);
        }

        return await messageDbContext.GetAuditEventsByReferencesTotalCount(tenantId, entryId, (byte)entryType, fromDate, toDate);
    }

    /// <summary>
    /// Streams the history of a folder, newest first, in batches of at most <paramref name="batchSize"/>. Every
    /// batch is a short query of its own that resumes below the last event id of the previous one, so events
    /// recorded while the report is read neither shift a batch nor show up twice, and no query reads the batches
    /// before it again.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<AuditEvent>> GetFolderAuditEventBatchesAsync(
        int folderId,
        DateTime? fromDate,
        DateTime? toDate,
        int batchSize,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var entry = await daoFactory.GetFolderDao<int>().GetFolderAsync(folderId)
            ?? throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);

        var tenantId = tenantManager.GetCurrentTenantId();
        var lastId = int.MaxValue;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var batch = new List<AuditEvent>();

            await using (var messageDbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken))
            {
                var events = messageDbContext.GetAuditEventsByReferencesBefore(tenantId, entry.Id, (byte)entry.FileEntryType, lastId, batchSize, fromDate, toDate);

                await foreach (var (dbEvent, _) in events.WithCancellation(cancellationToken))
                {
                    lastId = dbEvent.Id;
                    batch.Add(await ToAuditEventAsync(dbEvent));
                }
            }

            if (batch.Count == 0)
            {
                yield break;
            }

            yield return batch;

            if (batch.Count < batchSize)
            {
                yield break;
            }
        }
    }

    private async Task<AuditEvent> ToAuditEventAsync(DbAuditEvent dbEvent)
    {
        var query = new AuditEventQuery
        {
            Event = dbEvent,
            UserData = await GetUserDataAsync(dbEvent.UserId)
        };

        var auditEvent = auditEventMapper.ToAuditEvent(query);

        if (_reportActionTexts.TryGetValue(auditEvent.Action, out var text) && auditEvent.Description is { Count: > 2 } description)
        {
            auditEvent.ActionText = string.Format(text(), description[2], description[0]);
        }

        return auditEvent;
    }

    private async Task<UserData> GetUserDataAsync(Guid? userId)
    {
        if (!userId.HasValue || userId.Value == Guid.Empty)
        {
            return new UserData();
        }

        var user = await userManager.GetUsersAsync(userId.Value);

        return new UserData
        {
            FirstName = user.FirstName,
            LastName = user.LastName
        };
    }
}
