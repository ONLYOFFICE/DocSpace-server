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

/// <summary>
/// What a Knowledge room tells of its content; the default value is the one of a room with no website and no file queued
/// for indexing.
/// </summary>
public readonly record struct KnowledgeRoomInfo(VectorizationStatus? VectorizationStatus, int WebsitesCount);

[Scope]
public class AiHubRoomsInfoProvider(
    AiProjectRoomDao aiProjectRoomDao,
    AssignmentsStorage assignmentsStorage,
    ProfileReader profileReader,
    AiGateway aiGateway,
    TenantManager tenantManager,
    GlobalFolderHelper globalFolderHelper)
{
    private static readonly TimeSpan _gatewayTimeout = TimeSpan.FromSeconds(2);

    public async Task<Dictionary<int, int>> GetLinkedProjectsCountsAsync(IEnumerable<FileEntry> entries)
    {
        var roomIds = entries.OfType<Folder<int>>().Where(CarriesLinkedProjectsCount).Select(f => f.Id).ToList();
        if (roomIds.Count == 0)
        {
            return null;
        }

        return await aiProjectRoomDao.GetProjectsCountsAsync(tenantManager.GetCurrentTenantId(), roomIds);
    }

    public static bool CarriesLinkedProjectsCount(Folder<int> folder)
    {
        return folder is { FolderType: FolderType.KnowledgeRoom or FolderType.InstructionsRoom, RootFolderType: FolderType.AiHub };
    }

    public async Task<Dictionary<int, KnowledgeRoomInfo>> GetKnowledgeRoomsInfoAsync(IEnumerable<FileEntry> entries)
    {
        var roomIds = entries.OfType<Folder<int>>().Where(CarriesVectorizationStatus).Select(f => f.Id).ToHashSet();
        if (roomIds.Count == 0)
        {
            return [];
        }

        return AggregateVectorizationStatuses(await aiProjectRoomDao.GetVectorizationStatusesAsync(tenantManager.GetCurrentTenantId(), roomIds));
    }

    public static bool CarriesVectorizationStatus(Folder<int> folder)
    {
        return folder is { FolderType: FolderType.KnowledgeRoom, RootFolderType: FolderType.AiHub };
    }

    public static Dictionary<int, KnowledgeRoomInfo> AggregateVectorizationStatuses(IEnumerable<AiRoomVectorizationStatus> statuses)
    {
        var result = new Dictionary<int, KnowledgeRoomInfo>();

        foreach (var s in statuses)
        {
            var current = result.GetValueOrDefault(s.RoomId);

            result[s.RoomId] = new KnowledgeRoomInfo(
                current.VectorizationStatus is { } status && Weight(status) >= Weight(s.Status) ? status : s.Status,
                current.WebsitesCount + s.WebsitesCount);
        }

        return result;

        static int Weight(VectorizationStatus status) => status switch
        {
            VectorizationStatus.Failed => 2,
            VectorizationStatus.InProgress => 1,
            _ => 0
        };
    }

    public async Task<Dictionary<int, AiSummaryDto>> GetSummariesAsync(IEnumerable<FileEntry> entries)
    {
        var projectIds = entries
            .OfType<Folder<int>>()
            .Where(f => f.FolderType == FolderType.AiProjectRoom)
            .Select(f => f.Id)
            .ToHashSet();

        if (projectIds.Count == 0)
        {
            return new Dictionary<int, AiSummaryDto>();
        }

        var tenantId = tenantManager.GetCurrentTenantId();

        var roomsTask = GetRoomsAsync(tenantId, projectIds);
        var modelsTask = GetModelsAsync(tenantId, projectIds);

        await Task.WhenAll(roomsTask, modelsTask);

        var rooms = await roomsTask;
        var models = await modelsTask;

        return projectIds.ToDictionary(
            id => id,
            id => new AiSummaryDto
            {
                Model = models.GetValueOrDefault(id),
                SkillSets = GetSorted(rooms[id], FolderType.InstructionsRoom),
                KnowledgeBases = GetSorted(rooms[id], FolderType.KnowledgeRoom)
            });
    }

    private async Task<ILookup<int, AiProjectLinkedRoom>> GetRoomsAsync(int tenantId, HashSet<int> projectIds)
    {
        var rooms = await aiProjectRoomDao.GetLinkedRoomsAsync(tenantId, projectIds, await globalFolderHelper.GetFolderAiHubAsync());

        return rooms.ToLookup(r => r.ProjectId);
    }

    public static List<AiSummaryRoomDto> GetSorted(IEnumerable<AiProjectLinkedRoom> rooms, FolderType roomType)
    {
        return
        [
            .. rooms
                .Where(r => r.FolderType == roomType)
                .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(r => r.RoomId)
                .Select(r => new AiSummaryRoomDto { Id = r.RoomId, Title = r.Title })
        ];
    }

    private async Task<Dictionary<int, AiSummaryModelDto>> GetModelsAsync(int tenantId, HashSet<int> projectIds)
    {
        var assigned = await assignmentsStorage.ReadByEntriesAsync(tenantId, ActionType.Chat, projectIds);
        if (assigned.Count == 0)
        {
            return new Dictionary<int, AiSummaryModelDto>();
        }

        if (!aiGateway.Configured)
        {
            return ResolveModels(assigned, false, null);
        }

        return ResolveModels(assigned, true, await ReadNamesAsync(profileReader.ReadAllAsync(tenantId), _gatewayTimeout));
    }

    public static Dictionary<int, AiSummaryModelDto> ResolveModels(IEnumerable<EntryAssignedProfile> assigned, bool fromGateway, IReadOnlyDictionary<Guid, string> gatewayNames)
    {
        var models = new Dictionary<int, AiSummaryModelDto>();

        foreach (var a in assigned)
        {
            if (!fromGateway)
            {
                if (a.ProfileName != null)
                {
                    models.TryAdd(a.EntryId, new AiSummaryModelDto { ProfileId = a.ProfileId, Name = a.ProfileName });
                }
            }
            else if (gatewayNames == null)
            {
                models.TryAdd(a.EntryId, new AiSummaryModelDto { ProfileId = a.ProfileId });
            }
            else if (gatewayNames.TryGetValue(a.ProfileId, out var name))
            {
                models.TryAdd(a.EntryId, new AiSummaryModelDto { ProfileId = a.ProfileId, Name = name });
            }
        }

        return models;
    }

    public static async Task<Dictionary<Guid, string>> ReadNamesAsync(Task<List<Profile>> read, TimeSpan timeout)
    {
        try
        {
            var profiles = await read.WaitAsync(timeout);

            var names = new Dictionary<Guid, string>();
            foreach (var p in profiles)
            {
                names.TryAdd(p.Id, p.Name);
            }

            return names;
        }
        catch (Exception)
        {
            // unknown, not "no model": whatever the failure, the profile ID is kept without a name instead of failing the list
            return null;
        }
    }
}
