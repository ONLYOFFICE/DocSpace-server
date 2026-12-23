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

/// <summary>The OAuth 2.0 apps of the portal named by the caller's signature.</summary>
[Route("api/2.0/oauth2/clients")]
[Route("api/2.0/clients")]
[SignatureAuthorize(SignatureRole.Admin, SignatureRole.User)]
[IdentityProblemFilter]
[DisableResponseWrapper]
public class ClientsController(ClientService clientService) : ControllerBase
{
    private const int DefaultLimit = 30;
    private const string NoSignature = "The request has no valid signature, or the signature is a guest's";
    private const string ClientNotFound = "No app with this id is among the apps the caller may reach";

    private SignatureCaller Caller => User.GetSignatureCaller();

    /// <summary>Register an app</summary>
    /// <remarks>
    /// Registers an OAuth 2.0 app in the caller's portal. The answer carries the generated app id and secret. Any
    /// signed-in user can call it, except a guest. A guest or a request without a valid signature gets 403. A room
    /// admin or a user also gets 403 while the portal limits developer tools to admins. A portal and a user each hold a
    /// limited number of apps. The call returns 400 for an invalid field, an unknown scope, or a reached limit. It
    /// changes data. Do not repeat it. Each call registers another app.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients</path>
    [HttpPost]
    [SwaggerResponse(201, "The stored app with its generated id and secret", typeof(ClientDto))]
    [SwaggerResponse(400, "A field is invalid, a scope is unknown, or the portal or the user has reached its number of apps", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> CreateClient([FromBody] CreateClientRequestDto request)
    {
        return IdentityJson.Result(await clientService.CreateAsync(Caller, request), StatusCodes.Status201Created);
    }

    /// <summary>List apps</summary>
    /// <remarks>
    /// Returns one page of whole app records, newest first. Each record carries its secret. Any signed-in user can call
    /// it, except a guest. A guest or a request without a valid signature gets 403. A room admin or a user also gets
    /// 403 while the portal limits developer tools to admins. A DocSpace admin gets the apps of the portal, a user only
    /// their own. The call is read-only. For the next page, pass the last id and creation moment of this one. The call
    /// returns 400 if the limit is outside 1 to 50. A moment that is not a date-time also returns 400.
    /// </remarks>
    /// <param name="limit">The page size, 1 to 50; 30 when not sent.</param>
    /// <param name="lastClientId">The <c>last_client_id</c> of the previous page.</param>
    /// <param name="lastCreatedOn">The <c>last_created_on</c> of the previous page, an ISO 8601 date-time.</param>
    /// <path>api/2.0/oauth2/clients</path>
    [HttpGet]
    [SwaggerResponse(200, "The page; its data is empty when the caller may see no app", typeof(ClientPageDto<ClientDto>))]
    [SwaggerResponse(400, "The limit is outside 1 to 50, or the moment is not a date-time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> GetClients(
        [FromQuery(Name = "limit")] string limit,
        [FromQuery(Name = "last_client_id")] string lastClientId,
        [FromQuery(Name = "last_created_on")] string lastCreatedOn)
    {
        var page = await clientService.ListAsync(Caller, PageRequest.Limit(limit, DefaultLimit), PageRequest.Moment(lastCreatedOn, "last_created_on"), lastClientId);

        return IdentityJson.Result(page);
    }

    /// <summary>List app information</summary>
    /// <remarks>
    /// Returns one page of what a consent page shows of each app, newest first. It carries no secrets. Any signed-in
    /// user can call it, except a guest. A guest or a request without a valid signature gets 403. A room admin or a
    /// user also gets 403 while the portal limits developer tools to admins. A DocSpace admin gets the apps of the
    /// portal, a user only their own. The call is read-only. The page size has to be sent. The call returns 400 if the
    /// limit is missing or outside 1 to 50. A moment that is not a date-time also returns 400.
    /// </remarks>
    /// <param name="limit">The page size, 1 to 50.</param>
    /// <param name="lastClientId">The <c>last_client_id</c> of the previous page.</param>
    /// <param name="lastCreatedOn">The <c>last_created_on</c> of the previous page, an ISO 8601 date-time.</param>
    /// <path>api/2.0/oauth2/clients/info</path>
    [HttpGet("info")]
    [SwaggerResponse(200, "The page; its data is empty when the caller may see no app", typeof(ClientPageDto<ClientInfoDto>))]
    [SwaggerResponse(400, "The limit is missing or outside 1 to 50, or the moment is not a date-time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> GetClientsInfo(
        [FromQuery(Name = "limit")] string limit,
        [FromQuery(Name = "last_client_id")] string lastClientId,
        [FromQuery(Name = "last_created_on")] string lastCreatedOn)
    {
        var page = await clientService.ListInfoAsync(Caller, PageRequest.Limit(limit), PageRequest.Moment(lastCreatedOn, "last_created_on"), lastClientId);

        return IdentityJson.Result(page);
    }

    /// <summary>Get an app</summary>
    /// <remarks>
    /// Returns the whole stored record of an app, including its secret. Any signed-in user can call it, except a guest.
    /// A guest or a request without a valid signature gets 403. A room admin or a user also gets 403 while the portal
    /// limits developer tools to admins. A DocSpace admin reads any app of the portal. A user reads only the apps they
    /// registered. For any other app, the call returns 404. The call is read-only.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}</path>
    [HttpGet("{clientId}")]
    [SwaggerResponse(200, "The app", typeof(ClientDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> GetClient(string clientId)
    {
        return IdentityJson.Result(await clientService.GetAsync(Caller, clientId));
    }

    /// <summary>Get app information</summary>
    /// <remarks>
    /// Returns what a consent page shows of an app. It carries no secret, redirect addresses, or origins. Any signed-in
    /// user can call it, except a guest. A guest or a request without a valid signature gets 403. A room admin or a
    /// user also gets 403 while the portal limits developer tools to admins. A DocSpace admin reads any app of the
    /// portal. A user reads only the apps they registered. For any other app, the call returns 404. The call is
    /// read-only.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/info</path>
    [HttpGet("{clientId}/info")]
    [SwaggerResponse(200, "The consent-facing part of the app", typeof(ClientInfoDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> GetClientInfo(string clientId)
    {
        return IdentityJson.Result(await clientService.GetInfoAsync(Caller, clientId));
    }

    /// <summary>Update an app</summary>
    /// <remarks>
    /// Replaces the name, description, logo, PKCE setting, redirect addresses, origins, and scopes of an app. The id
    /// and the secret keep their values. The website, terms, policy, and logout addresses also keep theirs. Any
    /// signed-in user can call it, except a guest. A guest or a request without a valid signature gets 403. A room
    /// admin or a user also gets 403 while the portal limits developer tools to admins. A DocSpace admin changes any
    /// app of the portal, a user only their own. For any other app, the call returns 404. The call returns 400 for an
    /// invalid field, an unknown scope, or a concurrent change. It changes data. You can repeat it with the same body.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}</path>
    [HttpPut("{clientId}")]
    [SwaggerResponse(200, "The app was changed; the body is empty")]
    [SwaggerResponse(400, "A field is invalid, a scope is unknown, or another request changed the app at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> UpdateClient(string clientId, [FromBody] UpdateClientRequestDto request)
    {
        await clientService.UpdateAsync(Caller, clientId, request);

        return Ok();
    }

    /// <summary>Regenerate an app secret</summary>
    /// <remarks>
    /// Issues a new secret for an app and returns it. The previous secret stops working immediately. Any signed-in user
    /// can call it, except a guest. A guest or a request without a valid signature gets 403. A room admin or a user
    /// also gets 403 while the portal limits developer tools to admins. A DocSpace admin does this for any app of the
    /// portal, a user only for their own. For any other app, the call returns 404. If another request changes the app
    /// at the same time, the call returns 400. It changes data. Do not repeat it. Each call issues another secret.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/regenerate</path>
    [HttpPatch("{clientId}/regenerate")]
    [SwaggerResponse(200, "The new secret", typeof(ClientSecretDto))]
    [SwaggerResponse(400, "Another request changed the app at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> RegenerateSecret(string clientId)
    {
        return IdentityJson.Result(await clientService.RegenerateSecretAsync(Caller, clientId));
    }

    /// <summary>Enable or disable an app</summary>
    /// <remarks>
    /// Sets whether an app is enabled. A disabled app keeps its registration. Any signed-in user can call it, except a
    /// guest. A guest or a request without a valid signature gets 403. A room admin or a user also gets 403 while the
    /// portal limits developer tools to admins. A DocSpace admin does this for any app of the portal, a user only for
    /// their own. For any other app, the call returns 404. The call returns 400 if the body has no status or another
    /// request changes the app at the same time. It changes data. You can repeat it with the same body.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/activation</path>
    [HttpPatch("{clientId}/activation")]
    [SwaggerResponse(200, "The state was set; the body is empty")]
    [SwaggerResponse(400, "The body has no status, or another request changed the app at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> ChangeActivation(string clientId, [FromBody] ChangeClientActivationRequestDto request)
    {
        await clientService.ChangeActivationAsync(Caller, clientId, request);

        return Ok();
    }

    /// <summary>Delete an app</summary>
    /// <remarks>
    /// Deletes an app with the authorizations and tokens issued for it. Any signed-in user can call it, except a guest.
    /// A guest or a request without a valid signature gets 403. A room admin or a user also gets 403 while the portal
    /// limits developer tools to admins. A DocSpace admin deletes any app of the portal, a user only their own. For any
    /// other app, the call returns 404. If another request changes the app at the same time, the call returns 400. It
    /// cannot be undone. A repeated call returns 404.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}</path>
    [HttpDelete("{clientId}")]
    [SwaggerResponse(200, "The app was deleted; the body is empty")]
    [SwaggerResponse(400, "Another request changed the app at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> DeleteClient(string clientId)
    {
        await clientService.DeleteAsync(Caller, clientId);

        return Ok();
    }

    /// <summary>Delete the caller's apps</summary>
    /// <remarks>
    /// Deletes every app the caller registered in the portal, with its authorizations and tokens. It also revokes the
    /// consents the caller gave other apps, with their tokens. Any signed-in user can call it, except a guest. A guest
    /// or a request without a valid signature gets 403. A room admin or a user also gets 403 while the portal limits
    /// developer tools to admins. A DocSpace admin also loses only their own apps here. It cannot be undone. A repeated
    /// call returns 200 and deletes nothing more.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients</path>
    [HttpDelete]
    [SwaggerResponse(200, "The caller has no apps left; the body is empty")]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> DeleteUserClients()
    {
        await clientService.DeleteUserClientsAsync(Caller);

        return Ok();
    }

    /// <summary>Delete the portal's apps</summary>
    /// <remarks>
    /// Deletes every app of the caller's portal, whoever registered it. The call also deletes their authorizations and
    /// tokens. It also revokes every consent the portal's users gave, also to apps of other portals. Requires a
    /// DocSpace admin. Other callers get 403. It cannot be undone. A repeated call returns 200 and deletes nothing
    /// more.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/tenant</path>
    [HttpDelete("tenant")]
    [SignatureAuthorize(SignatureRole.Admin)]
    [SwaggerResponse(200, "The portal has no apps left; the body is empty")]
    [SwaggerResponse(403, "The request has no valid signature, or the signature is not a DocSpace admin's")]
    public async Task<IActionResult> DeleteTenantClients()
    {
        await clientService.DeleteTenantClientsAsync(Caller);

        return Ok();
    }
}
