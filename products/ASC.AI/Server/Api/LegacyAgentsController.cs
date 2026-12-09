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

namespace ASC.AI.Api;

[Scope]
[ApiEndpoint("ai", Internal = true)]
[AiFeature]
public class LegacyAgentsController(
    FileStorageService fileStorageService,
    FolderDtoHelper folderDtoHelper,
    FileDeleteOperationsManager fileDeleteOperationsManager,
    FileOperationDtoHelper fileOperationDtoHelper,
    GlobalFolderHelper globalFolderHelper,
    FolderContentDtoHelper folderContentDtoHelper,
    FilesMessageService filesMessageService,
    SettingsManager settingsManager,
    ApiDateTimeHelper apiDateTimeHelper,
    RootNewItemsDtoHelper rootNewItemsDtoHelper,
    FileSecurity fileSecurity)
    : ControllerBase
{
    /// <remarks>
    /// Get ai agents
    /// </remarks>
    /// <summary>Get ai agents</summary>
    /// <path>api/2.0/ai/agents</path>
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "Agent information", typeof(FolderContentDto<int>))]
    [SwaggerResponse(400, "A parameter has the wrong type, the `count` is outside its allowed range, the `startIndex` is negative, or `tags` is not a JSON array of strings")]
    [HttpGet("agents")]
    public async Task<FolderContentDto<int>> GetAgents(GetLegacyAgentListRequestDto inDto)
    {
        var parentId = await globalFolderHelper.GetFolderLegacyAiAgentsAsync();

        HashSet<FilterType> filter = [FilterType.LegacyAiRooms];

        IEnumerable<string>? tagNames = null;

        if (!string.IsNullOrEmpty(inDto.Tags))
        {
            try
            {
                tagNames = JsonSerializer.Deserialize<IEnumerable<string>>(inDto.Tags);
            }
            catch (JsonException)
            {
                // the parameter carries a JSON array as a string; anything else - a bare tag name, an array with a
                // number in it - used to end the request as 500. A malformed query value is the caller's mistake: 400,
                // as GET api/2.0/files/rooms answers for the same parameter
                throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(inDto.Tags));
            }
        }

        OrderBy? orderBy = null;
        if (SortedByTypeExtensions.TryParse(inDto.SortBy, true, out var sortBy))
        {
            orderBy = new OrderBy(sortBy, inDto.SortOrder == SortOrder.Ascending);
        }

        var startIndex = inDto.StartIndex;
        var count = inDto.Count;
        var filterValue = inDto.Text;

        var content = await fileStorageService.GetFolderItemsAsync(
            parentId,
            startIndex,
            count,
            filter,
            false,
            inDto.SubjectId,
            Guid.Empty,
            filterValue,
            [],
            true,
            false,
            orderBy,
            SearchArea.AiAgents,
            0,
            inDto.WithoutTags ?? false,
            tagNames,
            inDto.ExcludeSubject ?? false,
            ProviderFilter.None,
            inDto.SubjectOwnerId,
            quotaFilter: inDto.QuotaFilter ?? QuotaFilter.All,
            storageFilter: StorageFilter.None);

        var dto = await folderContentDtoHelper.GetAsync(parentId, content, startIndex, filterValue);

        return dto.NotFoundIfNull();
    }

    /// <remarks>
    /// Creates a legacy AI agent in the legacy AI agents section and returns it. Requires a room admin, a DocSpace admin or the
    /// portal owner. Other callers get 403. At the AI agent limit or on a restricted tariff, a user or a guest gets
    /// 402. It comes instead of the 403 for the user type, not of the other 403s. The call changes data, and a repeated
    /// call creates another agent. The call ignores the members in `share`. To invite them, use
    /// `PUT api/2.0/files/rooms/{id}/share` after this call. The call returns 400 if the body cannot be read, or
    /// `title` is blank or too long. It also returns 400 for a malformed address in `share`, or for more addresses than
    /// the portal allows at once. An AI agent cannot be private, so `private` also returns 400. Nothing is created
    /// then. The call returns 402 if the portal reached the AI agent limit of its plan. It also returns 402 if the
    /// tariff is restricted, as `restricted` of `GET api/2.0/portal/tariff` shows. A logo that does not fit into the
    /// storage quota also returns 402. The call returns 403 if `quota` is set while the AI agent quota is turned off. A
    /// `quota` over the portal limit also returns 403. If `logo.tmpFile` names no uploaded picture, or one already
    /// used, the call returns 404. A `logo.width` or `logo.height` above 2147483647 returns 500.
    /// </remarks>
    /// <summary>Create an ai agent</summary>
    /// <path>api/2.0/ai/agents</path>
    [RaisesWebhook(WebhookTrigger.AgentCreated)]
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "Agent information", typeof(FolderDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title`, `title` is blank or longer than 170 characters, `color` is longer than 6 characters, `cover` is longer than 50 characters or not a known cover, an `email` in `share` is malformed or longer than 255 characters, `share` invites more addresses by email than the portal allows at once, `lifetime` has an unknown `period` or a `value` outside 1-999, the `watermark` text is longer than 255 characters, `logo` has no `tmpFile`, a position outside 0-1280, a size outside 1-1280 or a position outside the uploaded picture, a tag name is empty, or `private` is set")]
    [SwaggerResponse(402, "The portal has reached the AI agent limit of its pricing plan, its tariff is restricted, as `restricted` of `GET api/2.0/portal/tariff` shows, or the logo does not fit into the portal storage quota")]
    [SwaggerResponse(403, "The caller is a user or a guest, `quota` is set while the storage quota for AI agents is turned off or exceeds the portal storage limit, or `logo.tmpFile` is not a picture the caller uploaded")]
    [SwaggerResponse(404, "`logo.tmpFile` names no uploaded picture, or one already used")]
    [HttpPost("agents")]
    public async Task<FolderDto<int>> CreateAgent(CreateLegacyAgentRequestDto inDto)
    {
        var lifetime = inDto.Lifetime.Map();
        lifetime?.StartDate = DateTime.UtcNow;

        var room = await fileStorageService.CreateLegacyAiAgentAsync(
            inDto.Title,
            inDto.Private,
            inDto.Indexing,
            inDto.Quota,
            lifetime,
            inDto.DenyDownload,
            inDto.Watermark,
            inDto.Color,
            inDto.Cover,
            inDto.Tags,
            inDto.Logo,
            inDto.ChatSettings);

        return await folderDtoHelper.GetAsync(room);
    }

    /// <remarks>
    /// Returns one AI agent of the portal by its ID. Requires the right to read the agent. Other callers get 403.
    /// The call also returns 403 if AI is turned off on the portal. It is read-only. If no AI agent has this ID, the
    /// call returns 404. A room or folder that is not an AI agent also returns 404.
    /// </remarks>
    /// <summary>Return an ai agent</summary>
    /// <path>api/2.0/ai/agents/{id}</path>
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "Agent information", typeof(FolderDto<int>))]
    [SwaggerResponse(403, "The caller cannot read the AI agent, or AI is turned off on the portal")]
    [SwaggerResponse(404, "The AI agent is not found")]
    [HttpGet("agents/{id}")]
    public async Task<FolderDto<int>> GetAgentInfo(RoomIdRequestDto<int> inDto)
    {
        var agent = await fileStorageService.GetFolderAsync(inDto.Id);
        if (agent is not { FolderType: FolderType.LegacyAiRoom })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        return await folderDtoHelper.GetAsync(agent);
    }

    /// <remarks>
    /// Updates an ai agent.
    /// </remarks>
    /// <summary>Update an ai agent</summary>
    /// <path>api/2.0/ai/agents/{id}</path>
    [RaisesWebhook(WebhookTrigger.AgentUpdated, When = "on every successful call, even one that changes nothing")]
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "Updated agent information", typeof(FolderDto<int>))]
    [SwaggerResponse(400, "The request body cannot be read or holds a property the room update does not define, `title` is longer than 170 characters, `color` is not six hexadecimal digits, `cover` is longer than 50 characters or not a known cover, `lifetime` has an unknown `period` or a `value` outside 1-999, `logo` has no `tmpFile`, a position outside 0-1280, a size outside 1-1280 or a position outside the uploaded picture, the `watermark` text is longer than 255 characters, or a tag name is empty")]
    [SwaggerResponse(402, "The new logo or watermark image does not fit into the portal storage quota")]
    [SwaggerResponse(403, "The caller may not edit the agent, the agent lies in Trash or in the archive, `quota` exceeds the storage limit of the portal, or `logo.tmpFile` or a relative `watermark.imageUrl` is not an image the caller uploaded")]
    [SwaggerResponse(404, "The AI agent is not found, or the uploaded image named by `logo.tmpFile` or `watermark.imageUrl` no longer exists")]
    [HttpPut("agents/{id}")]
    public async Task<FolderDto<int>> UpdateAgent(UpdateRoomRequestDto<int> inDto)
    {
        var agent = await fileStorageService.GetFolderAsync(inDto.Id);
        if (agent is not { FolderType: FolderType.LegacyAiRoom })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        var room = await fileStorageService.UpdateRoomAsync(inDto.Id, inDto.UpdateRoom);

        return await folderDtoHelper.GetAsync(room);
    }

    /// <remarks>
    /// Removes an ai agent.
    /// </remarks>
    /// <summary>Remove an ai agent</summary>
    /// <path>api/2.0/ai/agents/{id}</path>
    [RaisesWebhook(WebhookTrigger.AgentDeleted, When = "once the queued operation deletes the agent")]
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "File operation", typeof(FileOperationDto))]
    [SwaggerResponse(403, "The caller may not read or delete the agent")]
    [SwaggerResponse(404, "No AI agent has the specified ID")]
    [HttpDelete("agents/{id}")]
    public async Task<FileOperationDto> DeleteAgent(DeleteRoomRequestDto<int> inDto)
    {
        var agent = await fileStorageService.GetFolderAsync(inDto.Id);
        if (agent is not { FolderType: FolderType.LegacyAiRoom })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanDeleteAsync(agent))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        await fileDeleteOperationsManager.Publish([inDto.Id], [], false, !inDto.DeleteRoom.DeleteAfter, true);

        return await fileOperationDtoHelper.GetAsync((await fileDeleteOperationsManager.GetOperationResults()).FirstOrDefault());
    }


    /// <remarks>
    /// Changes the storage quota of the listed AI agents to `quota` bytes and returns them. Requires the right to edit
    /// each listed agent. Other callers get 403. The call changes data, and you can repeat it with the same body.
    /// Agents changed before a refused one keep the new quota. The call skips unknown IDs and IDs that are not whole
    /// numbers. It also changes a listed ordinary room or folder. To return agents to the portal default, use
    /// `PUT internal/ai/agents/resetquota`. If AI or the AI agent quota is turned off, the call returns 403. It also
    /// returns 403 if `quota` exceeds the portal limit. An agent in Trash or the archive also returns 403. If the body
    /// cannot be read or an ID is not a 32-bit integer, the call returns 400.
    /// </remarks>
    /// <summary>
    /// Change the AI agent quota limit
    /// </summary>
    /// <path>api/2.0/ai/agents/agentquota</path>
    /// <collection>list</collection>
    [RaisesWebhook(WebhookTrigger.AgentUpdated, When = "for every listed agent, even when its quota does not change")]
    [RaisesWebhook(WebhookTrigger.RoomUpdated, When = "instead for a listed ID that is an ordinary room, which the operation does not refuse")]
    [RaisesWebhook(WebhookTrigger.SkillSetUpdated, When = "instead for a listed skill set, which the operation does not refuse")]
    [RaisesWebhook(WebhookTrigger.KnowledgeBaseUpdated, When = "instead for a listed knowledge base, which the operation does not refuse")]
    [RaisesWebhook(WebhookTrigger.FolderUpdated, When = "instead for a listed ID that is a folder rather than a room, which the operation does not refuse")]
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "List of AI agents with the detailed information", typeof(IAsyncEnumerable<FolderDto<int>>))]
    [SwaggerResponse(400, "The request body cannot be read, or a number in `roomIds` is not a 32-bit integer")]
    [SwaggerResponse(403, "AI or the storage quota for AI agents is turned off, `quota` exceeds the storage limit of the portal, the caller may not edit a listed agent, or a listed agent is in Trash or the archive")]
    [HttpPut("agents/agentquota")]
    public async IAsyncEnumerable<FolderDto<int>> UpdateAgentsQuota(UpdateRoomsQuotaRequestDto<int> inDto)
    {
        var (agentIntIds, _) = FileOperationsManager.GetIds(inDto.RoomIds);

        var agentNames = new List<string>();

        foreach (var agentId in agentIntIds)
        {
            var agent = await fileStorageService.FolderQuotaChangeAsync(agentId, inDto.Quota);
            if (agent is null)
            {
                continue;
            }

            agentNames.Add(agent.Title);
            yield return await folderDtoHelper.GetAsync(agent);
        }

        if (agentNames.Count == 0)
        {
            yield break;
        }

        if (inDto.Quota >= 0)
        {
            filesMessageService.Send(MessageAction.CustomQuotaPerAiAgentChanged, inDto.Quota.ToString(), agentNames.ToArray());
        }
        else
        {
            filesMessageService.Send(MessageAction.CustomQuotaPerAiAgentDisabled, string.Join(", ", agentNames.ToArray()));
        }
    }

    /// <remarks>
    /// Resets the storage quota of the listed AI agents to the portal default and returns them. Requires the right to
    /// edit each listed agent. Other callers get 403. The call changes data, and you can repeat it with the same body.
    /// Agents reset before a refused one keep the default quota. The call skips unknown IDs and IDs that are not whole
    /// numbers. It also resets a listed ordinary room or folder. If AI or the AI agent quota is turned off, the call
    /// returns 403. An agent in Trash or the archive also returns 403. If the body cannot be read or an ID is not a
    /// 32-bit integer, the call returns 400.
    /// </remarks>
    /// <summary>
    /// Reset the AI agents quota limit
    /// </summary>
    /// <path>api/2.0/ai/agents/resetquota</path>
    /// <collection>list</collection>
    [RaisesWebhook(WebhookTrigger.AgentUpdated, When = "for every listed agent")]
    [RaisesWebhook(WebhookTrigger.RoomUpdated, When = "instead for a listed ID that is an ordinary room, which the operation does not refuse")]
    [RaisesWebhook(WebhookTrigger.SkillSetUpdated, When = "instead for a listed skill set, which the operation does not refuse")]
    [RaisesWebhook(WebhookTrigger.KnowledgeBaseUpdated, When = "instead for a listed knowledge base, which the operation does not refuse")]
    [RaisesWebhook(WebhookTrigger.FolderUpdated, When = "instead for a listed ID that is a folder rather than a room, which the operation does not refuse")]
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "List of AI agents with the detailed information", typeof(IAsyncEnumerable<FolderDto<int>>))]
    [SwaggerResponse(400, "The request body cannot be read, or a number in `roomIds` is not a 32-bit integer")]
    [SwaggerResponse(403, "AI or the storage quota for AI agents is turned off, the caller may not edit a listed agent, or a listed agent is in Trash or the archive")]
    [HttpPut("agents/resetquota")]
    public async IAsyncEnumerable<FolderDto<int>> ResetAgentsQuota(UpdateRoomsRoomIdsRequestDto<int> inDto)
    {
        var (agentIntIds, _) = FileOperationsManager.GetIds(inDto.RoomIds);
        var agentTitles = new List<string>();
        var quotaAiAgentSettings = await settingsManager.LoadAsync<TenantAiAgentQuotaSettings>();

        foreach (var agentId in agentIntIds)
        {
            var agent = await fileStorageService.FolderQuotaChangeAsync(agentId, -2);
            if (agent is null)
            {
                continue;
            }

            agentTitles.Add(agent.Title);

            yield return await folderDtoHelper.GetAsync(agent);
        }

        if (agentTitles.Count == 0)
        {
            yield break;
        }

        filesMessageService.Send(MessageAction.CustomQuotaPerAiAgentDefault, quotaAiAgentSettings.DefaultQuota.ToString(), agentTitles.ToArray());
    }

    /// <remarks>
    /// Returns the room new items.
    /// </remarks>
    /// <summary>Get the room new items</summary>
    /// <path>api/2.0/ai/agents/news</path>
    [Tags("AI / Agents")]
    [SwaggerResponse(200, "List of new items", typeof(List<NewItemsDto<LegacyAgentNewItemsDto>>))]
    [HttpGet("agents/news")]
    public async Task<List<NewItemsDto<LegacyAgentNewItemsDto>>> GetAgentsNewItems()
    {
        var rootId = await globalFolderHelper.FolderLegacyAiAgentsAsync;
        var newItems = await fileStorageService.GetNewRootFilesAsync(rootId);
        var result = new List<NewItemsDto<LegacyAgentNewItemsDto>>();

        foreach (var (key, value) in newItems)
        {
            var date = apiDateTimeHelper.Get(key);
            var items = new List<LegacyAgentNewItemsDto>();

            foreach (var (k, v) in value)
            {
                var item = await rootNewItemsDtoHelper.GetAsync(k, v, (agent, agentItems) =>
                    new LegacyAgentNewItemsDto
                    {
                        Agent = agent,
                        Items = agentItems
                    });
                items.Add(item);
            }

            result.Add(new NewItemsDto<LegacyAgentNewItemsDto> { Date = date, Items = items });
        }

        return result;
    }
}
