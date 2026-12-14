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

namespace ASC.Identity.Stores;

/// <summary>
/// The OpenIddict EF store of applications. Authorizations and tokens hold their application by its id with no
/// relationship, so deleting an application deletes them by that id.
/// </summary>
public sealed class IdentityApplicationStore(
    IMemoryCache cache,
    IOpenIddictEntityFrameworkCoreContext storeContext,
    IOptionsMonitor<OpenIddictEntityFrameworkCoreOptions> options)
    : OpenIddictEntityFrameworkCoreApplicationStore<OAuthApplication, OAuthAuthorization, OAuthToken, string>(cache, storeContext, options)
{
    /// <summary>Deletes the application with its tokens and authorizations in one transaction.</summary>
    public override async ValueTask DeleteAsync(OAuthApplication application, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(application);

        var context = (IdentityDbContext)await Context.GetDbContextAsync(cancellationToken);
        var strategy = context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            string[] ids = [application.Id];

            await context.DeleteApplicationTokensAsync(ids);
            await context.DeleteApplicationAuthorizationsAsync(ids);
            context.Remove(application);

            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException e)
            {
                // A later SaveChanges of the scope must not try the delete again.
                context.Entry(application).State = EntityState.Unchanged;

                throw new OpenIddictExceptions.ConcurrencyException("The application was changed or deleted by another request.", e);
            }

            await transaction.CommitAsync(cancellationToken);
        });
    }
}
