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

using ASC.Files.Core.Core.Thirdparty;

namespace ASC.Data.Backup.Tasks.Modules;

public class FilesModuleSpecifics(ILogger<ModuleProvider> logger, Helpers helpers) : ModuleSpecificsBase(helpers)
{
    public override ModuleName ModuleName => ModuleName.Files;
    public override IEnumerable<TableInfo> Tables => _tables;
    public override IEnumerable<RelationInfo> TableRelations => _tableRelations;

    private const string _bunchRightNodeStartProject = "projects/project/";
    private const string _bunchRightNodeStartCrmOpportunity = "crm/opportunity/";
    private const string _bunchRightNodeStartMy = "files/my/";
    private const string _bunchRightNodeStartTrash = "files/trash/";
    private const string _bunchRightNodeStartPrivacy = "files/privacy/";

    private static readonly Regex _regexIsInteger = new(@"^\d+$", RegexOptions.Compiled);

    private readonly TableInfo[] _tables =
    [
        new("files_file", "tenant_id", "id", IdType.Integer)
            {
                UserIDColumns = ["create_by", "modified_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}, {"modified_on", false}}
            },
            new("files_folder", "tenant_id", "id")
            {
                UserIDColumns = ["create_by", "modified_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}, {"modified_on", false}}
            },
            new("files_bunch_objects", "tenant_id"),
            new("files_folder_tree"),
            new("files_security", "tenant_id") {UserIDColumns = ["owner"] },
            new("files_thirdparty_account", "tenant_id", "id")
            {
                UserIDColumns = ["user_id"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}}
            },
            new("files_thirdparty_id_mapping", "tenant_id"),
            new("files_room_settings", "tenant_id"),
            new("files_group", "tenant_id", "id") { UserIDColumns = ["user_id"] },
            new("files_roomgroup", "tenant_id", "id"),
            new("files_order", "tenant_id"),
            new("files_ai_project_room", "tenant_id"),
            new("files_skill", "tenant_id"),
            new("files_knowledge_website", "tenant_id", "id")
            {
                UserIDColumns = ["create_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}}
            },

            // metadata templates: the template and field ids are autoincrement and get remapped, the link and
            // value rows carry composite keys only and follow the remapped template, field and entry ids
            new("files_metadata_template", "tenant_id", "id")
            {
                UserIDColumns = ["create_by", "modified_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}, {"modified_on", false}}
            },
            new("files_metadata_field", "tenant_id", "id")
            {
                UserIDColumns = ["create_by", "modified_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}, {"modified_on", false}}
            },
            new("files_metadata_link", "tenant_id")
            {
                UserIDColumns = ["create_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}}
            },
            new("files_metadata_value", "tenant_id")
            {
                UserIDColumns = ["create_by", "modified_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}, {"modified_on", false}}
            }
    ];

    private readonly RelationInfo[] _tableRelations =
    [
        new("core_user", "id", "files_bunch_objects", "right_node", typeof(TenantsModuleSpecifics),
                x =>
                {
                    var rightNode = Convert.ToString(x["right_node"]);

                    return rightNode.StartsWith(_bunchRightNodeStartMy) || rightNode.StartsWith(_bunchRightNodeStartTrash) || rightNode.StartsWith(_bunchRightNodeStartPrivacy);
                }),
            new("core_user", "id", "files_security", "subject", typeof(TenantsModuleSpecifics)),
            new("core_group", "id", "files_security", "subject", typeof(TenantsModuleSpecifics)),

            new("files_folder", "id", "files_bunch_objects", "left_node"),
            new("files_folder", "id", "files_room_settings", "room_id"),
            new("ai_providers", "id", "files_room_settings", "chat_provider_id"),
            new("files_folder", "id", "files_file", "folder_id"),
            new("files_folder", "id", "files_folder", "parent_id"),
            new("files_folder", "id", "files_folder_tree", "folder_id"),
            new("files_folder", "id", "files_folder_tree", "parent_id"),
            new("files_file", "id", "files_security", "entry_id",
                x => Convert.ToInt32(x["entry_type"]) == 2 && _regexIsInteger.IsMatch(Convert.ToString(x["entry_id"]))),

            new("files_folder", "id", "files_security", "entry_id",
                x => Convert.ToInt32(x["entry_type"]) == 1 && _regexIsInteger.IsMatch(Convert.ToString(x["entry_id"]))),

            new("files_thirdparty_id_mapping", "hash_id", "files_security", "entry_id",
                x => !_regexIsInteger.IsMatch(Convert.ToString(x["entry_id"]))),

            new("files_thirdparty_account", "id", "files_thirdparty_id_mapping", "id"),
            new("files_thirdparty_account", "id", "files_thirdparty_id_mapping", "hash_id"),

            new("files_group", "id", "files_roomgroup", "group_id"),

            // A room-group link points at either an internal folder or a third-party room, never both,
            // so each id column gets its own relation guarded by the column that is actually filled in.
            new("files_folder", "id", "files_roomgroup", "internal_room_id", HasInternalRoom),

            // thirdparty_room_id holds the same shape as files_thirdparty_id_mapping.id and
            // files_thirdparty_account.folder_id — "{selector}-{providerId}" — and neither of those has a
            // ColumnMapper entry of its own. The only thing that can be remapped is the provider id
            // embedded in the string, so the account is the parent here.
            new("files_thirdparty_account", "id", "files_roomgroup", "thirdparty_room_id", HasThirdPartyRoom),

            // files_order.entry_id is an int column, so unlike files_security there is no third-party
            // variant to guard against — only the entry type tells a file from a folder.
            new("files_file", "id", "files_order", "entry_id", x => Convert.ToInt32(x["entry_type"]) == 2),
            new("files_folder", "id", "files_order", "entry_id", x => Convert.ToInt32(x["entry_type"]) == 1),
            new("files_folder", "id", "files_order", "parent_folder_id"),

            new("files_folder", "id", "files_ai_project_room", "project_id"),
            new("files_folder", "id", "files_ai_project_room", "room_id"),

            new("files_file", "id", "files_skill", "file_id"),

            new("files_folder", "id", "files_knowledge_website", "room_id"),

            // metadata entry_id columns are int and are stored for the internal entries only, so like
            // files_order the entry type alone tells a file from a folder
            new("files_metadata_template", "id", "files_metadata_field", "template_id"),
            new("files_metadata_template", "id", "files_metadata_link", "template_id"),
            new("files_file", "id", "files_metadata_link", "entry_id", x => Convert.ToInt32(x["entry_type"]) == 2),
            new("files_folder", "id", "files_metadata_link", "entry_id", x => Convert.ToInt32(x["entry_type"]) == 1),
            // source_folder_id is filled for the inherited (cascade) links only and stays NULL otherwise
            new("files_folder", "id", "files_metadata_link", "source_folder_id", HasSourceFolder),
            new("files_metadata_field", "id", "files_metadata_value", "field_id"),
            new("files_file", "id", "files_metadata_value", "entry_id", x => Convert.ToInt32(x["entry_type"]) == 2),
            new("files_folder", "id", "files_metadata_value", "entry_id", x => Convert.ToInt32(x["entry_type"]) == 1)
    ];

    private static readonly Regex _regexThirdPartyProviderId = new(
        "(?<=(?:" + string.Join("-|", Selectors.All.Select(s => s.Id)) + "-))\\d+", RegexOptions.Compiled);

    private static bool HasInternalRoom(DataRowInfo row)
    {
        // A third-party link leaves this column NULL, which arrives as DBNull or as an empty string
        // depending on how the archive was written.
        var value = Convert.ToString(row["internal_room_id"]);

        return !string.IsNullOrEmpty(value) && value != "0";
    }

    private static bool HasThirdPartyRoom(DataRowInfo row)
    {
        return !string.IsNullOrEmpty(Convert.ToString(row["thirdparty_room_id"]));
    }

    private static bool HasSourceFolder(DataRowInfo row)
    {
        var value = Convert.ToString(row["source_folder_id"]);

        return !string.IsNullOrEmpty(value) && value != "0";
    }

    /// <summary>
    /// Rewrites the provider id embedded in a third-party room id, the same way the
    /// <c>files_thirdparty_id_mapping</c> rows and <c>files_thirdparty_account.folder_id</c> are rewritten.
    /// </summary>
    private static bool TryRemapThirdPartyRoomId(ColumnMapper columnMapper, ref object value)
    {
        var strValue = Convert.ToString(value);
        if (string.IsNullOrEmpty(strValue))
        {
            return true;
        }

        var remapped = false;

        var result = _regexThirdPartyProviderId.Replace(strValue, match =>
        {
            var providerId = columnMapper.GetMapping("files_thirdparty_account", "id", match.Value);
            if (providerId == null)
            {
                return match.Value;
            }

            remapped = true;

            return Convert.ToString(providerId);
        });

        if (!remapped)
        {
            return false;
        }

        value = result;

        return true;
    }

    public override bool TryAdjustFilePath(bool dump, ColumnMapper columnMapper, ref string filePath)
    {
        var match = Regex.Match(filePath.Replace('\\', '/'), @"^folder_\d+/file_(?'fileId'\d+)/(?'versionExtension'v\d+/[\.\w]+)$", RegexOptions.Compiled);
        if (match.Success)
        {
            var fileId = columnMapper.GetMapping("files_file", "id", match.Groups["fileId"].Value);
            if (fileId == null)
            {
                if (!dump)
                {
                    return false;
                }

                fileId = match.Groups["fileId"].Value;
            }

            filePath = string.Format("folder_{0}/file_{1}/{2}", (Convert.ToInt32(fileId) / 1000 + 1) * 1000, fileId, match.Groups["versionExtension"].Value);

            return true;
        }

        return false;
    }

    public override void PrepareData(DataTable data, BackupCorrection backupCorrection)
    {
        switch (data.TableName)
        {
            case "files_folder":
                {
                    for (var i = 0; i < data.Rows.Count; i++)
                    {
                        var folderId = Convert.ToInt32(data.Rows[i]["id"]);

                        if (backupCorrection.FoldersTable.TryGetValue(folderId, out var correction))
                        {
                            data.Rows[i]["counter"] = correction;
                        }
                    }

                    break;
                }
            case "files_file":
                {
                    for (var i = 0; i < data.Rows.Count; i++)
                    {
                        data.Rows[i]["thumb"] = "0";
                    }

                    break;
                }
            case "files_thirdparty_account":
                {
                    var providerColumn = data.Columns.Cast<DataColumn>().Single(c => c.ColumnName == "provider");
                    var pwdColumn = data.Columns.Cast<DataColumn>().Single(c => c.ColumnName == "password");
                    var tokenColumn = data.Columns.Cast<DataColumn>().Single(c => c.ColumnName == "token");
                    for (var i = 0; i < data.Rows.Count; i++)
                    {
                        var row = data.Rows[i];
                        try
                        {
                            row[pwdColumn] = Helpers.CreateHash2(row[pwdColumn] as string);
                            row[tokenColumn] = Helpers.CreateHash2(row[tokenColumn] as string);
                        }
                        catch (Exception ex)
                        {
                            logger.ErrorCanNotPrepareData(row[providerColumn] as string, ex);
                            data.Rows.Remove(row);
                            i--;
                        }
                    }

                    break;
                }
        }
    }

    protected override string GetSelectCommandConditionText(int tenantId, TableInfo table)
    {
        return table.Name switch
        {
            "files_folder_tree" => "inner join files_folder as t1 on t1.id = t.folder_id where t1.tenant_id = " + tenantId,
            "files_file" =>
                // do not backup previus backup files
                "where not exists(select 1 from backup_backup b where b.tenant_id = t.tenant_id and b.storage_path = t.id) and t.tenant_id = " + tenantId,
            _ => base.GetSelectCommandConditionText(tenantId, table)
        };
    }

    protected override async Task<(bool, Dictionary<string, object>)> TryPrepareRow(bool dump, DbConnection connection, ColumnMapper columnMapper,
        TableInfo table, DataRowInfo row)
    {
        if (row.TableName == "files_knowledge_website")
        {
            if (row.HasColumn("deleted_on") && row["deleted_on"] is not (null or DBNull))
            {
                return (false, null);
            }

            var (prepared, preparedRow) = await base.TryPrepareRow(dump, connection, columnMapper, table, row);
            if (!prepared)
            {
                return (false, null);
            }

            // the page text is not in a backup, and a completed website cannot be indexed again
            preparedRow["vectorization_status"] = (int)VectorizationStatus.Failed;

            return (true, preparedRow);
        }

        if (row.TableName == "files_thirdparty_id_mapping")
        {
            //todo: think...
            var preparedRow = new Dictionary<string, object>();

            object folderId = null;
            var ids = string.Join("-|", Selectors.All.Select(s => s.Id));
            var sboxId = Regex.Replace(row[2].ToString(), @"(?<=(?:" + $"{ids}-" + @"))\d+", match =>
            {
                folderId = columnMapper.GetMapping("files_thirdparty_account", "id", match.Value);

                return Convert.ToString(folderId);
            }, RegexOptions.Compiled);

            if (folderId == null)
            {
                return (false, null);
            }

            var hashBytes = MD5.HashData(Encoding.UTF8.GetBytes(sboxId));
            var hashedId = BitConverter.ToString(hashBytes).Replace("-", "").ToLower();

            preparedRow.Add("hash_id", hashedId);
            preparedRow.Add("id", sboxId);
            preparedRow.Add("tenant_id", columnMapper.GetTenantMapping());

            columnMapper.SetMapping("files_thirdparty_id_mapping", "hash_id", row["hash_id"], hashedId);

            return (true, preparedRow);
        }

        if (row.TableName == "files_security")
        {
            var (prepared, preparedRow) = await base.TryPrepareRow(dump, connection, columnMapper, table, row);
            if (!prepared)
            {
                return (false, null);
            }

            // internal_entry_id duplicates entry_id for internal entries, but it has no relation of its
            // own, so without this it keeps the source portal's id after a restore and every query that
            // joins on it (share flags, ParentShared, tree lookups) stops matching the restored folder.
            // Derive it from the already remapped entry_id; third-party entries have no internal id and
            // keep 0, exactly as SecurityDao writes them.
            preparedRow["internal_entry_id"] =
                preparedRow.TryGetValue("entry_id", out var entryId) && int.TryParse(Convert.ToString(entryId), out var internalEntryId)
                    ? internalEntryId
                    : 0;

            return (true, preparedRow);
        }

        return await base.TryPrepareRow(dump, connection, columnMapper, table, row);
    }

    protected override bool TryPrepareValue(bool dump, DbConnection connection, ColumnMapper columnMapper, TableInfo table, string columnName, IEnumerable<RelationInfo> relations, ref object value)
    {
        var relationList = relations.ToList();
        if (relationList.All(x => x.ChildTable == "files_security" && x.ChildColumn == "subject"))
        {
            //note: value could be ShareForEveryoneID and in that case result should be always false
            var strVal = Convert.ToString(value);
            if (Helpers.IsEmptyOrSystemUser(strVal) || Helpers.IsEmptyOrSystemGroup(strVal))
            {
                return true;
            }

            foreach (var relation in relationList)
            {
                var mapping = columnMapper.GetMapping(relation.ParentTable, relation.ParentColumn, value);
                if (mapping != null)
                {
                    value = mapping;

                    return true;
                }
            }

            return true;
        }

        return base.TryPrepareValue(dump, connection, columnMapper, table, columnName, relationList, ref value);
    }

    protected override bool TryPrepareValue(DbConnection connection, ColumnMapper columnMapper, RelationInfo relation, ref object value)
    {
        if (relation.ChildTable == "files_roomgroup" && relation.ChildColumn == "thirdparty_room_id")
        {
            return TryRemapThirdPartyRoomId(columnMapper, ref value);
        }

        if (relation.ChildTable == "files_bunch_objects" && relation.ChildColumn == "right_node")
        {
            var strValue = Convert.ToString(value);

            var start = GetStart(strValue);
            if (start == null)
            {
                return false;
            }

            var entityId = columnMapper.GetMapping(relation.ParentTable, relation.ParentColumn, strValue[start.Length..]);
            if (entityId == null)
            {
                return false;
            }

            value = strValue[..start.Length] + entityId;

            return true;
        }

        return base.TryPrepareValue(connection, columnMapper, relation, ref value);
    }

    protected override bool TryPrepareValue(DbConnection connection, ColumnMapper columnMapper, TableInfo table, string columnName, ref object value)
    {
        switch (table.Name)
        {
            case "files_thirdparty_account" when columnName is "password" or "token" && value != null:
                try
                {
                    value = Helpers.CreateHash(value as string); // save original hash
                }
                catch (Exception err)
                {
                    logger.ErrorCanNotPrepareValue(value as string, err);
                    value = null;
                }
                return true;
            case "files_folder" when columnName is "create_by" or "modified_by":
                base.TryPrepareValue(connection, columnMapper, table, columnName, ref value);

                return true;
            default:
                return base.TryPrepareValue(connection, columnMapper, table, columnName, ref value);
        }
    }

    private static string GetStart(string value)
    {
        var allStarts = new[] { _bunchRightNodeStartProject, _bunchRightNodeStartMy, _bunchRightNodeStartPrivacy, _bunchRightNodeStartTrash, _bunchRightNodeStartCrmOpportunity };

        return allStarts.FirstOrDefault(value.StartsWith);
    }
}



public class FilesModuleSpecifics2(Helpers helpers) : ModuleSpecificsBase(helpers)
{
    public override ModuleName ModuleName => ModuleName.Files2;
    public override IEnumerable<TableInfo> Tables => _tables;
    public override IEnumerable<RelationInfo> TableRelations => _rels;

    private static readonly Regex _regexIsInteger = new(@"^\d+$", RegexOptions.Compiled);
    private const string _tagStartMessage = "Message";
    private const string _tagStartTask = "Task";
    private const string _tagStartProject = "Project";
    private const string _tagStartRelationshipEvent = "RelationshipEvent_";

    private readonly TableInfo[] _tables =
    [
        new("files_tag", "tenant_id", "id") {UserIDColumns = ["owner"] },
            new("files_tag_link", "tenant_id")
            {
                UserIDColumns = ["create_by"],
                DateColumns = new Dictionary<string, bool> {{"create_on", false}}
            }
    ];

    private readonly RelationInfo[] _rels =
    [
        new("files_tag", "id", "files_tag_link", "tag_id", typeof(FilesModuleSpecifics)),

            new("files_file", "id", "files_tag_link", "entry_id", typeof(FilesModuleSpecifics),
                x => Convert.ToInt32(x["entry_type"]) == 2 && _regexIsInteger.IsMatch(Convert.ToString(x["entry_id"]))),

            new("files_folder", "id", "files_tag_link", "entry_id",typeof(FilesModuleSpecifics),
                x => Convert.ToInt32(x["entry_type"]) == 1 && _regexIsInteger.IsMatch(Convert.ToString(x["entry_id"]))),

            new("files_thirdparty_id_mapping", "hash_id", "files_tag_link", "entry_id", typeof(FilesModuleSpecifics),
                x => !_regexIsInteger.IsMatch(Convert.ToString(x["entry_id"])))
    ];

    protected override bool TryPrepareValue(DbConnection connection, ColumnMapper columnMapper, RelationInfo relation, ref object value)
    {
        if (relation.ChildTable == "files_tag" && relation.ChildColumn == "name")
        {
            var str = Convert.ToString(value);
            var start = GetStart(str);
            if (start == null)
            {
                return false;
            }
            var entityId = columnMapper.GetMapping(relation.ParentTable, relation.ParentColumn, str[start.Length..]);
            if (entityId == null)
            {
                return false;
            }
            value = str[..start.Length] + entityId;

            return true;
        }

        return base.TryPrepareValue(connection, columnMapper, relation, ref value);
    }

    private static string GetStart(string value)
    {
        var allStarts = new[] { _tagStartMessage, _tagStartTask, _tagStartRelationshipEvent, _tagStartProject };

        return allStarts.FirstOrDefault(value.StartsWith);
    }
}
