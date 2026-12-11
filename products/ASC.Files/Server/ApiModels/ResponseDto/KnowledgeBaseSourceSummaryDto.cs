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
/// What a knowledge base made from a room would take from it and what it would leave out.
/// </summary>
public class KnowledgeBaseSourceSummaryDto
{
    /// <summary>
    /// The number of files the knowledge base would take, at any depth of the room. Zero with `complete` true means
    /// that the knowledge base cannot be made from this room.
    /// </summary>
    /// <example>42</example>
    public required int EligibleCount { get; set; }

    /// <summary>
    /// The total size of the files the knowledge base would take, in bytes.
    /// </summary>
    /// <example>10485760</example>
    public required long EligibleSize { get; set; }

    /// <summary>
    /// The files the knowledge base would leave out, counted by the reason. A file with several reasons is counted
    /// once.
    /// </summary>
    public required KnowledgeBaseSkippedFilesDto Skipped { get; set; }

    /// <summary>
    /// Whether the room protects its content with a watermark, a download restriction or the Virtual Data Room type.
    /// The knowledge base keeps none of them, so `POST api/2.0/files/rooms/{id}/knowledgebase` asks for
    /// `confirmProtected` when this is true.
    /// </summary>
    /// <example>false</example>
    public required bool Protected { get; set; }

    /// <summary>
    /// The files the counts above are made of, at any depth of the room, each with the decision for it: the files
    /// the knowledge base would take and those it would leave out. Lets a client name the files instead of only
    /// counting them. It holds at most 1000 of them, those with the lowest IDs; when the counts add up to more, the
    /// rest are counted but not listed. The job decides again when it runs, so a file changed in between may land on
    /// the other side.
    /// </summary>
    /// <example>[{"id": 10245, "title": "Annual report 2025.pdf", "reason": "None"}, {"id": 10246, "title": "Site plan.png", "reason": "UnsupportedFormat"}]</example>
    public required List<KnowledgeBaseSourceFileDto> Files { get; set; }

    /// <summary>
    /// Whether the counts cover every file of the room. False when the call stopped before the last file: it looks at
    /// no more than 2000 files and counts for no more than 20 seconds. The counts then cover only the files it looked
    /// at, and the job, which reads the whole room, may take more.
    /// </summary>
    /// <example>true</example>
    public required bool Complete { get; set; }
}

/// <summary>
/// A file of the source room and whether a knowledge base made from the room would take it.
/// </summary>
public class KnowledgeBaseSourceFileDto
{
    /// <summary>
    /// The ID of the file in the room.
    /// </summary>
    /// <example>10245</example>
    public required int Id { get; set; }

    /// <summary>
    /// The title of the file, with its extension.
    /// </summary>
    /// <example>Annual report 2025.pdf</example>
    public required string Title { get; set; }

    /// <summary>
    /// `None` when the knowledge base would take the file; otherwise the one reason it would leave the file out,
    /// the first that applies in this order: `NoAccess` (the calling account may read it but may not copy or download
    /// files of the room), `UnsupportedFormat` (a knowledge base does not index the format), `TooLarge` (over the size
    /// limit of a knowledge base). Each file is counted under this reason in `skipped`.
    /// </summary>
    /// <example>TooLarge</example>
    [JsonConverter(typeof(JsonStringEnumConverter<KnowledgeBaseSkipReason>))]
    public required KnowledgeBaseSkipReason Reason { get; set; }
}

/// <summary>
/// The files of a room that a knowledge base would leave out, by the reason.
/// </summary>
public class KnowledgeBaseSkippedFilesDto
{
    /// <summary>
    /// The number of files in a format that a knowledge base does not index.
    /// </summary>
    /// <example>5</example>
    public required int UnsupportedFormat { get; set; }

    /// <summary>
    /// The number of files in an indexed format that are over the size limit of a knowledge base.
    /// </summary>
    /// <example>1</example>
    public required int TooLarge { get; set; }

    /// <summary>
    /// The number of files the calling account may read in a room whose files it may not copy or download. They are
    /// counted here whatever their format and size. A file the account may not read is not counted anywhere.
    /// </summary>
    /// <example>0</example>
    public required int NoAccess { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class KnowledgeBaseSourceSummaryDtoMapper
{
    public static partial KnowledgeBaseSourceSummaryDto Map(this KnowledgeBaseSourceSummary source);
}
