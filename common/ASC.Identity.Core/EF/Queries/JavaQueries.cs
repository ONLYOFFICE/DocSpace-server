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

namespace ASC.Identity.Core.EF;

// The migrator reads the Java service's tables once per start of the service. A row it has recorded in
// identity_oauth_java_moves is not read again.
public partial class IdentityDbContext
{
    /// <summary>
    /// Which of the two tables the Java service creates first, its clients and its consents, are here.
    /// </summary>
    // Not precompiled on purpose: SQL over the database's catalogue, which is not in the model.
    public IQueryable<string> JavaTablesPresent()
    {
        // MySQL has no current_schema(), PostgreSQL no DATABASE()
        return Database.IsNpgsql()
            ? Database.SqlQueryRaw<string>(
                """
                SELECT table_name AS "Value" FROM information_schema.tables
                WHERE table_schema = current_schema() AND table_name IN ('identity_clients', 'identity_consents')
                """)
            : Database.SqlQueryRaw<string>(
                """
                SELECT table_name AS Value FROM information_schema.tables
                WHERE table_schema = DATABASE() AND table_name IN ('identity_clients', 'identity_consents')
                """);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<JavaClientRow> JavaClientsAsync()
    {
        return JavaQueries.JavaClientsAsync(this);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<JavaClientValueRow> JavaClientRedirectUrisAsync()
    {
        return JavaQueries.JavaClientRedirectUrisAsync(this);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<JavaClientValueRow> JavaClientAllowedOriginsAsync()
    {
        return JavaQueries.JavaClientAllowedOriginsAsync(this);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<JavaClientValueRow> JavaClientScopesAsync()
    {
        return JavaQueries.JavaClientScopesAsync(this);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<JavaClientValueRow> JavaClientAuthenticationMethodsAsync()
    {
        return JavaQueries.JavaClientAuthenticationMethodsAsync(this);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<JavaConsentRow> JavaConsentsAsync()
    {
        return JavaQueries.JavaConsentsAsync(this);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<JavaConsentScopeRow> JavaConsentScopesAsync()
    {
        return JavaQueries.JavaConsentScopesAsync(this);
    }

    /// <summary>The recorded starts of the portals whose ids are the principals (<see cref="OAuthJavaMove.PortalStart"/>).</summary>
    [PreCompileQuery]
    public IAsyncEnumerable<OAuthJavaMove> JavaPortalStartsAsync(string[] principals)
    {
        return JavaQueries.JavaPortalStartsAsync(this, principals);
    }

    /// <summary>
    /// When the migration of each of the portals started: recorded by the first run that finds Java rows of the portal, as a
    /// row with an empty client id, which no Java row matches, and the portal's id as its principal, and kept.
    /// </summary>
    // Not precompiled on purpose: it writes the missing starts between two reads.
    public async Task<Dictionary<long, DateTime>> JavaMigrationStartedAsync(IReadOnlyCollection<long> tenantIds, DateTime now, CancellationToken cancellationToken)
    {
        var portals = tenantIds.Distinct().ToDictionary(OAuthJavaMove.PortalStart, StringComparer.Ordinal);
        if (portals.Count == 0)
        {
            return [];
        }

        string[] principals = [.. portals.Keys];
        var recorded = await JavaPortalStartsAsync(principals).Select(r => r.PrincipalId).ToListAsync(cancellationToken);

        // Under the migrator's distributed lock: no other node records a start in between.
        JavaMoves.AddRange(principals.Except(recorded, StringComparer.Ordinal)
            .Select(p => new OAuthJavaMove { ClientId = string.Empty, PrincipalId = p, MovedOn = now }));
        await SaveChangesAsync(cancellationToken);

        // Read back: the column keeps whole seconds.
        return await JavaPortalStartsAsync(principals).ToDictionaryAsync(r => portals[r.PrincipalId], r => r.MovedOn, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// The portal of a user who is not removed, when that portal exists; null otherwise. A terminated user is still one:
    /// People deletes a member's applications when it removes the member, not when it terminates them.
    /// </summary>
    [PreCompileQuery]
    public Task<int?> ActiveUserTenantAsync(Guid userId)
    {
        return JavaQueries.ActiveUserTenantAsync(this, userId);
    }

    /// <summary>Whether the user was removed from the portal: their row is there, marked removed.</summary>
    [PreCompileQuery]
    public Task<bool> IsRemovedUserOfTenantAsync(int tenantId, Guid userId)
    {
        return JavaQueries.IsRemovedUserOfTenantAsync(this, tenantId, userId);
    }

    /// <summary>The owner of the portal, when the portal exists and its owner is a user of it who is not removed; null otherwise.</summary>
    [PreCompileQuery]
    public Task<Guid?> ActivePortalOwnerAsync(int tenantId)
    {
        return JavaQueries.ActivePortalOwnerAsync(this, tenantId);
    }

    /// <summary>
    /// The secrets of the Java clients the migrator has already decided on, created or refused: a secret that decrypts
    /// among them shows that the configured Java secret is the installation's.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<string> DecidedJavaClientSecretsAsync()
    {
        return JavaQueries.DecidedJavaClientSecretsAsync(this);
    }
}

static file class JavaQueries
{
    public static readonly Func<IdentityDbContext, IAsyncEnumerable<JavaClientRow>> JavaClientsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaClients
                    .Where(c => c.IsInvalidated != true
                        && !ctx.JavaMoves.Any(m => m.ClientId == c.ClientId && m.PrincipalId == OAuthJavaMove.Client))
                    .Select(c => new JavaClientRow
                    {
                        ClientId = c.ClientId,
                        TenantId = c.TenantId,
                        ClientSecret = c.ClientSecret,
                        Name = c.Name,
                        Description = c.Description,
                        Logo = c.Logo,
                        WebsiteUrl = c.WebsiteUrl,
                        TermsUrl = c.TermsUrl,
                        PolicyUrl = c.PolicyUrl,
                        LogoutRedirectUri = c.LogoutRedirectUri,
                        IsPublic = c.IsPublic,
                        IsEnabled = c.IsEnabled,
                        CreatedOn = c.CreatedOn,
                        CreatedBy = c.CreatedBy,
                        ModifiedOn = c.ModifiedOn,
                        ModifiedBy = c.ModifiedBy
                    }));

    public static readonly Func<IdentityDbContext, IAsyncEnumerable<JavaClientValueRow>> JavaClientRedirectUrisAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaClientRedirectUris
                    .Where(v => !ctx.JavaMoves.Any(m => m.ClientId == v.ClientId && m.PrincipalId == OAuthJavaMove.Client))
                    .Select(v => new JavaClientValueRow { ClientId = v.ClientId, Value = v.RedirectUri }));

    public static readonly Func<IdentityDbContext, IAsyncEnumerable<JavaClientValueRow>> JavaClientAllowedOriginsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaClientAllowedOrigins
                    .Where(v => !ctx.JavaMoves.Any(m => m.ClientId == v.ClientId && m.PrincipalId == OAuthJavaMove.Client))
                    .Select(v => new JavaClientValueRow { ClientId = v.ClientId, Value = v.AllowedOrigin }));

    public static readonly Func<IdentityDbContext, IAsyncEnumerable<JavaClientValueRow>> JavaClientScopesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaClientScopes
                    .Where(v => !ctx.JavaMoves.Any(m => m.ClientId == v.ClientId && m.PrincipalId == OAuthJavaMove.Client))
                    .Select(v => new JavaClientValueRow { ClientId = v.ClientId, Value = v.ScopeName }));

    public static readonly Func<IdentityDbContext, IAsyncEnumerable<JavaClientValueRow>> JavaClientAuthenticationMethodsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaClientAuthenticationMethods
                    .Where(v => !ctx.JavaMoves.Any(m => m.ClientId == v.ClientId && m.PrincipalId == OAuthJavaMove.Client))
                    .Select(v => new JavaClientValueRow { ClientId = v.ClientId, Value = v.AuthenticationMethod }));

    public static readonly Func<IdentityDbContext, IAsyncEnumerable<JavaConsentRow>> JavaConsentsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaConsents
                    .Where(c => c.IsInvalidated != true
                        && !ctx.JavaMoves.Any(m => m.ClientId == c.RegisteredClientId && m.PrincipalId == c.PrincipalId))
                    .Select(c => new JavaConsentRow { ClientId = c.RegisteredClientId, PrincipalId = c.PrincipalId, ModifiedAt = c.ModifiedAt }));

    public static readonly Func<IdentityDbContext, IAsyncEnumerable<JavaConsentScopeRow>> JavaConsentScopesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaConsentScopes
                    .Where(s => !ctx.JavaMoves.Any(m => m.ClientId == s.RegisteredClientId && m.PrincipalId == s.PrincipalId))
                    .Select(s => new JavaConsentScopeRow { ClientId = s.RegisteredClientId, PrincipalId = s.PrincipalId, Scope = s.Scopes }));

    public static readonly Func<IdentityDbContext, string[], IAsyncEnumerable<OAuthJavaMove>> JavaPortalStartsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, string[] principals) =>
                ctx.JavaMoves
                    .AsNoTracking()
                    .Where(m => m.ClientId == "" && principals.Contains(m.PrincipalId)));

    public static readonly Func<IdentityDbContext, Guid, Task<int?>> ActiveUserTenantAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, Guid userId) =>
                ctx.Users
                    .Where(u => u.Id == userId && !u.Removed)
                    .Join(ctx.Tenants, u => u.TenantId, t => t.Id, (u, t) => (int?)t.Id)
                    .FirstOrDefault());

    public static readonly Func<IdentityDbContext, int, Guid, Task<bool>> IsRemovedUserOfTenantAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId, Guid userId) =>
                ctx.Users.Any(u => u.TenantId == tenantId && u.Id == userId && u.Removed));

    public static readonly Func<IdentityDbContext, int, Task<Guid?>> ActivePortalOwnerAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx, int tenantId) =>
                ctx.Tenants
                    .Where(t => t.Id == tenantId)
                    .SelectMany(t => ctx.Users.Where(u => u.Id == t.OwnerId && u.TenantId == t.Id && !u.Removed))
                    .Select(u => (Guid?)u.Id)
                    .FirstOrDefault());

    public static readonly Func<IdentityDbContext, IAsyncEnumerable<string>> DecidedJavaClientSecretsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (IdentityDbContext ctx) =>
                ctx.JavaClients
                    .Where(c => ctx.JavaMoves.Any(m => m.ClientId == c.ClientId && m.PrincipalId == OAuthJavaMove.Client))
                    .Select(c => c.ClientSecret));
}
