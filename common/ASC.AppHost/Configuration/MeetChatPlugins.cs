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
/// The folders of the plugins `meet` and `chat` among the system plugins of a development stack
/// (Data/Studio/webplugins). A folder installed here holds a marker, and only such a folder is replaced or removed: a
/// plugin of the same name that came another way stays as it is.
/// <para>
/// A folder is put in place and taken away by renames, in a work folder on the same disk, so a start that was
/// interrupted leaves a whole copy: `name.new` is not finished, `name.new.previous` is the installed copy while the new
/// one takes its place (<see cref="Recover"/> puts it back), and `name.removed-*` is only left to delete.
/// </para>
/// </summary>
public static class MeetChatPlugins
{
    /// <summary>The file that says the AppHost has installed the folder.</summary>
    public const string MarkerFileName = ".installed-by-apphost";

    private static readonly System.Text.Json.JsonSerializerOptions _manifestOptions = new() { WriteIndented = true };

    /// <summary>What a build of a plugin from one ref of its repository gave.</summary>
    public enum BuildOutcome
    {
        Built,

        /// <summary>The ref was read, and the plugin is not in it.</summary>
        NoPlugin,

        /// <summary>Anything else: whether the ref has the plugin is not known.</summary>
        Failed
    }

    /// <summary>
    /// Builds the plugin from the first of <paramref name="references"/> that has it, and says which one that was. A
    /// build that failed ends the search: the next ref may hold an older plugin.
    /// </summary>
    public static (BuildOutcome Outcome, string Reference) BuildFirst(IReadOnlyList<string> references, Func<string, BuildOutcome> build)
    {
        foreach (var reference in references)
        {
            var outcome = build(reference);

            if (outcome != BuildOutcome.NoPlugin)
            {
                return (outcome, reference);
            }
        }

        return (BuildOutcome.NoPlugin, string.Join(", ", references));
    }

    /// <summary>
    /// Runs a command to its end and returns its exit code, or null when it did not end within <paramref name="limit"/>
    /// and was stopped.
    /// </summary>
    public static int? Run(ProcessStartInfo start, TimeSpan limit)
    {
        using var process = Process.Start(start)!;

        if (process.WaitForExit(limit))
        {
            return process.ExitCode;
        }

        process.Kill(entireProcessTree: true);
        return null;
    }

    /// <summary>Whether a plugin of this name is there that the AppHost has not installed.</summary>
    public static bool IsForeign(string webPlugins, string name)
    {
        var folder = Path.Combine(webPlugins, name);

        return Directory.Exists(folder)
            && !File.Exists(Path.Combine(folder, MarkerFileName))
            && Directory.EnumerateFileSystemEntries(folder).Any();
    }

    /// <summary>
    /// Finishes what an interrupted start has left in <paramref name="work"/>: puts the installed copy back when the new
    /// one has not taken its place, and deletes an earlier or removed copy. An unfinished `name.new` stays until an
    /// <see cref="Install"/> that goes on to unpack deletes it.
    /// </summary>
    public static void Recover(string webPlugins, string work, string name)
    {
        var folder = Path.Combine(webPlugins, name);
        var previous = Previous(work, name);

        if (Directory.Exists(previous))
        {
            if (Directory.Exists(folder))
            {
                Discard(previous, work, name);
            }
            else
            {
                Directory.CreateDirectory(webPlugins);
                Directory.Move(previous, folder);
            }
        }

        if (Directory.Exists(work))
        {
            foreach (var removed in Directory.GetDirectories(work, $"{name}.removed-*"))
            {
                DeleteRemoved(removed, name);
            }
        }
    }

    /// <summary>
    /// Unpacks <paramref name="archive"/> into <paramref name="work"/>, switches the plugin on there and only then puts
    /// it in the place of the installed copy. Returns null, or why the plugin was not installed: the earlier copy, when
    /// there is one, is then left as it was.
    /// </summary>
    public static string? Install(string archive, string webPlugins, string work, string name)
    {
        var folder = Path.Combine(webPlugins, name);
        var staging = Path.Combine(work, $"{name}.new");
        var previous = Previous(work, name);

        try
        {
            Recover(webPlugins, work, name);

            if (IsForeign(webPlugins, name))
            {
                return "the AppHost has not installed the plugin that is there";
            }

            DeleteFolder(staging);
            ZipFile.ExtractToDirectory(archive, staging);

            var manifestPath = Path.Combine(staging, "config.json");

            if (JsonNode.Parse(File.ReadAllText(manifestPath)) is not JsonObject manifest)
            {
                return "its config.json is not an object";
            }

            manifest["enabled"] = true;
            File.WriteAllText(manifestPath, manifest.ToJsonString(_manifestOptions));
            File.WriteAllText(Path.Combine(staging, MarkerFileName), "");

            Directory.CreateDirectory(webPlugins);

            if (Directory.Exists(folder))
            {
                Directory.Move(folder, previous);
            }

            try
            {
                Directory.Move(staging, folder);
            }
            catch when (Directory.Exists(previous))
            {
                Directory.Move(previous, folder);
                throw;
            }
        }
        // ArgumentException: a manifest with the same key twice is parsed, and refused only when it is changed
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {
            return e.Message;
        }

        // the new copy is in place: what is left of the earlier one does not make it a failure
        try
        {
            if (Directory.Exists(previous))
            {
                Discard(previous, work, name);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{name}: the earlier copy stays in {previous} until the next start: {e.Message}");
        }

        return null;
    }

    /// <summary>
    /// Removes the plugin when the AppHost has installed it. Returns whether it did. The folder goes as a whole or, when
    /// a file of it is in use and the system refuses the rename, stays as a whole with its marker, for the next start.
    /// </summary>
    public static bool Remove(string webPlugins, string work, string name)
    {
        var folder = Path.Combine(webPlugins, name);

        Recover(webPlugins, work, name);

        if (!File.Exists(Path.Combine(folder, MarkerFileName)))
        {
            return false;
        }

        Discard(folder, work, name);
        return true;
    }

    private static string Previous(string work, string name) => Path.Combine(work, $"{name}.new.previous");

    /// <summary>Takes a folder away with one rename and then deletes it; what is not deleted now, the next start deletes.</summary>
    private static void Discard(string folder, string work, string name)
    {
        var removed = Path.Combine(work, $"{name}.removed-{Guid.NewGuid():N}");

        Directory.CreateDirectory(work);
        Directory.Move(folder, removed);
        DeleteRemoved(removed, name);
    }

    private static void DeleteRemoved(string removed, string name)
    {
        try
        {
            DeleteFolder(removed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{name}: {removed} is not deleted yet, the next start tries again: {e.Message}");
        }
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
