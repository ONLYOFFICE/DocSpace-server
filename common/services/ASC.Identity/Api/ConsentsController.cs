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

/// <summary>What the user named by the signature granted to apps. Open to every role, a guest included.</summary>
[Route("api/2.0/oauth2/clients")]
[Route("api/2.0/clients")]
[SignatureAuthorize]
[IdentityProblemFilter]
[DisableResponseWrapper]
public class ConsentsController(ConsentService consentService) : ControllerBase
{
    private const string NoSignature = "The request has no valid signature";

    private SignatureCaller Caller => User.GetSignatureCaller();

    /// <summary>List the caller's consents</summary>
    /// <remarks>
    /// Returns one page of the consents the caller gave, last changed first. Each consent carries its app. Any
    /// signed-in user can call it. A request without a valid signature gets 403. The caller sees only their own
    /// consents. The call is read-only. The page size has to be sent. The call returns 400 if the limit is missing or
    /// outside 1 to 50. A moment that is not a date-time also returns 400.
    /// </remarks>
    /// <param name="limit">The page size, 1 to 50.</param>
    /// <param name="lastModifiedOn">The <c>last_modified_on</c> of the previous page, an ISO 8601 date-time.</param>
    /// <path>api/2.0/oauth2/clients/consents</path>
    [HttpGet("consents")]
    [SwaggerResponse(200, "The page; its data is empty when the caller has given no consent", typeof(ConsentPageDto))]
    [SwaggerResponse(400, "The limit is missing or outside 1 to 50, or the moment is not a date-time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> GetConsents(
        [FromQuery(Name = "limit")] string limit,
        [FromQuery(Name = "last_modified_on")] string lastModifiedOn)
    {
        var page = await consentService.GetAsync(Caller, PageRequest.Limit(limit), PageRequest.Moment(lastModifiedOn, "last_modified_on"));

        return IdentityJson.Result(page);
    }

    /// <summary>Revoke a consent</summary>
    /// <remarks>
    /// Deletes what the caller granted an app, with the tokens issued on it. The app and other users' consents stay.
    /// Any signed-in user can call it. A request without a valid signature gets 403. It cannot be undone. A repeated
    /// call returns 200, as does a call for an app the caller gave no consent.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/revoke</path>
    [HttpDelete("{clientId}/revoke")]
    [SwaggerResponse(200, "The caller has no consent for the app; the body is empty")]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> RevokeUserClient(string clientId)
    {
        await consentService.RevokeAsync(Caller, clientId);

        return Ok();
    }
}
