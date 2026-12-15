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
/// The progress of the job that makes a knowledge base from a room.
/// </summary>
public class KnowledgeBaseCreatingStatusDto
{
    /// <summary>
    /// The ID of the job. Pass it as `id` to `GET api/2.0/files/rooms/knowledgebase/status` to read this job only.
    /// </summary>
    /// <example>3f2a9c1e5b7d4e8fa0c6b1d2e3f4a5b6</example>
    public required string Id { get; set; }

    /// <summary>
    /// The ID of the room the job takes the files from.
    /// </summary>
    /// <example>1234</example>
    public required int SourceRoomId { get; set; }

    /// <summary>
    /// The ID of the knowledge base the job creates, or -1 when there is no such room.
    /// </summary>
    /// <example>456</example>
    public required int RoomId { get; set; }

    /// <summary>
    /// How far the job has got, in percent. It grows with every file handled and reaches 100 only after a
    /// successful job.
    /// </summary>
    /// <example>75.5</example>
    public required double Progress { get; set; }

    /// <summary>
    /// Why the job failed or stopped, as a text you can show to the user. Null while the job runs and after a
    /// successful one.
    /// </summary>
    /// <example>No file of the room could be copied into the knowledge base</example>
    public string Error { get; set; }

    /// <summary>
    /// Whether the job has ended. True after a success and after a failure alike, so `error` tells the two apart.
    /// </summary>
    /// <example>false</example>
    public required bool IsCompleted { get; set; }

    /// <summary>
    /// The number of files copied into the knowledge base so far.
    /// </summary>
    /// <example>42</example>
    public required int CopiedCount { get; set; }

    /// <summary>
    /// The number of files of the room left out so far: those a knowledge base does not accept, those the caller
    /// may not copy, and those whose copy failed.
    /// </summary>
    /// <example>6</example>
    public required int SkippedCount { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class KnowledgeBaseCreatingStatusDtoMapper
{
    public static KnowledgeBaseCreatingStatusDto Map(this CreateKnowledgeBaseOperation source)
    {
        return source is null ? null : MapOperation(source);
    }

    [MapProperty(nameof(CreateKnowledgeBaseOperation.Percentage), nameof(KnowledgeBaseCreatingStatusDto.Progress))]
    private static partial KnowledgeBaseCreatingStatusDto MapOperation(CreateKnowledgeBaseOperation source);
}
