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
    /// The number of files the knowledge base would take, at any depth of the room. Zero means that the knowledge
    /// base cannot be made from this room.
    /// </summary>
    /// <example>42</example>
    public required int EligibleCount { get; set; }

    /// <summary>
    /// The total size of the files the knowledge base would take, in bytes. Indexing spends AI credits in proportion
    /// to it.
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
    /// The number of files the calling account may not copy or download. They are counted here whatever their
    /// format and size.
    /// </summary>
    /// <example>0</example>
    public required int NoAccess { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class KnowledgeBaseSourceSummaryDtoMapper
{
    public static partial KnowledgeBaseSourceSummaryDto Map(this KnowledgeBaseSourceSummary source);
}
