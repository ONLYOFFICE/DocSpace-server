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

namespace ASC.Identity.Migration;

/// <summary>A client of the Java service with its child tables.</summary>
public sealed record JavaClient(
    JavaClientRow Row,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> AllowedOrigins,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> AuthenticationMethods);

/// <summary>A consent of the Java service with its scopes.</summary>
public sealed record JavaConsent(string ClientId, string PrincipalId, DateTime? ModifiedAt, IReadOnlyList<string> Scopes);

/// <summary>Where the Java service kept its clients and consents: its MySQL tables, in SaaS a DynamoDB table for the clients.</summary>
public interface IJavaDataSource
{
    /// <summary>Whether the Java service's tables are there at all: a new installation never had them.</summary>
    Task<bool> ExistsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<JavaClient>> ReadClientsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<JavaConsent>> ReadConsentsAsync(CancellationToken cancellationToken);
}

/// <summary>The Java service's MySQL tables, as a standalone installation has them.</summary>
public sealed class MySqlJavaDataSource(IDbContextFactory<IdentityDbContext> dbContextFactory) : IJavaDataSource
{
    public async Task<bool> ExistsAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await context.JavaTablesPresent().CountAsync(cancellationToken) == 2;
    }

    public async Task<IReadOnlyList<JavaClient>> ReadClientsAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await context.JavaClientsAsync().ToListAsync(cancellationToken);
        var redirectUris = await ByClientAsync(context.JavaClientRedirectUrisAsync(), cancellationToken);
        var origins = await ByClientAsync(context.JavaClientAllowedOriginsAsync(), cancellationToken);
        var scopes = await ByClientAsync(context.JavaClientScopesAsync(), cancellationToken);
        var methods = await ByClientAsync(context.JavaClientAuthenticationMethodsAsync(), cancellationToken);

        return [.. rows.Select(r => new JavaClient(r, Of(redirectUris, r.ClientId), Of(origins, r.ClientId), Of(scopes, r.ClientId), Of(methods, r.ClientId)))];
    }

    public async Task<IReadOnlyList<JavaConsent>> ReadConsentsAsync(CancellationToken cancellationToken)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await context.JavaConsentsAsync().ToListAsync(cancellationToken);
        var scopes = (await context.JavaConsentScopesAsync().ToListAsync(cancellationToken))
            .ToLookup(s => (s.ClientId, s.PrincipalId), s => s.Scope);

        return [.. rows.Select(r => new JavaConsent(r.ClientId, r.PrincipalId, r.ModifiedAt, [.. scopes[(r.ClientId, r.PrincipalId)]]))];
    }

    private static async Task<ILookup<string, string>> ByClientAsync(IAsyncEnumerable<JavaClientValueRow> query, CancellationToken cancellationToken)
    {
        return (await query.ToListAsync(cancellationToken)).ToLookup(v => v.ClientId, v => v.Value);
    }

    private static List<string> Of(ILookup<string, string> values, string clientId)
    {
        return [.. values[clientId]];
    }
}
