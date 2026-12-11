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
/// Starts the job that makes a Knowledge room from a room and reads its status for the current user.
/// </summary>
[Scope]
public class KnowledgeBaseFromRoomService(
    KnowledgeBaseSourceReader reader,
    KnowledgeBaseWorker worker,
    CountAIAgentChecker countAIAgentChecker,
    TenantManager tenantManager,
    AuthContext authContext,
    IEventBus eventBus,
    ILogger<KnowledgeBaseFromRoomService> logger)
{
    /// <summary>
    /// Queues a new job and returns its record, whatever other jobs of the caller are queued or running. The job is
    /// created by a background operation, so the checks <c>createRoom</c> makes and the protection, read from the
    /// room's own settings, are refused here, before queueing. The files of the room are not read here: whether one
    /// of them is eligible is decided by the job, which ends with an error when none is.
    /// </summary>
    /// <exception cref="ItemNotFoundException">No room has this id.</exception>
    /// <exception cref="SecurityException">The room is not a source for the current user.</exception>
    /// <exception cref="ArgumentException">The room is protected and the protection loss is not confirmed.</exception>
    public async Task<CreateKnowledgeBaseOperation> StartAsync(int roomId, string title, bool confirmProtected, IDictionary<string, string> headers)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = authContext.CurrentAccount.ID;

        var room = await reader.GetSourceRoomAsync(roomId);

        await countAIAgentChecker.CheckAppend();

        if (KnowledgeBaseSource.IsProtected(room.FolderType, room.SettingsDenyDownload, room.SettingsWatermark != null) && !confirmProtected)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_KnowledgeBaseProtectedRoom);
        }

        title = title.Trim();

        var record = await worker.PublishAsync(tenantId, userId, room.Id, title);

        try
        {
            await eventBus.PublishAsync(new CreateKnowledgeBaseIntegrationEvent(userId, tenantId)
            {
                SourceRoomId = room.Id,
                Title = title,
                TaskId = record.Id,
                Headers = headers
            });
        }
        catch
        {
            // no worker will learn of the job: its record goes, so that the status shows no job that never runs
            try
            {
                await worker.RemoveNotAcceptedAsync(record.Id);
            }
            catch (Exception ex)
            {
                logger.WarningCanNotRemoveRecord(ex, record.Id);
            }

            throw;
        }

        return record;
    }

    /// <summary>
    /// The records of the jobs the current user started, running or ended, oldest first; with <paramref name="taskId"/>,
    /// only that job's. Empty when there is none.
    /// </summary>
    public async Task<List<CreateKnowledgeBaseOperation>> GetStatusAsync(string taskId)
    {
        return await worker.GetRecordsAsync(tenantManager.GetCurrentTenantId(), authContext.CurrentAccount.ID, taskId);
    }
}
