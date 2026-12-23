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

namespace ASC.Data.Backup.Tasks.Modules;

/// <summary>
/// The OAuth applications of a portal and the consents of its users. Two generations of tables: the Java
/// service's <c>identity_*</c> ones, kept until they are dropped with that service, and the
/// <c>identity_oauth_*</c> ones of the .NET service.
/// </summary>
public class IdentityModuleSpecifics(ILogger<ModuleProvider> logger, Helpers helpers) : ModuleSpecificsBase(helpers)
{
    private const string JavaClients = "identity_clients";
    private const string Applications = "identity_oauth_applications";
    private const string Authorizations = "identity_oauth_authorizations";

    public override ModuleName ModuleName => ModuleName.Identity;

    public override IEnumerable<TableInfo> Tables => _tables;

    public override IEnumerable<RelationInfo> TableRelations => _tableRelations;

    private readonly TableInfo[] _tables =
    [
        // The creator and the last editor are mapped as those of an application below: the .NET service moves a client
        // with its creator when the creator is a user of the client's portal, and with the portal's owner otherwise.
        new(JavaClients, "tenant_id", "client_id", IdType.Guid),
        new("identity_authorizations", "tenant_id", "id", IdType.Guid){ UserIDColumns = ["principal_id"] },
        new("identity_client_allowed_origins"),
        new("identity_client_authentication_methods"),
        new("identity_client_redirect_uris"),
        new("identity_client_scopes"),
        new("identity_consents"){ UserIDColumns = ["principal_id"] },
        new("identity_consent_scopes"){ UserIDColumns = ["principal_id"] },

        // The creator and the last editor are mapped where the user is restored and kept otherwise (TryPrepareValue):
        // an application outlives its creator, and an administrator still sees it.
        new(Applications, "tenant_id", "id", IdType.Guid)
        {
            DateColumns = new Dictionary<string, bool> { { "created_on", true }, { "modified_on", true } }
        },

        // The tokens stay behind (BackupCoverageTests): they are signed and encrypted with the keys of the
        // installation that issued them.
        new(Authorizations, "tenant_id", "id", IdType.Guid)
        {
            UserIDColumns = ["subject"],
            DateColumns = new Dictionary<string, bool> { { "creation_date", true }, { "modified_on", true } }
        }
    ];

    private readonly RelationInfo[] _tableRelations =
    [
        new("identity_clients", "client_id", "identity_authorizations", "registered_client_id"),
        new("identity_clients", "client_id", "identity_client_allowed_origins", "client_id"),
        new("identity_clients", "client_id", "identity_client_authentication_methods", "client_id"),
        new("identity_clients", "client_id", "identity_client_redirect_uris", "client_id"),
        new("identity_clients", "client_id", "identity_client_scopes", "client_id"),
        new("identity_clients", "client_id", "identity_consents", "registered_client_id"),
        new("identity_clients", "client_id", "identity_consent_scopes", "registered_client_id"),
        new(Applications, "id", Authorizations, "application_id")
    ];

    public override void PrepareData(DataTable data, BackupCorrection backupCorrection)
    {
        if (data.TableName != Applications || !data.Columns.Contains("encrypted_secret"))
        {
            return;
        }

        // The secret the application API shows is encrypted with the instance key; the archive carries it in a form
        // another installation can read. The secret still works without it: the client is checked by its hash.
        foreach (DataRow row in data.Rows)
        {
            try
            {
                row["encrypted_secret"] = Helpers.CreateHash2(row["encrypted_secret"] as string);
            }
            catch (Exception ex)
            {
                logger.ErrorCanNotPrepareColumn(data.TableName, "encrypted_secret", ex);
                row["encrypted_secret"] = null;
            }
        }
    }

    protected override async Task<(bool, Dictionary<string, object>)> TryPrepareRow(bool dump, DbConnection connection, ColumnMapper columnMapper, TableInfo table, DataRowInfo row)
    {
        var (prepared, preparedRow) = await base.TryPrepareRow(dump, connection, columnMapper, table, row);

        if (!prepared || table.Name != Authorizations)
        {
            return (prepared, preparedRow);
        }

        // A consent of a user of this portal may be for an application of another portal, which this archive does not
        // carry. It is kept when that application exists where the portal is restored, and dropped otherwise.
        var applicationId = Convert.ToString(row["application_id"]);

        if (columnMapper.GetMapping(Applications, "id", applicationId) != null || await ApplicationExistsAsync(connection, applicationId))
        {
            return (true, preparedRow);
        }

        return (false, null);
    }

    protected virtual async Task<bool> ApplicationExistsAsync(DbConnection connection, string applicationId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"select count(*) from {Applications} where id = @id;";
        AddParameter(command, "id", applicationId);

        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
    }

    protected override bool TryPrepareValue(DbConnection connection, ColumnMapper columnMapper, TableInfo table, string columnName, ref object value)
    {
        if (table.Name == JavaClients && columnName is "created_by" or "modified_by" && value is not null and not DBNull)
        {
            value = columnMapper.GetUserMapping(Convert.ToString(value)) ?? value;

            return true;
        }

        if (table.Name != Applications)
        {
            return base.TryPrepareValue(connection, columnMapper, table, columnName, ref value);
        }

        switch (columnName)
        {
            // A new client id, as the Java service's backup gave one: the old id may still be in use on this installation.
            case "client_id":
                value = Guid.NewGuid().ToString();

                return true;
            case "created_by" or "modified_by" when value is not null and not DBNull:
                value = columnMapper.GetUserMapping(Convert.ToString(value)) ?? value;

                return true;
            case "encrypted_secret" when value is string secret:
                try
                {
                    value = Helpers.CreateHash(secret);
                }
                catch (Exception ex)
                {
                    logger.ErrorCanNotPrepareColumn(table.Name, columnName, ex);
                    value = null;
                }

                return true;
            default:
                return base.TryPrepareValue(connection, columnMapper, table, columnName, ref value);
        }
    }

    // A Java row the .NET service has moved (or refused) is recorded in identity_oauth_java_moves and left out: the
    // archive carries the client once, as its application, and a restore does not move it a second time.
    protected override string GetSelectCommandConditionText(int tenantId, TableInfo table, BackupSqlDialect dialect)
    {
        const string notMovedClient = " and not exists (select 1 from identity_oauth_java_moves as m where m.client_id = t1.client_id and m.principal_id = '')";

        switch (table.Name)
        {
            case "identity_clients" or "identity_client_allowed_origins" or "identity_client_authentication_methods" or "identity_client_redirect_uris" or "identity_client_scopes":
                return "inner join identity_clients as t1 on t1.client_id = t.client_id where t1.tenant_id = " + tenantId + notMovedClient;
            // A consent of a moved client goes with the client: restored without it, it would point at no client.
            case "identity_consents" or "identity_consent_scopes":
                return "inner join identity_clients as t1 on t1.client_id = t.registered_client_id where t1.tenant_id = " + tenantId + notMovedClient +
                    " and not exists (select 1 from identity_oauth_java_moves as m where m.client_id = t.registered_client_id and m.principal_id = t.principal_id)";
            case "identity_authorizations":
                return "inner join identity_clients as t1 on t1.client_id = t.registered_client_id where t.tenant_id = " + tenantId + notMovedClient;
            default:
                return base.GetSelectCommandConditionText(tenantId, table, dialect);
        }
    }
}
