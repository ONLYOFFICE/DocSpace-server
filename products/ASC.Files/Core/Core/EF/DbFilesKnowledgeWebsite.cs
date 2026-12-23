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

namespace ASC.Files.Core.EF;

public class DbFilesKnowledgeWebsite : BaseEntity
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int RoomId { get; set; }
    public required string Url { get; set; }
    public required string UrlHash { get; set; }
    public string Title { get; set; }
    public string SortTitle { get; private set; }
    public Guid CreateBy { get; set; }
    public DateTime CreateOn { get; set; }
    public VectorizationStatus VectorizationStatus { get; set; }
    public DateTime? DeletedOn { get; set; }

    public DbTenant Tenant { get; set; }

    public override object[] GetKeys()
    {
        return [Id];
    }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class DbFilesKnowledgeWebsiteMapper
{
    [MapPropertyFromSource(nameof(KnowledgeWebsite.Title), Use = nameof(MapTitle))]
    [MapProperty(nameof(DbFilesKnowledgeWebsite.CreateOn), nameof(KnowledgeWebsite.CreateOn), Use = nameof(MapCreateOn))]
    public static partial KnowledgeWebsite Map(this DbFilesKnowledgeWebsite source);

    private static string MapTitle(DbFilesKnowledgeWebsite source)
    {
        return source.Title ?? source.Url;
    }

    private static DateTime MapCreateOn(DateTime createOn)
    {
        return DateTime.SpecifyKind(createOn, DateTimeKind.Utc);
    }
}

public static class DbFilesKnowledgeWebsiteExtension
{
    public const int UrlMaxLength = 2048;
    public const int UrlHashLength = 64;
    public const int TitleMaxLength = 400;
    private const string ActiveUrlHash = "ActiveUrlHash";

    public static ModelBuilderWrapper AddDbFilesKnowledgeWebsite(this ModelBuilderWrapper modelBuilder)
    {
        modelBuilder.Entity<DbFilesKnowledgeWebsite>().Navigation(e => e.Tenant).AutoInclude(false);

        modelBuilder
            .Add(MySqlAddDbFilesKnowledgeWebsite, Provider.MySql)
            .Add(PgSqlAddDbFilesKnowledgeWebsite, Provider.PostgreSql);

        return modelBuilder;
    }

    extension(ModelBuilder modelBuilder)
    {
        public void MySqlAddDbFilesKnowledgeWebsite()
        {
            modelBuilder.Entity<DbFilesKnowledgeWebsite>(entity =>
            {
                entity.ToTable("files_knowledge_website")
                    .HasCharSet("utf8");

                entity.Property(e => e.Id).HasColumnName("id");

                entity.Property(e => e.TenantId).HasColumnName("tenant_id");

                entity.Property(e => e.RoomId).HasColumnName("room_id");

                entity.Property(e => e.Url)
                    .HasColumnName("url")
                    .HasColumnType($"varchar({UrlMaxLength})")
                    .HasCharSet("utf8mb4")
                    .UseCollation("utf8mb4_general_ci")
                    .IsRequired();

                entity.Property(e => e.UrlHash)
                    .HasColumnName("url_hash")
                    .HasColumnType($"char({UrlHashLength})")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci")
                    .IsRequired();

                entity.Property(e => e.Title)
                    .HasColumnName("title")
                    .HasColumnType($"varchar({TitleMaxLength})")
                    .HasCharSet("utf8mb4")
                    .UseCollation("utf8mb4_general_ci");

                entity.Property(e => e.SortTitle)
                    .HasColumnName("sort_title")
                    .HasColumnType($"varchar({TitleMaxLength})")
                    .HasCharSet("utf8mb4")
                    .UseCollation("utf8mb4_general_ci")
                    .HasComputedColumnSql($"LEFT(COALESCE(`title`, SUBSTRING(`url`, LOCATE('://', `url`) + 3)), {TitleMaxLength})", stored: true);

                entity.Property(e => e.CreateBy)
                    .IsRequired()
                    .HasColumnName("create_by")
                    .HasColumnType("char(38)")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.CreateOn)
                    .HasColumnName("create_on")
                    .HasColumnType("datetime");

                entity.Property(e => e.VectorizationStatus)
                    .HasColumnName("vectorization_status");

                entity.Property(e => e.DeletedOn)
                    .HasColumnName("deleted_on")
                    .HasColumnType("datetime");

                entity.Property<string>(ActiveUrlHash)
                    .HasColumnName("active_url_hash")
                    .HasColumnType($"char({UrlHashLength})")
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci")
                    .HasComputedColumnSql("IF(`deleted_on` IS NULL, `url_hash`, NULL)", stored: true);

                entity.HasIndex(nameof(DbFilesKnowledgeWebsite.TenantId), nameof(DbFilesKnowledgeWebsite.RoomId), ActiveUrlHash)
                    .IsUnique()
                    .HasDatabaseName("uq_knowledge_website_url");

                entity.HasIndex(e => e.DeletedOn)
                    .HasDatabaseName("idx_knowledge_website_deleted");

                entity.HasIndex(e => new { e.TenantId, e.RoomId, e.CreateOn })
                    .HasDatabaseName("idx_knowledge_website_created");

                entity.HasIndex(e => new { e.TenantId, e.RoomId, e.DeletedOn, e.SortTitle })
                    .HasDatabaseName("idx_knowledge_website_sort_title");
            });
        }

        public void PgSqlAddDbFilesKnowledgeWebsite()
        {
            modelBuilder.Entity<DbFilesKnowledgeWebsite>(entity =>
            {
                entity.ToTable("files_knowledge_website");

                entity.Property(e => e.Id)
                    .HasColumnName("id")
                    .HasColumnType("integer");

                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .HasColumnType("integer");

                entity.Property(e => e.RoomId)
                    .HasColumnName("room_id")
                    .HasColumnType("integer");

                entity.Property(e => e.Url)
                    .HasColumnName("url")
                    .HasColumnType($"varchar({UrlMaxLength})")
                    .IsRequired();

                entity.Property(e => e.UrlHash)
                    .HasColumnName("url_hash")
                    .HasColumnType($"char({UrlHashLength})")
                    .IsRequired();

                entity.Property(e => e.Title)
                    .HasColumnName("title")
                    .HasColumnType($"varchar({TitleMaxLength})");

                entity.Property(e => e.SortTitle)
                    .HasColumnName("sort_title")
                    .HasColumnType($"varchar({TitleMaxLength})")
                    .HasComputedColumnSql($"LEFT(COALESCE(title, SUBSTRING(url, STRPOS(url, '://') + 3)), {TitleMaxLength})", stored: true);

                entity.Property(e => e.CreateBy)
                    .IsRequired()
                    .HasColumnName("create_by")
                    .HasColumnType("uuid");

                entity.Property(e => e.CreateOn)
                    .HasColumnName("create_on")
                    .HasColumnType("timestamptz");

                entity.Property(e => e.VectorizationStatus)
                    .HasColumnName("vectorization_status")
                    .HasColumnType("integer");

                entity.Property(e => e.DeletedOn)
                    .HasColumnName("deleted_on")
                    .HasColumnType("timestamptz");

                entity.HasIndex(e => new { e.TenantId, e.RoomId, e.UrlHash })
                    .IsUnique()
                    .HasFilter("deleted_on IS NULL")
                    .HasDatabaseName("uq_knowledge_website_url");

                entity.HasIndex(e => e.DeletedOn)
                    .HasDatabaseName("idx_knowledge_website_deleted");

                entity.HasIndex(e => new { e.TenantId, e.RoomId, e.CreateOn })
                    .HasDatabaseName("idx_knowledge_website_created");

                entity.HasIndex(e => new { e.TenantId, e.RoomId, e.SortTitle, e.Id })
                    .HasFilter("deleted_on IS NULL")
                    .HasDatabaseName("idx_knowledge_website_sort_title");
            });
        }
    }
}
