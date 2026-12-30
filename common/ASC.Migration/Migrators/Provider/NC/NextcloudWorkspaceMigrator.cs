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

using ASCShare = ASC.Files.Core.Security.FileShare;

namespace ASC.Migration.Core.Migrators.Provider.NC;

[Transient(typeof(Migrator))]
public class NextcloudWorkspaceMigrator : Migrator
{
    private CancellationToken _cancellationToken;
    private string _takeout;

    private readonly Regex _emailRegex = new(@"(\S*@\S*\.\S*)");
    private HashSet<string> _storages = [];
    private Dictionary<string, List<NCFileCache>> _filesByStorage;
    private readonly Regex _phoneRegex = new(@"(\+?\d+)");

    public NextcloudWorkspaceMigrator(
        SecurityContext securityContext,
        UserManager userManager,
        UserPhotoManager userPhotoManager,
        TenantQuotaFeatureStatHelper tenantQuotaFeatureStatHelper,
        QuotaSocketManager quotaSocketManager,
        FileStorageService fileStorageService,
        GlobalFolderHelper globalFolderHelper,
        IServiceProvider serviceProvider,
        IDaoFactory daoFactory,
        MigrationLogger migrationLogger,
        AuthContext authContext,
        DisplayUserSettingsHelper displayUserSettingsHelper,
        UserManagerWrapper userManagerWrapper,
        UserSocketManager socketManager) : base(securityContext, userManager, userPhotoManager, tenantQuotaFeatureStatHelper, quotaSocketManager, fileStorageService, globalFolderHelper, serviceProvider, daoFactory, migrationLogger, authContext, displayUserSettingsHelper, userManagerWrapper, socketManager)
    {
        MigrationInfo = new MigrationInfo { Name = "Nextcloud" };
    }

    public override async Task InitAsync(string path, OperationType operation, CancellationToken cancellationToken)
    {
        MigrationLogger.Init();
        _cancellationToken = cancellationToken;

        MigrationInfo.Operation = operation;

        var files = GetUploadedFiles(path);
        _takeout = files.FirstOrDefault(IsSupportedArchive);
        if (_takeout == null)
        {
            MigrationInfo.FailedArchives = files.ToList();
            throw new Exception("Archive must be .zip, .tar.gz or .tgz");
        }
        MigrationInfo.Files = [Path.GetFileName(_takeout)];
        TmpFolder = path;
        await ReportProgressAsync(1, "start");
    }

    public override async Task<MigrationApiInfo> ParseAsync(bool reportProgress = true)
    {
        if (reportProgress)
        {
            await ReportProgressAsync(5, MigrationResource.Unzipping);
        }
        try
        {
            // A successful parse unpacks the archive next to it and leaves the tree behind; a failed or stopped one
            // clears the folder. A later parse or the migration reads that tree: unpacking again would only collide
            // with the files already there. A migration started through the API without a parse finds only the
            // archive in the folder and unpacks it itself, within the same limits.
            if (Directory.GetDirectories(TmpFolder).Length == 0)
            {
                try
                {
                    var extracted = IsZip(_takeout)
                        ? await ExtractZipAsync(reportProgress)
                        : await ExtractTarGzAsync(reportProgress);
                    if (!extracted)
                    {
                        if (reportProgress)
                        {
                            return null;
                        }

                        // the parse returns quietly when stopped; the import must not go on with an archive unpacked in part
                        throw new OperationCanceledException(_cancellationToken);
                    }
                }
                catch (Exception ex) when (ex is not LargeBackupException && !IsStopped(ex, _cancellationToken))
                {
                    // a truncated or broken archive fails the parse rather than leaving part of the backup out of it
                    Log(string.Format(MigrationResource.CanNotToUnzip, _takeout), ex);
                    throw;
                }
            }

            if (reportProgress)
            {
                await ReportProgressAsync(50, MigrationResource.UnzippingFinished);
            }

            var dbFile = Directory.GetFiles(GetBackupRoot()).FirstOrDefault(f => f.EndsWith(".bak") || f.EndsWith(".sql"));
            dbFile ??= Directory.GetFiles(TmpFolder).FirstOrDefault(f => f.EndsWith(".bak") || f.EndsWith(".sql"));
            if (dbFile == null)
            {
                throw new Exception("*.bak file not found");
            }
            if (reportProgress)
            {
                await ReportProgressAsync(60, MigrationResource.DumpParse);
            }
            var users = DbExtractUser(dbFile);
            _storages = users.Values.Select(u => u.Storage.RootKey).Where(k => k != null).ToHashSet();
            _filesByStorage = null;
            double progress = 60;
            foreach (var user in users)
            {
                if (_cancellationToken.IsCancellationRequested && reportProgress)
                {
                    return null;
                }
                if (reportProgress)
                {
                    await ReportProgressAsync(progress, MigrationResource.DataProcessing);
                    progress += 20d / users.Count;
                }
                if (!string.IsNullOrEmpty(user.Value.Info.FirstName))
                {
                    try
                    {
                        var rootFolder = GetBackupRoot();
                        // the user id comes from the dump, so the folder built from it must stay inside the backup
                        var cachePath = GetSafeExtractPath(Path.Combine(rootFolder, "data"), Path.Combine(user.Key, "cache"));
                        var drivePath = Directory.Exists(cachePath) ? cachePath : null;
                        if (drivePath == null)
                        {
                            user.Value.HasPhoto = false;
                        }
                        else
                        {
                            user.Value.PathToPhoto = File.Exists(Path.Combine(drivePath, "avatar_upload")) ? Directory.GetFiles(drivePath, "avatar_upload")[0] : null;
                            user.Value.HasPhoto = user.Value.PathToPhoto != null;
                        }

                        if (!user.Value.HasPhoto)
                        {
                            var appdataDir = Directory.GetDirectories(Path.Combine(rootFolder, "data")).FirstOrDefault(dir => dir.Split(Path.DirectorySeparatorChar).Last().StartsWith("appdata_"));
                            if (appdataDir != null)
                            {
                                var pathToAvatarDir = GetSafeExtractPath(Path.Combine(appdataDir, "avatar"), user.Key);
                                user.Value.PathToPhoto = File.Exists(Path.Combine(pathToAvatarDir, "generated")) ? null : Path.Combine(pathToAvatarDir, "avatar.jpg");
                                user.Value.HasPhoto = user.Value.PathToPhoto != null;
                            }
                        }
                        ParseStorage(user.Key, user.Value, dbFile);
                        if (string.IsNullOrEmpty(user.Value.Info.Email))
                        {
                            MigrationInfo.WithoutEmailUsers.Add(user.Key, user.Value);
                        }
                        else
                        {
                            var ascUser = await UserManager.GetUserByEmailAsync(user.Value.Info.Email);
                            if (ascUser.Status == EmployeeStatus.Terminated)
                            {
                                continue;
                            }
                            if (!ascUser.Equals(Constants.LostUser))
                            {
                                MigrationInfo.ExistUsers.Add(user.Key, user.Value);
                            }
                            else
                            {
                                MigrationInfo.Users.Add(user.Key, user.Value);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log(string.Format(MigrationResource.CanNotParseUser, user.Value.Info.DisplayUserName(false, DisplayUserSettingsHelper)), ex);
                    }
                }
            }
            if (reportProgress)
            {
                await ReportProgressAsync(90, MigrationResource.DataProcessing);
            }
            _filesByStorage = null;
            DbExtractGroup(dbFile);
        }
        catch (Exception e) when (IsStopped(e, _cancellationToken))
        {
            // a stop is not a broken archive: the parse returns quietly, as it does between entries, and the
            // import ends with the cancellation rather than an archive error
            if (reportProgress)
            {
                return null;
            }

            throw;
        }
        catch (Exception e)
        {
            MigrationInfo.FailedArchives.Add(Path.GetFileName(_takeout));
            var error = e is LargeBackupException ? e.Message : string.Format(MigrationResource.CanNotParseArchive, Path.GetFileNameWithoutExtension(_takeout));
            await ReportProgressAsync(100, error);
            throw new Exception(error, e);
        }
        if (reportProgress)
        {
            await ReportProgressAsync(100, MigrationResource.DataProcessingCompleted);
        }
        return MigrationInfo.ToApiInfo();
    }

    private static bool IsSupportedArchive(string file)
    {
        return IsZip(file)
            || file.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
            || file.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsZip(string file)
    {
        return file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    }

    // the archive lies in TmpFolder itself, next to what it unpacks to: a file that was there before the extraction
    // (the uploaded archive) is never replaced
    private async Task<bool> ExtractZipAsync(bool reportProgress)
    {
        await using var archive = await ZipFile.OpenReadAsync(_takeout, _cancellationToken);
        return await ExtractZipAsync(archive, TmpFolder,
            (number, count) => reportProgress ? ReportUnzippingAsync(5 + 45d * number / count) : Task.CompletedTask,
            _cancellationToken);
    }

    private async Task<bool> ExtractTarGzAsync(bool reportProgress)
    {
        await using var fileStream = File.OpenRead(_takeout);
        await using var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress);
        // a gzip stream has no entry count up front, so progress follows the compressed bytes read
        return await ExtractTarAsync(gzipStream, TmpFolder, false,
            () => reportProgress ? ReportUnzippingAsync(5 + 45d * fileStream.Position / fileStream.Length) : Task.CompletedTask,
            _cancellationToken);
    }

    private void DbExtractGroup(string dbFile)
    {
        foreach (var (name, members) in ReadGroups(dbFile) ?? [])
        {
            var group = new MigrationGroup { Info = new GroupInfo { Name = name }, UserKeys = [] };
            group.UserKeys.UnionWith(members);
            MigrationInfo.Groups.Add(name, group);
        }
    }

    /// <summary>
    /// The groups of a dump with the users of each, by the name of the group; null when the dump has no data for the
    /// groups. A dump can break a statement off, and the reader leaves such a statement out: without the statement of
    /// the users the groups come without users, and a user of a group that is not listed is left out.
    /// </summary>
    internal static Dictionary<string, List<string>> ReadGroups(string dbFile)
    {
        var groupList = NextcloudDumpReader.ReadRows(dbFile, "oc_groups", values => values);
        if (groupList == null)
        {
            return null;
        }

        var groups = new Dictionary<string, List<string>>();

        foreach (var g in groupList)
        {
            groups.Add(g[0], []);
        }

        var usersInGroups = NextcloudDumpReader.ReadRows(dbFile, "oc_group_user", values => values);
        foreach (var user in usersInGroups ?? [])
        {
            if (groups.TryGetValue(user[0], out var members))
            {
                members.Add(user[^1]);
            }
        }

        return groups;
    }

    private Dictionary<string, MigrationUser> DbExtractUser(string dbFile)
    {
        var usersData = new Dictionary<string, MigrationUser>();

        var accounts = NextcloudDumpReader.ReadRows(dbFile, "oc_accounts", values => values);
        if (accounts == null)
        {
            return usersData;
        }

        foreach (var account in accounts)
        {
            var userId = account[0];

            usersData.Add(userId, new MigrationUser(DisplayUserSettingsHelper)
            {
                Info = new UserInfo(),
                Storage = new MigrationStorage()
            });
        }

        var accountsData = NextcloudDumpReader.ReadRows(dbFile, "oc_accounts_data", values => values);
        if (accountsData != null)
        {
            foreach (var values in accountsData)
            {
                usersData.TryGetValue(values[1], out var user);
                if (user == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(values[3]))
                {
                    switch (values[2])
                    {
                        case "displayname":
                            if (!string.IsNullOrEmpty(values[3]))
                            {
                                var userName = values[3].Split(' ');
                                values[3] = userName.Length > 1 ? $"{userName[0]} {userName[1]}".Trim() : userName[0].Trim();
                                userName = values[3].Split(' ');
                                user.Info.FirstName = userName[0];
                                if (userName.Length > 1)
                                {
                                    user.Info.LastName = userName[1];
                                }
                            }
                            break;
                        case "address":
                            user.Info.Location = values[3];
                            break;
                        case "email":
                            if (values[3] != "NULL")
                            {
                                user.Info.Email = values[3];
                            }
                            if (!string.IsNullOrEmpty(user.Info.Email))
                            {
                                var email = _emailRegex.Match(user.Info.Email);
                                if (email.Success)
                                {
                                    user.Info.Email = email.Groups[1].Value;
                                }
                            }
                            break;
                        case "phone":
                            var phone = _phoneRegex.Match(values[3]);
                            if (phone.Success)
                            {
                                user.Info.ContactsList.Add(phone.Groups[1].Value);
                            }
                            break;
                        case "twitter":
                            user.Info.ContactsList.Add(values[3]);
                            break;
                    }
                }
            }
        }
        else
        {
            throw new Exception("accounts_data not found");
        }

        var storages = NextcloudDumpReader.ReadRows(dbFile, "oc_storages", values => values);
        if (storages != null)
        {
            foreach (var values in storages)
            {
                var uid = values[1].Split(':').Last();
                usersData.TryGetValue(uid, out var user);

                user?.Storage.RootKey = values[0];
            }
        }
        return usersData;
    }

    // The dump holds the files and the shares of all users: it is read once for the files and once for the shares, not
    // for each user. Of the files only the users' own are kept, not the previews and the caches of the installation,
    // which are most of the rows.
    private void LoadFileCache(string dbFile)
    {
        _filesByStorage ??= ReadFiles(dbFile, _storages, (table, count) => Log(string.Format(MigrationResource.DumpRowsSkipped, count, table)));
    }

    internal static Dictionary<string, List<NCFileCache>> ReadFiles(string dbFile, HashSet<string> storages, Action<string, int> rowsSkipped = null)
    {
        var filesByStorage = new Dictionary<string, List<NCFileCache>>();
        var filesById = new Dictionary<int, NCFileCache>();

        // One pass reads the rows of every user, so a row that cannot be read is left out and counted for the log of
        // the import: thrown here, it would stop the import of each user that has files. Such a row comes back as a
        // mark instead of being counted where it is read: the returned rows are those of the complete statements only,
        // so the rows of a statement the dump breaks off are not in the count.
        var unreadableFile = Tuple.Create<string, NCFileCache>(null, null);
        var unreadableShare = Tuple.Create<NCFileCache, NCShare>(null, null);

        var fileRows = NextcloudDumpReader.ReadRows(dbFile, "oc_filecache", values =>
        {
            // a row with too few values cannot say whose file it is: it is counted, before the rows of other storages
            // are left out
            if (values.Length < 3)
            {
                return unreadableFile;
            }

            if (!storages.Contains(values[1]))
            {
                return null;
            }

            if (!int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var fileId))
            {
                return unreadableFile;
            }

            return Tuple.Create(values[1], new NCFileCache { FileId = fileId, Path = values[2], Share = [] });
        }) ?? [];

        Report("oc_filecache", fileRows.RemoveAll(r => r == unreadableFile));

        foreach (var (storage, file) in fileRows)
        {
            if (!filesByStorage.TryGetValue(storage, out var files))
            {
                filesByStorage.Add(storage, files = []);
            }

            files.Add(file);
            filesById.TryAdd(file.FileId, file);
        }

        var shareRows = NextcloudDumpReader.ReadRows(dbFile, "oc_share", values =>
        {
            if (values.Length < 13
                || !int.TryParse(values[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out var fileId)
                || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                || !int.TryParse(values[12], NumberStyles.Integer, CultureInfo.InvariantCulture, out var permissions))
            {
                return unreadableShare;
            }

            return filesById.TryGetValue(fileId, out var file)
                ? Tuple.Create(file, new NCShare { Id = id, ShareWith = values[2], Premissions = permissions })
                : null;
        }) ?? [];

        Report("oc_share", shareRows.RemoveAll(r => r == unreadableShare));

        foreach (var (file, share) in shareRows)
        {
            file.Share.Add(share);
        }

        return filesByStorage;

        void Report(string table, int skipped)
        {
            if (skipped > 0)
            {
                rowsSkipped?.Invoke(table, skipped);
            }
        }
    }

    private void ParseStorage(string key, MigrationUser user, string dbFile)
    {
        var rootFolder = GetBackupRoot();

        var filesPath = GetSafeExtractPath(Path.Combine(rootFolder, "data"), Path.Combine(key, "files"));
        var drivePath = Directory.Exists(filesPath) ? filesPath : null;
        if (drivePath == null)
        {
            return;
        }

        LoadFileCache(dbFile);

        var filesAndFolders = user.Storage.RootKey != null && _filesByStorage.TryGetValue(user.Storage.RootKey, out var files) ? files : [];
        var folderIds = new Dictionary<string, int>(filesAndFolders.Count);
        foreach (var entry in filesAndFolders)
        {
            // the dump may list an id or a path twice: the first one counts
            folderIds.TryAdd(entry.Path, entry.FileId);
        }

        var j = 1;
        foreach (var entry in filesAndFolders)
        {
            var paths = entry.Path.Split('/');
            if (paths[0] != "files")
            {
                continue;
            }

            entry.Path = string.Join("/", paths);

            if (paths.Length >= 1)
            {
                // oc_filecache.path comes from the dump: a row with ".." segments must not reach files outside the user's folder
                string tmpPath;
                try
                {
                    tmpPath = GetSafeExtractPath(drivePath, Path.Combine(paths[1..]));
                }
                catch (InvalidDataException ex)
                {
                    Log(string.Format(MigrationResource.CanNotCreateFile, entry.Path), ex);
                    continue;
                }

                if (Directory.Exists(tmpPath) || File.Exists(tmpPath))
                {
                    var attr = File.GetAttributes(tmpPath);
                    if (attr.HasFlag(FileAttributes.Directory))
                    {
                        var split = entry.Path.Split('/');
                        var folder = new MigrationFolder
                        {
                            Id = entry.FileId,
                            Level = j++,
                            ParentId = split.Length > 1 ? folderIds[string.Join('/', split[..^1])] : int.Parse(user.Storage.RootKey),
                            Title = split.Last()
                        };
                        user.Storage.Folders.Add(folder);
                        AddShare(user, entry, false);
                    }
                    else
                    {
                        var fi = new FileInfo(tmpPath);
                        user.Storage.BytesTotal += fi.Length;
                        var split = entry.Path.Split('/');
                        var file = new MigrationFile
                        {
                            Id = entry.FileId,
                            Path = tmpPath,
                            Title = split.Last(),
                            Folder = split.Length > 1 ? folderIds[string.Join('/', split[..^1])] : int.Parse(user.Storage.RootKey)
                        };
                        user.Storage.Files.Add(file);
                        AddShare(user, entry, true);
                    }
                }
            }
        }
    }

    private void AddShare(MigrationUser user, NCFileCache entry, bool isFile)
    {
        if (entry.Share.Count == 0)
        {
            return;
        }

        foreach (var shareInfo in entry.Share)
        {
            if (shareInfo.ShareWith == null)
            {
                continue;
            }

            var shareType = GetPortalShare(shareInfo.Premissions, isFile);

            var security = new MigrationSecurity
            {
                Subject = shareInfo.ShareWith,
                EntryId = entry.FileId,
                EntryType = isFile ? 2 : 1,
                Security = (int)shareType
            };

            user.Storage.Securities.Add(security);
        }
    }

    private ASCShare GetPortalShare(int role, bool entryType)
    {
        if (entryType)
        {
            return role is 1 or 17 ? ASCShare.Read : ASCShare.Editing; //permission = 19 => denySharing = true, permission = 3 => denySharing = false; ASCShare.ReadWrite
        }

        return Array.Exists([1, 17, 9, 25, 5, 21, 13, 29, 3, 19, 11, 27], el => el == role) ? ASCShare.Read : ASCShare.Editing; //permission = 19||23 => denySharing = true, permission = 7||15 => denySharing = false; ASCShare.ReadWrite
    }

    /// <summary>
    /// The folder that holds the backup's <c>data</c> folder. An archive is packed either with one folder around
    /// the backup or with the backup's own entries at its top level, and is unpacked into <see cref="Migrator.TmpFolder"/>.
    /// </summary>
    private string GetBackupRoot()
    {
        var folders = Directory.GetDirectories(TmpFolder);
        var wrapper = folders.FirstOrDefault(folder => Directory.Exists(Path.Combine(folder, "data")));
        if (wrapper != null)
        {
            return wrapper;
        }

        return Directory.Exists(Path.Combine(TmpFolder, "data")) ? TmpFolder : folders[0];
    }
}
