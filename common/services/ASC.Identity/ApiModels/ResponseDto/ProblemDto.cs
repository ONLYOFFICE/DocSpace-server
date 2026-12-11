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

namespace ASC.Identity.ApiModels.ResponseDto;

/// <summary>The body of a refused request.</summary>
public class ProblemDto
{
    /// <summary>A link to the description of the API's errors.</summary>
    /// <example>https://api.onlyoffice.com/docspace/api-backend/get-started/basic-concepts</example>
    [JsonPropertyName("type")]
    public string Type { get; set; }

    /// <summary>The reason phrase of the status.</summary>
    /// <example>Bad Request</example>
    [JsonPropertyName("title")]
    public string Title { get; set; }

    /// <summary>The HTTP status of the answer.</summary>
    /// <example>400</example>
    [JsonPropertyName("status")]
    public int Status { get; set; }

    /// <summary>What was refused.</summary>
    /// <example>Validation failed</example>
    [JsonPropertyName("detail")]
    public string Detail { get; set; }

    /// <summary>The path of the request.</summary>
    /// <example>/api/2.0/oauth2/clients</example>
    [JsonPropertyName("instance")]
    public string Instance { get; set; }

    /// <summary>The invalid fields of the body; absent when the refusal is not about a field.</summary>
    [JsonPropertyName("errors")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<FieldErrorDto> Errors { get; set; }
}

/// <summary>One invalid field of a request body.</summary>
public class FieldErrorDto
{
    /// <summary>The field as the body names it, e.g. <c>redirect_uris</c>.</summary>
    /// <example>redirect_uris</example>
    [JsonPropertyName("field")]
    public string Field { get; set; }

    /// <summary><c>EmptyFieldError</c>, <c>ErrorName</c>, <c>ErrorPattern</c>, <c>ErrorWrongURL</c> or <c>ErrorInvalidScope</c>.</summary>
    /// <example>ErrorWrongURL</example>
    [JsonPropertyName("code")]
    public string Code { get; set; }

    /// <summary>The reason, in English.</summary>
    /// <example>url collection has invalid entries</example>
    [JsonPropertyName("message")]
    public string Message { get; set; }
}
