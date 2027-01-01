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
/// Reads the local stand of the `onlyoffice-mail` repository (rust/deploy/local) for <see cref="MailConfiguration"/>:
/// the images, the commands and the settings of its services from compose.yml, and the configuration of its identity
/// provider. The passwords in the settings are the ones the stand's scripts know, so they are read, not repeated.
/// Not a YAML reader: it knows the file as the repository writes it, and says so when it finds something else.
/// </summary>
public static class MailStand
{
    /// <summary>A service of the stand: what the AppHost cannot know without the checkout.</summary>
    public sealed record Service(string? Image, IReadOnlyList<string> Entrypoint, IReadOnlyList<string> Command, IReadOnlyDictionary<string, string> Environment);

    /// <summary>
    /// The services of a compose file, by their names: `image`, `entrypoint` and `command` (lists in brackets) and
    /// `environment` (a map). Everything else in the file is the AppHost's own to decide.
    /// </summary>
    public static IReadOnlyDictionary<string, Service> Read(IEnumerable<string> lines)
    {
        var services = new Dictionary<string, Service>(StringComparer.Ordinal);
        string? name = null;
        string? image = null;
        IReadOnlyList<string> entrypoint = [];
        IReadOnlyList<string> command = [];
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        var inServices = false;
        var inEnvironment = false;

        void Close()
        {
            if (name is not null)
            {
                services[name] = new Service(image, entrypoint, command, environment);
            }

            name = null;
            image = null;
            entrypoint = [];
            command = [];
            environment = new Dictionary<string, string>(StringComparer.Ordinal);
            inEnvironment = false;
        }

        foreach (var raw in lines)
        {
            var text = raw.TrimStart();

            if (text.Length == 0 || text[0] == '#')
            {
                continue;
            }

            var indent = raw.Length - text.Length;
            var (key, value) = Pair(text.TrimEnd());

            switch (indent)
            {
                case 0:
                    Close();
                    inServices = key == "services";
                    break;
                case 2 when inServices:
                    Close();
                    name = key;
                    break;
                case 4 when name is not null:
                    inEnvironment = key == "environment";

                    switch (key)
                    {
                        case "image":
                            image = Scalar(value);
                            break;
                        case "entrypoint":
                            entrypoint = Sequence(name, key, value);
                            break;
                        case "command":
                            command = Sequence(name, key, value);
                            break;
                        case "environment" when value.Length > 0:
                            throw new InvalidOperationException($"the stand's compose file: environment of {name} is not a map of lines");
                    }

                    break;
                case 6 when inEnvironment:
                    if (key.StartsWith('-'))
                    {
                        throw new InvalidOperationException($"the stand's compose file: environment of {name} is a list, not a map");
                    }

                    environment[key] = Scalar(value);
                    break;
            }
        }

        Close();

        return services;
    }

    /// <summary>`key: value` of a line; a line with no value has an empty one.</summary>
    private static (string Key, string Value) Pair(string text)
    {
        var colon = text.IndexOf(": ", StringComparison.Ordinal);

        return colon >= 0 ? (text[..colon], text[(colon + 2)..].Trim())
            : text.EndsWith(':') ? (text[..^1], "")
            : (text, "");
    }

    /// <summary>A value as YAML writes it on one line: in double or single quotes, or plain up to a comment.</summary>
    private static string Scalar(string value)
    {
        if (value.Length >= 2 && value[0] == '"')
        {
            var result = new StringBuilder();

            for (var i = 1; i < value.Length && value[i] != '"'; i++)
            {
                result.Append(value[i] == '\\' && i + 1 < value.Length ? value[++i] : value[i]);
            }

            return result.ToString();
        }

        if (value.Length >= 2 && value[0] == '\'')
        {
            var result = new StringBuilder();

            for (var i = 1; i < value.Length; i++)
            {
                if (value[i] == '\'')
                {
                    // a doubled quote is the quote itself, a single one ends the value
                    if (i + 1 < value.Length && value[i + 1] == '\'')
                    {
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                result.Append(value[i]);
            }

            return result.ToString();
        }

        var comment = value.IndexOf(" #", StringComparison.Ordinal);

        return comment >= 0 ? value[..comment].TrimEnd() : value;
    }

    /// <summary>A list in brackets with its strings in double quotes, which is JSON too.</summary>
    private static string[] Sequence(string service, string key, string value)
    {
        try
        {
            if (value.StartsWith('[') && System.Text.Json.JsonSerializer.Deserialize<string[]>(value) is { } list)
            {
                return list;
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // said below
        }

        throw new InvalidOperationException(
            $"the stand's compose file: {key} of {service} is not a list in brackets with its strings in double quotes");
    }

    /// <summary>
    /// The configuration of the stand's identity provider (dex.yaml) for another address of the provider and of the
    /// mail site: the stand's own are taken by the stand when it runs next to the AppHost's stack. The people and the
    /// client stay the stand's. Stops the start when the file no longer names the stand's addresses.
    /// </summary>
    public static string SsoConfig(string config, string issuer, string publicUrl, string newIssuer, string newPublicUrl)
    {
        var port = new Uri(issuer).Port;
        var newPort = new Uri(newIssuer).Port;
        var listener = $"0.0.0.0:{newPort.ToString(CultureInfo.InvariantCulture)}";

        var result = config
            .Replace(issuer, newIssuer, StringComparison.Ordinal)
            .Replace($"0.0.0.0:{port.ToString(CultureInfo.InvariantCulture)}", listener, StringComparison.Ordinal)
            .Replace($"{publicUrl}/", $"{newPublicUrl}/", StringComparison.Ordinal);

        foreach (var expected in (string[])[$"issuer: {newIssuer}", listener, $"{newPublicUrl}/"])
        {
            if (!result.Contains(expected, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"the stand's dex.yaml does not name {issuer}, its port on 0.0.0.0 and {publicUrl}/ any more: \"{expected}\" could not be set");
            }
        }

        return result;
    }
}
