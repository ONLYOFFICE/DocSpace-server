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

[Trait("Category", "Backup")]
[Trait("Feature", "Restore")]
public class IdentityModuleSpecificsTests
{
    private const int OldTenantId = 1;
    private const int NewTenantId = 7;

    private static readonly string _oldUser = Guid.NewGuid().ToString();
    private static readonly string _newUser = Guid.NewGuid().ToString();
    private static readonly string _oldApplication = Guid.NewGuid().ToString();
    private static readonly string _newApplication = Guid.NewGuid().ToString();

    [Fact]
    public async Task Application_GetsTheNewPortal_ANewClientId_AndItsRestoredCreator()
    {
        var specifics = CreateSpecifics();
        var row = ApplicationRow(createdBy: _oldUser, modifiedBy: _oldUser);

        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "identity_oauth_applications"), row);

        prepared.Should().BeTrue();
        Convert.ToInt32(preparedRow!["tenant_id"]).Should().Be(NewTenantId);
        preparedRow["client_id"].Should().NotBe(row["client_id"]);
        Guid.TryParse(Convert.ToString(preparedRow["client_id"]), out _).Should().BeTrue();
        preparedRow["created_by"].Should().Be(_newUser);
        preparedRow["modified_by"].Should().Be(_newUser);
        preparedRow["client_secret"].Should().Be(row["client_secret"], "the hash checks the secret on any installation");
    }

    [Fact]
    public async Task Application_OfACreatorWhoIsNotRestored_IsKept_WithTheOldCreator()
    {
        var specifics = CreateSpecifics();
        var gone = Guid.NewGuid().ToString();

        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "identity_oauth_applications"), ApplicationRow(createdBy: gone, modifiedBy: null));

        prepared.Should().BeTrue();
        preparedRow!["created_by"].Should().Be(gone);
        preparedRow["modified_by"].Should().BeNull();
    }

    /// <summary>
    /// An archive taken while the Java service ran carries only its tables. The .NET service moves a client when its
    /// creator is a user of the client's portal, so the restore has to name the restored user.
    /// </summary>
    [Fact]
    public async Task JavaClient_GetsTheNewPortal_AndItsRestoredCreator()
    {
        var specifics = CreateSpecifics();
        var row = JavaClientRow(createdBy: _oldUser, modifiedBy: _oldUser);

        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "identity_clients"), row);

        prepared.Should().BeTrue();
        Convert.ToInt32(preparedRow!["tenant_id"]).Should().Be(NewTenantId);
        preparedRow["created_by"].Should().Be(_newUser);
        preparedRow["modified_by"].Should().Be(_newUser);
    }

    [Fact]
    public async Task JavaClient_OfACreatorWhoIsNotRestored_IsKept_WithTheOldCreator()
    {
        var specifics = CreateSpecifics();
        var gone = Guid.NewGuid().ToString();

        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "identity_clients"), JavaClientRow(createdBy: gone, modifiedBy: null));

        prepared.Should().BeTrue();
        preparedRow!["created_by"].Should().Be(gone);
        preparedRow["modified_by"].Should().BeNull();
    }

    [Fact]
    public void Secret_IsCarriedInTheFormAnotherInstallationReads_AndEncryptedAgainOnRestore()
    {
        var specifics = CreateSpecifics();
        var crypto = Crypto();
        var data = new DataTable("identity_oauth_applications");
        data.Columns.Add("encrypted_secret", typeof(string));
        data.Rows.Add(crypto.Encrypt("the-secret"));

        specifics.PrepareData(data, new BackupCorrection());
        var archived = data.Rows[0]["encrypted_secret"] as string;
        object restored = archived!;
        specifics.PrepareValue(CreateColumnMapper(), DeclaredTable(specifics, "identity_oauth_applications"), "encrypted_secret", ref restored);

        archived.Should().StartWith("S|");
        crypto.Decrypt((string)restored).Should().Be("the-secret");
    }

    /// <summary>In the database the column OpenIddict checks holds its hash, which any installation checks as it is.</summary>
    [Fact]
    public void ClientSecretHash_IsCarriedAndRestoredAsItIs()
    {
        var specifics = CreateSpecifics();
        var data = new DataTable("identity_oauth_applications");
        data.Columns.Add("client_secret", typeof(string));
        data.Columns.Add("encrypted_secret", typeof(string));
        data.Rows.Add("AQAAAAEAACcQ-hash", Crypto().Encrypt("the-secret"));

        specifics.PrepareData(data, new BackupCorrection());
        var restored = data.Rows[0]["client_secret"];
        specifics.PrepareValue(CreateColumnMapper(), DeclaredTable(specifics, "identity_oauth_applications"), "client_secret", ref restored);

        data.Rows[0]["client_secret"].Should().Be("AQAAAAEAACcQ-hash");
        restored.Should().Be("AQAAAAEAACcQ-hash");
    }

    [Fact]
    public async Task Consent_GetsTheNewPortal_User_AndApplication()
    {
        var specifics = CreateSpecifics();

        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "identity_oauth_authorizations"), AuthorizationRow(_oldApplication, _oldUser));

        prepared.Should().BeTrue();
        Convert.ToInt32(preparedRow!["tenant_id"]).Should().Be(NewTenantId);
        preparedRow["subject"].Should().Be(_newUser);
        preparedRow["application_id"].Should().Be(_newApplication);
    }

    [Fact]
    public async Task Consent_OfAUserWhoIsNotRestored_IsDropped()
    {
        var specifics = CreateSpecifics();

        var (prepared, _) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "identity_oauth_authorizations"), AuthorizationRow(_oldApplication, Guid.NewGuid().ToString()));

        prepared.Should().BeFalse();
    }

    /// <summary>A user's consent to an application of another portal: the archive does not carry the application.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Consent_ToAnApplicationOfAnotherPortal_IsKeptOnlyWhereThatApplicationExists(bool exists)
    {
        var foreign = Guid.NewGuid().ToString();
        var specifics = CreateSpecifics(id => exists && id == foreign);

        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "identity_oauth_authorizations"), AuthorizationRow(foreign, _oldUser));

        prepared.Should().Be(exists);

        if (exists)
        {
            preparedRow!["application_id"].Should().Be(foreign);
        }
    }

    private static InstanceCrypto Crypto()
    {
        return new InstanceCrypto(new MachinePseudoKeys(new ConfigurationBuilder().Build()));
    }

    private static TestableIdentityModuleSpecifics CreateSpecifics(Func<string, bool>? applicationExists = null)
    {
        return new TestableIdentityModuleSpecifics(new Helpers(Crypto()), applicationExists ?? (_ => false));
    }

    private static ColumnMapper CreateColumnMapper()
    {
        var columnMapper = new ColumnMapper();
        columnMapper.SetMapping("tenants_tenants", "id", OldTenantId, NewTenantId);
        columnMapper.SetMapping("core_user", "id", _oldUser, _newUser);
        columnMapper.SetMapping("identity_oauth_applications", "id", _oldApplication, _newApplication);
        columnMapper.Commit();

        return columnMapper;
    }

    private static DataRowInfo ApplicationRow(string createdBy, string? modifiedBy)
    {
        var row = new DataRowInfo("identity_oauth_applications");
        row.SetValue("id", _oldApplication);
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("client_id", Guid.NewGuid().ToString());
        row.SetValue("client_secret", "AQAAAAEAACcQ-hash");
        row.SetValue("display_name", "Reporting");
        row.SetValue("created_by", createdBy);
        row.SetValue("modified_by", modifiedBy);

        return row;
    }

    private static DataRowInfo JavaClientRow(string createdBy, string? modifiedBy)
    {
        var row = new DataRowInfo("identity_clients");
        row.SetValue("client_id", Guid.NewGuid().ToString());
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("client_secret", "encrypted-by-java");
        row.SetValue("name", "Reporting");
        row.SetValue("created_by", createdBy);
        row.SetValue("modified_by", modifiedBy);

        return row;
    }

    private static DataRowInfo AuthorizationRow(string applicationId, string subject)
    {
        var row = new DataRowInfo("identity_oauth_authorizations");
        row.SetValue("id", Guid.NewGuid().ToString());
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("application_id", applicationId);
        row.SetValue("subject", subject);
        row.SetValue("type", "permanent");

        return row;
    }

    private static TableInfo DeclaredTable(TestableIdentityModuleSpecifics specifics, string name)
    {
        var table = specifics.Tables.SingleOrDefault(t => t.Name == name);

        table.Should().NotBeNull($"{name} has to be declared in IdentityModuleSpecifics to be backed up at all");

        return table!;
    }

    [Theory]
    [InlineData("identity_clients", "m.client_id = t1.client_id and m.principal_id = ''")]
    [InlineData("identity_client_redirect_uris", "m.client_id = t1.client_id and m.principal_id = ''")]
    [InlineData("identity_client_allowed_origins", "m.client_id = t1.client_id and m.principal_id = ''")]
    [InlineData("identity_client_scopes", "m.client_id = t1.client_id and m.principal_id = ''")]
    [InlineData("identity_client_authentication_methods", "m.client_id = t1.client_id and m.principal_id = ''")]
    [InlineData("identity_consents", "m.client_id = t.registered_client_id and m.principal_id = t.principal_id")]
    [InlineData("identity_consent_scopes", "m.client_id = t.registered_client_id and m.principal_id = t.principal_id")]
    [InlineData("identity_consents", "m.client_id = t1.client_id and m.principal_id = ''")]
    [InlineData("identity_consent_scopes", "m.client_id = t1.client_id and m.principal_id = ''")]
    [InlineData("identity_authorizations", "m.client_id = t1.client_id and m.principal_id = ''")]
    public void JavaRow_TheServiceHasMoved_IsLeftOutOfTheArchive(string table, string moved)
    {
        var specifics = CreateSpecifics();

        var condition = specifics.SelectCondition(OldTenantId, DeclaredTable(specifics, table));

        condition.Should().MatchRegex(@"\bt1?\.tenant_id = " + OldTenantId)
            .And.Contain("not exists (select 1 from identity_oauth_java_moves as m where " + moved + ")");
    }

    private sealed class TestableIdentityModuleSpecifics(Helpers helpers, Func<string, bool> applicationExists)
        : IdentityModuleSpecifics(NullLogger<ModuleProvider>.Instance, helpers)
    {
        public Task<(bool, Dictionary<string, object>)> PrepareRowAsync(ColumnMapper columnMapper, TableInfo table, DataRowInfo row)
        {
            return TryPrepareRow(false, null!, columnMapper, table, row);
        }

        public bool PrepareValue(ColumnMapper columnMapper, TableInfo table, string columnName, ref object value)
        {
            return TryPrepareValue(null!, columnMapper, table, columnName, ref value);
        }

        public string SelectCondition(int tenantId, TableInfo table)
        {
            return GetSelectCommandConditionText(tenantId, table, BackupSqlDialect.MySql);
        }

        protected override Task<bool> ApplicationExistsAsync(DbConnection connection, string applicationId)
        {
            return Task.FromResult(applicationExists(applicationId));
        }
    }
}
