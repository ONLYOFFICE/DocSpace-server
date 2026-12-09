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

namespace ASC.AI.Models.ResponseDto;

public class ChatContextDto
{
    public required AiSettingsDto Config { get; init; }
    public required List<ProfileDto> Profiles { get; init; }
    public required ChatContextScopeDto Global { get; init; }
    public ChatContextScopeDto? Entity { get; init; }
    public ChatContextScopeDto? ContextEntity { get; init; }
    public ThreadDto? Thread { get; init; }
    public List<MessageDto>? Messages { get; init; }
    public WebSearchConfigDto? WebSearch { get; init; }
    public required bool DocumentAgentEnabled { get; init; }
}

public class ChatContextScopeDto
{
    public string? EntityId { get; init; }
    public ChatContextFolderDto? Folder { get; init; }
    public required Dictionary<string, Guid> Assignments { get; init; }
    public PreferencesDto? Preferences { get; init; }
    public required IReadOnlyDictionary<string, ToolPreference> ToolPrefs { get; init; }
    public required List<McpServerDto> McpServers { get; init; }
}

public class ChatContextFolderDto
{
    public required int Id { get; init; }
    public required string Title { get; init; }
    public required int FolderType { get; init; }
    [JsonPropertyName("isAgent")]
    public required bool IsLegacyAgent { get; init; }
    public string? Prompt { get; init; }
    public bool? CanCreate { get; init; }
}
