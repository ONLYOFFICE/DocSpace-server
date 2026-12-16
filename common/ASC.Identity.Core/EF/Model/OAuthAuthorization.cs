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

/// <summary>An OpenIddict authorization; a permanent one is a user's consent to an application.</summary>
public class OAuthAuthorization : OpenIddictEntityFrameworkCoreAuthorization<string, OAuthApplication, OAuthToken>
{
    /// <summary>The portal of the user in <c>Subject</c>, which is not always the portal of the application.</summary>
    public int TenantId { get; set; }

    /// <summary>The application by its id, with no foreign key: in SaaS the applications are not kept in this database.</summary>
    public string ApplicationId { get; set; }

    public DateTime ModifiedOn { get; set; }

    public DbTenant Tenant { get; set; }
}

public static class OAuthAuthorizationExtension
{
    public static ModelBuilderWrapper AddOAuthAuthorization(this ModelBuilderWrapper modelBuilder)
    {
        modelBuilder.Entity<OAuthAuthorization>().Navigation(e => e.Tenant).AutoInclude(false);

        // Removing a portal deletes its row in tenants_tenants and relies on the database for the rest.
        modelBuilder.Entity<OAuthAuthorization>()
            .HasOne(e => e.Tenant)
            .WithMany()
            .HasForeignKey(e => e.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        // No relationship to the application: the stores and the deletion of a client go by ApplicationId.
        modelBuilder.Entity<OAuthAuthorization>().Ignore(e => e.Application);

        return modelBuilder
            .Add(MySqlAddOAuthAuthorization, Provider.MySql)
            .Add(PgSqlAddOAuthAuthorization, Provider.PostgreSql);
    }

    extension(ModelBuilder modelBuilder)
    {
        private void MySqlAddOAuthAuthorization()
        {
            modelBuilder.Entity<OAuthAuthorization>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("PRIMARY");

                entity.ToTable("identity_oauth_authorizations")
                    .HasCharSet("utf8");

                entity.HasIndex("ApplicationId", "Status", "Subject", "Type")
                    .HasDatabaseName("application_id_status_subject_type");

                entity.HasIndex(e => new { e.TenantId, e.Subject, e.ModifiedOn })
                    .HasDatabaseName("tenant_id_subject_modified_on");

                // The pruner's searches.
                entity.HasIndex(e => e.CreationDate)
                    .HasDatabaseName("creation_date");

                entity.HasIndex(e => new { e.Type, e.ModifiedOn })
                    .HasDatabaseName("type_modified_on");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .HasColumnType("int");

                entity.Property(e => e.ApplicationId)
                    .HasColumnName("application_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Subject)
                    .HasColumnName("subject")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Status)
                    .HasColumnName("status")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Type)
                    .HasColumnName("type")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Scopes)
                    .HasColumnName("scopes")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Properties)
                    .HasColumnName("properties")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.CreationDate)
                    .HasColumnName("creation_date")
                    .HasColumnType("datetime(6)");

                entity.Property(e => e.ModifiedOn)
                    .HasColumnName("modified_on")
                    .HasColumnType("datetime(6)");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");
            });
        }

        private void PgSqlAddOAuthAuthorization()
        {
            modelBuilder.Entity<OAuthAuthorization>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("pk_identity_oauth_authorizations");

                entity.ToTable("identity_oauth_authorizations");

                entity.HasIndex("ApplicationId", "Status", "Subject", "Type")
                    .HasDatabaseName("idx_identity_oauth_authorizations_app_status_subject_type");

                entity.HasIndex(e => new { e.TenantId, e.Subject, e.ModifiedOn })
                    .HasDatabaseName("idx_identity_oauth_authorizations_tenant_id_subject_modified_on");

                entity.HasIndex(e => e.CreationDate)
                    .HasDatabaseName("idx_identity_oauth_authorizations_creation_date");

                entity.HasIndex(e => new { e.Type, e.ModifiedOn })
                    .HasDatabaseName("idx_identity_oauth_authorizations_type_modified_on");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36);

                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .HasColumnType("integer");

                entity.Property(e => e.ApplicationId)
                    .HasColumnName("application_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36);

                entity.Property(e => e.Subject)
                    .HasColumnName("subject")
                    .HasColumnType("varchar");

                entity.Property(e => e.Status)
                    .HasColumnName("status")
                    .HasColumnType("varchar");

                entity.Property(e => e.Type)
                    .HasColumnName("type")
                    .HasColumnType("varchar");

                entity.Property(e => e.Scopes)
                    .HasColumnName("scopes")
                    .HasColumnType("text");

                entity.Property(e => e.Properties)
                    .HasColumnName("properties")
                    .HasColumnType("text");

                entity.Property(e => e.CreationDate)
                    .HasColumnName("creation_date")
                    .HasColumnType("timestamp");

                entity.Property(e => e.ModifiedOn)
                    .HasColumnName("modified_on")
                    .HasColumnType("timestamp");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar");
            });
        }
    }
}
