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

/// <summary>A scope of the catalogue: <c>Name</c> is "<c>Group</c>:<c>Type</c>" as the API checks it, e.g. "files:read".</summary>
public class OAuthScope : OpenIddictEntityFrameworkCoreScope<string>
{
    public string Group { get; set; }
    public string Type { get; set; }
}

public static class OAuthScopeExtension
{
    public static ModelBuilderWrapper AddOAuthScope(this ModelBuilderWrapper modelBuilder)
    {
        return modelBuilder
            .Add(MySqlAddOAuthScope, Provider.MySql)
            .Add(PgSqlAddOAuthScope, Provider.PostgreSql);
    }

    extension(ModelBuilder modelBuilder)
    {
        private void MySqlAddOAuthScope()
        {
            modelBuilder.Entity<OAuthScope>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("PRIMARY");

                entity.ToTable("identity_oauth_scopes")
                    .HasCharSet("utf8");

                entity.HasIndex(e => e.Name)
                    .HasDatabaseName("name");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Name)
                    .HasColumnName("name")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Group)
                    .HasColumnName("group")
                    .HasColumnType("varchar")
                    .HasMaxLength(255)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci")
                    .IsRequired();

                entity.Property(e => e.Type)
                    .HasColumnName("type")
                    .HasColumnType("varchar")
                    .HasMaxLength(255)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci")
                    .IsRequired();

                entity.Property(e => e.DisplayName)
                    .HasColumnName("display_name")
                    .HasColumnType("varchar")
                    .HasMaxLength(255)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.DisplayNames)
                    .HasColumnName("display_names")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Description)
                    .HasColumnName("description")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Descriptions)
                    .HasColumnName("descriptions")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Resources)
                    .HasColumnName("resources")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.Properties)
                    .HasColumnName("properties")
                    .HasColumnType("text")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");
            });
        }

        private void PgSqlAddOAuthScope()
        {
            modelBuilder.Entity<OAuthScope>(entity =>
            {
                entity.HasKey(e => e.Id)
                    .HasName("pk_identity_oauth_scopes");

                entity.ToTable("identity_oauth_scopes");

                entity.HasIndex(e => e.Name)
                    .HasDatabaseName("idx_identity_oauth_scopes_name");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36);

                entity.Property(e => e.Name)
                    .HasColumnName("name")
                    .HasColumnType("varchar");

                entity.Property(e => e.Group)
                    .HasColumnName("group")
                    .HasColumnType("varchar")
                    .HasMaxLength(255)
                    .IsRequired();

                entity.Property(e => e.Type)
                    .HasColumnName("type")
                    .HasColumnType("varchar")
                    .HasMaxLength(255)
                    .IsRequired();

                entity.Property(e => e.DisplayName)
                    .HasColumnName("display_name")
                    .HasColumnType("varchar")
                    .HasMaxLength(255);

                entity.Property(e => e.DisplayNames)
                    .HasColumnName("display_names")
                    .HasColumnType("text");

                entity.Property(e => e.Description)
                    .HasColumnName("description")
                    .HasColumnType("text");

                entity.Property(e => e.Descriptions)
                    .HasColumnName("descriptions")
                    .HasColumnType("text");

                entity.Property(e => e.Resources)
                    .HasColumnName("resources")
                    .HasColumnType("text");

                entity.Property(e => e.Properties)
                    .HasColumnName("properties")
                    .HasColumnType("text");

                entity.Property(e => e.ConcurrencyToken)
                    .HasColumnName("concurrency_token")
                    .HasColumnType("varchar");
            });
        }
    }
}
