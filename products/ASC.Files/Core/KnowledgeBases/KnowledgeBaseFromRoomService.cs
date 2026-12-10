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
    /// Queues the job and returns its record. While the caller's job is in progress (<see cref="KnowledgeBaseWorker.IsInProgress"/>:
    /// accepted within a minute and with a sign of life within the last ten), that job is returned and nothing is
    /// checked or queued. The job is created by a background operation, so the checks <c>createRoom</c> makes, the
    /// protection and the eligible files are refused here, before queueing.
    /// </summary>
    /// <exception cref="ItemNotFoundException">No room has this id.</exception>
    /// <exception cref="SecurityException">The room is not a source for the current user.</exception>
    /// <exception cref="ArgumentException">The room is protected and the protection loss is not confirmed, or it has no eligible file.</exception>
    public async Task<CreateKnowledgeBaseOperation> StartAsync(int roomId, string title, bool confirmProtected, IDictionary<string, string> headers)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var userId = authContext.CurrentAccount.ID;

        var current = await worker.GetAccountJobAsync(tenantId, userId);
        if (current is { InProgress: true })
        {
            return current.Record;
        }

        var room = await reader.GetSourceRoomAsync(roomId);

        await countAIAgentChecker.CheckAppend();

        var summary = await reader.GetSummaryAsync(room);

        if (summary.Protected && !confirmProtected)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_KnowledgeBaseProtectedRoom);
        }

        if (summary.EligibleCount == 0)
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_KnowledgeBaseNoEligibleFiles);
        }

        title = title.Trim();

        var taskId = await worker.PublishAsync(tenantId, userId, room.Id, title);
        if (taskId != null)
        {
            try
            {
                await eventBus.PublishAsync(new CreateKnowledgeBaseIntegrationEvent(userId, tenantId)
                {
                    SourceRoomId = room.Id,
                    Title = title,
                    TaskId = taskId,
                    Headers = headers
                });
            }
            catch
            {
                // no worker will learn of the job: its record goes, so that the caller's retry starts one
                try
                {
                    await worker.RemoveNotAcceptedAsync(tenantId, userId, taskId);
                }
                catch (Exception ex)
                {
                    logger.WarningCanNotRemoveRecord(ex, taskId);
                }

                throw;
            }
        }

        return await GetStatusAsync(tenantId, userId);
    }

    /// <summary>
    /// The job the current user started, running or ended, or null when there is none. A record that neither ended nor
    /// is in progress is shown as a job that stopped with an error, so a caller polling until it ends gets an end.
    /// </summary>
    public async Task<CreateKnowledgeBaseOperation> GetStatusAsync()
    {
        return await GetStatusAsync(tenantManager.GetCurrentTenantId(), authContext.CurrentAccount.ID);
    }

    private async Task<CreateKnowledgeBaseOperation> GetStatusAsync(int tenantId, Guid userId)
    {
        return KnowledgeBaseWorker.ToAnswer(await worker.GetAccountJobAsync(tenantId, userId), FilesCommonResource.ErrorMessage_KnowledgeBaseJobStopped);
    }
}
