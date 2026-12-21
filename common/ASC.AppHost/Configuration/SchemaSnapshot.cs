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

namespace ASC.AppHost.Configuration;

/// <summary>
/// The migrated, still empty database of a test stack, kept as an SQL dump between runs. Applying every migration to an
/// empty server takes ~8 seconds on an idle machine and ~20 while the rest of the stack starts, and every service waits
/// for it; loading the dump takes under a second (measured 2026-12-18).
/// </summary>
/// <remarks>
/// The dump only saves time, it decides nothing: the migration runner still runs against the loaded database, finds its
/// migrations in the history table and applies the ones that are missing. The file name is a hash of the migration
/// assemblies of the runner in the configuration of this AppHost (the one Aspire passes to <c>dotnet run</c> of the
/// runner: <c>--configuration Debug</c> for a Debug AppHost, seen on 2026-12-21), of the EF provider that turns them into
/// SQL, of the edition and of the server image, so a rebuilt migration gives another file and a runner built in
/// another configuration is not read. Without a dump the run makes one after its migrations, before any
/// service connects. <c>DOCSPACE_TEST_SCHEMA_SNAPSHOT=false</c> turns both off.
/// </remarks>
public sealed class SchemaSnapshot
{
    private const string Folder = "_schema";
    private const string Switch = "DOCSPACE_TEST_SCHEMA_SNAPSHOT";
    private const int KeptFiles = 20;

    private SchemaSnapshot(string path)
    {
        FilePath = path;
    }

    /// <summary>The dump of this stack's schema; it may not exist yet.</summary>
    public string FilePath { get; }

    public string FileName => Path.GetFileName(FilePath);

    public string Directory => Path.GetDirectoryName(FilePath)!;

    public bool Exists => File.Exists(FilePath);

    /// <summary>The snapshot this stack uses, or null when it is switched off or the runner is not built.</summary>
    /// <param name="basePath">The folder that holds <c>Data/</c>.</param>
    /// <param name="runnerProjectPath">The project file of the migration runner.</param>
    /// <param name="image">The database image the dump is made with and loaded into.</param>
    /// <param name="standalone">The edition whose migrations are applied.</param>
    public static SchemaSnapshot? Find(string basePath, string runnerProjectPath, string image, bool standalone)
    {
        if (string.Equals(Environment.GetEnvironmentVariable(Switch), "false", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            // the configuration Aspire runs the runner in is the one of the AppHost assembly
            var configuration = typeof(SchemaSnapshot).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration;
            if (string.IsNullOrEmpty(configuration))
            {
                return null;
            }

            var bin = Path.Combine(Path.GetDirectoryName(runnerProjectPath)!, "bin", configuration);
            var runner = System.IO.Directory.Exists(bin)
                ? System.IO.Directory.EnumerateFiles(bin, "ASC.Migration.Runner.dll", SearchOption.AllDirectories)
                    .MaxBy(File.GetLastWriteTimeUtc)
                : null;

            if (runner == null)
            {
                return null;
            }

            var directory = Path.Combine(basePath, "Data", "test", Folder);

            System.IO.Directory.CreateDirectory(directory);
            DeleteOld(directory);

            return new SchemaSnapshot(Path.Combine(directory, $"{ComputeKey(Path.GetDirectoryName(runner)!, image, standalone)}.sql"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the snapshot only saves time: a folder or an assembly that cannot be read leaves the run without one
            Console.Error.WriteLine($"Schema snapshot is off for this run: {e}");

            return null;
        }
    }

    private static string ComputeKey(string runnerDirectory, string image, bool standalone)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        hash.AppendData(Encoding.UTF8.GetBytes($"{image}|{standalone}"));

        foreach (var file in System.IO.Directory.EnumerateFiles(runnerDirectory, "*.dll").Where(DecidesTheSchema).Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(file)));
            hash.AppendData(SHA256.HashData(File.ReadAllBytes(file)));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..32];
    }

    private static bool DecidesTheSchema(string path)
    {
        var name = Path.GetFileName(path);

        return name.StartsWith("ASC.Migration", StringComparison.Ordinal) || name.Contains("EntityFrameworkCore", StringComparison.Ordinal);
    }

    // Every change of the migrations leaves a file behind; the ones written last are enough for a few branches.
    private static void DeleteOld(string directory)
    {
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles().OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeptFiles))
        {
            try
            {
                file.Delete();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // another run is reading it
            }
        }
    }
}
