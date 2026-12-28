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
/// Covers how <see cref="FilesModuleSpecifics"/> rewrites <c>files_security</c> rows while a portal is
/// being restored into a new tenant, where every folder and file gets a brand-new id.
/// </summary>
[Trait("Category", "Backup")]
[Trait("Feature", "Restore")]
public class FilesModuleSpecificsTests
{
    // files_security.entry_type as stored in the database: 1 = folder, 2 = file.
    private const int FolderEntryType = 1;

    private const int OldTenantId = 1;
    private const int NewTenantId = 7;
    private const int OldFolderId = 2749;
    private const int NewFolderId = 2774;

    private static readonly string _oldOwner = Guid.NewGuid().ToString();
    private static readonly string _newOwner = Guid.NewGuid().ToString();

    private static TestableFilesModuleSpecifics CreateSpecifics()
    {
        var helpers = new Helpers(new InstanceCrypto(new MachinePseudoKeys(new ConfigurationBuilder().Build())));

        return new TestableFilesModuleSpecifics(helpers);
    }

    private static ColumnMapper CreateColumnMapper()
    {
        var columnMapper = new ColumnMapper();
        columnMapper.SetMapping("tenants_tenants", "id", OldTenantId, NewTenantId);
        columnMapper.SetMapping("files_folder", "id", OldFolderId, NewFolderId);
        columnMapper.SetMapping("core_user", "id", _oldOwner, _newOwner);
        columnMapper.Commit();

        return columnMapper;
    }

    private static TableInfo CreateSecurityTable() => new("files_security", "tenant_id") { UserIDColumns = ["owner"] };

    private static DataRowInfo CreateSecurityRow(bool withInternalEntryId, object entryId)
    {
        var row = new DataRowInfo("files_security");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("entry_id", entryId);

        if (withInternalEntryId)
        {
            row.SetValue("internal_entry_id", OldFolderId);
        }

        row.SetValue("entry_type", FolderEntryType);
        row.SetValue("subject", Guid.NewGuid().ToString());
        row.SetValue("owner", _oldOwner);

        return row;
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "82056")]
    public async Task TryPrepareRow_FilesSecurity_RemapsInternalEntryIdAlongsideEntryId()
    {
        // Arrange — a share record of a public room whose folder gets a new id on restore
        var specifics = CreateSpecifics();
        var row = CreateSecurityRow(withInternalEntryId: true, entryId: OldFolderId.ToString());

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), CreateSecurityTable(), row);

        // Assert — internal_entry_id must follow entry_id, otherwise every query joining on it
        // stops matching the restored folder and the room looks unshared
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["entry_id"]).Should().Be(NewFolderId);
        Convert.ToInt32(preparedRow["internal_entry_id"]).Should().Be(NewFolderId);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "82056")]
    public async Task TryPrepareRow_FilesSecurity_WhenInternalEntryIdMissingFromDump_DerivesItFromEntryId()
    {
        // Arrange — a backup taken before the internal_entry_id column existed
        var specifics = CreateSpecifics();
        var row = CreateSecurityRow(withInternalEntryId: false, entryId: OldFolderId.ToString());

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), CreateSecurityTable(), row);

        // Assert — the column is filled in rather than left at the database default of 0
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["internal_entry_id"]).Should().Be(NewFolderId);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "82056")]
    public async Task TryPrepareRow_FilesSecurity_ThirdPartyEntry_KeepsInternalEntryIdZero()
    {
        // Arrange — third-party entries are addressed by hash and have no internal id
        const string oldHash = "0123456789abcdef0123456789abcdef";
        const string newHash = "fedcba9876543210fedcba9876543210";

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping("files_thirdparty_id_mapping", "hash_id", oldHash, newHash);
        columnMapper.Commit();

        var row = CreateSecurityRow(withInternalEntryId: false, entryId: oldHash);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, CreateSecurityTable(), row);

        // Assert — matches how SecurityDao writes third-party share records
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        preparedRow!["entry_id"].Should().Be(newHash);
        Convert.ToInt32(preparedRow["internal_entry_id"]).Should().Be(0);
    }

    [Fact]
    public async Task TryPrepareRow_FilesGroup_RemapsTenantAndOwner()
    {
        // Arrange — a room group belongs to the user who created it
        var specifics = CreateSpecifics();
        var table = DeclaredTable(specifics, "files_group");

        var row = new DataRowInfo("files_group");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("name", "My rooms");
        row.SetValue("icon", "folder");
        row.SetValue("user_id", _oldOwner);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), table, row);

        // Assert — the id column is left to the autoincrement, so only tenant and owner are rewritten
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["tenant_id"]).Should().Be(NewTenantId);
        preparedRow["user_id"].Should().Be(_newOwner);
        preparedRow.Should().NotContainKey("id");
    }

    [Fact]
    public async Task TryPrepareRow_FilesRoomGroup_InternalRoom_RemapsGroupAndRoom()
    {
        // Arrange — a link between a room group and an internal room
        const int oldGroupId = 11;
        const int newGroupId = 42;

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping("files_group", "id", oldGroupId, newGroupId);
        columnMapper.Commit();

        var row = CreateRoomGroupRow(oldGroupId, internalRoomId: OldFolderId, thirdPartyRoomId: null);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, DeclaredTable(specifics, "files_roomgroup"), row);

        // Assert — both the group and the room must follow their new ids
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["group_id"]).Should().Be(newGroupId);
        Convert.ToInt32(preparedRow["internal_room_id"]).Should().Be(NewFolderId);
    }

    /// <summary>
    /// The internal id of a third-party link is unset, and the archive can present that as a missing
    /// value, an empty string or <see cref="DBNull"/> — all three must be treated the same.
    /// </summary>
    public static TheoryData<object?> UnsetInternalRoomIds => [(object?)null, "", DBNull.Value];

    [Theory]
    [MemberData(nameof(UnsetInternalRoomIds))]
    public async Task TryPrepareRow_FilesRoomGroup_ThirdPartyRoom_RemapsProviderId(object? unsetInternalRoomId)
    {
        // Arrange — a third-party room is addressed as "{selector}-{providerId}", the shape stored by
        // RoomGroupDao and seen in a real archive as "drive-1"
        const int oldGroupId = 11;
        const int newGroupId = 42;
        const int oldProviderId = 1;
        const int newProviderId = 9;

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping("files_group", "id", oldGroupId, newGroupId);
        columnMapper.SetMapping("files_thirdparty_account", "id", oldProviderId, newProviderId);
        columnMapper.Commit();

        var row = new DataRowInfo("files_roomgroup");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("group_id", oldGroupId);
        row.SetValue("internal_room_id", unsetInternalRoomId);
        row.SetValue("thirdparty_room_id", $"drive-{oldProviderId}");

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, DeclaredTable(specifics, "files_roomgroup"), row);

        // Assert — the provider id inside the string follows the restored account
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["group_id"]).Should().Be(newGroupId);
        preparedRow["thirdparty_room_id"].Should().Be($"drive-{newProviderId}");
    }

    [Theory]
    // entry_type as stored in the database: 1 = folder, 2 = file.
    [InlineData(1)]
    [InlineData(2)]
    public async Task TryPrepareRow_FilesOrder_RemapsEntryAndParentFolder(int entryType)
    {
        // Arrange — the manual position of an entry inside its parent folder
        const int oldParentId = 100;
        const int newParentId = 500;

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping(entryType == 1 ? "files_folder" : "files_file", "id", OldFolderId, NewFolderId);
        columnMapper.SetMapping("files_folder", "id", oldParentId, newParentId);
        columnMapper.Commit();

        var row = new DataRowInfo("files_order");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("entry_id", OldFolderId);
        row.SetValue("entry_type", entryType);
        row.SetValue("parent_folder_id", oldParentId);
        row.SetValue("order", 3);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, DeclaredTable(specifics, "files_order"), row);

        // Assert — both the ordered entry and the folder it is ordered in have to follow their new ids
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["entry_id"]).Should().Be(NewFolderId);
        Convert.ToInt32(preparedRow["parent_folder_id"]).Should().Be(newParentId);
        Convert.ToInt32(preparedRow["order"]).Should().Be(3);
    }

    [Fact]
    public async Task TryPrepareRow_FilesAiProjectRoom_RemapsProjectAndRoom()
    {
        // Arrange — an Instructions or Knowledge room linked to an AI project
        const int oldRoomId = 100;
        const int newRoomId = 500;

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping("files_folder", "id", OldFolderId, NewFolderId);
        columnMapper.SetMapping("files_folder", "id", oldRoomId, newRoomId);
        columnMapper.Commit();

        var row = new DataRowInfo("files_ai_project_room");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("project_id", OldFolderId);
        row.SetValue("room_id", oldRoomId);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, DeclaredTable(specifics, "files_ai_project_room"), row);

        // Assert — both the project and the linked room are folders and have to follow their new ids
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["project_id"]).Should().Be(NewFolderId);
        Convert.ToInt32(preparedRow["room_id"]).Should().Be(newRoomId);
    }

    [Fact]
    public async Task TryPrepareRow_FilesSkill_RemapsFile()
    {
        // Arrange — the frontmatter of a skill file in an Instructions room
        const int oldFileId = 100;
        const int newFileId = 500;

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping("files_file", "id", oldFileId, newFileId);
        columnMapper.Commit();

        var row = new DataRowInfo("files_skill");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("file_id", oldFileId);
        row.SetValue("name", "pdf-review");
        row.SetValue("description", "Reviews PDF documents");

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, DeclaredTable(specifics, "files_skill"), row);

        // Assert — the row follows its file; the texts are copied as they are
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["file_id"]).Should().Be(newFileId);
        preparedRow["name"].Should().Be("pdf-review");
    }

    [Fact]
    public async Task TryPrepareRow_FilesKnowledgeWebsite_RemapsTenantRoomAndCreator()
    {
        // Arrange — a website added to a Knowledge room
        const string url = "https://help.example.com/Pricing";
        const string urlHash = "0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0";

        var specifics = CreateSpecifics();

        var row = new DataRowInfo("files_knowledge_website");
        row.SetValue("id", 5);
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("room_id", OldFolderId);
        row.SetValue("url", url);
        row.SetValue("url_hash", urlHash);
        row.SetValue("title", "Pricing");
        row.SetValue("create_by", _oldOwner);
        row.SetValue("create_on", new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc));

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "files_knowledge_website"), row);

        // Assert — the website follows the restored room and its creator; the address and its hash are copied as they are
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["tenant_id"]).Should().Be(NewTenantId);
        Convert.ToInt32(preparedRow["room_id"]).Should().Be(NewFolderId);
        preparedRow["create_by"].Should().Be(_newOwner);
        preparedRow["url"].Should().Be(url);
        preparedRow["url_hash"].Should().Be(urlHash);
        preparedRow["title"].Should().Be("Pricing");
    }

    [Theory]
    [InlineData(VectorizationStatus.Completed)]
    [InlineData(VectorizationStatus.InProgress)]
    public async Task TryPrepareRow_FilesKnowledgeWebsite_BecomesFailed(VectorizationStatus archivedStatus)
    {
        // Arrange
        var specifics = CreateSpecifics();
        var row = CreateKnowledgeWebsiteRow(archivedStatus, deletedOn: null);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "files_knowledge_website"), row);

        // Assert
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["vectorization_status"]).Should().Be((int)VectorizationStatus.Failed);
    }

    [Fact]
    public async Task TryPrepareRow_FilesKnowledgeWebsite_MarkedDeleted_IsNotRestored()
    {
        // Arrange
        var specifics = CreateSpecifics();
        var row = CreateKnowledgeWebsiteRow(VectorizationStatus.Completed, deletedOn: new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc));

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(CreateColumnMapper(), DeclaredTable(specifics, "files_knowledge_website"), row);

        // Assert
        prepared.Should().BeFalse();
        preparedRow.Should().BeNull();
    }

    private static DataRowInfo CreateKnowledgeWebsiteRow(VectorizationStatus status, DateTime? deletedOn)
    {
        var row = new DataRowInfo("files_knowledge_website");
        row.SetValue("id", 5);
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("room_id", OldFolderId);
        row.SetValue("url", "https://help.example.com/Pricing");
        row.SetValue("vectorization_status", (int)status);
        row.SetValue("create_by", _oldOwner);
        row.SetValue("create_on", new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc));
        row.SetValue("deleted_on", deletedOn);

        return row;
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    public async Task TryPrepareRow_FilesMetadataLink_RemapsTemplateEntryAndSourceFolder(int entryType, bool inherited)
    {
        // Arrange — a template assigned to an entry, either directly or inherited from a cascading folder
        const int oldTemplateId = 11;
        const int newTemplateId = 44;
        const int oldSourceFolderId = 300;
        const int newSourceFolderId = 900;

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping(entryType == 1 ? "files_folder" : "files_file", "id", OldFolderId, NewFolderId);
        columnMapper.SetMapping("files_metadata_template", "id", oldTemplateId, newTemplateId);
        columnMapper.SetMapping("files_folder", "id", oldSourceFolderId, newSourceFolderId);
        columnMapper.Commit();

        var row = new DataRowInfo("files_metadata_link");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("template_id", oldTemplateId);
        row.SetValue("entry_id", OldFolderId);
        row.SetValue("entry_type", entryType);
        row.SetValue("is_cascade", 0);
        row.SetValue("cascade_conflict", 0);
        row.SetValue("source_folder_id", inherited ? oldSourceFolderId : null);
        row.SetValue("create_by", _oldOwner);
        row.SetValue("create_on", DateTime.UtcNow);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, DeclaredTable(specifics, "files_metadata_link"), row);

        // Assert — the template, the entry and the cascading source all live in the new tenant under new ids
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["tenant_id"]).Should().Be(NewTenantId);
        Convert.ToInt32(preparedRow["template_id"]).Should().Be(newTemplateId);
        Convert.ToInt32(preparedRow["entry_id"]).Should().Be(NewFolderId);
        preparedRow["create_by"].Should().Be(_newOwner);

        if (inherited)
        {
            Convert.ToInt32(preparedRow["source_folder_id"]).Should().Be(newSourceFolderId);
        }
        else
        {
            preparedRow["source_folder_id"].Should().BeNull("a direct assignment has no source folder to remap");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TryPrepareRow_FilesMetadataValue_RemapsFieldAndEntry(int entryType)
    {
        // Arrange — a value of a template field stored on an entry
        const int oldFieldId = 21;
        const int newFieldId = 84;

        var specifics = CreateSpecifics();
        var columnMapper = CreateColumnMapper();
        columnMapper.SetMapping(entryType == 1 ? "files_folder" : "files_file", "id", OldFolderId, NewFolderId);
        columnMapper.SetMapping("files_metadata_field", "id", oldFieldId, newFieldId);
        columnMapper.Commit();

        var row = new DataRowInfo("files_metadata_value");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("entry_id", OldFolderId);
        row.SetValue("entry_type", entryType);
        row.SetValue("field_id", oldFieldId);
        row.SetValue("option_id", "");
        row.SetValue("value_string", "ACME");
        row.SetValue("value_number", null);
        row.SetValue("value_date", null);
        row.SetValue("create_by", _oldOwner);
        row.SetValue("create_on", DateTime.UtcNow);
        row.SetValue("modified_by", _oldOwner);
        row.SetValue("modified_on", DateTime.UtcNow);

        // Act
        var (prepared, preparedRow) = await specifics.PrepareRowAsync(columnMapper, DeclaredTable(specifics, "files_metadata_value"), row);

        // Assert — the value follows both its field and its entry to their new ids, the payload is untouched
        prepared.Should().BeTrue();
        preparedRow.Should().NotBeNull();
        Convert.ToInt32(preparedRow!["field_id"]).Should().Be(newFieldId);
        Convert.ToInt32(preparedRow["entry_id"]).Should().Be(NewFolderId);
        preparedRow["value_string"].Should().Be("ACME");
        preparedRow["modified_by"].Should().Be(_newOwner);
    }

    /// <summary>
    /// Takes the table definition from the module instead of restating it, so these tests also fail when
    /// the declaration itself is missing rather than only when the id relations are.
    /// </summary>
    private static TableInfo DeclaredTable(TestableFilesModuleSpecifics specifics, string name)
    {
        var table = specifics.Tables.SingleOrDefault(t => t.Name == name);

        table.Should().NotBeNull($"{name} has to be declared in FilesModuleSpecifics to be backed up at all");

        return table!;
    }

    private static DataRowInfo CreateRoomGroupRow(int groupId, int? internalRoomId, string? thirdPartyRoomId)
    {
        var row = new DataRowInfo("files_roomgroup");
        row.SetValue("tenant_id", OldTenantId);
        row.SetValue("group_id", groupId);
        row.SetValue("internal_room_id", internalRoomId);
        row.SetValue("thirdparty_room_id", thirdPartyRoomId);

        return row;
    }

    /// <summary>
    /// Exposes the protected row-preparation hook. The restore path never touches the connection for
    /// <c>files_security</c> columns, so it is safe to leave it unset here.
    /// </summary>
    private sealed class TestableFilesModuleSpecifics(Helpers helpers)
        : FilesModuleSpecifics(NullLogger<ModuleProvider>.Instance, helpers)
    {
        public Task<(bool, Dictionary<string, object>)> PrepareRowAsync(ColumnMapper columnMapper, TableInfo table, DataRowInfo row)
        {
            return TryPrepareRow(false, null!, columnMapper, table, row);
        }
    }
}
