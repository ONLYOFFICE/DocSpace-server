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

/// <summary>
/// A row of the Java service's tables that the migrator has moved, found here or refused for good, with no record of which: a client
/// (<see cref="PrincipalId"/> empty) or a consent of a user to a client. A recorded row is not read again, so what was
/// deleted here does not come back, and the backup leaves it out. One more row per portal, with the client id empty and
/// the portal's id as the principal (<see cref="PortalStart"/>), keeps when the first run that found Java rows of that
/// portal started: the rows of the portal that still wait or fail are refused once the migrator's wait limit has passed
/// from it, and deleting it starts that count again (CODE-ONLY).
/// </summary>
public class OAuthJavaMove
{
    public const string Client = "";

    /// <summary>The principal of the row that keeps a portal's start; its client id is empty.</summary>
    public static string PortalStart(long tenantId)
    {
        return tenantId.ToString(CultureInfo.InvariantCulture);
    }

    public string ClientId { get; set; }

    /// <summary>The user of a consent, or <see cref="Client"/> for the client itself.</summary>
    public string PrincipalId { get; set; }

    public DateTime MovedOn { get; set; }
}

public static class OAuthJavaMoveExtension
{
    public static ModelBuilderWrapper AddOAuthJavaMove(this ModelBuilderWrapper modelBuilder)
    {
        return modelBuilder
            .Add(MySqlAddOAuthJavaMove, Provider.MySql)
            .Add(PgSqlAddOAuthJavaMove, Provider.PostgreSql);
    }

    extension(ModelBuilder modelBuilder)
    {
        private void MySqlAddOAuthJavaMove()
        {
            modelBuilder.Entity<OAuthJavaMove>(entity =>
            {
                entity.HasKey(e => new { e.ClientId, e.PrincipalId })
                    .HasName("PRIMARY");

                entity.ToTable("identity_oauth_java_moves")
                    .HasCharSet("utf8");

                entity.Property(e => e.ClientId)
                    .HasColumnName("client_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.PrincipalId)
                    .HasColumnName("principal_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(255)
                    .HasCharSet("utf8")
                    .UseCollation("utf8_general_ci");

                entity.Property(e => e.MovedOn)
                    .HasColumnName("moved_on")
                    .HasColumnType("datetime");
            });
        }

        private void PgSqlAddOAuthJavaMove()
        {
            modelBuilder.Entity<OAuthJavaMove>(entity =>
            {
                entity.HasKey(e => new { e.ClientId, e.PrincipalId })
                    .HasName("pk_identity_oauth_java_moves");

                entity.ToTable("identity_oauth_java_moves");

                entity.Property(e => e.ClientId)
                    .HasColumnName("client_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(36);

                entity.Property(e => e.PrincipalId)
                    .HasColumnName("principal_id")
                    .HasColumnType("varchar")
                    .HasMaxLength(255);

                entity.Property(e => e.MovedOn)
                    .HasColumnName("moved_on")
                    .HasColumnType("timestamp");
            });
        }
    }
}
