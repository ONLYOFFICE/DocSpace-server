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

namespace ASC.Identity.Clients;

/// <summary>
/// The clients of a portal as the application API manages them. The portal and the member come from the
/// signature; an administrator reaches every client of the portal, a user only the ones they created.
/// </summary>
public sealed class ClientService(
    OpenIddictApplicationManager<OAuthApplication> manager,
    IDbContextFactory<IdentityDbContext> dbContextFactory,
    IClientDirectory directory,
    ClientSecrets secrets,
    IdentitySettings settings,
    ClientDtoHelper dtoHelper,
    IClientAudit audit,
    RemovedClientCleaner cleaner)
{
    public const string PersonalAccessTokenGrant = "personal_access_token";

    private const int SecretLength = 36;
    private const string SecretCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public async Task<ClientDto> CreateAsync(SignatureCaller caller, CreateClientRequestDto request)
    {
        Require(request is not null);
        ThrowIfInvalid(ClientValidator.Validate(request));
        ThrowIfInvalid(ClientValidator.ValidateStoredUrls(request));

        await using (var context = await dbContextFactory.CreateDbContextAsync())
        {
            await ThrowIfUnknownScopesAsync(context, request.Scopes);
        }

        // Counted before the insert, without a lock: requests that arrive together can pass the limit by their number.
        if (await directory.CountAsync(caller.TenantId, null) >= settings.ClientsPerTenant)
        {
            throw IdentityProblemException.BadRequest("Tenant has reached the maximum allowed number of clients");
        }

        if (await directory.CountAsync(caller.TenantId, caller.UserId) >= settings.ClientsPerUser)
        {
            throw IdentityProblemException.BadRequest("User has reached the maximum allowed number of clients");
        }

        var secret = RandomNumberGenerator.GetString(SecretCharacters, SecretLength);

        var application = request.Map();
        application.TenantId = caller.TenantId;
        application.CreatedOn = Now();
        application.CreatedBy = caller.UserId;
        application.IsPublic = true;
        application.Enabled = true;
        application.AllowedOrigins = ClientDtoHelper.WriteOrigins(request.AllowedOrigins);
        application.EncryptedSecret = secrets.Protect(secret);

        var descriptor = NewDescriptor(Guid.NewGuid().ToString(), request.Name);
        descriptor.PostLogoutRedirectUris.Add(new Uri(request.LogoutRedirectUri));
        SetAddressesAndScopes(descriptor, request.RedirectUris, request.Scopes);

        await manager.PopulateAsync(application, descriptor);

        try
        {
            await manager.CreateAsync(application, secret);
        }
        catch (OpenIddictExceptions.ValidationException e)
        {
            throw Refused(e, "redirect_uris", "logout_redirect_uri");
        }

        audit.Send(caller, MessageAction.CreateClient);

        return await dtoHelper.GetAsync(application, secret);
    }

    public async Task<ClientDto> GetAsync(SignatureCaller caller, string clientId)
    {
        return await dtoHelper.GetAsync(await ReadAsync(caller, clientId));
    }

    public async Task<ClientInfoDto> GetInfoAsync(SignatureCaller caller, string clientId)
    {
        return await dtoHelper.GetInfoAsync(await ReadAsync(caller, clientId));
    }

    /// <summary>The consent-facing part of any client, whatever its portal and creator: a login page shows it before the user is known.</summary>
    public async Task<ClientInfoDto> GetPublicInfoAsync(string clientId)
    {
        var id = NormalizeClientId(clientId);
        var application = await manager.FindByClientIdAsync(id)
            ?? throw IdentityProblemException.NotFound($"Client with id {clientId} was not found");

        return await dtoHelper.GetInfoAsync(application);
    }

    public Task<ClientPageDto<ClientDto>> ListAsync(SignatureCaller caller, int limit, DateTime? lastCreatedOn, string lastClientId)
    {
        return PageAsync(caller, limit, lastCreatedOn, lastClientId, application => dtoHelper.GetAsync(application));
    }

    public Task<ClientPageDto<ClientInfoDto>> ListInfoAsync(SignatureCaller caller, int limit, DateTime? lastCreatedOn, string lastClientId)
    {
        return PageAsync(caller, limit, lastCreatedOn, lastClientId, dtoHelper.GetInfoAsync);
    }

    private async Task<ClientPageDto<T>> PageAsync<T>(SignatureCaller caller, int limit, DateTime? lastCreatedOn, string lastClientId, Func<OAuthApplication, Task<T>> map)
    {
        // The same reach as a single client: the whole portal for an administrator, their own for a user.
        Guid? createdBy = caller.Role == SignatureRole.Admin ? null : caller.UserId;

        // One row more than the page tells whether another page follows.
        var rows = await directory.PageAsync(caller.TenantId, createdBy, lastCreatedOn, lastClientId, limit + 1);
        var last = rows.Count > limit ? rows[limit - 1] : null;
        var data = new List<T>();

        foreach (var application in rows.Take(limit))
        {
            data.Add(await map(application));
        }

        return new ClientPageDto<T> { Data = data, LastClientId = last?.ClientId, LastCreatedOn = last?.CreatedOn, Limit = limit };
    }

    public async Task UpdateAsync(SignatureCaller caller, string clientId, UpdateClientRequestDto request)
    {
        Require(request is not null);
        ThrowIfInvalid(ClientValidator.Validate(request));

        await using (var context = await dbContextFactory.CreateDbContextAsync())
        {
            await ThrowIfUnknownScopesAsync(context, request.Scopes);
        }

        var application = await FindForChangeAsync(caller, clientId);

        request.Apply(application);
        application.IsPublic = true;
        application.AllowedOrigins = ClientDtoHelper.WriteOrigins(request.AllowedOrigins);
        Touch(application, caller);

        var descriptor = new OpenIddictApplicationDescriptor();
        await manager.PopulateAsync(descriptor, application);
        descriptor.DisplayName = request.Name;
        descriptor.RedirectUris.Clear();
        descriptor.Permissions.RemoveWhere(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal));
        SetAddressesAndScopes(descriptor, request.RedirectUris, request.Scopes);

        try
        {
            await SaveAsync(clientId, "update client {0}", () => manager.UpdateAsync(application, descriptor));
        }
        catch (OpenIddictExceptions.ValidationException e)
        {
            throw Refused(e, "redirect_uris");
        }

        audit.Send(caller, MessageAction.UpdateClient, application.ClientId);
    }

    public async Task ChangeActivationAsync(SignatureCaller caller, string clientId, ChangeClientActivationRequestDto request)
    {
        Require(request is not null);
        if (request.Status is null)
        {
            throw IdentityProblemException.Invalid(
                [new FieldErrorDto { Field = "status", Code = ClientValidator.EmptyFieldError, Message = "activation status must not be null" }]);
        }

        var application = await FindForChangeAsync(caller, clientId);

        application.Enabled = request.Status.Value;
        Touch(application, caller);

        await SaveAsync(clientId, "change activation for client {0}", () => manager.UpdateAsync(application));
        audit.Send(caller, MessageAction.ChangeClientActivation, application.ClientId);
    }

    public async Task<ClientSecretDto> RegenerateSecretAsync(SignatureCaller caller, string clientId)
    {
        var application = await FindForChangeAsync(caller, clientId);
        var secret = RandomNumberGenerator.GetString(SecretCharacters, SecretLength);

        application.EncryptedSecret = secrets.Protect(secret);
        Touch(application, caller);

        await SaveAsync(clientId, "regenerate secret for client {0}", () => manager.UpdateAsync(application, secret));
        audit.Send(caller, MessageAction.RegenerateSecret, application.ClientId);

        return new ClientSecretDto { ClientSecret = secret };
    }

    /// <summary>
    /// Deletes the client with its authorizations and tokens, and once more after the grace a grant written while the delete
    /// ran (<see cref="RemovedClientCleaner"/>).
    /// </summary>
    public async Task DeleteAsync(SignatureCaller caller, string clientId)
    {
        var application = await FindForChangeAsync(caller, clientId);

        await SaveAsync(clientId, "delete client {0}", () => manager.DeleteAsync(application));
        cleaner.CleanLater(application.Id);
        audit.Send(caller, MessageAction.DeleteClient, application.ClientId);
    }

    /// <summary>
    /// Deletes the clients the caller created, whatever the caller's role, with their authorizations and tokens, and what
    /// the caller granted other clients: People calls it when a member is deleted.
    /// </summary>
    public async Task DeleteUserClientsAsync(SignatureCaller caller)
    {
        await DeleteApplicationsAsync(caller.TenantId, caller.UserId);

        await using var context = await dbContextFactory.CreateDbContextAsync();
        await context.DeleteSubjectAuthorizationsAsync(caller.TenantId, ConsentService.Subject(caller));
    }

    /// <summary>
    /// Deletes every client of the caller's portal with their authorizations and tokens, and, as the Java service did, what
    /// the portal's users granted the clients of other portals. The portal removal calls it.
    /// </summary>
    public async Task DeleteTenantClientsAsync(SignatureCaller caller)
    {
        await DeleteApplicationsAsync(caller.TenantId, null);

        await using var context = await dbContextFactory.CreateDbContextAsync();
        await context.DeleteTenantAuthorizationsAsync(caller.TenantId);
    }

    /// <summary>
    /// Deletes the applications after their tokens and authorizations, which hold them by id: a failure in between leaves
    /// applications without grants, and the call repeated deletes them. As for one client, a grant written while the
    /// delete ran is deleted after the grace (<see cref="RemovedClientCleaner"/>).
    /// </summary>
    private async Task DeleteApplicationsAsync(int tenantId, Guid? createdBy)
    {
        var ids = await directory.IdsAsync(tenantId, createdBy);
        if (ids.Length == 0)
        {
            return;
        }

        await using (var context = await dbContextFactory.CreateDbContextAsync())
        {
            await context.DeleteApplicationTokensAsync(ids);
            await context.DeleteApplicationAuthorizationsAsync(ids);
        }

        await directory.DeleteAsync(tenantId, ids);

        foreach (var id in ids)
        {
            cleaner.CleanLater(id);
        }
    }

    private async Task<OAuthApplication> ReadAsync(SignatureCaller caller, string clientId)
    {
        clientId = NormalizeClientId(clientId);

        return Visible(caller, clientId, await directory.FindAsync(caller.TenantId, clientId));
    }

    // Read through the manager: it returns the instance its store tracks and can save.
    private async Task<OAuthApplication> FindForChangeAsync(SignatureCaller caller, string clientId)
    {
        clientId = NormalizeClientId(clientId);

        return Visible(caller, clientId, await manager.FindByClientIdAsync(clientId));
    }

    /// <summary>
    /// The client when the caller may reach it. A client of another portal, another member's client for a user
    /// and an unknown id are the same 404.
    /// </summary>
    internal static OAuthApplication Visible(SignatureCaller caller, string clientId, OAuthApplication application)
    {
        if (application is not null && application.TenantId != caller.TenantId)
        {
            application = null;
        }

        if (caller.Role == SignatureRole.Admin)
        {
            return application ?? throw IdentityProblemException.NotFound(
                string.Create(CultureInfo.InvariantCulture, $"Client with id {clientId} for tenant {caller.TenantId} was not found"));
        }

        if (caller.Role == SignatureRole.User && application is not null && application.CreatedBy == caller.UserId)
        {
            return application;
        }

        throw IdentityProblemException.NotFound(
            string.Create(CultureInfo.InvariantCulture, $"Client with id {clientId} for tenant {caller.TenantId} and user {caller.UserEmail} was not found"));
    }

    /// <summary>Whether the client id is written as the service writes one: a GUID in lower case with hyphens.</summary>
    internal static bool IsCanonicalClientId(string clientId)
    {
        return Guid.TryParseExact(clientId, "D", out var id) && string.Equals(id.ToString("D"), clientId, StringComparison.Ordinal);
    }

    internal static string NormalizeClientId(string clientId)
    {
        return TryNormalizeClientId(clientId, out var normalized)
            ? normalized
            : throw IdentityProblemException.NotFound($"Client with id {clientId} was not found. Invalid client id format");
    }

    /// <summary>The client id as the service writes one, for any spelling of the same GUID; false for what is no GUID.</summary>
    internal static bool TryNormalizeClientId(string clientId, out string normalized)
    {
        var parsed = Guid.TryParse(clientId, out var id);
        normalized = parsed ? id.ToString() : null;

        return parsed;
    }

    private static async Task ThrowIfUnknownScopesAsync(IdentityDbContext context, HashSet<string> scopes)
    {
        var known = await context.ScopeNamesAsync().ToHashSetAsync();
        var unknown = scopes.Where(s => !known.Contains(s)).ToList();

        if (unknown.Count > 0)
        {
            throw IdentityProblemException.Invalid(
                [new FieldErrorDto { Field = "scopes", Code = ClientValidator.ErrorInvalidScope, Message = "Invalid scopes: " + string.Join(", ", unknown) }]);
        }
    }

    /// <summary>A confidential client with the endpoints and grants every client of the service has.</summary>
    internal static OpenIddictApplicationDescriptor NewDescriptor(string clientId, string name)
    {
        return new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientType = ClientTypes.Confidential,
            DisplayName = name,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.Introspection,
                Permissions.Endpoints.Revocation,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.Prefixes.GrantType + PersonalAccessTokenGrant,
                Permissions.ResponseTypes.Code
            }
        };
    }

    internal static void SetAddressesAndScopes(OpenIddictApplicationDescriptor descriptor, HashSet<string> redirectUris, HashSet<string> scopes)
    {
        foreach (var uri in redirectUris)
        {
            descriptor.RedirectUris.Add(new Uri(uri));
        }

        foreach (var scope in scopes)
        {
            descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
        }
    }

    private static void Touch(OAuthApplication application, SignatureCaller caller)
    {
        application.ModifiedOn = Now();
        application.ModifiedBy = caller.UserId;
    }

    // The MySQL columns keep microseconds, as the Java ones: clients made in one second keep their order. Cut here,
    // the answer of a write is what a read returns.
    private static DateTime Now()
    {
        var now = DateTime.UtcNow;

        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }

    private static void Require(bool hasBody)
    {
        if (!hasBody)
        {
            throw IdentityProblemException.BadRequest("The request body is missing or is not valid JSON");
        }
    }

    /// <summary>
    /// OpenIddict checks the addresses of a client again, by rules of its own that name no field. What it still refuses
    /// after <see cref="ClientValidator"/> let the request through is reported for the address fields the request wrote.
    /// </summary>
    internal static IdentityProblemException Refused(OpenIddictExceptions.ValidationException exception, params string[] fields)
    {
        var messages = exception.Results.Select(r => r.ErrorMessage).DefaultIfEmpty(exception.Message).ToList();

        return IdentityProblemException.Invalid(
            [.. fields.SelectMany(field => messages.Select(message => new FieldErrorDto { Field = field, Code = ClientValidator.ErrorWrongUrl, Message = message }))]);
    }

    private static void ThrowIfInvalid(List<FieldErrorDto> errors)
    {
        if (errors.Count > 0)
        {
            throw IdentityProblemException.Invalid(errors);
        }
    }

    // Another request changed or deleted the client between the read and the save.
    private static async Task SaveAsync(string clientId, string operation, Func<ValueTask> save)
    {
        try
        {
            await save();
        }
        catch (OpenIddictExceptions.ConcurrencyException)
        {
            throw IdentityProblemException.BadRequest($"Could not {string.Format(CultureInfo.InvariantCulture, operation, clientId)} due to concurrent access");
        }
    }
}
