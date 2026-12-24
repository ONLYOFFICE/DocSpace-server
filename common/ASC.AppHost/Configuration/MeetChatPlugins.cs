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
/// (Data/Studio/webplugins). A folder installed here holds a marker, so a start without the service's key removes only
/// what an earlier start has put there, never a plugin of the same name that came another way.
/// </summary>
public static class MeetChatPlugins
{
    /// <summary>The file that says the AppHost has installed the folder.</summary>
    public const string MarkerFileName = ".installed-by-apphost";

    private static readonly System.Text.Json.JsonSerializerOptions _manifestOptions = new() { WriteIndented = true };

    /// <summary>
    /// Unpacks <paramref name="archive"/> into <paramref name="staging"/>, switches the plugin on there and only then
    /// puts it in the place of the installed copy. Returns null, or why the plugin was not installed: the earlier copy,
    /// when there is one, is then left as it was.
    /// </summary>
    public static string? Install(string archive, string webPlugins, string name, string staging)
    {
        var folder = Path.Combine(webPlugins, name);
        var previous = staging + ".previous";

        try
        {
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
            DeleteFolder(previous);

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
            DeleteFolder(previous);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{name}: the earlier copy was not deleted from {previous}: {e.Message}");
        }

        return null;
    }

    /// <summary>Removes the plugin when the AppHost has installed it. Returns whether it did.</summary>
    public static bool Remove(string webPlugins, string name)
    {
        var folder = Path.Combine(webPlugins, name);

        if (!File.Exists(Path.Combine(folder, MarkerFileName)))
        {
            return false;
        }

        Directory.Delete(folder, recursive: true);
        return true;
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
