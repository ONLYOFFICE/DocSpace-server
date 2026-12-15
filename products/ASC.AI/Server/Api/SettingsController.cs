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

namespace ASC.AI.Api;

[Scope]
[ApiEndpoint("ai", Internal = true)]
public class SettingsController(AiSettingsService aiSettingsService) : ControllerBase
{
    /// <remarks>
    /// Sets the embedding provider and its API key that the portal uses to vectorize documents. With `type` set to
    /// `None`, the call removes the provider and its key. For any other type, the call first checks `key` with the
    /// provider. Requires a DocSpace admin. Other callers get 403. The call also returns 403 if AI is turned off on the
    /// portal. An installation with an AI gateway also returns 403. The call changes data, and you can repeat it with
    /// the same body. The call returns 400 if `type` is `PortalAi` or unknown, or `key` is empty. It also returns 400
    /// if the provider refuses `key` or the body cannot be read. If the provider does not answer or fails, the call
    /// returns 502.
    /// </remarks>
    /// <summary>Set the vectorization settings</summary>
    /// <path>api/2.0/ai/config/vectorization</path>
    [Tags("AI / Settings")]
    [SwaggerResponse(200, "Vectorization settings", typeof(VectorizationSettingsDto))]
    [SwaggerResponse(400, "The request body cannot be read, `type` is `PortalAi` or not a known provider type, `key` is empty for a provider, or the provider rejects `key`")]
    [SwaggerResponse(403, "The installation has an AI gateway configured, which manages these settings, the caller is not a DocSpace administrator, or AI is turned off on the portal")]
    [SwaggerResponse(502, "The embedding provider did not answer or answered with an error status (a server error, a limit of the requests, or any other refusal)")]
    [HttpPut("config/vectorization")]
    [AiFeature]
    public async Task<VectorizationSettingsDto> SetVectorizationSettingsAsync(SetEmbeddingConfigRequestDto inDto)
    {
        var settings = await aiSettingsService.SetVectorizationSettingsAsync(inDto.Body.Type, inDto.Body.Key);

        return settings.MapToDto();
    }

    /// <remarks>
    /// Returns the embedding provider that the portal uses to vectorize documents. The answer does not include the API
    /// key. Requires a DocSpace admin. Other callers get 403. The call also returns 403 if AI is turned off on the
    /// portal or the installation has an AI gateway. It is read-only. If `needReset` is true, the stored key cannot be
    /// read. Then set the provider again with `PUT api/2.0/ai/config/vectorization`.
    /// </remarks>
    /// <summary>Get the vectorization settings</summary>
    /// <path>api/2.0/ai/config/vectorization</path>
    [Tags("AI / Settings")]
    [SwaggerResponse(200, "Vectorization settings", typeof(VectorizationSettingsDto))]
    [SwaggerResponse(403, "The installation has an AI gateway configured, which manages these settings, the caller is not a DocSpace administrator, or AI is turned off on the portal")]
    [HttpGet("config/vectorization")]
    [AiFeature]
    public async Task<VectorizationSettingsDto> GetVectorizationSettingsAsync()
    {
        var settings = await aiSettingsService.GetVectorizationSettingsAsync();
        return settings.MapToDto();
    }

    /// <remarks>
    /// Returns the AI module settings.
    /// </remarks>
    /// <summary>Get the AI settings</summary>
    /// <path>api/2.0/ai/config</path>
    [Tags("AI / Settings")]
    [SwaggerResponse(200, "AI settings", typeof(AiSettingsDto))]
    [HttpGet("config")]
    public async Task<AiSettingsDto> GetAiSettingsAsync()
    {
        var settings = await aiSettingsService.GetAiSettingsAsync();
        return settings.MapToDto();
    }

    /// <remarks>
    /// Returns the per-user AI settings.
    /// </remarks>
    /// <summary>Get the user AI settings</summary>
    /// <path>api/2.0/ai/config/user</path>
    [Tags("AI / Settings")]
    [SwaggerResponse(200, "User AI settings", typeof(AiUserSettingsDto))]
    [HttpGet("config/user")]
    public async Task<AiUserSettingsDto> GetAiUserSettingsAsync()
    {
        var settings = await aiSettingsService.GetAiUserSettingsAsync();
        return settings.MapToDto();
    }

    /// <remarks>
    /// Updates the per-user AI settings.
    /// </remarks>
    /// <summary>Set the user AI settings</summary>
    /// <path>api/2.0/ai/config/user</path>
    [Tags("AI / Settings")]
    [SwaggerResponse(200, "User AI settings", typeof(AiUserSettingsDto))]
    [HttpPut("config/user")]
    public async Task<AiUserSettingsDto> SetAiUserSettingsAsync([FromBody] SetAiUserSettingsRequestDto inDto)
    {
        var settings = await aiSettingsService.SetAiUserSettingsAsync(inDto.ChatRecommendedModelVisible);
        return settings.MapToDto();
    }

    /// <remarks>
    /// Returns how tool calls made by the model are approved for the current user. The stored mode applies to every
    /// chat of the user in the portal; while nothing is stored, the default mode is returned. Available to DocSpace
    /// admins, room admins and users; guests are refused.
    /// </remarks>
    /// <summary>Get the tool permission mode</summary>
    /// <path>api/2.0/ai/config/tool-mode</path>
    [Tags("AI / Settings")]
    [SwaggerResponse(200, "Tool permission mode", typeof(ToolPermissionModeDto))]
    [SwaggerResponse(403, "AI is disabled for the portal, or the caller is a guest")]
    [HttpGet("config/tool-mode")]
    [AiFeature]
    public async Task<ToolPermissionModeDto> GetToolPermissionModeAsync()
    {
        var mode = await aiSettingsService.GetToolPermissionModeAsync();
        return new ToolPermissionModeDto { Mode = mode };
    }

    /// <remarks>
    /// Stores how tool calls made by the model are approved for the current user. The mode applies to every chat of the
    /// user in the portal and replaces the one stored before. Available to DocSpace admins, room admins and users; guests
    /// are refused. A value outside the declared members is rejected rather than coerced.
    /// </remarks>
    /// <summary>Set the tool permission mode</summary>
    /// <path>api/2.0/ai/config/tool-mode</path>
    [Tags("AI / Settings")]
    [SwaggerResponse(200, "Tool permission mode", typeof(ToolPermissionModeDto))]
    [SwaggerResponse(400, "The mode is not one of the declared members")]
    [SwaggerResponse(403, "AI is disabled for the portal, or the caller is a guest")]
    [HttpPut("config/tool-mode")]
    [AiFeature]
    public async Task<ToolPermissionModeDto> SetToolPermissionModeAsync(SetToolPermissionModeRequestDto inDto)
    {
        var mode = await aiSettingsService.SetToolPermissionModeAsync(inDto.Body.Mode);
        return new ToolPermissionModeDto { Mode = mode };
    }

    /// <remarks>
    /// The chat service calls this route before it sends a request to a model or search provider with a key the
    /// portal keeps. For the route map of scopes the call is a write, so an OAuth token or an API key that holds
    /// neither `ai:write` nor `*:write` is refused here with 403, as it is on a chat route that stores a message.
    /// The action checks nothing itself and changes nothing: it carries no AI feature check, and who may use the AI
    /// is decided by the calls made after it.
    /// </remarks>
    /// <summary>Check the scope of a model or search provider call</summary>
    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpPost("modelCalls")]
    public IActionResult AuthorizeModelCall()
    {
        return NoContent();
    }
}