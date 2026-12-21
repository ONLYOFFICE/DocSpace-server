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

// Not precompiled on purpose: the tables of the Java service and core_user are not in this model; the migrator
// reads them through SQL, once per start of the service. A row the migrator has recorded in identity_oauth_java_moves is
// not read again.
public partial class IdentityDbContext
{
    /// <summary>How many of the two tables the Java service creates first, its clients and its consents, are here.</summary>
    public IQueryable<int> JavaTablesPresent()
    {
        return Database.SqlQueryRaw<int>(
            """
            SELECT COUNT(*) AS Value FROM information_schema.tables
            WHERE table_schema = DATABASE() AND table_name IN ('identity_clients', 'identity_consents')
            """);
    }

    public IQueryable<JavaClientRow> JavaClients()
    {
        return Database.SqlQueryRaw<JavaClientRow>(
            """
            SELECT client_id AS ClientId, tenant_id AS TenantId, client_secret AS ClientSecret, name AS Name,
                   description AS Description, logo AS Logo, website_url AS WebsiteUrl, terms_url AS TermsUrl,
                   policy_url AS PolicyUrl, logout_redirect_uri AS LogoutRedirectUri, is_public AS IsPublic,
                   is_enabled AS IsEnabled, created_on AS CreatedOn, created_by AS CreatedBy,
                   modified_on AS ModifiedOn, modified_by AS ModifiedBy
            FROM identity_clients c
            WHERE COALESCE(c.is_invalidated, 0) = 0 AND NOT EXISTS (
                SELECT 1 FROM identity_oauth_java_moves m WHERE m.client_id = c.client_id AND m.principal_id = '')
            """);
    }

    public IQueryable<JavaClientValueRow> JavaClientRedirectUris()
    {
        return Database.SqlQueryRaw<JavaClientValueRow>("SELECT client_id AS ClientId, redirect_uri AS Value FROM identity_client_redirect_uris v WHERE " + NotMoved);
    }

    public IQueryable<JavaClientValueRow> JavaClientAllowedOrigins()
    {
        return Database.SqlQueryRaw<JavaClientValueRow>("SELECT client_id AS ClientId, allowed_origin AS Value FROM identity_client_allowed_origins v WHERE " + NotMoved);
    }

    public IQueryable<JavaClientValueRow> JavaClientScopes()
    {
        return Database.SqlQueryRaw<JavaClientValueRow>("SELECT client_id AS ClientId, scope_name AS Value FROM identity_client_scopes v WHERE " + NotMoved);
    }

    public IQueryable<JavaClientValueRow> JavaClientAuthenticationMethods()
    {
        return Database.SqlQueryRaw<JavaClientValueRow>(
            "SELECT client_id AS ClientId, CAST(authentication_method AS CHAR) AS Value FROM identity_client_authentication_methods v WHERE " + NotMoved);
    }

    public IQueryable<JavaConsentRow> JavaConsents()
    {
        return Database.SqlQueryRaw<JavaConsentRow>(
            """
            SELECT registered_client_id AS ClientId, principal_id AS PrincipalId, modified_at AS ModifiedAt
            FROM identity_consents c
            WHERE COALESCE(c.is_invalidated, 0) = 0 AND NOT EXISTS (
                SELECT 1 FROM identity_oauth_java_moves m WHERE m.client_id = c.registered_client_id AND m.principal_id = c.principal_id)
            """);
    }

    public IQueryable<JavaConsentScopeRow> JavaConsentScopes()
    {
        return Database.SqlQueryRaw<JavaConsentScopeRow>(
            """
            SELECT registered_client_id AS ClientId, principal_id AS PrincipalId, scopes AS Scope FROM identity_consent_scopes s
            WHERE NOT EXISTS (SELECT 1 FROM identity_oauth_java_moves m WHERE m.client_id = s.registered_client_id AND m.principal_id = s.principal_id)
            """);
    }

    private const string NotMoved = "NOT EXISTS (SELECT 1 FROM identity_oauth_java_moves m WHERE m.client_id = v.client_id AND m.principal_id = '')";

    /// <summary>
    /// When the migration of each of the portals started: recorded by the first run that finds Java rows of the portal, as a
    /// row with an empty client id, which no Java row matches, and the portal's id as its principal, and kept.
    /// </summary>
    public async Task<Dictionary<long, DateTime>> JavaMigrationStartedAsync(IReadOnlyCollection<long> tenantIds, DateTime now, CancellationToken cancellationToken)
    {
        var portals = tenantIds.Distinct().ToDictionary(OAuthJavaMove.PortalStart, StringComparer.Ordinal);
        if (portals.Count == 0)
        {
            return [];
        }

        // One statement for every portal: its principal at {2i}, the time at {1}.
        var principals = portals.Keys.ToArray();
        var values = string.Join(", ", principals.Select((_, i) => $"('', {{{i + 2}}}, {{1}})"));
        var inList = string.Join(", ", principals.Select((_, i) => $"{{{i + 2}}}"));
        object[] parameters = [string.Empty, now, .. principals];
        await Database.ExecuteSqlAsync(FormattableStringFactory.Create(
            "INSERT IGNORE INTO identity_oauth_java_moves (client_id, principal_id, moved_on) VALUES " + values, parameters), cancellationToken);
        var rows = await Database.SqlQuery<JavaPortalStartRow>(FormattableStringFactory.Create(
                "SELECT principal_id AS PrincipalId, moved_on AS MovedOn FROM identity_oauth_java_moves WHERE client_id = {0} AND principal_id IN (" + inList + ")", parameters))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => portals[r.PrincipalId], r => r.MovedOn);
    }

    /// <summary>
    /// The portal of a user who is not removed, when that portal exists; empty otherwise. A terminated user is still one:
    /// People deletes a member's applications when it removes the member, not when it terminates them.
    /// </summary>
    public IQueryable<int> ActiveUserTenant(string userId)
    {
        return Database.SqlQuery<int>(
            $"""
            SELECT u.tenant AS Value
            FROM core_user u
            JOIN tenants_tenants t ON t.id = u.tenant
            WHERE u.id = {userId} AND u.removed = 0
            """);
    }

    /// <summary>Whether the user was removed from the portal: their row is there, marked removed.</summary>
    public IQueryable<int> RemovedUserOfTenant(string userId, long tenantId)
    {
        return Database.SqlQuery<int>(
            $"""
            SELECT COUNT(*) AS Value FROM core_user u
            WHERE u.id = {userId} AND u.tenant = {tenantId} AND u.removed = 1
            """);
    }

    /// <summary>The owner of the portal, when the portal exists and its owner is a user of it who is not removed; empty otherwise.</summary>
    public IQueryable<string> ActivePortalOwner(long tenantId)
    {
        return Database.SqlQuery<string>(
            $"""
            SELECT u.id AS Value FROM tenants_tenants t
            JOIN core_user u ON u.id = t.owner_id AND u.tenant = t.id
            WHERE t.id = {tenantId} AND u.removed = 0
            """);
    }

    /// <summary>
    /// The secrets of the Java clients the migrator has already decided on, created or refused: a secret that decrypts
    /// among them shows that the configured Java secret is the installation's.
    /// </summary>
    public IQueryable<string> DecidedJavaClientSecrets()
    {
        return Database.SqlQueryRaw<string>(
            """
            SELECT c.client_secret AS Value FROM identity_clients c
            WHERE EXISTS (SELECT 1 FROM identity_oauth_java_moves m WHERE m.client_id = c.client_id AND m.principal_id = '')
            """);
    }
}
