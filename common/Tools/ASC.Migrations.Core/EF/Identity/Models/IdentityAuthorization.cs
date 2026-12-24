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

namespace ASC.Migrations.Core.Identity;

public class IdentityAuthorization
{
    public string? Id { get; set; }

    public string RegisteredClientId { get; set; } = null!;

    public string PrincipalId { get; set; } = null!;

    public int TenantId { get; set; }

    public long? OwnerTenantId { get; set; }

    public string? OwnerUserId { get; set; }

    public string? State { get; set; }

    public string? Attributes { get; set; }

    public string? AuthorizationGrantType { get; set; }

    public string? AuthorizedScopes { get; set; }

    public string? AuthorizationCodeValue { get; set; }

    public string? AuthorizationCodeMetadata { get; set; }

    public DateTime? AuthorizationCodeIssuedAt { get; set; }

    public DateTime? AuthorizationCodeExpiresAt { get; set; }

    public string? AccessTokenType { get; set; }

    public string? AccessTokenValue { get; set; }

    public string? AccessTokenHash { get; set; }

    public string? AccessTokenScopes { get; set; }

    public string? AccessTokenMetadata { get; set; }

    public DateTime? AccessTokenIssuedAt { get; set; }

    public DateTime? AccessTokenExpiresAt { get; set; }

    public string? RefreshTokenValue { get; set; }

    public string? RefreshTokenHash { get; set; }

    public string? RefreshTokenMetadata { get; set; }

    public DateTime? RefreshTokenIssuedAt { get; set; }

    public DateTime? RefreshTokenExpiresAt { get; set; }

    public bool? IsInvalidated { get; set; }

    public DateTime? ModifiedAt { get; set; }

    public DateTime? PurgeAt { get; set; }

    public string? IdTokenValue { get; set; }
    public string? IdTokenClaims { get; set; }
    public string? IdTokenMetadata { get; set; }
    public DateTime? IdTokenIssuedAt { get; set; }
    public DateTime? IdTokenExpiresAt { get; set; }

    public DbTenant Tenant { get; set; }
}

public static class IdentityExtension
{
    public static ModelBuilderWrapper AddIdentity(this ModelBuilderWrapper modelBuilder)
    {
        modelBuilder.Entity<IdentityAuthorization>().Navigation(e => e.Tenant).AutoInclude(false);

        modelBuilder
            .Add(MySqlAddIdentity, Provider.MySql)
            .Add(PgSqlAddIdentity, Provider.PostgreSql);

        return modelBuilder;
    }

    extension(ModelBuilder modelBuilder)
    {
        public void MySqlAddIdentity()
        {
            modelBuilder.Entity<IdentityAuthorization>(entity =>
            {
                entity.HasKey(e => new { e.PrincipalId, e.RegisteredClientId, e.AuthorizationGrantType }).HasName("PRIMARY");

                entity.ToTable("identity_authorizations");

                entity.HasIndex(e => e.Id, "UK_id").IsUnique();

                entity.HasIndex(e => e.Id, "idx_identity_authorizations_id");

                entity.HasIndex(e => e.AccessTokenHash, "idx_identity_authorizations_access_token_hash")
                    .HasPrefixLength(64);

                entity.HasIndex(e => e.RefreshTokenHash, "idx_identity_authorizations_refresh_token_hash")
                    .HasPrefixLength(64);

                entity.HasIndex(e => e.State, "idx_identity_authorizations_state");

                entity.HasIndex(e => e.AuthorizationCodeValue, "idx_identity_authorizations_authorization_code_value")
                    .HasPrefixLength(255);

                entity.HasIndex(e => e.RegisteredClientId, "idx_identity_authorizations_registered_client_id");

                entity.HasIndex(e => e.TenantId, "idx_identity_authorizations_tenant_id");

                entity.HasIndex(e => new { e.OwnerTenantId, e.OwnerUserId }, "idx_identity_authorizations_owner");

                entity.HasIndex(e => e.PurgeAt, "idx_identity_authorizations_purge_at");

                entity.Property(e => e.PrincipalId).HasColumnName("principal_id");
                entity.Property(e => e.RegisteredClientId)
                    .HasColumnName("registered_client_id");
                entity.Property(e => e.AccessTokenExpiresAt)
                    .HasMaxLength(6)
                    .HasColumnName("access_token_expires_at");
                entity.Property(e => e.AccessTokenHash)
                    .HasColumnType("text")
                    .HasColumnName("access_token_hash");
                entity.Property(e => e.AccessTokenIssuedAt)
                    .HasMaxLength(6)
                    .HasColumnName("access_token_issued_at");
                entity.Property(e => e.AccessTokenMetadata)
                    .HasColumnType("text")
                    .HasColumnName("access_token_metadata");
                entity.Property(e => e.AccessTokenScopes)
                    .HasColumnType("text")
                    .HasColumnName("access_token_scopes");
                entity.Property(e => e.AccessTokenType)
                    .HasMaxLength(255)
                    .HasColumnName("access_token_type");
                entity.Property(e => e.AccessTokenValue)
                    .HasColumnType("text")
                    .HasColumnName("access_token_value");
                entity.Property(e => e.Attributes)
                    .HasColumnType("text")
                    .HasColumnName("attributes");
                entity.Property(e => e.AuthorizationCodeExpiresAt)
                    .HasMaxLength(6)
                    .HasColumnName("authorization_code_expires_at");
                entity.Property(e => e.AuthorizationCodeIssuedAt)
                    .HasMaxLength(6)
                    .HasColumnName("authorization_code_issued_at");
                entity.Property(e => e.AuthorizationCodeMetadata)
                    .HasMaxLength(255)
                    .HasColumnName("authorization_code_metadata");
                entity.Property(e => e.AuthorizationCodeValue)
                    .HasColumnType("text")
                    .HasColumnName("authorization_code_value");
                entity.Property(e => e.AuthorizationGrantType)
                    .HasMaxLength(255)
                    .HasColumnName("authorization_grant_type");
                entity.Property(e => e.AuthorizedScopes)
                    .HasColumnType("text")
                    .HasColumnName("authorized_scopes");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.IsInvalidated)
                    .HasDefaultValueSql("'0'")
                    .HasColumnName("is_invalidated");
                entity.Property(e => e.ModifiedAt)
                    .HasMaxLength(6)
                    .HasColumnName("modified_at");
                entity.Property(e => e.PurgeAt)
                    .HasColumnType("datetime(6)")
                    .HasColumnName("purge_at")
                    .HasComputedColumnSql(
                        "GREATEST(COALESCE(modified_at, TIMESTAMP'1000-01-01 00:00:00'), " +
                        "COALESCE(authorization_code_expires_at, TIMESTAMP'1000-01-01 00:00:00'), " +
                        "COALESCE(access_token_expires_at, TIMESTAMP'1000-01-01 00:00:00'), " +
                        "COALESCE(refresh_token_expires_at, TIMESTAMP'1000-01-01 00:00:00'), " +
                        "COALESCE(id_token_expires_at, TIMESTAMP'1000-01-01 00:00:00'))",
                        stored: false);
                entity.Property(e => e.RefreshTokenExpiresAt)
                    .HasMaxLength(6)
                    .HasColumnName("refresh_token_expires_at");
                entity.Property(e => e.RefreshTokenHash)
                    .HasColumnType("text")
                    .HasColumnName("refresh_token_hash");
                entity.Property(e => e.RefreshTokenIssuedAt)
                    .HasMaxLength(6)
                    .HasColumnName("refresh_token_issued_at");
                entity.Property(e => e.RefreshTokenMetadata)
                    .HasColumnType("text")
                    .HasColumnName("refresh_token_metadata");
                entity.Property(e => e.RefreshTokenValue)
                    .HasColumnType("text")
                    .HasColumnName("refresh_token_value");
                entity.Property(e => e.State)
                    .HasMaxLength(500)
                    .HasColumnName("state");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.OwnerTenantId)
                    .HasColumnName("owner_tenant_id");
                entity.Property(e => e.OwnerUserId)
                    .HasMaxLength(255)
                    .HasColumnName("owner_user_id");

                entity.Property(e => e.IdTokenValue)
                    .HasColumnType("text")
                    .HasColumnName("id_token_value");

                entity.Property(e => e.IdTokenClaims)
                    .HasColumnType("text")
                    .HasColumnName("id_token_claims");

                entity.Property(e => e.IdTokenMetadata)
                    .HasColumnType("text")
                    .HasColumnName("id_token_metadata");

                entity.Property(e => e.IdTokenIssuedAt)
                    .HasMaxLength(6)
                    .HasColumnName("id_token_issued_at");

                entity.Property(e => e.IdTokenExpiresAt)
                    .HasMaxLength(6)
                    .HasColumnName("id_token_expires_at");

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(b => b.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }

        public void PgSqlAddIdentity()
        {
            // Same table, key, columns and indexes as the MySQL section, for symmetry (the indexes without MySQL's prefix
            // lengths, the dates as timestamptz), except purge_at and its index, which only the MySQL purge event reads
            // (PurgeAt is ignored below). The Java containers of IDENTITY_JAVA=true write these rows on
            // PostgreSQL too; the .NET service keeps its grants in the identity_oauth_ tables. The text
            // columns stay text, not jsonb, which would refuse a value that is not JSON. principal_id,
            // registered_client_id and id get the varchar(255) MySQL gives a string key or index column. Index names
            // carry the table name, since PostgreSQL scopes them to the schema.
            modelBuilder.Entity<IdentityAuthorization>(entity =>
            {
                entity.HasKey(e => new { e.PrincipalId, e.RegisteredClientId, e.AuthorizationGrantType })
                    .HasName("pk_identity_authorizations");

                entity.ToTable("identity_authorizations");

                entity.HasIndex(e => e.Id, "uk_identity_authorizations_id").IsUnique();

                entity.HasIndex(e => e.Id, "idx_identity_authorizations_id");

                entity.HasIndex(e => e.AccessTokenHash, "idx_identity_authorizations_access_token_hash");

                entity.HasIndex(e => e.RefreshTokenHash, "idx_identity_authorizations_refresh_token_hash");

                entity.HasIndex(e => e.State, "idx_identity_authorizations_state");

                entity.HasIndex(e => e.AuthorizationCodeValue, "idx_identity_authorizations_authorization_code_value");

                entity.HasIndex(e => e.RegisteredClientId, "idx_identity_authorizations_registered_client_id");

                entity.HasIndex(e => e.TenantId, "idx_identity_authorizations_tenant_id");

                entity.HasIndex(e => new { e.OwnerTenantId, e.OwnerUserId }, "idx_identity_authorizations_owner");

                entity.Property(e => e.PrincipalId)
                    .HasMaxLength(255)
                    .HasColumnName("principal_id");
                entity.Property(e => e.RegisteredClientId)
                    .HasMaxLength(255)
                    .HasColumnName("registered_client_id");
                entity.Property(e => e.AccessTokenExpiresAt)
                    .HasColumnName("access_token_expires_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.AccessTokenHash)
                    .HasColumnName("access_token_hash")
                    .HasColumnType("text");
                entity.Property(e => e.AccessTokenIssuedAt)
                    .HasColumnName("access_token_issued_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.AccessTokenMetadata)
                    .HasColumnName("access_token_metadata")
                    .HasColumnType("text");
                entity.Property(e => e.AccessTokenScopes)
                    .HasColumnName("access_token_scopes")
                    .HasColumnType("text");
                entity.Property(e => e.AccessTokenType)
                    .HasMaxLength(255)
                    .HasColumnName("access_token_type");
                entity.Property(e => e.AccessTokenValue)
                    .HasColumnName("access_token_value")
                    .HasColumnType("text");
                entity.Property(e => e.Attributes)
                    .HasColumnName("attributes")
                    .HasColumnType("text");
                entity.Property(e => e.AuthorizationCodeExpiresAt)
                    .HasColumnName("authorization_code_expires_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.AuthorizationCodeIssuedAt)
                    .HasColumnName("authorization_code_issued_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.AuthorizationCodeMetadata)
                    .HasMaxLength(255)
                    .HasColumnName("authorization_code_metadata");
                entity.Property(e => e.AuthorizationCodeValue)
                    .HasColumnName("authorization_code_value")
                    .HasColumnType("text");
                entity.Property(e => e.AuthorizationGrantType)
                    .HasMaxLength(255)
                    .HasColumnName("authorization_grant_type");
                entity.Property(e => e.AuthorizedScopes)
                    .HasColumnName("authorized_scopes")
                    .HasColumnType("text");
                entity.Property(e => e.Id)
                    .HasMaxLength(255)
                    .HasColumnName("id");
                entity.Property(e => e.IsInvalidated)
                    .HasColumnName("is_invalidated")
                    .HasDefaultValueSql("false");
                entity.Property(e => e.ModifiedAt)
                    .HasColumnName("modified_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.RefreshTokenExpiresAt)
                    .HasColumnName("refresh_token_expires_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.RefreshTokenHash)
                    .HasColumnName("refresh_token_hash")
                    .HasColumnType("text");
                entity.Property(e => e.RefreshTokenIssuedAt)
                    .HasColumnName("refresh_token_issued_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.RefreshTokenMetadata)
                    .HasColumnName("refresh_token_metadata")
                    .HasColumnType("text");
                entity.Property(e => e.RefreshTokenValue)
                    .HasColumnName("refresh_token_value")
                    .HasColumnType("text");
                entity.Property(e => e.State)
                    .HasMaxLength(500)
                    .HasColumnName("state");
                entity.Property(e => e.TenantId)
                    .HasColumnName("tenant_id")
                    .IsRequired();
                entity.Property(e => e.OwnerTenantId).HasColumnName("owner_tenant_id");
                entity.Property(e => e.OwnerUserId)
                    .HasMaxLength(255)
                    .HasColumnName("owner_user_id");
                entity.Property(e => e.IdTokenValue)
                    .HasColumnName("id_token_value")
                    .HasColumnType("text");
                entity.Property(e => e.IdTokenClaims)
                    .HasColumnName("id_token_claims")
                    .HasColumnType("text");
                entity.Property(e => e.IdTokenMetadata)
                    .HasColumnName("id_token_metadata")
                    .HasColumnType("text");
                entity.Property(e => e.IdTokenIssuedAt)
                    .HasColumnName("id_token_issued_at")
                    .HasColumnType("timestamptz");
                entity.Property(e => e.IdTokenExpiresAt)
                    .HasColumnName("id_token_expires_at")
                    .HasColumnType("timestamptz");

                // Only the MySQL purge event reads this column; PostgreSQL has no such event.
                entity.Ignore(e => e.PurgeAt);

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}