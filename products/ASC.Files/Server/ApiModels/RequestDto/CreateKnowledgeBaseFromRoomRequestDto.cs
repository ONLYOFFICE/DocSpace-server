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

namespace ASC.Files.ApiModels.RequestDto;

/// <summary>
/// The parameters of a knowledge base made from a room.
/// </summary>
public class CreateKnowledgeBaseFromRoomRequest : IValidatableObject
{
    private const int RoomTitleMaxLength = 170;

    /// <summary>
    /// The name of the knowledge base to create. The title of the source room is not reused, so pass it here to keep
    /// it; a blank value is rejected.
    /// </summary>
    /// <example>Contracts</example>
    [StringLength(RoomTitleMaxLength)]
    public required string Title { get; set; }

    /// <summary>
    /// Confirms that the knowledge base may be made from a room that protects its content, as `protected` of
    /// `GET api/2.0/files/rooms/{id}/knowledgebase/summary` shows. True starts the job for such a room; false or no
    /// value makes the call refuse it. The value is ignored for a room that is not protected.
    /// </summary>
    /// <example>false</example>
    public bool ConfirmProtected { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            yield return new ValidationResult("A room title cannot be empty or consist of whitespace only.", [nameof(Title)]);
        }
    }
}

/// <summary>
/// Request to make a knowledge base from a room.
/// </summary>
public class CreateKnowledgeBaseFromRoomRequestDto
{
    /// <summary>
    /// ID of the room to take the files from, as `GET api/2.0/files/rooms` lists it.
    /// </summary>
    /// <example>1234</example>
    [FromRoute(Name = "id")]
    public required int Id { get; set; }

    /// <summary>
    /// The parameters of the knowledge base.
    /// </summary>
    [FromBody]
    public required CreateKnowledgeBaseFromRoomRequest KnowledgeBase { get; set; }
}

/// <summary>
/// The job to report on.
/// </summary>
public class KnowledgeBaseCreatingStatusRequestDto
{
    /// <summary>
    /// The job to report on, as `id` of the answer that started it. Without it, every job of the caller is reported.
    /// An ID that is not among the caller's jobs gives an empty list, not an error.
    /// </summary>
    /// <example>3f2a9c1e5b7d4e8fa0c6b1d2e3f4a5b6</example>
    [FromQuery(Name = "id")]
    public string Id { get; set; }
}
