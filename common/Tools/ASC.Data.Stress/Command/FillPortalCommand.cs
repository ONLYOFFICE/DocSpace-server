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

namespace ASC.Data.Stress.Command;

/// <summary>
/// Fills one portal with a large amount of data by writing the rows straight into MySQL: users, groups, rooms with
/// members, tags, folders and files, and one room with a long flat list and a deep chain of folders. The API creates
/// the same rows with one request per entry, which takes hours for a million of them.
/// </summary>
/// <remarks>
/// What the rows lack, because no request created them: the files have no content in the storage (a listing shows
/// them, opening one fails), the users have no password and cannot sign in, nothing is in the search index until the
/// indexer passes, no quota is counted and no audit record is written. Run it against a stand, never a portal in use.
/// </remarks>
public class FillPortalCommand : AsyncCommand<FillPortalCommand.Settings>, IBaseCommand
{
    public static string Name => "fill-portal";
    public static string Description => "Fills a portal with users, groups, rooms, folders and files straight in MySQL";

    /// <summary><c>AuthConstants.User</c>: the group whose members have the User type.</summary>
    private const string UserTypeGroupId = "88f11e7c-7407-4bea-b4cb-070010cdbb6b";
    private const string NobodyId = "00000000-0000-0000-0000-000000000000";
    private const string RoomsRootKey = "files/virtualrooms/";

    // FolderType.CustomRoom and EditingRoom; FileShare.ContentCreator, Editing and Read; TagType.Custom
    private static readonly int[] _roomTypes = [19, 16];
    private static readonly int[] _memberAccess = [11, 10, 2];
    private const int GroupAccess = 2;
    private const int CustomTagFlag = 64;
    private const int FolderEntryType = 1;
    private const int GroupSubjectType = 2;

    private const int MaxDepth = 500;
    private const int MaxExistingUsers = 200_000;

    public class Settings : CommandSettings
    {
        [CommandOption("--connection")]
        [Description("MySQL connection string of the portal's database; the variable STRESS_MYSQL_CONNECTION when left out")]
        public string? Connection { get; set; }

        [CommandOption("--tenant")]
        [DefaultValue(1)]
        public int Tenant { get; set; }

        [CommandOption("--prefix")]
        [Description("Starts the names of everything the run creates: lower-case letters and digits, 1 to 16")]
        [DefaultValue("bulk")]
        public string Prefix { get; set; } = "bulk";

        [CommandOption("--users")]
        public int Users { get; set; }

        [CommandOption("--groups")]
        public int Groups { get; set; }

        [CommandOption("--group-size")]
        [DefaultValue(20)]
        public int GroupSize { get; set; }

        [CommandOption("--rooms")]
        public int Rooms { get; set; }

        [CommandOption("--room-members")]
        [DefaultValue(5)]
        public int RoomMembers { get; set; }

        [CommandOption("--room-groups")]
        public int RoomGroups { get; set; }

        [CommandOption("--room-folders")]
        public int RoomFolders { get; set; }

        [CommandOption("--room-files")]
        public int RoomFiles { get; set; }

        [CommandOption("--tags")]
        [Description("Room tags to create; each room gets one of them")]
        public int Tags { get; set; }

        [CommandOption("--flat-files")]
        [Description("Files in the one folder of the room with the long list")]
        public int FlatFiles { get; set; }

        [CommandOption("--flat-folders")]
        [Description("Folders in the same room")]
        public int FlatFolders { get; set; }

        [CommandOption("--depth")]
        [Description("Length of a chain of nested folders in the same room, up to 500")]
        public int Depth { get; set; }

        [CommandOption("--batch")]
        [DefaultValue(2000)]
        public int Batch { get; set; }
    }

    public override ValidationResult Validate(CommandContext context, Settings settings)
    {
        settings.Connection ??= Environment.GetEnvironmentVariable("STRESS_MYSQL_CONNECTION");

        if (string.IsNullOrWhiteSpace(settings.Connection))
        {
            return ValidationResult.Error("No connection string: pass --connection or set STRESS_MYSQL_CONNECTION");
        }

        if (settings.Prefix.Length is < 1 or > 16 || !settings.Prefix.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9'))
        {
            return ValidationResult.Error("--prefix takes 1 to 16 lower-case letters and digits");
        }

        int[] counts = [settings.Users, settings.Groups, settings.Rooms, settings.RoomMembers, settings.RoomGroups, settings.RoomFolders, settings.RoomFiles, settings.Tags, settings.FlatFiles, settings.FlatFolders, settings.Depth];

        if (counts.Any(c => c < 0) || settings.GroupSize < 1)
        {
            return ValidationResult.Error("A count cannot be negative, and --group-size is 1 or more");
        }

        if (settings.Depth > MaxDepth)
        {
            return ValidationResult.Error($"--depth is at most {MaxDepth}: a chain writes a row per folder and ancestor");
        }

        if (settings.Batch is < 1 or > 20_000)
        {
            return ValidationResult.Error("--batch is from 1 to 20000 rows");
        }

        return counts.Sum(c => (long)c) == 0
            ? ValidationResult.Error("Nothing to create: pass --users, --groups, --rooms, --flat-files, --flat-folders or --depth")
            : ValidationResult.Success();
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        await using var connection = new MySqlConnection(settings.Connection);
        await connection.OpenAsync(cancellationToken);

        var run = new Run(connection, settings, cancellationToken);

        return await run.ExecuteAsync();
    }

    private sealed class Run(MySqlConnection connection, Settings settings, CancellationToken cancellationToken)
    {
        private readonly DateTime _now = DateTime.UtcNow;
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private string _owner = NobodyId;
        private int _roomsRoot;
        private List<string> _users = [];
        private List<string> _groups = [];
        private List<int> _tags = [];
        private long _addedFolders;
        private long _addedFiles;

        public async Task<int> ExecuteAsync()
        {
            var owner = await ScalarAsync($"SELECT owner_id FROM tenants_tenants WHERE id = {settings.Tenant}");

            if (owner is null)
            {
                AnsiConsole.MarkupLine($"[red]No portal with the id {settings.Tenant}[/]");

                return 1;
            }

            _owner = owner;

            // a batch of one table is sent when it is full, so a row can arrive before the folder it points at
            await ExecuteAsync("SET SESSION foreign_key_checks = 0");

            var needsRooms = settings.Rooms > 0 || settings.FlatFiles > 0 || settings.FlatFolders > 0 || settings.Depth > 0;

            if (needsRooms)
            {
                var root = await ScalarAsync($"SELECT left_node FROM files_bunch_objects WHERE tenant_id = {settings.Tenant} AND right_node = '{RoomsRootKey}'");

                if (root is null)
                {
                    AnsiConsole.MarkupLine("[red]The portal has no Rooms section yet: open it once as a member[/]");

                    return 1;
                }

                _roomsRoot = int.Parse(root, CultureInfo.InvariantCulture);
            }

            await CreateUsersAsync();
            await CreateGroupsAsync();

            if (needsRooms)
            {
                await LoadMembersAsync();
                await CreateTagsAsync();
                await CreateRoomsAsync();
                await CreateFlatRoomAsync();

                // the counters of a folder take in everything below it
                await ExecuteAsync($"UPDATE files_folder SET foldersCount = foldersCount + {_addedFolders}, filesCount = filesCount + {_addedFiles} WHERE id = {_roomsRoot}");
            }

            await AnalyzeAsync();

            AnsiConsole.MarkupLine($"[green]Done in {_watch.Elapsed.TotalSeconds:0} s[/]");

            return 0;
        }

        private async Task CreateUsersAsync()
        {
            if (settings.Users == 0)
            {
                return;
            }

            var first = await CountAsync($"SELECT COUNT(*) FROM core_user WHERE tenant = {settings.Tenant} AND username LIKE '{settings.Prefix}.user.%'");
            var created = BulkInsert.Date(_now);

            await using var users = Table("core_user", "id, tenant, username, firstname, lastname, status, activation_status, email, removed, create_on, last_modified, created_by");
            await using var types = Table("core_usergroup", "tenant, userid, groupid, ref_type, removed, last_modified");

            for (var i = 0; i < settings.Users; i++)
            {
                var id = Guid.NewGuid().ToString();
                var number = first + i + 1;
                var name = $"{settings.Prefix}.user.{number}";

                // EmployeeStatus.Active, EmployeeActivationStatus.Activated
                await users.AddAsync($"'{id}', {settings.Tenant}, '{name}', '{Capitalized()}', 'User {number:D7}', 1, 1, '{name}@stress.example.com', 0, {created}, {created}, '{_owner}'", cancellationToken);
                await types.AddAsync($"{settings.Tenant}, '{id}', '{UserTypeGroupId}', 0, 0, {created}", cancellationToken);

                _users.Add(id);
            }

            await users.FlushAsync(cancellationToken);
            await types.FlushAsync(cancellationToken);
            Report("users", settings.Users);
        }

        private async Task CreateGroupsAsync()
        {
            if (settings.Groups == 0)
            {
                return;
            }

            await LoadMembersAsync();

            var first = await CountAsync($"SELECT COUNT(*) FROM core_group WHERE tenant = {settings.Tenant} AND name LIKE '{Capitalized()} group %'");
            var created = BulkInsert.Date(_now);
            var size = Math.Min(settings.GroupSize, _users.Count);

            await using var groups = Table("core_group", "id, tenant, name, removed, last_modified");
            await using var members = Table("core_usergroup", "tenant, userid, groupid, ref_type, removed, last_modified");

            for (var i = 0; i < settings.Groups; i++)
            {
                var id = Guid.NewGuid().ToString();

                await groups.AddAsync($"'{id}', {settings.Tenant}, '{Capitalized()} group {first + i + 1:D7}', 0, {created}", cancellationToken);

                for (var m = 0; m < size; m++)
                {
                    var user = _users[(int)(((long)i * size + m) % _users.Count)];

                    await members.AddAsync($"{settings.Tenant}, '{user}', '{id}', 0, 0, {created}", cancellationToken);
                }

                _groups.Add(id);
            }

            await groups.FlushAsync(cancellationToken);
            await members.FlushAsync(cancellationToken);
            Report("groups", settings.Groups);
        }

        /// <summary>The accounts and groups the rooms are shared with: the ones of this run, or else the ones the portal has.</summary>
        private async Task LoadMembersAsync()
        {
            if (_users.Count == 0)
            {
                _users = await ListAsync($"SELECT id FROM core_user WHERE tenant = {settings.Tenant} AND removed = 0 AND status = 1 AND id <> '{_owner}' LIMIT {MaxExistingUsers}");
            }

            if (_users.Count == 0)
            {
                _users = [_owner];
            }

            if (_groups.Count == 0 && settings.RoomGroups > 0)
            {
                _groups = await ListAsync($"SELECT id FROM core_group WHERE tenant = {settings.Tenant} AND removed = 0 LIMIT {MaxExistingUsers}");
            }
        }

        private async Task CreateTagsAsync()
        {
            if (settings.Tags == 0 || settings.Rooms == 0)
            {
                return;
            }

            var first = await CountAsync($"SELECT COUNT(*) FROM files_tag WHERE tenant_id = {settings.Tenant} AND flag = {CustomTagFlag} AND name LIKE '{settings.Prefix} tag %'");

            await using (var tags = Table("files_tag", "tenant_id, name, owner, flag"))
            {
                for (var i = 0; i < settings.Tags; i++)
                {
                    await tags.AddAsync($"{settings.Tenant}, '{settings.Prefix} tag {first + i + 1:D6}', '{NobodyId}', {CustomTagFlag}", cancellationToken);
                }
            }

            var ids = await ListAsync($"SELECT id FROM files_tag WHERE tenant_id = {settings.Tenant} AND flag = {CustomTagFlag} AND name LIKE '{settings.Prefix} tag %' ORDER BY id DESC LIMIT {settings.Tags}");

            _tags = ids.ConvertAll(id => int.Parse(id, CultureInfo.InvariantCulture));
            Report("tags", settings.Tags);
        }

        private async Task CreateRoomsAsync()
        {
            if (settings.Rooms == 0)
            {
                return;
            }

            var first = await CountAsync($"SELECT COUNT(*) FROM files_folder WHERE tenant_id = {settings.Tenant} AND parent_id = {_roomsRoot} AND title LIKE '{Capitalized()} room %'");
            var folderId = await CountAsync("SELECT COALESCE(MAX(id), 0) FROM files_folder");
            var fileId = await CountAsync("SELECT COALESCE(MAX(id), 0) FROM files_file");
            var members = Math.Min(settings.RoomMembers, _users.Count);
            var groups = Math.Min(settings.RoomGroups, _groups.Count);

            await using var tables = new EntryTables(this);
            await using var rights = Table("files_security", "tenant_id, entry_id, entry_type, subject, subject_type, owner, security, timestamp, internal_entry_id");
            await using var rooms = Table("files_room_settings", "room_id, tenant_id, color");
            await using var links = Table("files_tag_link", "tenant_id, tag_id, entry_type, entry_id, create_by, create_on, tag_count");

            for (var i = 0; i < settings.Rooms; i++)
            {
                var room = checked((int)++folderId);
                var creator = _users[i % _users.Count];

                // a second apart, so that a sort by date has an order to find
                var changed = _now.AddSeconds(-i);
                var date = BulkInsert.Date(changed);

                await tables.FolderAsync(room, _roomsRoot, $"{Capitalized()} room {first + i + 1:D7}", _roomTypes[i % _roomTypes.Length], creator, changed, settings.RoomFolders, settings.RoomFiles, [_roomsRoot]);
                await rooms.AddAsync($"{room}, {settings.Tenant}, '70E096'", cancellationToken);

                for (var m = 0; m < members; m++)
                {
                    var user = _users[(int)(((long)i * members + m) % _users.Count)];

                    await rights.AddAsync($"{settings.Tenant}, '{room}', {FolderEntryType}, '{user}', 0, '{creator}', {_memberAccess[m % _memberAccess.Length]}, {date}, {room}", cancellationToken);
                }

                for (var g = 0; g < groups; g++)
                {
                    var group = _groups[(int)(((long)i * groups + g) % _groups.Count)];

                    await rights.AddAsync($"{settings.Tenant}, '{room}', {FolderEntryType}, '{group}', {GroupSubjectType}, '{creator}', {GroupAccess}, {date}, {room}", cancellationToken);
                }

                if (_tags.Count > 0)
                {
                    await links.AddAsync($"{settings.Tenant}, {_tags[i % _tags.Count]}, {FolderEntryType}, '{room}', '{creator}', {date}, 0", cancellationToken);
                }

                for (var f = 0; f < settings.RoomFolders; f++)
                {
                    await tables.FolderAsync(checked((int)++folderId), room, $"Folder {f + 1:D4}", 0, creator, changed, 0, 0, [room, _roomsRoot]);
                }

                for (var f = 0; f < settings.RoomFiles; f++)
                {
                    await tables.FileAsync(checked((int)++fileId), room, $"Document {f + 1:D4}.docx", creator, changed);
                }
            }

            await tables.FlushAsync();
            await rights.FlushAsync(cancellationToken);
            await rooms.FlushAsync(cancellationToken);
            await links.FlushAsync(cancellationToken);

            _addedFolders += (long)settings.Rooms * (1 + settings.RoomFolders);
            _addedFiles += (long)settings.Rooms * settings.RoomFiles;
            Report("rooms", settings.Rooms);
        }

        /// <summary>One room with a long list of files and folders and a chain of nested folders.</summary>
        private async Task CreateFlatRoomAsync()
        {
            if (settings.FlatFiles == 0 && settings.FlatFolders == 0 && settings.Depth == 0)
            {
                return;
            }

            var folderId = await CountAsync("SELECT COALESCE(MAX(id), 0) FROM files_folder");
            var fileId = await CountAsync("SELECT COALESCE(MAX(id), 0) FROM files_file");
            var room = checked((int)++folderId);

            await using var tables = new EntryTables(this);

            await tables.FolderAsync(room, _roomsRoot, $"{Capitalized()} long list {_now:yyyyMMddHHmmss}", _roomTypes[0], _owner, _now, settings.FlatFolders + settings.Depth, settings.FlatFiles, [_roomsRoot]);
            await ExecuteAsync($"INSERT INTO files_room_settings (room_id, tenant_id, color) VALUES ({room}, {settings.Tenant}, '70E096')");

            for (var f = 0; f < settings.FlatFolders; f++)
            {
                await tables.FolderAsync(checked((int)++folderId), room, $"Folder {f + 1:D7}", 0, _owner, _now.AddSeconds(-f), 0, 0, [room, _roomsRoot]);
            }

            for (var f = 0; f < settings.FlatFiles; f++)
            {
                await tables.FileAsync(checked((int)++fileId), room, $"Document {f + 1:D7}.docx", _owner, _now.AddSeconds(-f));
            }

            // the nearest ancestor first, as the tree rows count their level from the folder
            List<int> ancestors = [room, _roomsRoot];

            for (var d = 0; d < settings.Depth; d++)
            {
                var folder = checked((int)++folderId);

                await tables.FolderAsync(folder, ancestors[0], $"Level {d + 1:D3}", 0, _owner, _now, d + 1 < settings.Depth ? settings.Depth - d - 1 : 0, 0, ancestors);
                ancestors.Insert(0, folder);
            }

            await tables.FlushAsync();

            _addedFolders += 1 + settings.FlatFolders + settings.Depth;
            _addedFiles += settings.FlatFiles;
            AnsiConsole.MarkupLine($"The room with the long list has the id [green]{room}[/] ({_watch.Elapsed.TotalSeconds:0} s)");
        }

        /// <summary>The optimizer chooses by the statistics, and they are not refreshed at once after a load of this size.</summary>
        private async Task AnalyzeAsync()
        {
            foreach (var table in (string[])["core_user", "core_usergroup", "core_group", "files_folder", "files_folder_tree", "files_file", "files_security", "files_room_settings", "files_tag", "files_tag_link"])
            {
                await ExecuteAsync($"ANALYZE TABLE `{table}`");
            }
        }

        private string Capitalized()
        {
            return char.ToUpperInvariant(settings.Prefix[0]) + settings.Prefix[1..];
        }

        private void Report(string what, int count)
        {
            AnsiConsole.MarkupLine($"{count} {what} ({_watch.Elapsed.TotalSeconds:0} s)");
        }

        private BulkInsert Table(string table, string columns)
        {
            return new BulkInsert(connection, table, columns, settings.Batch);
        }

        private async Task ExecuteAsync(string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 3600;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        private async Task<string?> ScalarAsync(string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;

            var value = await command.ExecuteScalarAsync(cancellationToken);

            return value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private async Task<long> CountAsync(string sql)
        {
            return long.Parse(await ScalarAsync(sql) ?? "0", CultureInfo.InvariantCulture);
        }

        private async Task<List<string>> ListAsync(string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;

            List<string> values = [];

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
            }

            return values;
        }

        /// <summary>The three tables every folder and file of a run goes to.</summary>
        private sealed class EntryTables(Run run) : IAsyncDisposable
        {
            private readonly BulkInsert _folders = run.Table("files_folder", "id, parent_id, title, folder_type, create_by, create_on, modified_by, modified_on, tenant_id, foldersCount, filesCount");
            private readonly BulkInsert _tree = run.Table("files_folder_tree", "folder_id, parent_id, level");
            private readonly BulkInsert _files = run.Table("files_file", "id, version, tenant_id, version_group, current_version, folder_id, title, content_length, category, create_by, create_on, modified_by, modified_on, comment, thumb");

            /// <param name="ancestors">The folders above this one, the nearest first.</param>
            public async Task FolderAsync(int id, int parent, string title, int type, string creator, DateTime changed, int folders, int files, IReadOnlyList<int> ancestors)
            {
                var date = BulkInsert.Date(changed);

                await _folders.AddAsync($"{id}, {parent}, {BulkInsert.Text(title)}, {type}, '{creator}', {date}, '{creator}', {date}, {run.Tenant}, {folders}, {files}", run.Cancellation);
                await _tree.AddAsync($"{id}, {id}, 0", run.Cancellation);

                for (var level = 0; level < ancestors.Count; level++)
                {
                    await _tree.AddAsync($"{id}, {ancestors[level]}, {level + 1}", run.Cancellation);
                }
            }

            public Task FileAsync(int id, int folder, string title, string creator, DateTime changed)
            {
                var date = BulkInsert.Date(changed);

                // FilterType.DocumentsOnly for the category, Thumbnail.NotRequired
                return _files.AddAsync($"{id}, 1, {run.Tenant}, 1, 1, {folder}, {BulkInsert.Text(title)}, 7726, 3, '{creator}', {date}, '{creator}', {date}, 'Created', 3", run.Cancellation);
            }

            public async Task FlushAsync()
            {
                await _folders.FlushAsync(run.Cancellation);
                await _tree.FlushAsync(run.Cancellation);
                await _files.FlushAsync(run.Cancellation);
            }

            public async ValueTask DisposeAsync()
            {
                await FlushAsync();
            }
        }

        private int Tenant => settings.Tenant;
        private CancellationToken Cancellation => cancellationToken;
    }
}
