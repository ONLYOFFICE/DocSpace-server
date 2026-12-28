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

namespace ASC.Files.Api;

[ConstraintRoute("int")]
[ApiEndpoint(Template = "rooms")]
[AiFeature]
public class AiHubController(
    AiHubService aiHubService,
    AiProjectSourcesDtoMapper aiProjectSourcesDtoMapper,
    AiSkillsDtoMapper aiSkillsDtoMapper,
    AiRoomProjectDtoMapper aiRoomProjectDtoMapper,
    KnowledgeWebsiteDtoMapper knowledgeWebsiteDtoMapper,
    AiAccessibility aiAccessibility,
    ApiContext apiContext,
    FolderDtoHelper folderDtoHelper,
    FileDtoHelper fileDtoHelper)
    : ApiControllerBase(folderDtoHelper, fileDtoHelper)
{
    /// <remarks>
    /// Returns the skill sets and knowledge bases linked to an AI agent as its sources.
    /// Requires read access to the agent. Other callers get 403.
    /// The call is read-only and returns the two kinds of rooms in separate lists.
    /// Both lists are empty when nothing is linked.
    /// If the ID is not an AI agent, the call returns 404.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To link sources, use `POST api/2.0/files/rooms/{id}/sources`.
    /// To unlink them, use `DELETE api/2.0/files/rooms/{id}/sources`.
    /// </remarks>
    /// <summary>Get the AI agent sources</summary>
    /// <path>api/2.0/files/rooms/{id}/sources</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The skill sets and knowledge bases linked to the agent", typeof(AiProjectSourcesDto))]
    [SwaggerResponse(403, "The caller may not read the agent, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No AI agent has this id")]
    [HttpGet("{id}/sources")]
    public async Task<AiProjectSourcesDto> GetProjectSources(RoomIdRequestDto<int> inDto)
    {
        var rooms = await aiHubService.GetSourcesAsync(inDto.Id);

        return await aiProjectSourcesDtoMapper.MapAsync(rooms);
    }

    /// <remarks>
    /// Links skill sets and knowledge bases to an AI agent as its sources.
    /// Every agent member then gets read access to these rooms.
    /// A member with a higher role in a room keeps that role.
    /// Requires the right to manage the agent. Other callers get 403, including members with read access only.
    /// Each listed room must be a skill set or knowledge base the caller can read.
    /// Read access that comes only from a membership of another agent does not count.
    /// If any room fails this check, the call returns 400 and links nothing.
    /// The call changes data and skips rooms that are already linked.
    /// So you can repeat it with the same body.
    /// It returns 400 if `roomIds` is empty or too long.
    /// It also returns 400 if the agent would hold more than 20 rooms of one kind.
    /// If the ID is not an AI agent, the call returns 404.
    /// The call also returns 403 if AI features are turned off on the portal.
    /// To see the linked sources, use `GET api/2.0/files/rooms/{id}/sources`.
    /// </remarks>
    /// <summary>Link sources to an AI agent</summary>
    /// <path>api/2.0/files/rooms/{id}/sources</path>
    [RaisesWebhook(WebhookTrigger.AgentUpdated, When = "for the AI agent, only when the call links a new source")]
    [Tags("Rooms / AI")]
    [SwaggerResponse(204, "The sources are linked")]
    [SwaggerResponse(400, "`roomIds` is empty or longer than 40 items, a room is not an active skill set or knowledge base that the caller can read (read access through another agent does not count), or the agent would hold more than 20 rooms of one kind")]
    [SwaggerResponse(403, "The caller may not edit the agent, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No AI agent has this id")]
    [HttpPost("{id}/sources")]
    public async Task<IActionResult> LinkProjectSources(LinkAiProjectSourcesRequestDto inDto)
    {
        await aiHubService.LinkSourcesAsync(inDto.Id, inDto.Rooms.RoomIds);

        return NoContent();
    }

    /// <remarks>
    /// Unlinks skill sets and knowledge bases from an AI agent.
    /// Agent members then lose the read access that the link gave them.
    /// The rooms themselves do not change.
    /// Requires the right to manage the agent. Other callers get 403, even a manager of the listed rooms.
    /// The call does not check rights on the rooms.
    /// The call changes data and ignores IDs that are not linked to the agent.
    /// So you can repeat it with the same body.
    /// The call returns 400 if `roomIds` is empty or too long.
    /// If the ID is not an AI agent, the call returns 404.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To see the linked sources, use `GET api/2.0/files/rooms/{id}/sources`.
    /// </remarks>
    /// <summary>Unlink sources from an AI agent</summary>
    /// <path>api/2.0/files/rooms/{id}/sources</path>
    [RaisesWebhook(WebhookTrigger.AgentUpdated, When = "for the AI agent, only when the call unlinks a linked source")]
    [Tags("Rooms / AI")]
    [SwaggerResponse(204, "The sources are unlinked")]
    [SwaggerResponse(400, "`roomIds` is empty or longer than 40 items")]
    [SwaggerResponse(403, "The caller may not edit the agent, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No AI agent has this id")]
    [HttpDelete("{id}/sources")]
    public async Task<IActionResult> UnlinkProjectSources(UnlinkAiProjectSourcesRequestDto inDto)
    {
        await aiHubService.UnlinkSourcesAsync(inDto.Id, inDto.Rooms.RoomIds);

        return NoContent();
    }

    /// <remarks>
    /// Returns the skills of a skill set, or of the skill sets linked to an AI agent.
    /// Requires read access to the room or the agent. Other callers get 403.
    /// The call is read-only.
    /// For an agent, it lists the linked skill sets but no knowledge bases.
    /// It sorts the rooms by title, then by ID.
    /// It sorts the skills of a room by file name, then by `id`.
    /// The call lists a room without skills with an empty `skills` list.
    /// An agent without linked skill sets gives an empty `rooms` list.
    /// An unknown ID or another kind of room, such as a knowledge base, returns 404.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To get the skills of several skill sets, use `GET api/2.0/files/rooms/skills`.
    /// </remarks>
    /// <summary>Get the skills of an AI room</summary>
    /// <path>api/2.0/files/rooms/{id}/skills</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The skill sets with their skills", typeof(AiSkillsDto))]
    [SwaggerResponse(403, "The caller may not read the room, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No active skill set or AI agent has this id")]
    [HttpGet("{id}/skills")]
    public async Task<AiSkillsDto> GetRoomSkills(RoomIdRequestDto<int> inDto)
    {
        var rooms = await aiHubService.GetSkillsAsync(inDto.Id);

        return await aiSkillsDtoMapper.MapAsync(rooms);
    }

    /// <remarks>
    /// Returns the skills of several skill sets.
    /// Any signed-in user can call it.
    /// The call is read-only.
    /// It returns only the skill sets that the caller can read.
    /// It leaves out unknown IDs and other kinds of rooms without an error.
    /// Each room appears once, even if its ID repeats.
    /// A room without skills has an empty `skills` list.
    /// The call returns 400 if `roomIds` is empty or has more than 20 items.
    /// It returns 403 if AI features are turned off on the portal.
    /// To get the skills of one room or of an AI agent, use `GET api/2.0/files/rooms/{id}/skills`.
    /// </remarks>
    /// <summary>Get the skills of skill sets</summary>
    /// <path>api/2.0/files/rooms/skills</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The readable skill sets among the requested ones, with their skills", typeof(AiSkillsDto))]
    [SwaggerResponse(400, "`roomIds` is empty or longer than 20 items")]
    [SwaggerResponse(403, "The AI features are turned off on the portal")]
    [HttpGet("skills")]
    public async Task<AiSkillsDto> GetRoomsSkills(GetAiRoomsSkillsRequestDto inDto)
    {
        var rooms = await aiHubService.GetSkillsAsync(inDto.RoomIds);

        return await aiSkillsDtoMapper.MapAsync(rooms);
    }

    /// <remarks>
    /// Returns the AI agents that use a knowledge base or skill set as a source, one page at a time.
    /// Requires read access to the room. Other callers get 403.
    /// The call is read-only.
    /// It lists only the agents the caller created or is a member of, for a DocSpace admin too.
    /// So the list can be shorter than `linkedProjectsCount` of the room, which counts every agent.
    /// The call sorts the agents by title.
    /// The total in the answer counts the listed agents of all pages.
    /// A room that no listed agent uses gives an empty list.
    /// An unknown ID or another kind of room, such as an AI agent, returns 404.
    /// The call returns 400 if `count` or `startIndex` is out of range.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To see the sources of an agent, use `GET api/2.0/files/rooms/{id}/sources`.
    /// </remarks>
    /// <summary>Get the AI agents of a room</summary>
    /// <path>api/2.0/files/rooms/{id}/projects</path>
    /// <collection>list</collection>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "One page of the AI agents that use the room and that the caller may read", typeof(IEnumerable<AiRoomProjectDto>))]
    [SwaggerResponse(400, "`count` is outside its allowed range or `startIndex` is negative")]
    [SwaggerResponse(403, "The caller may not read the room, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No knowledge base or skill set has this id")]
    [HttpGet("{id}/projects")]
    public async Task<IEnumerable<AiRoomProjectDto>> GetRoomProjects(GetAiRoomProjectsRequestDto inDto)
    {
        var (projects, total) = await aiHubService.GetRoomProjectsAsync(inDto.Id, inDto.StartIndex, inDto.Count);

        apiContext.SetCount(projects.Count).SetTotalCount(total);

        var result = new List<AiRoomProjectDto>(projects.Count);

        foreach (var project in projects)
        {
            result.Add(await aiRoomProjectDtoMapper.MapAsync(project));
        }

        return result;
    }

    /// <remarks>
    /// Returns the websites of a knowledge base, one page at a time.
    /// Requires read access to the knowledge base. Other callers get 403.
    /// The call is read-only.
    /// The call keeps only the websites whose address or page title contains `filterValue`, case-insensitive.
    /// The total in the answer counts the matching websites of all pages.
    /// A `sortBy` of `AZ` sorts by page title. A website without a page title takes its address without `http://` or `https://`.
    /// A `sortBy` of `Author` sorts by the ID of the account that added the website.
    /// Any other file sort field, such as `Size`, sorts by the time the website was added.
    /// Websites with equal values are then ordered by their IDs, in the same direction.
    /// With `sortBy` and without `sortOrder`, the call sorts in ascending order.
    /// Without `sortBy` and `sortOrder`, the newest websites come first.
    /// A knowledge base without websites gives an empty list.
    /// The call returns 400 if `count` or `startIndex` is out of range, or `sortBy` is not a file sort field.
    /// If the ID is not a knowledge base, the call returns 404.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To add a website, use `POST api/2.0/files/rooms/{id}/websites`.
    /// </remarks>
    /// <summary>Get the knowledge base websites</summary>
    /// <path>api/2.0/files/rooms/{id}/websites</path>
    /// <collection>list</collection>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "One page of the websites of the knowledge base", typeof(IEnumerable<KnowledgeWebsiteDto>))]
    [SwaggerResponse(400, "`count` is outside its allowed range, `startIndex` is negative, or `sortBy` is not a file sort field")]
    [SwaggerResponse(403, "The caller may not read the knowledge base, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No knowledge base has this id")]
    [HttpGet("{id}/websites")]
    public async Task<IEnumerable<KnowledgeWebsiteDto>> GetKnowledgeWebsites(GetKnowledgeWebsitesRequestDto inDto)
    {
        var sortBy = SortedByType.DateAndTime;
        if (!string.IsNullOrEmpty(inDto.SortBy) && !(SortedByTypeExtensions.TryParse(inDto.SortBy, true, out sortBy) && SortedByTypeExtensions.IsDefined(sortBy)))
        {
            throw new ArgumentException(FilesCommonResource.ErrorMessage_BadRequest, nameof(inDto.SortBy));
        }

        var isAsc = inDto.SortOrder is { } sortOrder ? sortOrder == SortOrder.Ascending : !string.IsNullOrEmpty(inDto.SortBy);

        var (room, websites, total) = await aiHubService.GetKnowledgeWebsitesAsync(inDto.Id, inDto.StartIndex, inDto.Count, new OrderBy(sortBy, isAsc), inDto.Text);

        apiContext.SetCount(websites.Count).SetTotalCount(total);

        return await knowledgeWebsiteDtoMapper.MapAsync(room, websites);
    }

    /// <remarks>
    /// Adds the address of a public web page to a knowledge base and returns the new website.
    /// The portal checks the host in DNS but does not request the address itself.
    /// The page is then read through the portal's web-search provider and indexed in the background.
    /// Once it is indexed, an AI chat that uses the knowledge base can find its text.
    /// The call returns the website with `vectorizationStatus` `InProgress`.
    /// If the indexing cannot be queued, the portal sets `Failed`. If that also fails, the website stays `InProgress`.
    /// To see the result, repeat `GET api/2.0/files/rooms/{id}/websites` until the status is `Completed` or `Failed`.
    /// A website whose indexing stops without finishing stays `InProgress`, so limit the number of repeats.
    /// The portal does not repeat a failed or stopped indexing.
    /// To repeat it, use `POST api/2.0/files/rooms/{id}/websites/vectorization`.
    /// The website's `security.Vectorization` flag tells when that call is possible.
    /// Requires `security.CreateWebsite` of the knowledge base to be true for the caller. Other callers get 403.
    /// It needs the right to create content there, with vectorization and web search turned on.
    /// The call changes data, and a repeated call with the same address returns 409.
    /// It removes the spaces around the address and compares the rest exactly.
    /// So two spellings of one page are two websites.
    /// The call returns 400 for a missing, empty, or too long address.
    /// An address that is not an absolute `http` or `https` URL with a host also returns 400.
    /// User names, spaces, and control characters also return 400.
    /// A host that does not exist also returns 400.
    /// A private, loopback, or other blocked host address also returns 400.
    /// This includes a host name that resolves to such an address.
    /// If DNS fails or takes over 3 seconds, the call returns 400 and adds nothing.
    /// If the ID is not a knowledge base, the call returns 404.
    /// It also returns 404 if the knowledge base is deleted during the call.
    /// It also returns 403 if AI features are turned off on the portal.
    /// </remarks>
    /// <summary>Add a knowledge base website</summary>
    /// <path>api/2.0/files/rooms/{id}/websites</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The website added to the knowledge base", typeof(KnowledgeWebsiteDto))]
    [SwaggerResponse(400, "The address is missing, empty, longer than 2048 characters without the surrounding spaces, not an absolute http or https URL with a host, or holds a user name, a space or a control character, or its host does not exist, could not be checked in DNS, or is or resolves to an address the portal blocks")]
    [SwaggerResponse(403, "The caller may not create content in the knowledge base, or vectorization, web search or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No knowledge base has this id, or it was deleted during the call")]
    [SwaggerResponse(409, "The knowledge base already holds this address")]
    [HttpPost("{id}/websites")]
    public async Task<KnowledgeWebsiteDto> AddKnowledgeWebsite(AddKnowledgeWebsiteRequestDto inDto)
    {
        var (room, website) = await aiHubService.AddKnowledgeWebsiteAsync(inDto.Id, inDto.Website.Url);
        if (website is null)
        {
            throw new CustomHttpException(HttpStatusCode.Conflict, FilesCommonResource.ErrorMessage_KnowledgeWebsiteExists);
        }

        return await knowledgeWebsiteDtoMapper.MapAsync(room, website);
    }

    /// <remarks>
    /// Queues the indexing of knowledge base websites again, and returns them.
    /// This works for a website that is `Failed`, or `InProgress` while nothing is indexing it.
    /// The call skips any other listed website without an error and returns it unchanged.
    /// The website's `security.Vectorization` flag tells whether the call would queue it.
    /// Each queued page is read again through the portal's web-search provider and indexed in the background.
    /// The call returns the listed websites ordered by ID, each in the state the call left it in.
    /// It leaves out a website deleted during the call.
    /// A queued website has `vectorizationStatus` `InProgress`.
    /// If its indexing cannot be queued, the portal sets `Failed`. If that also fails, the website stays `InProgress`.
    /// To see the result, repeat `GET api/2.0/files/rooms/{id}/websites` until the status is `Completed` or `Failed`.
    /// A website whose indexing stops without finishing stays `InProgress`, so limit the number of repeats.
    /// Requires `security.CreateWebsite` of the knowledge base to be true for the caller. Other callers get 403.
    /// It needs the right to create content there, with vectorization and web search turned on.
    /// The call changes data. A repeated call skips a website whose new indexing has started or ended `Completed`.
    /// The call returns 400 if `websiteIds` is missing, null, empty, or has more than 100 IDs. A repeated ID counts once.
    /// If the knowledge base does not hold one of the listed websites, the call returns 404 and queues none.
    /// This includes a deleted website.
    /// If the ID is not a knowledge base, the call returns 404.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To find website IDs, use `GET api/2.0/files/rooms/{id}/websites`.
    /// </remarks>
    /// <summary>Index knowledge base websites again</summary>
    /// <path>api/2.0/files/rooms/{id}/websites/vectorization</path>
    /// <collection>list</collection>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The listed websites, the ones the call could index again queued", typeof(IEnumerable<KnowledgeWebsiteDto>))]
    [SwaggerResponse(400, "The request body cannot be read, or `websiteIds` is missing, null, empty or longer than 100 items")]
    [SwaggerResponse(403, "The caller may not create content in the knowledge base, or vectorization, web search or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No knowledge base has this id, or it does not hold one of the listed websites")]
    [HttpPost("{id}/websites/vectorization")]
    public async Task<IEnumerable<KnowledgeWebsiteDto>> RetryKnowledgeWebsitesVectorization(RetryKnowledgeWebsitesVectorizationRequestDto inDto)
    {
        var (room, websites) = await aiHubService.RetryKnowledgeWebsitesVectorizationAsync(inDto.Id, inDto.Websites.WebsiteIds);

        return await knowledgeWebsiteDtoMapper.MapAsync(room, websites);
    }

    /// <remarks>
    /// Deletes a website from a knowledge base.
    /// Only the room owner, a room manager, or the account that added the website can call it. Other callers get 403.
    /// Without managing the room, that account also needs the right to create content there.
    /// That right needs vectorization turned on.
    /// The call changes data and cannot be undone. A repeated call returns 404.
    /// The indexed text of the page is deleted in the background. Until then, an AI chat can still find it.
    /// If that delete fails, a background pass repeats it.
    /// A `websiteId` the knowledge base does not hold returns 404, including a website of another knowledge base.
    /// If the ID is not a knowledge base, the call returns 404.
    /// It also returns 403 if AI features are turned off on the portal.
    /// The response body is empty.
    /// To find the ID of a website, use `GET api/2.0/files/rooms/{id}/websites`.
    /// </remarks>
    /// <summary>Delete a knowledge base website</summary>
    /// <path>api/2.0/files/rooms/{id}/websites/{websiteId}</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The website is deleted; the body is empty")]
    [SwaggerResponse(403, "The caller does not manage the knowledge base and either did not add the website or may no longer create content in it, may not read the knowledge base, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No knowledge base has this id, or it holds no website with this id")]
    [HttpDelete("{id}/websites/{websiteId:int}")]
    public async Task DeleteKnowledgeWebsite(DeleteKnowledgeWebsiteRequestDto inDto)
    {
        await aiHubService.DeleteKnowledgeWebsiteAsync(inDto.Id, inDto.WebsiteId);
    }

    /// <remarks>
    /// Returns the AI model selected for the chat of an AI agent, as the ID of an AI model profile.
    /// Requires read access to the agent. Other callers get 403.
    /// The call is read-only and returns only the agent's own choice.
    /// If `profileId` is null, the chat uses the portal-wide model, which this call does not return.
    /// If the ID is not an AI agent, the call returns 404.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To change the model, use `PUT api/2.0/files/rooms/{id}/model`.
    /// </remarks>
    /// <summary>Get the AI agent model</summary>
    /// <path>api/2.0/files/rooms/{id}/model</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The AI model profile selected for the agent, or null when none is selected", typeof(AiProjectModelDto))]
    [SwaggerResponse(403, "The caller may not read the agent, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No AI agent has this id")]
    [HttpGet("{id}/model")]
    public async Task<AiProjectModelDto> GetProjectModel(RoomIdRequestDto<int> inDto)
    {
        var profile = await aiHubService.GetModelAsync(inDto.Id);

        return profile.Map();
    }

    /// <remarks>
    /// Selects the AI model that answers in the chat of an AI agent.
    /// The new choice replaces the previous one for every agent member.
    /// Requires the right to manage the agent. Other callers get 403. Members with read access only also get 403.
    /// The call changes data, and a repeated call with the same body changes nothing.
    /// No call clears the selection or returns the agent to the portal-wide model.
    /// The call returns 400 for an invalid body or an unknown `profileId`.
    /// It also returns 400 if the profile serves only other tasks, such as image generation.
    /// If the ID is not an AI agent, the call returns 404.
    /// The call also returns 403 if AI features are turned off on the portal.
    /// </remarks>
    /// <summary>Set the AI agent model</summary>
    /// <path>api/2.0/files/rooms/{id}/model</path>
    [RaisesWebhook(WebhookTrigger.AgentUpdated, When = "for the AI agent, only when the call selects another model")]
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The AI model profile now selected for the agent", typeof(AiProjectModelDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `profileId`, the portal has no AI model profile with this id, or the profile cannot be used for chat")]
    [SwaggerResponse(403, "The caller may not edit the agent, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No AI agent has this id")]
    [HttpPut("{id}/model")]
    public async Task<AiProjectModelDto> SetProjectModel(UpdateAiProjectModelRequestDto inDto)
    {
        var profile = await aiHubService.SetModelAsync(inDto.Id, inDto.Model.ProfileId);

        return profile.Map();
    }

    /// <remarks>
    /// Returns the artifacts of a thread of an AI agent, one page at a time.
    /// They are the files that the chat tools created in the thread.
    /// Requires read access to the agent. Other callers get 403.
    /// Only the author of the thread sees these files.
    /// The call is read-only.
    /// The total in the answer counts the files of all pages.
    /// A thread with no artifacts yet gives an empty list.
    /// Without a valid `sortBy`, the call uses the saved default order of the account.
    /// The call returns 404 for an unknown AI agent or thread.
    /// A thread of another user also returns 404, even to the agent owner or a DocSpace admin.
    /// The call returns 400 if `count` or `startIndex` is out of range.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To get the files the user sent with the messages of the thread, use `GET api/2.0/files/rooms/{id}/threads/{threadId}/attachments`.
    /// </remarks>
    /// <summary>Get the AI thread artifacts</summary>
    /// <path>api/2.0/files/rooms/{id}/threads/{threadId}/artifacts</path>
    /// <collection>list</collection>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The artifacts of the thread", typeof(IEnumerable<FileDto<int>>))]
    [SwaggerResponse(400, "`count` is outside its allowed range or `startIndex` is negative")]
    [SwaggerResponse(403, "The caller may not read the agent, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No AI agent has this id, or it has no such thread of the caller")]
    [HttpGet("{id}/threads/{threadId:guid}/artifacts")]
    public async Task<IEnumerable<FileDto<int>>> GetThreadArtifacts(GetAiThreadFilesRequestDto inDto)
    {
        return await GetThreadFilesAsync(ThreadFolderKind.Artifacts, inDto);
    }

    /// <remarks>
    /// Returns the attachments of a thread of an AI agent, one page at a time.
    /// They are the files that the user sent with the messages of the thread.
    /// Requires read access to the agent. Other callers get 403.
    /// Only the author of the thread sees these files.
    /// The call is read-only.
    /// The total in the answer counts the files of all pages.
    /// A thread with no attachments yet gives an empty list.
    /// Without a valid `sortBy`, the call uses the saved default order of the account.
    /// The call returns 404 for an unknown AI agent or thread.
    /// A thread of another user also returns 404, even to the agent owner or a DocSpace admin.
    /// The call returns 400 if `count` or `startIndex` is out of range.
    /// It also returns 403 if AI features are turned off on the portal.
    /// To get the files the chat tools created in the thread, use `GET api/2.0/files/rooms/{id}/threads/{threadId}/artifacts`.
    /// </remarks>
    /// <summary>Get the AI thread attachments</summary>
    /// <path>api/2.0/files/rooms/{id}/threads/{threadId}/attachments</path>
    /// <collection>list</collection>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The attachments of the thread", typeof(IEnumerable<FileDto<int>>))]
    [SwaggerResponse(400, "`count` is outside its allowed range or `startIndex` is negative")]
    [SwaggerResponse(403, "The caller may not read the agent, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No AI agent has this id, or it has no such thread of the caller")]
    [HttpGet("{id}/threads/{threadId:guid}/attachments")]
    public async Task<IEnumerable<FileDto<int>>> GetThreadAttachments(GetAiThreadFilesRequestDto inDto)
    {
        return await GetThreadFilesAsync(ThreadFolderKind.Attachments, inDto);
    }

    private async Task<IEnumerable<FileDto<int>>> GetThreadFilesAsync(ThreadFolderKind kind, GetAiThreadFilesRequestDto inDto)
    {
        var orderBy = SortedByTypeExtensions.TryParse(inDto.SortBy, true, out var sortBy)
            ? new OrderBy(sortBy, inDto.SortOrder == SortOrder.Ascending)
            : null;

        var threadFiles = await aiHubService.GetThreadFilesAsync(inDto.Id, inDto.ThreadId, kind, orderBy, inDto.Text, inDto.StartIndex, inDto.Count);

        var aiStatus = await aiAccessibility.GetStatusAsync();
        var files = new List<FileDto<int>>(threadFiles.Files.Count);
        foreach (var file in threadFiles.Files)
        {
            files.Add(await _fileDtoHelper.GetAsync(file, contextFolder: threadFiles.Folder, aiStatus: aiStatus));
        }

        apiContext.SetCount(files.Count).SetTotalCount(threadFiles.Total);

        return files;
    }
}
