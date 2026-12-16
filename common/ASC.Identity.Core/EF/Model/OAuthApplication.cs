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

namespace ASC.Identity.Core.EF.Model;

/// <summary>An OAuth 2.0 application of a portal: the OpenIddict application with the DocSpace fields.</summary>
public class OAuthApplication : OpenIddictEntityFrameworkCoreApplication<string, OAuthAuthorization, OAuthToken>
{
    public int TenantId { get; set; }
    public string Description { get; set; }
    public string Logo { get; set; }
    public string WebsiteUrl { get; set; }
    public string TermsUrl { get; set; }
    public string PolicyUrl { get; set; }

    /// <summary>A JSON array of origins, stored the way OpenIddict stores <c>RedirectUris</c>.</summary>
    public string AllowedOrigins { get; set; }

    /// <summary>
    /// The secret as the application API returns it. <c>ClientSecret</c> holds the hash OpenIddict checks in the database,
    /// and the Java service's ciphertext with the DynamoDB store.
    /// </summary>
    public string EncryptedSecret { get; set; }

    public bool AllowPkce { get; set; }
    public bool IsPublic { get; set; }
    public bool Enabled { get; set; } = true;
    public DateTime CreatedOn { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTime? ModifiedOn { get; set; }
    public Guid? ModifiedBy { get; set; }

    public DbTenant Tenant { get; set; }
}

public static class OAuthApplicationExtension
{
    public static ModelBuilderWrapper AddOAuthApplication(this ModelBuilderWrapper modelBuilder)
    {
        modelBuilder.Entity<OAuthApplication>().Navigation(e => e.Tenant).AutoInclude(false);

        // Authorizations and tokens hold the application by its id alone (OAuthAuthorization.ApplicationId).
        modelBuilder.Entity<OAuthApplication>().Ignore(e => e.Authorizations);
        modelBuilder.Entity<OAuthApplication>().Ignore(e => e.Tokens);

        // Removing a portal deletes its row in tenants_tenants and relies on the database for the rest.
        modelBuilder.Entity<OAuthApplication>()
            .HasOne(e => e.Tenant)
            .WithMany()
            .HasForeignKey(e => e.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        return modelBuilder
            .Add(MySqlAddOAuthApplication, Provider.MySql)
            .Add(PgSqlAddOAuthApplication, Provider.PostgreSql);
    }

    extension(ModelBuilder modelBuilder)
    {
        private void MySqlAddOAuthApplication()
        {
            modelBuilder.Entity<OAuthApplication>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("PRIMARY");

                entity.ToTable("identity_oauth_applications")
                    .HasCharSet("utf8");

                entity.HasIndex(e => e.ClientId)
                    .HasDatabaseName("client_id");

                entity.HasIndex(e => new { e.TenantId, e.CreatedOn })
                    .HasDatabaseName("tenant_id_created_on");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .HasColumnType("int");

                entity.Property(e => e.ClientId)
                    .HasColumnName("client_id")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ClientSecret)
                    .HasColumnName("client_secret")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.EncryptedSecret)
                    .HasColumnName("encrypted_secret")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ClientType)
                    .HasColumnName("client_type")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ApplicationType)
                    .HasColumnName("application_type")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ConsentType)
                    .HasColumnName("consent_type")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.DisplayName)
                    .HasColumnName("display_name")
                    .HasColumnType("varchar")
                    .HasMaxLength(256)
                    .HasCharSet("utf8mb4")
                    .UseCollation("utf8mb4_general_ci");

                entity.Property(e => e.DisplayNames)
                    .HasColumnName("display_names")
                    .HasColumnType("text")
                    .HasCharSet("utf8mb4")
                    .UseCollation("utf8mb4_general_ci");

                entity.Property(e => e.Description)
                    .HasColumnName("description")
                    .HasColumnType("text")
                    .HasCharSet("utf8mb4")
                    .UseCollation("utf8mb4_general_ci");

                entity.Property(e => e.Logo)
                    .HasColumnName("logo")
                    .HasColumnType("mediumtext")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.WebsiteUrl)
                    .HasColumnName("website_url")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.TermsUrl)
                    .HasColumnName("terms_url")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.PolicyUrl)
                    .HasColumnName("policy_url")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.RedirectUris)
                    .HasColumnName("redirect_uris")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.PostLogoutRedirectUris)
                    .HasColumnName("post_logout_redirect_uris")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.AllowedOrigins)
                    .HasColumnName("allowed_origins")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Permissions)
                    .HasColumnName("permissions")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Requirements)
                    .HasColumnName("requirements")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Settings)
                    .HasColumnName("settings")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Properties)
                    .HasColumnName("properties")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.JsonWebKeySet)
                    .HasColumnName("json_web_key_set")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.AllowPkce)
                    .HasColumnName("allow_pkce")
                    .HasColumnType("tinyint(1)");

                entity.Property(e => e.IsPublic)
                    .HasColumnName("is_public")
                    .HasColumnType("tinyint(1)");

                entity.Property(e => e.Enabled)
                    .HasColumnName("enabled")
                    .HasColumnType("tinyint(1)");

                entity.Property(e => e.CreatedOn)
                    .HasColumnName("created_on")
                    .HasColumnType("datetime(6)");

                entity.Property(e => e.CreatedBy)
                    .HasColumnName("created_by")
                    .HasColumnType("varchar(38)")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ModifiedOn)
                    .HasColumnName("modified_on")
                    .HasColumnType("datetime(6)");

                entity.Property(e => e.ModifiedBy)
                    .HasColumnName("modified_by")
                    .HasColumnType("varchar(38)")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");
            });
        }

        private void PgSqlAddOAuthApplication()
        {
            modelBuilder.Entity<OAuthApplication>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("pk_identity_oauth_applications");

                entity.ToTable("identity_oauth_applications");

                entity.HasIndex(e => e.ClientId)
                    .HasDatabaseName("idx_identity_oauth_applications_client_id");

                entity.HasIndex(e => new { e.TenantId, e.CreatedOn })
                    .HasDatabaseName("idx_identity_oauth_applications_tenant_id_created_on");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36);

                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .HasColumnType("integer");

                entity.Property(e => e.ClientId)
                    .HasColumnName("client_id")
                    .HasColumnType("varchar");

                entity.Property(e => e.ClientSecret)
                    .HasColumnName("client_secret")
                    .HasColumnType("text");

                entity.Property(e => e.EncryptedSecret)
                    .HasColumnName("encrypted_secret")
                    .HasColumnType("text");

                entity.Property(e => e.ClientType)
                    .HasColumnName("client_type")
                    .HasColumnType("varchar");

                entity.Property(e => e.ApplicationType)
                    .HasColumnName("application_type")
                    .HasColumnType("varchar");

                entity.Property(e => e.ConsentType)
                    .HasColumnName("consent_type")
                    .HasColumnType("varchar");

                entity.Property(e => e.DisplayName)
                    .HasColumnName("display_name")
                    .HasColumnType("varchar")
                    .HasMaxLength(256);

                entity.Property(e => e.DisplayNames)
                    .HasColumnName("display_names")
                    .HasColumnType("text");

                entity.Property(e => e.Description)
                    .HasColumnName("description")
                    .HasColumnType("text");

                entity.Property(e => e.Logo)
                    .HasColumnName("logo")
                    .HasColumnType("text");

                entity.Property(e => e.WebsiteUrl)
                    .HasColumnName("website_url")
                    .HasColumnType("text");

                entity.Property(e => e.TermsUrl)
                    .HasColumnName("terms_url")
                    .HasColumnType("text");

                entity.Property(e => e.PolicyUrl)
                    .HasColumnName("policy_url")
                    .HasColumnType("text");

                entity.Property(e => e.RedirectUris)
                    .HasColumnName("redirect_uris")
                    .HasColumnType("text");

                entity.Property(e => e.PostLogoutRedirectUris)
                    .HasColumnName("post_logout_redirect_uris")
                    .HasColumnType("text");

                entity.Property(e => e.AllowedOrigins)
                    .HasColumnName("allowed_origins")
                    .HasColumnType("text");

                entity.Property(e => e.Permissions)
                    .HasColumnName("permissions")
                    .HasColumnType("text");

                entity.Property(e => e.Requirements)
                    .HasColumnName("requirements")
                    .HasColumnType("text");

                entity.Property(e => e.Settings)
                    .HasColumnName("settings")
                    .HasColumnType("text");

                entity.Property(e => e.Properties)
                    .HasColumnName("properties")
                    .HasColumnType("text");

                entity.Property(e => e.JsonWebKeySet)
                    .HasColumnName("json_web_key_set")
                    .HasColumnType("text");

                entity.Property(e => e.AllowPkce)
                    .HasColumnName("allow_pkce")
                    .HasColumnType("boolean");

                entity.Property(e => e.IsPublic)
                    .HasColumnName("is_public")
                    .HasColumnType("boolean");

                entity.Property(e => e.Enabled)
                    .HasColumnName("enabled")
                    .HasColumnType("boolean");

                entity.Property(e => e.CreatedOn)
                    .HasColumnName("created_on")
                    .HasColumnType("timestamp");

                entity.Property(e => e.CreatedBy)
                    .HasColumnName("created_by")
                    .HasColumnType("uuid");

                entity.Property(e => e.ModifiedOn)
                    .HasColumnName("modified_on")
                    .HasColumnType("timestamp");

                entity.Property(e => e.ModifiedBy)
                    .HasColumnName("modified_by")
                    .HasColumnType("uuid");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar");
            });
        }
    }
}
