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

public class OAuthToken : OpenIddictEntityFrameworkCoreToken<string, OAuthApplication, OAuthAuthorization>
{
    /// <summary>The application by its id, with no foreign key: in SaaS the applications are not kept in this database.</summary>
    public string ApplicationId { get; set; }
}

public static class OAuthTokenExtension
{
    public static ModelBuilderWrapper AddOAuthToken(this ModelBuilderWrapper modelBuilder)
    {
        modelBuilder.Entity<OAuthToken>().Ignore(e => e.Application);

        // OpenIddict leaves this relationship optional without a delete rule, which the database reads as RESTRICT:
        // an authorization with a token could then not be deleted with its portal.
        modelBuilder.Entity<OAuthToken>()
            .HasOne(e => e.Authorization)
            .WithMany(e => e.Tokens)
            .HasForeignKey("AuthorizationId")
            .OnDelete(DeleteBehavior.Cascade);

        return modelBuilder
            .Add(MySqlAddOAuthToken, Provider.MySql)
            .Add(PgSqlAddOAuthToken, Provider.PostgreSql);
    }

    extension(ModelBuilder modelBuilder)
    {
        private void MySqlAddOAuthToken()
        {
            modelBuilder.Entity<OAuthToken>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("PRIMARY");

                entity.ToTable("identity_oauth_tokens")
                    .HasCharSet("utf8");

                entity.HasIndex(e => e.ReferenceId)
                    .HasDatabaseName("reference_id");

                // The subject before the status: the pruner's search for a consent's tokens names the client and the user.
                // OpenIddict's index on the same columns in its own order would stay beside this one.
                RemoveOpenIddictIndex(entity);
                entity.HasIndex("ApplicationId", "Subject", "Status", "Type")
                    .HasDatabaseName("application_id_subject_status_type");

                entity.HasIndex(e => e.CreationDate)
                    .HasDatabaseName("creation_date");

                entity.HasIndex("AuthorizationId")
                    .HasDatabaseName("authorization_id");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ApplicationId)
                    .HasColumnName("application_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property<string>("AuthorizationId")
                    .HasColumnName("authorization_id")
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

                entity.Property(e => e.ReferenceId)
                    .HasColumnName("reference_id")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_bin");

                entity.Property(e => e.Payload)
                    .HasColumnName("payload")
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
                    .HasColumnType("datetime");

                entity.Property(e => e.ExpirationDate)
                    .HasColumnName("expiration_date")
                    .HasColumnType("datetime");

                entity.Property(e => e.RedemptionDate)
                    .HasColumnName("redemption_date")
                    .HasColumnType("datetime");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");
            });
        }

        private void PgSqlAddOAuthToken()
        {
            modelBuilder.Entity<OAuthToken>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("pk_identity_oauth_tokens");

                entity.ToTable("identity_oauth_tokens");

                entity.HasIndex(e => e.ReferenceId)
                    .HasDatabaseName("idx_identity_oauth_tokens_reference_id");

                RemoveOpenIddictIndex(entity);
                entity.HasIndex("ApplicationId", "Subject", "Status", "Type")
                    .HasDatabaseName("idx_identity_oauth_tokens_app_subject_status_type");

                entity.HasIndex(e => e.CreationDate)
                    .HasDatabaseName("idx_identity_oauth_tokens_creation_date");

                entity.HasIndex("AuthorizationId")
                    .HasDatabaseName("idx_identity_oauth_tokens_authorization_id");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36);

                entity.Property(e => e.ApplicationId)
                    .HasColumnName("application_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36);

                entity.Property<string>("AuthorizationId")
                    .HasColumnName("authorization_id")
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

                entity.Property(e => e.ReferenceId)
                    .HasColumnName("reference_id")
                    .HasColumnType("varchar");

                entity.Property(e => e.Payload)
                    .HasColumnName("payload")
                    .HasColumnType("text");

                entity.Property(e => e.Properties)
                    .HasColumnName("properties")
                    .HasColumnType("text");

                entity.Property(e => e.CreationDate)
                    .HasColumnName("creation_date")
                    .HasColumnType("timestamp");

                entity.Property(e => e.ExpirationDate)
                    .HasColumnName("expiration_date")
                    .HasColumnType("timestamp");

                entity.Property(e => e.RedemptionDate)
                    .HasColumnName("redemption_date")
                    .HasColumnType("timestamp");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar");
            });
        }
    }

    private static void RemoveOpenIddictIndex(EntityTypeBuilder<OAuthToken> entity)
    {
        var columns = new[] { "ApplicationId", "Status", "Subject", "Type" }.Select(name => (IReadOnlyProperty)entity.Metadata.FindProperty(name)).ToList();
        if (entity.Metadata.FindIndex(columns) is { } index)
        {
            entity.Metadata.RemoveIndex(index);
        }
    }
}
