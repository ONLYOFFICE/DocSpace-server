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

/// <summary>The OAuth 2.0 clients of the portal named by the caller's signature.</summary>
[Route("api/2.0/oauth2/clients")]
[Route("api/2.0/clients")]
[SignatureAuthorize(SignatureRole.Admin, SignatureRole.User)]
[IdentityProblemFilter]
[DisableResponseWrapper]
public class ClientsController(ClientService clientService) : ControllerBase
{
    private const int DefaultLimit = 30;
    private const string NoSignature = "The request has no valid signature, or the signature is a guest's";
    private const string ClientNotFound = "No client with this id is among the clients the caller may reach";

    private SignatureCaller Caller => User.GetSignatureCaller();

    /// <summary>Register a client</summary>
    /// <remarks>
    /// Registers an OAuth 2.0 client in the caller's portal. An administrator or a user may call it; a guest gets 403.
    /// The answer carries the generated client id and secret. A portal and a member each hold a limited number of
    /// clients, and a request over a limit gets 400. Each call registers another client.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients</path>
    [HttpPost]
    [SwaggerResponse(201, "The stored client with its generated id and secret", typeof(ClientDto))]
    [SwaggerResponse(400, "A field is invalid, a scope is unknown, or the portal or the member has reached its number of clients", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> CreateClient([FromBody] CreateClientRequestDto request)
    {
        return IdentityJson.Result(await clientService.CreateAsync(Caller, request), StatusCodes.Status201Created);
    }

    /// <summary>List clients</summary>
    /// <remarks>
    /// Returns one page of whole client records, newest first. Each record carries its secret. An administrator
    /// gets the clients of the portal. A user gets only their own. For the next page, pass the last id and moment
    /// of this one.
    /// </remarks>
    /// <param name="limit">The page size, 1 to 50; 30 when not sent.</param>
    /// <param name="lastClientId">The <c>last_client_id</c> of the previous page.</param>
    /// <param name="lastCreatedOn">The <c>last_created_on</c> of the previous page, an ISO 8601 date-time.</param>
    /// <path>api/2.0/oauth2/clients</path>
    [HttpGet]
    [SwaggerResponse(200, "The page; its data is empty when the caller may see no client", typeof(ClientPageDto<ClientDto>))]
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

    /// <summary>List client information</summary>
    /// <remarks>
    /// Returns one page of what a consent page shows of each client, newest first, without secrets. An
    /// administrator gets the clients of the portal, a user only their own. The page size has to be sent.
    /// </remarks>
    /// <param name="limit">The page size, 1 to 50.</param>
    /// <param name="lastClientId">The <c>last_client_id</c> of the previous page.</param>
    /// <param name="lastCreatedOn">The <c>last_created_on</c> of the previous page, an ISO 8601 date-time.</param>
    /// <path>api/2.0/oauth2/clients/info</path>
    [HttpGet("info")]
    [SwaggerResponse(200, "The page; its data is empty when the caller may see no client", typeof(ClientPageDto<ClientInfoDto>))]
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

    /// <summary>Get a client</summary>
    /// <remarks>
    /// Returns the whole stored record of a client, its secret included. An administrator reads any client of the
    /// portal. A user reads only the clients they registered, and gets 404 for any other.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}</path>
    [HttpGet("{clientId}")]
    [SwaggerResponse(200, "The client", typeof(ClientDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> GetClient(string clientId)
    {
        return IdentityJson.Result(await clientService.GetAsync(Caller, clientId));
    }

    /// <summary>Get client information</summary>
    /// <remarks>
    /// Returns what a consent page shows of a client. It carries no secret, redirect addresses or origins. An
    /// administrator reads any client of the portal. A user reads only the clients they registered, and gets 404
    /// for any other.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/info</path>
    [HttpGet("{clientId}/info")]
    [SwaggerResponse(200, "The consent-facing part of the client", typeof(ClientInfoDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> GetClientInfo(string clientId)
    {
        return IdentityJson.Result(await clientService.GetInfoAsync(Caller, clientId));
    }

    /// <summary>Update a client</summary>
    /// <remarks>
    /// Replaces the name, description, logo, PKCE setting, redirect addresses, origins and scopes of a client. The
    /// id and the secret stay as they are. So do the website, terms, policy and logout addresses. An administrator
    /// changes any client of the portal. A user changes only their own. The call can be repeated with the same
    /// result.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}</path>
    [HttpPut("{clientId}")]
    [SwaggerResponse(200, "The client was changed; the body is empty")]
    [SwaggerResponse(400, "A field is invalid, a scope is unknown, or another request changed the client at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> UpdateClient(string clientId, [FromBody] UpdateClientRequestDto request)
    {
        await clientService.UpdateAsync(Caller, clientId, request);

        return Ok();
    }

    /// <summary>Regenerate a client secret</summary>
    /// <remarks>
    /// Issues a new secret for a client and returns it. The previous secret stops working at once. An administrator
    /// does this for any client of the portal, a user only for their own. Each call issues another secret.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/regenerate</path>
    [HttpPatch("{clientId}/regenerate")]
    [SwaggerResponse(200, "The new secret", typeof(ClientSecretDto))]
    [SwaggerResponse(400, "Another request changed the client at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> RegenerateSecret(string clientId)
    {
        return IdentityJson.Result(await clientService.RegenerateSecretAsync(Caller, clientId));
    }

    /// <summary>Enable or disable a client</summary>
    /// <remarks>
    /// Sets whether a client is enabled. A disabled client keeps its registration. An administrator does this for
    /// any client of the portal, a user only for their own. The call can be repeated with the same result.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}/activation</path>
    [HttpPatch("{clientId}/activation")]
    [SwaggerResponse(200, "The state was set; the body is empty")]
    [SwaggerResponse(400, "The body has no status, or another request changed the client at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> ChangeActivation(string clientId, [FromBody] ChangeClientActivationRequestDto request)
    {
        await clientService.ChangeActivationAsync(Caller, clientId, request);

        return Ok();
    }

    /// <summary>Delete a client</summary>
    /// <remarks>
    /// Deletes a client for good, with the authorizations and tokens issued for it. An administrator deletes any
    /// client of the portal, a user only their own. A second call for the same client gets 404.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/{clientId}</path>
    [HttpDelete("{clientId}")]
    [SwaggerResponse(200, "The client was deleted; the body is empty")]
    [SwaggerResponse(400, "Another request changed the client at the same time", typeof(ProblemDto))]
    [SwaggerResponse(403, NoSignature)]
    [SwaggerResponse(404, ClientNotFound, typeof(ProblemDto))]
    public async Task<IActionResult> DeleteClient(string clientId)
    {
        await clientService.DeleteAsync(Caller, clientId);

        return Ok();
    }

    /// <summary>Delete the caller's clients</summary>
    /// <remarks>
    /// Deletes every client the caller registered in the portal, with their authorizations and tokens. It also revokes
    /// the consents the caller gave other clients, with their tokens. An administrator also loses only their own
    /// clients this way. The call answers 200 when there is nothing to delete.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients</path>
    [HttpDelete]
    [SwaggerResponse(200, "The caller has no clients left; the body is empty")]
    [SwaggerResponse(403, NoSignature)]
    public async Task<IActionResult> DeleteUserClients()
    {
        await clientService.DeleteUserClientsAsync(Caller);

        return Ok();
    }

    /// <summary>Delete the portal's clients</summary>
    /// <remarks>
    /// Deletes every client of the caller's portal, whoever registered it, with their authorizations and tokens.
    /// Only an administrator may call it; a user gets 403. The call answers 200 when there is nothing to delete.
    /// </remarks>
    /// <path>api/2.0/oauth2/clients/tenant</path>
    [HttpDelete("tenant")]
    [SignatureAuthorize(SignatureRole.Admin)]
    [SwaggerResponse(200, "The portal has no clients left; the body is empty")]
    [SwaggerResponse(403, "The request has no valid signature, or the signature is not an administrator's")]
    public async Task<IActionResult> DeleteTenantClients()
    {
        await clientService.DeleteTenantClientsAsync(Caller);

        return Ok();
    }
}
