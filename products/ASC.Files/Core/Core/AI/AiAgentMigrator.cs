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


namespace ASC.Files.Core.Core.AI;

public readonly record struct AiAgentMigrationResult(int Migrated, int Failed);

[Scope]
public class AiAgentMigrator(
    IDaoFactory daoFactory,
    IDbContextFactory<FilesDbContext> dbContextFactory,
    TenantManager tenantManager,
    AuthContext authContext,
    UserManager userManager,
    IDistributedLockProvider distributedLockProvider,
    RoomLogoManager roomLogoManager,
    SocketManager socketManager,
    IEventBus eventBus,
    ILogger<AiAgentMigrator> logger)
{
    public async Task<AiAgentMigrationResult> MigrateAgentsAsync(IReadOnlyList<int> agentIds, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantManager.GetCurrentTenantId();

        var migrated = 0;
        var failed = 0;

        try
        {
            foreach (var agentId in agentIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    await using (await distributedLockProvider.TryAcquireLockAsync(LockKeyHelper.GetLegacyAiAgentMigrationKey(tenantId, agentId), cancellationToken: cancellationToken))
                    {
                        if (await MigrateAgentAsync(tenantId, agentId))
                        {
                            migrated++;
                        }
                    }
                }
                catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                {
                    failed++;
                    logger.ErrorAgentFailed(e, tenantId, agentId);
                }
            }
        }
        finally
        {
            if (agentIds.Count > 0)
            {
                logger.InfoPortalProcessed(tenantId, agentIds.Count, migrated, failed);
            }
        }

        return new AiAgentMigrationResult(migrated, failed);
    }

    public async Task<List<int>> FindAgentsAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var folderDao = daoFactory.GetFolderDao<int>();

        int[] rootIds =
        [
            await folderDao.GetFolderIDLegacyAiAgentsAsync(false),
            await folderDao.GetFolderIDVirtualRooms(false),
            await folderDao.GetFolderIDAiChatAsync(false)
        ];

        var parentIds = rootIds.Where(id => id != 0).ToList();
        if (parentIds.Count == 0)
        {
            return [];
        }

        await using var filesDbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await filesDbContext.LegacyAiAgentRoomIdsAsync(tenantId, parentIds).ToListAsync(cancellationToken);
    }

    private async Task<bool> MigrateAgentAsync(int tenantId, int agentId)
    {
        var folderDao = daoFactory.GetFolderDao<int>();

        var agent = await folderDao.GetFolderAsync(agentId);
        if (agent is not { FolderType: FolderType.LegacyAiRoom })
        {
            return false;
        }

        await MoveOutputsAsync(folderDao, tenantId, agent);
        await DeleteKnowledgeSubfoldersAsync(folderDao, tenantId, agent.Id);

        var aiChatId = await folderDao.GetFolderIDAiChatAsync(true);
        if (agent.ParentId != aiChatId)
        {
            await folderDao.MoveFolderAsync(agentId, aiChatId, null);
        }

        var conversion = await folderDao.ConvertLegacyAiAgentAsync(agentId);
        if (conversion == null)
        {
            return false;
        }

        await CompleteAsync(folderDao, tenantId, agent, conversion);

        return true;
    }

    private async Task MoveOutputsAsync(IFolderDao<int> folderDao, int tenantId, Folder<int> agent)
    {
        List<DbFolder> children;

        await using (var filesDbContext = await dbContextFactory.CreateDbContextAsync())
        {
            children = await filesDbContext.LegacyAiAgentChildFoldersAsync(tenantId, agent.Id).ToListAsync();
        }

        int? myDocumentsId = null;

        foreach (var child in children.Where(c => c.FolderType != FolderType.LegacyKnowledge))
        {
            if (await folderDao.IsEmptyAsync(child.Id))
            {
                await folderDao.DeleteFolderAsync(child.Id);

                continue;
            }

            // The type goes first: a folder of a system type cannot be moved. The title is stored by the move
            // itself, so a run that stops between the two statements leaves the title of the folder as it was
            // and the next run composes the same one.
            if (child.FolderType != FolderType.DEFAULT)
            {
                await folderDao.ChangeFolderTypeAsync(await folderDao.GetFolderAsync(child.Id), FolderType.DEFAULT);
            }

            myDocumentsId ??= await folderDao.GetFolderIDUserAsync(true, await GetOutputsOwnerIdAsync(agent));

            List<int> subfolderIds = [];
            List<int> fileIds = [];

            await folderDao.MoveFolderAsync(child.Id, myDocumentsId.Value, AiAgentMigrationTitle.Compose(agent.Title, child.Title), async filesDbContext =>
            {
                var modifiedOn = DateTime.UtcNow;

                await filesDbContext.TouchLegacyAiAgentSubtreeFilesAsync(tenantId, child.Id, modifiedOn);
                await filesDbContext.TouchLegacyAiAgentSubtreeFoldersAsync(tenantId, child.Id, modifiedOn);

                subfolderIds = await filesDbContext.LegacyAiAgentSubtreeFolderIdsAsync(tenantId, child.Id).ToListAsync();
                fileIds = await filesDbContext.LegacyAiAgentSubtreeFileIdsAsync(tenantId, child.Id).ToListAsync();
            });

            await RunSideEffectAsync(tenantId, agent.Id, "the socket event of the moved Chat outputs folder", async () =>
            {
                await socketManager.CreateFolderAsync(await folderDao.GetFolderAsync(child.Id));
            });

            await PublishFolderIndexEventsAsync(tenantId, agent.Id, subfolderIds);
            await PublishFileIndexEventsAsync(tenantId, agent.Id, fileIds);
        }
    }

    private async Task PublishFileIndexEventsAsync(int tenantId, int agentId, IEnumerable<int> fileIds)
    {
        var currentAccount = authContext.CurrentAccount.ID;

        foreach (var fileId in fileIds)
        {
            await RunSideEffectAsync(tenantId, agentId, $"the index event of the moved file {fileId}", () =>
                eventBus.PublishAsync(new FileIndexIntegrationEvent(currentAccount, tenantId) { FileId = fileId, Action = FileIndexAction.UpdateFolders }));
        }
    }

    private async Task PublishFolderIndexEventsAsync(int tenantId, int agentId, IEnumerable<int> folderIds)
    {
        var currentAccount = authContext.CurrentAccount.ID;

        foreach (var folderId in folderIds)
        {
            await RunSideEffectAsync(tenantId, agentId, $"the index event of the moved folder {folderId}", () =>
                eventBus.PublishAsync(new FolderIndexIntegrationEvent(currentAccount, tenantId) { FolderId = folderId, Action = FolderIndexAction.UpdateFolders }));
        }
    }

    private async Task DeleteKnowledgeSubfoldersAsync(IFolderDao<int> folderDao, int tenantId, int agentId)
    {
        List<int> subfolderIds;
        List<int> fileIds;

        await using (var filesDbContext = await dbContextFactory.CreateDbContextAsync())
        {
            var knowledge = await filesDbContext.LegacyAiAgentKnowledgeFolderAsync(tenantId, agentId);
            if (knowledge == null)
            {
                return;
            }

            subfolderIds = await filesDbContext.LegacyAiAgentChildFoldersAsync(tenantId, knowledge.Id).Select(f => f.Id).ToListAsync();
            fileIds = await filesDbContext.LegacyAiAgentNestedFileIdsAsync(tenantId, knowledge.Id).ToListAsync();
        }

        if (subfolderIds.Count == 0)
        {
            return;
        }

        if (fileIds.Count > 0)
        {
            var fileDao = daoFactory.GetFileDao<int>();
            var files = await fileDao.GetFilesAsync(fileIds).ToListAsync();

            await fileDao.DeleteFilesAsync(files.Select(f => KeyValuePair.Create(f.Id, f.GetFileQuotaOwner())));
        }

        foreach (var subfolderId in subfolderIds)
        {
            await folderDao.DeleteFolderAsync(subfolderId);
        }

        logger.InfoKnowledgeSubfoldersDeleted(tenantId, agentId, subfolderIds.Count, fileIds.Count);
    }

    private async Task<Guid> GetOutputsOwnerIdAsync(Folder<int> agent)
    {
        var owner = await userManager.GetUsersAsync(agent.CreateBy);

        return userManager.UserExists(owner) && !userManager.IsSystemUser(owner.Id) && owner.Status != EmployeeStatus.Terminated
            ? owner.Id
            : tenantManager.GetCurrentTenant().OwnerId;
    }

    private async Task CompleteAsync(IFolderDao<int> folderDao, int tenantId, Folder<int> agent, AiAgentConversion conversion)
    {
        var agentId = agent.Id;
        var newAgentId = conversion.AgentId;
        var currentAccount = authContext.CurrentAccount.ID;

        if (agent.SettingsHasLogo)
        {
            await RunSideEffectAsync(tenantId, agentId, "the copy of the logo", async () =>
            {
                var newAgent = await folderDao.GetFolderAsync(newAgentId);

                if (await roomLogoManager.CopyAsync(agent, newAgent))
                {
                    newAgent.SettingsHasLogo = true;
                    await folderDao.SaveFolderAsync(newAgent);
                }
            });
        }

        await RunSideEffectAsync(tenantId, agentId, "the index event of the new agent", () =>
            eventBus.PublishAsync(new FolderIndexIntegrationEvent(currentAccount, tenantId) { FolderId = newAgentId, Action = FolderIndexAction.Index }));

        await RunSideEffectAsync(tenantId, agentId, "the socket event of the new agent", async () =>
        {
            await socketManager.CreateFolderAsync(await folderDao.GetFolderAsync(newAgentId));
        });

        if (!conversion.HasKnowledge)
        {
            await DeleteRoomWithoutKnowledgeAsync(folderDao, tenantId, agentId, agent.SettingsHasLogo);

            return;
        }

        await RunSideEffectAsync(tenantId, agentId, "the index event of the room", () =>
            eventBus.PublishAsync(new FolderIndexIntegrationEvent(currentAccount, tenantId) { FolderId = agentId, Action = FolderIndexAction.Index }));

        await RunSideEffectAsync(tenantId, agentId, "the index event of the deleted Knowledge folder", () =>
            eventBus.PublishAsync(new FolderIndexIntegrationEvent(currentAccount, tenantId) { FolderIds = [conversion.KnowledgeFolderId.Value], Action = FolderIndexAction.Delete }));

        await PublishFileIndexEventsAsync(tenantId, agentId, conversion.KnowledgeFileIds);

        await RunSideEffectAsync(tenantId, agentId, "the socket event of the room", async () =>
        {
            await socketManager.CreateFolderAsync(await folderDao.GetFolderAsync(agentId));
        });
    }

    private async Task DeleteRoomWithoutKnowledgeAsync(IFolderDao<int> folderDao, int tenantId, int roomId, bool hasLogo)
    {
        var deleted = false;

        await RunSideEffectAsync(tenantId, roomId, "the deletion of the room without knowledge files", async () =>
        {
            await folderDao.DeleteFolderAsync(roomId);
            deleted = true;
        });

        if (deleted && hasLogo)
        {
            await RunSideEffectAsync(tenantId, roomId, "the deletion of the logo files of the deleted room", () =>
                roomLogoManager.DeleteLogoFilesAsync(roomId));
        }

        if (!deleted)
        {
            await RunSideEffectAsync(tenantId, roomId, "the index event of the room left without knowledge files", () =>
                eventBus.PublishAsync(new FolderIndexIntegrationEvent(authContext.CurrentAccount.ID, tenantId) { FolderId = roomId, Action = FolderIndexAction.Index }));

            await RunSideEffectAsync(tenantId, roomId, "the socket event of the room left without knowledge files", async () =>
            {
                await socketManager.CreateFolderAsync(await folderDao.GetFolderAsync(roomId));
            });
        }
    }

    private async Task RunSideEffectAsync(int tenantId, int agentId, string effect, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            logger.WarningEffectFailed(e, tenantId, agentId, effect);
        }
    }
}
