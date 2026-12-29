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

namespace ASC.Data.Backup.Tasks;

public class RestoreDbModuleTask : PortalTaskBase
{
    private const int TransactionLength = 10000;

    // each of its rows is updated right after the INSERT, by its new id
    private const string ThirdPartyAccountTable = "files_thirdparty_account";

    private readonly IDataReadOperator _reader;
    private readonly ILogger<RestoreDbModuleTask> _logger;
    private readonly IModuleSpecifics _module;
    private readonly ColumnMapper _columnMapper;
    private readonly bool _replaceDate;
    private readonly bool _dump;
    private readonly string _region;

    public RestoreDbModuleTask(
        ILogger<RestoreDbModuleTask> logger,
        IModuleSpecifics module,
        IDataReadOperator reader,
        ColumnMapper columnMapper,
        DbFactory factory,
        bool replaceDate,
        bool dump,
        string region,
        StorageFactory storageFactory,
        StorageFactoryConfig storageFactoryConfig,
        ModuleProvider moduleProvider)
        : base(factory, logger, storageFactory, storageFactoryConfig, moduleProvider)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _columnMapper = columnMapper ?? throw new ArgumentNullException(nameof(columnMapper));
        DbFactory = factory ?? throw new ArgumentNullException(nameof(factory));
        _logger = logger;
        _module = module;
        _replaceDate = replaceDate;
        _dump = dump;
        _region = region;
        Init(-1);
    }

    public override async Task RunJob()
    {
        _logger.DebugBeginRestoreDataForModule(_module.ModuleName);
        SetStepsCount(_module.Tables.Count(t => !_ignoredTables.Contains(t.Name)));

        await using (var connection = DbFactory.OpenConnection(region: _region))
        {
            foreach (var table in _module.GetTablesOrdered().Where(t => !_ignoredTables.Contains(t.Name) && t.InsertMethod != InsertMethod.None))
            {
                _logger.DebugBeginRestoreTable(table.Name);

                var transactionData = new TransactionData();
                await ActionInvoker.TryAsync(state => RestoreTable(connection.Fix(), (TableInfo)state, transactionData), table, 5,
                    onAttemptFailure: _ => _columnMapper.Rollback(),
                    onFailure: error => throw ThrowHelper.CantRestoreTable(table.Name, error));

                await SetStepCompleted();
                _logger.DebugRowsInserted(transactionData.RowsInserted, table.Name);
            }
        }

        _logger.DebugEndRestoreDataForModule(_module.ModuleName);
    }

    private async Task RestoreTable(DbConnection connection, TableInfo tableInfo, TransactionData transactionData)
    {
        SetColumns(connection, tableInfo);

        await using var stream = _reader.GetEntry(KeyHelper.GetTableZipKey(_module, tableInfo.Name));
        if (stream == null)
        {
            return;
        }

        var lowImportanceRelations = _module
            .TableRelations
            .Where(r => string.Equals(r.ParentTable, tableInfo.Name, StringComparison.InvariantCultureIgnoreCase))
            .Where(r => r.Importance == RelationImportance.Low && !r.IsSelfRelation())
            .Select(r => Tuple.Create(r, _module.Tables.Single(t => t.Name == r.ChildTable)))
            .ToList();

        var batch = new InsertBatch(tableInfo.Name == ThirdPartyAccountTable ? 1 : InsertBatch.GetMaxRows(tableInfo, _module.TableRelations));
        var autoincrement = tableInfo.HasIdColumn() && tableInfo.IdType == IdType.Autoincrement;
        var idStep = autoincrement ? await GetAutoincrementStepAsync(connection) : 1;

        foreach (
            var rows in
                GetRows(tableInfo, stream)
                    .Skip(transactionData.TransactionsCommited * TransactionLength)
                    .MakeParts(TransactionLength))
        {
            await using var transaction = await connection.BeginTransactionAsync();
            var rowsSuccess = 0;
            var integerIds = new IntegerIdCounter();
            batch.Clear();

            foreach (var row in rows)
            {
                if (_replaceDate)
                {
                    foreach (var column in tableInfo.DateColumns)
                    {
                        _columnMapper.SetDateMapping(tableInfo.Name, column, row[column.Key]);
                    }
                }

                object oldIdValue = null;
                object newIdValue = null;

                if (tableInfo.HasIdColumn())
                {
                    oldIdValue = row[tableInfo.IdColumn];
                    newIdValue = _columnMapper.GetMapping(tableInfo.Name, tableInfo.IdColumn, oldIdValue);
                    if (newIdValue == null)
                    {
                        switch (tableInfo.IdType)
                        {
                            case IdType.Guid:
                                newIdValue = Guid.NewGuid().ToString("D");
                                break;
                            case IdType.GuidV7:
                                newIdValue = Guid.CreateVersion7().ToString("D");
                                break;
                            case IdType.Integer:
                                {
                                    // asked once for the rows of a batch, which are not in the table yet
                                    if (integerIds.NeedsTheTable)
                                    {
                                        var command = connection.CreateCommand();
                                        command.CommandText = $"select max({tableInfo.IdColumn}) from {tableInfo.Name};";
                                        integerIds.TableEndsAt((int)await command.WithTimeout(120).ExecuteScalarAsync());
                                    }

                                    newIdValue = integerIds.Next();
                                    break;
                                }
                        }
                    }
                    if (newIdValue != null)
                    {
                        _columnMapper.SetMapping(tableInfo.Name, tableInfo.IdColumn, oldIdValue,
                            newIdValue);
                    }
                }

                var preparedRow = await _module.PrepareRowAsync(_dump, connection, _columnMapper, tableInfo, row);
                if (preparedRow == null)
                {
                    _logger.WarningCantCreateCommand(tableInfo, row);
                    _columnMapper.Rollback();

                    continue;
                }

                if (!batch.Fits(preparedRow))
                {
                    await InsertBatchAsync();
                }

                // before the INSERT: a later row that is not restored drops the mappings that are not committed
                _columnMapper.Commit();

                if (tableInfo.HasIdColumn() && tableInfo.IdType == IdType.Integer && newIdValue != null)
                {
                    integerIds.Waits(Convert.ToInt32(newIdValue, CultureInfo.InvariantCulture));
                }

                batch.Add(preparedRow, oldIdValue);
                if (batch.IsFull)
                {
                    await InsertBatchAsync();
                    integerIds.BatchInserted();
                }

                if (tableInfo.Name == ThirdPartyAccountTable && row[12] != null && row[12].ToString() != "")
                {
                    var ids = string.Join("-|", Selectors.All.Select(s => s.Id));
                    var sboxId = Regex.Replace(row[12].ToString(), @"(?<=(?:" + $"{ids}-" + @"))\d+", match =>
                    {
                        var folderId = _columnMapper.GetMapping(tableInfo.Name, tableInfo.IdColumn, match.Value);

                        return Convert.ToString(folderId);
                    }, RegexOptions.Compiled);

                    var command = connection.CreateCommand();
                    command.CommandText = $"update {tableInfo.Name} set folder_id = '{sboxId}' where {tableInfo.IdColumn} = '{_columnMapper.GetMapping(tableInfo.Name, tableInfo.IdColumn, row[0])}'";
                    await command.WithTimeout(120).ExecuteNonQueryAsync();
                }

                _columnMapper.Commit();

                foreach (var relation in lowImportanceRelations)
                {
                    if (!relation.Item2.HasTenantColumn())
                    {
                        _logger.WarningTableDoesNotContainTenantIdColumn(relation.Item2.Name);

                        continue;
                    }

                    var oldValue = row[relation.Item1.ParentColumn];
                    var newValue = _columnMapper.GetMapping(relation.Item1.ParentTable,
                        relation.Item1.ParentColumn, oldValue);
                    var command = connection.CreateCommand();
                    command.CommandText = string.Format("update {0} set {1} = {2} where {1} = {3} and {4} = {5}",
                            relation.Item1.ChildTable,
                            relation.Item1.ChildColumn,
                            newValue is string ? "'" + newValue + "'" : newValue,
                            oldValue is string ? "'" + oldValue + "'" : oldValue,
                            relation.Item2.TenantColumn,
                            _columnMapper.GetTenantMapping());
                    await command.WithTimeout(120).ExecuteNonQueryAsync();
                }
            }

            await InsertBatchAsync();

            await transaction.CommitAsync();
            transactionData.TransactionsCommited++;
            transactionData.RowsInserted += rowsSuccess;

            async Task InsertBatchAsync()
            {
                if (batch.Rows.Count == 0)
                {
                    return;
                }

                await using var insertCommand = _module.CreateInsertCommand(connection, tableInfo, batch.Rows);
                await insertCommand.WithTimeout(120).ExecuteNonQueryAsync();
                rowsSuccess += batch.Rows.Count;

                if (autoincrement)
                {
                    var lastIdCommand = DbFactory.CreateLastInsertIdCommand();
                    lastIdCommand.Connection = connection;
                    var firstId = Convert.ToInt32(await lastIdCommand.ExecuteScalarAsync());

                    foreach (var (oldId, newId) in batch.GetNewIds(firstId, idStep))
                    {
                        _columnMapper.SetMapping(tableInfo.Name, tableInfo.IdColumn, oldId, newId);
                    }
                }

                _columnMapper.Commit();
                batch.Clear();
            }
        }
    }

    private static async Task<int> GetAutoincrementStepAsync(DbConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "select @@auto_increment_increment;";

        return Convert.ToInt32(await command.WithTimeout(120).ExecuteScalarAsync());
    }

    private IEnumerable<DataRowInfo> GetRows(TableInfo table, Stream xmlStream)
    {
        if (xmlStream == null)
        {
            return [];
        }

        var rows = DataRowInfoReader.ReadFromStream(xmlStream);

        var selfRelation = _module.TableRelations.SingleOrDefault(x => x.ChildTable == table.Name && x.IsSelfRelation());
        if (selfRelation != null)
        {
            rows = ParentsFirst(rows, selfRelation);
        }

        return rows;
    }

    // Streams the rows of a table that refers to itself so that a parent always comes before its children. A row whose
    // parent is empty or already passed goes on at once; only a row that arrives before its parent is held back, and the
    // held rows follow at the end as a tree, parents first (a row whose parent is not in the archive at all ends up there
    // as a root). Building the whole tree up front loaded every row of the archive, payloads included, before the first
    // insert, once per attempt of the table: for webhooks_logs, whose retries always point at the original row, which the
    // archive normally holds before them, nearly nothing is held back now. Only the keys of the passed rows are kept.
    // An archive taken before the table referred to itself has no parent column at all: none of its rows has a parent.
    internal static IEnumerable<DataRowInfo> ParentsFirst(IEnumerable<DataRowInfo> rows, RelationInfo selfRelation)
    {
        var passed = new HashSet<object>();
        var heldBack = new List<DataRowInfo>();

        foreach (var row in rows)
        {
            var parentKey = row.HasColumn(selfRelation.ChildColumn) ? row[selfRelation.ChildColumn] : null;

            if (parentKey is null || parentKey == DBNull.Value || passed.Contains(parentKey))
            {
                passed.Add(row[selfRelation.ParentColumn]);

                yield return row;
            }
            else
            {
                heldBack.Add(row);
            }
        }

        if (heldBack.Count == 0)
        {
            yield break;
        }

        foreach (var row in heldBack
                     .ToTree(x => x[selfRelation.ParentColumn], x => x[selfRelation.ChildColumn])
                     .SelectMany(OrderNode))
        {
            yield return row;
        }
    }

    private static IEnumerable<DataRowInfo> OrderNode(TreeNode<DataRowInfo> node)
    {
        var result = new List<DataRowInfo> { node.Entry };
        result.AddRange(node.Children.SelectMany(OrderNode));

        return result;
    }

    private void SetColumns(DbConnection connection, TableInfo table)
    {
        var showColumnsCommand = DbFactory.CreateShowColumnsCommand(table.Name);
        showColumnsCommand.Connection = connection;

        var list = new List<string>();
        using (var result = showColumnsCommand.ExecuteReader())
        {
            while (result.Read())
            {
                var extra = result.GetString(5);
                if (!extra.Contains("GENERATED", StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(result.GetString(0));
                }
            }
        }

        table.Columns = list.ToArray();
    }

    private class TransactionData
    {
        public int TransactionsCommited { get; set; }
        public int RowsInserted { get; set; }
    }
}

/// <summary>
/// The integer ids <see cref="RestoreDbModuleTask"/> gives the new rows of one part of a table. The id of the next
/// row is one above the last id given out or read from the table, and above the ids of the rows that wait in the
/// batch. Those rows are not in the table yet; they wait with ids when an attempt of the part numbered them, failed
/// and rolled their rows back, while their ids stayed in the mapper. They are counted at every new id: a row
/// without an id may be numbered before the rows that kept theirs are reached.
/// </summary>
internal sealed class IntegerIdCounter
{
    private int? _last;
    private int _waiting;

    /// <summary>
    /// The highest id of the table has to be read before the next id: at the start of the part, and after a full
    /// batch went into the table.
    /// </summary>
    public bool NeedsTheTable => _last == null;

    /// <summary>The highest id the table holds now.</summary>
    public void TableEndsAt(int highestId)
    {
        _last = highestId;
    }

    /// <summary>The id of the next new row.</summary>
    public int Next()
    {
        _last = Math.Max(_last.Value, _waiting) + 1;

        return _last.Value;
    }

    /// <summary>A row with this id waits in the batch, whether the id is new or kept from an attempt before.</summary>
    public void Waits(int id)
    {
        _waiting = Math.Max(_waiting, id);
    }

    /// <summary>A full batch went into the table: the table is read again before the next id.</summary>
    public void BatchInserted()
    {
        _last = null;
    }
}
