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

namespace ASC.Identity.Api;

/// <summary>The scopes an app may ask for.</summary>
[Route("api/2.0/oauth2/scopes")]
[Route("api/2.0/scopes")]
[SignatureAuthorize]
[IdentityProblemFilter]
[DisableResponseWrapper]
public class ScopesController(ScopeService scopeService) : ControllerBase
{
    /// <summary>List scopes</summary>
    /// <remarks>
    /// Returns every scope an app can ask for. The order is alphabetical, with `openid` last. Any signed-in user can
    /// call it. A request without a valid signature gets 403. The list does not depend on the caller or on the apps.
    /// The call is read-only.
    /// </remarks>
    /// <path>api/2.0/oauth2/scopes</path>
    [HttpGet]
    [SwaggerResponse(200, "The scopes", typeof(List<ScopeDto>))]
    [SwaggerResponse(403, "The request has no valid signature")]
    public async Task<IActionResult> GetScopes()
    {
        return IdentityJson.Result(await scopeService.GetAsync());
    }
}
