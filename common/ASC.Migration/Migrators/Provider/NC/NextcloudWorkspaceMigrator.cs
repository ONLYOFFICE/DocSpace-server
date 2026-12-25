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
        var sqlFile = File.ReadAllText(dbFile);

        var groupList = GetDumpChunk("oc_groups", sqlFile);
        if (groupList == null)
        {
            return;
        }

        foreach (var g in groupList)
        {
            var group = new MigrationGroup { Info = new GroupInfo(), UserKeys = [] };
            group.Info.Name = g[0];
            MigrationInfo.Groups.Add(group.Info.Name, group);
        }

        var usersInGroups = GetDumpChunk("oc_group_user", sqlFile);
        foreach (var user in usersInGroups)
        {
            var userGroupGid = user[0];
            var userUid = user[^1];
            MigrationInfo.Groups[userGroupGid].UserKeys.Add(userUid);
        }
    }

    /// <summary>
    /// The rows of a table as the dump lists them, each row as its values in column order with NULL as the text
    /// "NULL", or null when the dump has no data for the table. A MySQL or MariaDB dump holds them in an INSERT,
    /// a PostgreSQL dump in a COPY block.
    /// </summary>
    private static IEnumerable<string[]> GetDumpChunk(string tableName, string dump)
    {
        return GetInsertRows(tableName, dump) ?? GetCopyRows(tableName, dump);
    }

    private static List<string[]> GetInsertRows(string tableName, string dump)
    {
        // A dump writes the rows of an INSERT either on its line or one per line after VALUES. A line break inside
        // a value is escaped in a dump, so the statement ends at the first ";" that ends a line.
        var regex = new Regex($@"INSERT INTO `{tableName}` VALUES\s*(.*?);[ \t]*(\r?\n|\z)", RegexOptions.Singleline);
        var match = regex.Match(dump);
        if (!match.Success)
        {
            return null;
        }

        var entryRegex = new Regex(@"(\(.*?\))[,;]");
        var accountDataMatches = entryRegex.Matches(match.Groups[1].Value + ";");
        return accountDataMatches
            .Select(m => m.Groups[1].Value.Trim('(', ')').Split(',').Select(s => s.Trim('\'')).ToArray())
            .ToList();
    }

    private static List<string[]> GetCopyRows(string tableName, string dump)
    {
        // pg_dump writes the rows after "COPY schema.table (columns) FROM stdin;", one per line with the values
        // separated by tabs, and ends them with a line "\."
        var regex = new Regex($@"^COPY (?:""?\w+""?\.)?""?{tableName}""? \([^)]*\) FROM stdin;[ \t]*\r?\n", RegexOptions.Multiline);
        var match = regex.Match(dump);
        if (!match.Success)
        {
            return null;
        }

        var rows = new List<string[]>();
        var position = match.Index + match.Length;
        while (position < dump.Length)
        {
            var end = dump.IndexOf('\n', position);
            if (end < 0)
            {
                end = dump.Length;
            }

            var line = dump[position..end].TrimEnd('\r');
            position = end + 1;
            if (line == @"\.")
            {
                break;
            }

            rows.Add(line.Split('\t').Select(UnescapeCopyValue).ToArray());
        }

        return rows;
    }

    private static string UnescapeCopyValue(string value)
    {
        if (value == @"\N")
        {
            return "NULL";
        }

        if (!value.Contains('\\'))
        {
            return value;
        }

        var result = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i == value.Length - 1)
            {
                result.Append(value[i]);
                continue;
            }

            i++;
            result.Append(value[i] switch
            {
                'b' => '\b',
                'f' => '\f',
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                'v' => '\v',
                _ => value[i]
            });
        }

        return result.ToString();
    }

    private Dictionary<string, MigrationUser> DbExtractUser(string dbFile)
    {
        var usersData = new Dictionary<string, MigrationUser>();

        var sqlFile = File.ReadAllText(dbFile);

        var accounts = GetDumpChunk("oc_accounts", sqlFile);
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

        var accountsData = GetDumpChunk("oc_accounts_data", sqlFile);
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

        var storages = GetDumpChunk("oc_storages", sqlFile);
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

    private void ParseStorage(string key, MigrationUser user, string dbFile)
    {
        var rootFolder = GetBackupRoot();

        var filesPath = GetSafeExtractPath(Path.Combine(rootFolder, "data"), Path.Combine(key, "files"));
        var drivePath = Directory.Exists(filesPath) ? filesPath : null;
        if (drivePath == null)
        {
            return;
        }

        var sqlFile = File.ReadAllText(dbFile);

        var filesAndFolders = new List<NCFileCache>();
        var fileCaches = GetDumpChunk("oc_filecache", sqlFile);
        if (fileCaches != null)
        {
            foreach (var values in fileCaches)
            {
                if (user.Storage.RootKey != values[1])
                {
                    continue;
                }

                filesAndFolders.Add(new NCFileCache
                {
                    FileId = int.Parse(values[0]),
                    Path = values[2],
                    Share = []
                });
            }
        }

        var shares = GetDumpChunk("oc_share", sqlFile);
        if (shares != null)
        {
            foreach (var values in shares)
            {
                var fileId = int.Parse(values[10]);
                var file = filesAndFolders.FirstOrDefault(ff => ff.FileId == fileId);

                file?.Share.Add(new NCShare
                {
                    Id = int.Parse(values[0]),
                    ShareWith = values[2],
                    Premissions = int.Parse(values[12])
                });
            }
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
                            ParentId = split.Length > 1 ? filesAndFolders.FirstOrDefault(ff => ff.Path == string.Join('/', split[..(split.Length - 1)])).FileId : int.Parse(user.Storage.RootKey),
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
                            Folder = split.Length > 1 ? filesAndFolders.FirstOrDefault(ff => ff.Path == string.Join('/', split[..(split.Length - 1)])).FileId : int.Parse(user.Storage.RootKey)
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
