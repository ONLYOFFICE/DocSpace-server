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


namespace ASC.Files.Core.ApiModels.ResponseDto;

/// <summary>
/// What an AI project works with: its own chat model and the rooms linked to it.
/// </summary>
/// <example>{"model": {"profileId": "0198b6a2-6c1e-7f3a-9d42-5e8c1b7a2f10", "name": "GPT-4.1"}, "skillSets": [{"id": 17001, "title": "Brand voice"}], "knowledgeBases": [{"id": 17005, "title": "Product docs"}]}</example>
public class AiSummaryDto
{
    /// <summary>
    /// The chat model chosen for the project itself. Null when the project has no model of its own and chats with the
    /// portal's default one, and also when the model chosen for it is no longer available, so that the project chats
    /// with the default one as well. While the list of available models cannot be read, a model of its own is reported
    /// with a null `name`, whether it is still available or not.
    /// </summary>
    public AiSummaryModelDto Model { get; set; }

    /// <summary>
    /// The Instructions rooms linked to the project, all of them, sorted by title and then by ID. Empty when no
    /// Instructions room is linked.
    /// </summary>
    /// <example>[{"id": 17001, "title": "Brand voice"}]</example>
    public List<AiSummaryRoomDto> SkillSets { get; set; }

    /// <summary>
    /// The Knowledge rooms linked to the project, all of them, sorted by title and then by ID. Empty when no Knowledge
    /// room is linked.
    /// </summary>
    /// <example>[{"id": 17005, "title": "Product docs"}]</example>
    public List<AiSummaryRoomDto> KnowledgeBases { get; set; }
}

/// <summary>
/// The chat model chosen for an AI project.
/// </summary>
public class AiSummaryModelDto
{
    /// <summary>
    /// ID of the AI profile of the model, the one `GET api/2.0/files/rooms/{id}/model` reports for the project.
    /// </summary>
    /// <example>0198b6a2-6c1e-7f3a-9d42-5e8c1b7a2f10</example>
    public Guid ProfileId { get; set; }

    /// <summary>
    /// The display name of the model. Null when the list of available models could not be read, because of an error
    /// or no answer within the wait; the profile ID is reported all the same.
    /// </summary>
    /// <example>GPT-4.1</example>
    public string Name { get; set; }
}

/// <summary>
/// A room linked to an AI project.
/// </summary>
public class AiSummaryRoomDto
{
    /// <summary>
    /// ID of the room.
    /// </summary>
    /// <example>17001</example>
    public int Id { get; set; }

    /// <summary>
    /// Title of the room.
    /// </summary>
    /// <example>Brand voice</example>
    public string Title { get; set; }
}
