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

public partial class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : BaseDbContext(options)
{
    public DbSet<OAuthApplication> Applications { get; set; }
    public DbSet<OAuthAuthorization> Authorizations { get; set; }
    public DbSet<OAuthScope> Scopes { get; set; }
    public DbSet<OAuthToken> Tokens { get; set; }
    public DbSet<OAuthKey> Keys { get; set; }
    public DbSet<OAuthJavaMove> JavaMoves { get; set; }

    // The tables of the Java service and the users: only read, by the migrator (JavaQueries).
    public DbSet<IdentityClient> JavaClients { get; set; }
    public DbSet<IdentityClientRedirectUri> JavaClientRedirectUris { get; set; }
    public DbSet<IdentityClientAllowedOrigin> JavaClientAllowedOrigins { get; set; }
    public DbSet<IdentityClientScope> JavaClientScopes { get; set; }
    public DbSet<IdentityClientAuthenticationMethod> JavaClientAuthenticationMethods { get; set; }
    public DbSet<IdentityConsent> JavaConsents { get; set; }
    public DbSet<IdentityConsentScope> JavaConsentScopes { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<DbTenant> Tenants { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ModelBuilderWrapper.From(modelBuilder, Database)
            .AddOAuth()
            .AddIIdentityClient()
            .AddIdentityClientRedirectUri()
            .AddIdentityClientAllowedOrigin()
            .AddIdentityClientScope()
            .AddIdentityClientAuthenticationMethod()
            .AddIdentityConsent()
            .AddIdentityConsentScope()
            .AddIdentityScope()
            .AddUser()
            .AddDbTenant();
    }
}
