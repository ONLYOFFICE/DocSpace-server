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
/// The website to add to a knowledge base.
/// </summary>
/// <example>{"url": "https://partner-portal.example.com/help"}</example>
public class AddKnowledgeWebsiteRequest
{
    /// <summary>
    /// Address of a public web page: an absolute `http` or `https` URL with a host and without a user name, spaces or
    /// control characters, at most 2048 characters without the surrounding spaces.
    /// </summary>
    /// <example>https://partner-portal.example.com/help</example>
    public required string Url { get; set; }
}

/// <summary>
/// Request to add a website to a knowledge base.
/// </summary>
public class AddKnowledgeWebsiteRequestDto
{
    /// <summary>
    /// ID of the knowledge base. Take it from `GET api/2.0/files/rooms` with `searchArea=AiHub`.
    /// </summary>
    /// <example>17001</example>
    [FromRoute(Name = "id")]
    public required int Id { get; set; }

    /// <summary>
    /// The website to add.
    /// </summary>
    [FromBody]
    public required AddKnowledgeWebsiteRequest Website { get; set; }
}
