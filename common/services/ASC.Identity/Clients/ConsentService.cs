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

/// <summary>The consents of the member named by the signature: the permanent authorizations they hold in their portal.</summary>
public sealed class ConsentService(
    IDbContextFactory<IdentityDbContext> dbContextFactory,
    OpenIddictApplicationManager<OAuthApplication> applicationManager,
    OpenIddictAuthorizationManager<OAuthAuthorization> authorizationManager,
    IClientDirectory directory,
    ClientDtoHelper dtoHelper,
    IClientAudit audit,
    RemovedClientCleaner cleaner,
    IdentitySettings settings)
{
    public async Task<ConsentPageDto> GetAsync(SignatureCaller caller, int limit, DateTime? lastModifiedOn)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync();

        // One row more than the page tells whether another page follows.
        var rows = await context.ConsentsAsync(caller.TenantId, Subject(caller), lastModifiedOn, limit + 1).ToListAsync();
        var page = rows.Take(limit).Where(r => !string.IsNullOrEmpty(r.ApplicationId)).ToList();
        var data = new List<ConsentDto>(page.Count);

        // The clients of the whole page in one read.
        var applications = await directory.FindManyAsync([.. page.Select(r => r.ApplicationId)]);

        foreach (var consent in page)
        {
            // A consent to a client that is gone is left out of the page; RemovedClientCleaner decides whether its grants go.
            if (!applications.TryGetValue(consent.ApplicationId, out var application))
            {
                cleaner.Report(consent.ApplicationId, consent.ModifiedOn);

                continue;
            }

            var scopes = string.Join(' ', await authorizationManager.GetScopesAsync(consent));
            data.Add(consent.MapConsent(application.ClientId, scopes, await dtoHelper.GetInfoAsync(application)));
        }

        return new ConsentPageDto
        {
            Data = data,
            LastModifiedOn = rows.Count > limit ? rows[limit - 1].ModifiedOn : null,
            Limit = limit
        };
    }

    /// <summary>Deletes what the caller granted the client, tokens included. Nothing to delete is not an error.</summary>
    public async Task RevokeAsync(SignatureCaller caller, string clientId)
    {
        // Another spelling of a client's id names that client, as in the other operations; what is no id names none.
        if (!ClientService.TryNormalizeClientId(clientId, out clientId))
        {
            return;
        }

        var applicationId = await ApplicationIdAsync(clientId);
        if (applicationId == null)
        {
            return;
        }

        await using var context = await dbContextFactory.CreateDbContextAsync();

        // Recorded only when something was revoked: the call answers 200 for any id, and the id becomes the record's target.
        if (await context.DeleteAuthorizationsAsync(caller.TenantId, Subject(caller), applicationId) > 0)
        {
            audit.Send(caller, MessageAction.RevokeUserClient, clientId);
        }
    }

    // In the DynamoDB table the application id is the client id (DynamoApplicationStore), so the grants are reached
    // without the item: a grant to a client whose item is gone, or is not read here, is revoked as well.
    private async Task<string> ApplicationIdAsync(string clientId)
    {
        if (settings.ClientStore == ClientStoreKind.DynamoDb)
        {
            return clientId;
        }

        return (await applicationManager.FindByClientIdAsync(clientId))?.Id;
    }

    public static string Subject(SignatureCaller caller)
    {
        return caller.UserId.ToString();
    }
}
