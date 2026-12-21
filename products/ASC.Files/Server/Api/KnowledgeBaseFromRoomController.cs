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
public class KnowledgeBaseFromRoomController(
    KnowledgeBaseSourceReader knowledgeBaseSourceReader,
    KnowledgeBaseFromRoomService knowledgeBaseFromRoomService,
    FolderDtoHelper folderDtoHelper,
    FileDtoHelper fileDtoHelper)
    : ApiControllerBase(folderDtoHelper, fileDtoHelper)
{
    /// <remarks>
    /// Returns what a knowledge base made from a room would take and what it would leave out.
    /// Requires `security.CreateKnowledgeBase` of the room to be true for the caller. Other callers get 403.
    /// The call is read-only. Call it before `POST api/2.0/files/rooms/{id}/knowledgebase`.
    /// It counts the files at every depth of the room.
    /// Files in the form filling folders of a Form filling room or a Virtual Data Room are left out.
    /// Each skipped file is counted under one reason.
    /// A file the caller cannot read is neither counted nor listed.
    /// If the caller may not copy or download files of the room, every readable file counts as `noAccess`.
    /// The call reads no more than 2000 files of the room, for no more than 20 seconds.
    /// If it stops before the last file, `complete` is false and the counts cover only the files it looked at.
    /// The `files` list names at most 1000 of the counted files, those with the lowest IDs.
    /// The numbers describe the room at the moment of the call. The job counts again when it copies.
    /// It also returns 403 if AI features are turned off on the portal.
    /// If no room has this id, the call returns 404.
    /// It returns 402 if the tariff of the portal is restricted.
    /// </remarks>
    /// <summary>Get the knowledge base source summary</summary>
    /// <path>api/2.0/files/rooms/{id}/knowledgebase/summary</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The files a knowledge base would take from the room and those it would leave out", typeof(KnowledgeBaseSourceSummaryDto))]
    [SwaggerResponse(402, "The tariff of the portal is restricted, as `restricted` of `GET api/2.0/portal/tariff` shows")]
    [SwaggerResponse(403, "`security.CreateKnowledgeBase` of the room is false for the caller, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No room has this id")]
    [HttpGet("{id}/knowledgeBase/summary")]
    public async Task<KnowledgeBaseSourceSummaryDto> GetKnowledgeBaseSourceSummary(RoomIdRequestDto<int> inDto, CancellationToken cancellationToken)
    {
        var room = await knowledgeBaseSourceReader.GetSourceRoomAsync(inDto.Id);
        var summary = await knowledgeBaseSourceReader.GetSummaryAsync(room, cancellationToken);

        return summary.Map();
    }

    /// <remarks>
    /// Starts a job that makes a knowledge base from a room and returns the progress record of the job.
    /// Requires `security.CreateKnowledgeBase` of the room to be true for the caller. Other callers get 403.
    /// The call queues work. The knowledge base does not exist yet when the response arrives.
    /// Pass `id` of the answer to `GET api/2.0/files/rooms/knowledgebase/status` and repeat it until `isCompleted` is true.
    /// A non-null `error` means that the job failed or stopped. A failed job deletes its copies and the knowledge base.
    /// It keeps the knowledge base if it holds a folder or a file the job did not copy.
    /// The job fails if the room has no eligible file when it runs. It then creates no knowledge base.
    /// The job copies the current version of every eligible file into the root of the knowledge base.
    /// Folders are not kept. A copy whose name is taken gets a free name.
    /// The source room is not changed. Its members, links, tags, logo, and settings are not carried over.
    /// The job skips a file that it cannot copy and counts it in `skippedCount`.
    /// Each copied file is queued for indexing.
    /// Each call starts a new job, even while other jobs of yours are queued or running.
    /// The job checks the AI agent limit again when it creates the knowledge base. Past the limit, it ends with an `error`.
    /// The call returns 400 if the body cannot be read, or if `title` is missing, blank or too long.
    /// It also returns 400 for a protected room without `confirmProtected`.
    /// Call `GET api/2.0/files/rooms/{id}/knowledgebase/summary` first to see whether the room is protected and has eligible files.
    /// It returns 402 if the portal reached the AI agent limit of its plan.
    /// It also returns 402 if the tariff of the portal is restricted.
    /// It also returns 403 if AI features are turned off on the portal.
    /// If no room has this id, the call returns 404.
    /// </remarks>
    /// <summary>Create knowledge base from a room</summary>
    /// <path>api/2.0/files/rooms/{id}/knowledgebase</path>
    [RaisesWebhook(WebhookTrigger.KnowledgeBaseCreated, When = "once the queued job creates the knowledge base")]
    [RaisesWebhook(WebhookTrigger.FileCopied, When = "for each file the queued job copies")]
    [RaisesWebhook(WebhookTrigger.FileDeleted, When = "for each copy a failed job deletes from a knowledge base it keeps")]
    [RaisesWebhook(WebhookTrigger.KnowledgeBaseDeleted, When = "when a failed job deletes the knowledge base it created")]
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The progress record of the new job", typeof(KnowledgeBaseCreatingStatusDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `title`, `title` is blank or longer than 170 characters, or the room is protected and `confirmProtected` is not true")]
    [SwaggerResponse(402, "The portal has reached the AI agent limit of its pricing plan, or its tariff is restricted, as `restricted` of `GET api/2.0/portal/tariff` shows")]
    [SwaggerResponse(403, "`security.CreateKnowledgeBase` of the room is false for the caller, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No room has this id")]
    [HttpPost("{id}/knowledgeBase")]
    public async Task<KnowledgeBaseCreatingStatusDto> CreateKnowledgeBaseFromRoom(CreateKnowledgeBaseFromRoomRequestDto inDto)
    {
        var headers = MessageSettings.GetHttpHeaders(Request)?.ToDictionary(x => x.Key, x => x.Value.ToString());
        var status = await knowledgeBaseFromRoomService.StartAsync(inDto.Id, inDto.KnowledgeBase.Title, inDto.KnowledgeBase.ConfirmProtected, headers);

        return status.Map();
    }

    /// <remarks>
    /// Returns the progress of the jobs that `POST api/2.0/files/rooms/{id}/knowledgebase` started for your account.
    /// Pass `id` to read one job. Without it, the call lists all your jobs, oldest first.
    /// Any signed-in user can call it. The call shows only the jobs of your own account.
    /// The call is read-only. This is the call to poll.
    /// Repeat it until `isCompleted` is true. Then pass `roomId` to `GET api/2.0/files/rooms/{id}` to read the room.
    /// A non-null `error` means that the job failed. The job then deletes the knowledge base and sets `roomId` to -1.
    /// If `roomId` still names a room next to an `error`, the job kept that room.
    /// It keeps a room it cannot delete, or one that holds a folder or a file it did not copy.
    /// From a room it keeps, it deletes the copies it can name. A stopped job may leave some copies.
    /// If the job fails while it creates the knowledge base, `roomId` stays -1, even if the room was saved.
    /// If the worker stops before the job ends, the job deletes nothing. Its record is gone within about 11 minutes.
    /// The record is kept for about 11 minutes after the job ends.
    /// A job that waits in the queue for more than 11 minutes is missing from the list until it ends.
    /// Read with its `id`, it is shown again once it starts.
    /// If you have no job, or none with this `id`, the list is empty.
    /// It returns 403 if AI features are turned off on the portal.
    /// It also returns 402 if the tariff of the portal is restricted.
    /// </remarks>
    /// <summary>Get the knowledge base creation progress</summary>
    /// <path>api/2.0/files/rooms/knowledgebase/status</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The progress records of the caller's jobs, or of the one named by `id`; empty when there is none", typeof(IEnumerable<KnowledgeBaseCreatingStatusDto>))]
    [SwaggerResponse(402, "The tariff of the portal is restricted, as `restricted` of `GET api/2.0/portal/tariff` shows")]
    [SwaggerResponse(403, "The AI features are turned off on the portal")]
    [HttpGet("knowledgeBase/status")]
    public async Task<IEnumerable<KnowledgeBaseCreatingStatusDto>> GetKnowledgeBaseCreatingStatus(KnowledgeBaseCreatingStatusRequestDto inDto)
    {
        var statuses = await knowledgeBaseFromRoomService.GetStatusAsync(inDto.Id);

        return statuses.Select(status => status.Map());
    }
}
