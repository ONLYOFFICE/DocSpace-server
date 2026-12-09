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
    FolderDtoHelper folderDtoHelper,
    FileDtoHelper fileDtoHelper)
    : ApiControllerBase(folderDtoHelper, fileDtoHelper)
{
    /// <remarks>
    /// Returns what a knowledge base made from a room would take and what it would leave out.
    /// Requires `security.CreateKnowledgeBase` of the room to be true for the caller. Other callers get 403.
    /// The call is read-only. Call it before `POST api/2.0/files/rooms/{id}/knowledgebase`.
    /// It counts the files at every depth of the room.
    /// The system folders of a form filling room and the trash are left out.
    /// Each skipped file is counted under one reason.
    /// A file the caller may not copy counts as `noAccess`, whatever its format and size.
    /// The numbers describe the room at the moment of the call. The job counts again when it copies.
    /// It also returns 403 if AI features are turned off on the portal.
    /// If no room has this id, the call returns 404.
    /// </remarks>
    /// <summary>Get the knowledge base source summary</summary>
    /// <path>api/2.0/files/rooms/{id}/knowledgebase/summary</path>
    [Tags("Rooms / AI")]
    [SwaggerResponse(200, "The files a knowledge base would take from the room and those it would leave out", typeof(KnowledgeBaseSourceSummaryDto))]
    [SwaggerResponse(403, "`security.CreateKnowledgeBase` of the room is false for the caller, or the AI features are turned off on the portal")]
    [SwaggerResponse(404, "No room has this id")]
    [HttpGet("{id}/knowledgeBase/summary")]
    public async Task<KnowledgeBaseSourceSummaryDto> GetKnowledgeBaseSourceSummary(RoomIdRequestDto<int> inDto)
    {
        var room = await knowledgeBaseSourceReader.GetSourceRoomAsync(inDto.Id);
        var summary = await knowledgeBaseSourceReader.GetSummaryAsync(room);

        return summary.Map();
    }
}
