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

/// <summary>What a login or consent page shows of an app before the user is known.</summary>
[Route("api/2.0/oauth2/clients")]
[Route("api/2.0/clients")]
[AllowAnonymous]
[IdentityProblemFilter]
[DisableResponseWrapper]
public class PublicClientsController(ClientService clientService) : ControllerBase
{
    /// <summary>Get public app information</summary>
    /// <remarks>
    /// Returns what a consent page shows of an app. It carries no secret, redirect addresses, or origins. Anyone can
    /// call it without signing in. The call checks neither the portal nor the creator. It also returns a disabled app.
    /// The call is read-only. For an unknown app id, the call returns 404.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/public/info</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [HttpGet("{clientId}/public/info")]
    [SwaggerResponse(200, "The consent-facing part of the app", typeof(ClientInfoDto))]
    [SwaggerResponse(404, "No app has this id", typeof(ProblemDto))]
    public async Task<IActionResult> GetPublicClientInfo(string clientId)
    {
        return IdentityJson.Result(await clientService.GetPublicInfoAsync(clientId));
    }
}
