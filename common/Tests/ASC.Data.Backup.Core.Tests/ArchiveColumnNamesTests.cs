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

namespace ASC.Data.Backup.Core.Tests;

/// <summary>
/// The names of a column in the archive and in the database can differ in case (webstudio_settings has TenantID on
/// MySQL and tenantid on PostgreSQL): the insert takes the column all the same, under the name the database has.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "PostgreSql")]
public class ArchiveColumnNamesTests
{
    [Fact]
    public async Task CreateInsertCommand_ColumnsDifferingInCase_AreInsertedUnderTheNamesOfTheTable()
    {
        var specifics = new WebStudioModuleSpecifics(NullLogger<ModuleProvider>.Instance, new Helpers(new InstanceCrypto(new MachinePseudoKeys(new ConfigurationBuilder().Build()))));
        var table = specifics.Tables.Single(t => t.Name == "webstudio_settings");
        table.Columns = ["tenantid", "id", "userid", "data"];

        var row = new DataRowInfo(table.Name);
        row.SetValue("TenantID", 1);
        row.SetValue("ID", Guid.NewGuid().ToString());
        row.SetValue("UserID", Guid.Empty.ToString());
        row.SetValue("Data", "{}");
        row.SetValue("dropped", "x");

        var mapper = new ColumnMapper();
        mapper.SetMapping("tenants_tenants", "id", 1, 7);
        mapper.Commit();

        await using var connection = new Npgsql.NpgsqlConnection();
        await using var command = await specifics.CreateInsertCommand(false, connection, mapper, table, row);

        command.CommandText.Should().StartWith("insert into \"webstudio_settings\"(\"tenantid\",\"id\",\"userid\",\"data\") values(@tenantid,@id,@userid,@data)");
        command.Parameters.Cast<DbParameter>().Select(p => p.ParameterName).Should().Equal("@tenantid", "@id", "@userid", "@data");
        command.Parameters["@tenantid"].Value.Should().Be(7);
    }
}
