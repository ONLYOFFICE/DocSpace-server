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

namespace ASC.Api.Documentation;

public class JoinSettings : CommandSettings
{
    [CommandOption("-o|--output <OUTPUT>")]
    public string Output { get; set; } = null!;

    [CommandOption("-f|--file <FILES>")]
    public IEnumerable<string>? Files { get; set; }

    /// <summary>
    /// Where the published contract goes - the joined document without the openapi-generator
    /// workarounds, in the YAML the documentation site consumes. Absent from the configuration
    /// means the SDK input is the only output.
    /// </summary>
    public string? PublishOutput { get; set; }

    /// <summary>
    /// Host to fill the empty `baseUrl` server variable of the published contract with.
    /// </summary>
    public string? ServerUrl { get; set; }

    /// <summary>
    /// The input document whose `info` the joined document carries. The inputs do not agree on it - the AI Chat
    /// and OAuth documents describe their own services - so it cannot be left to whichever input comes first.
    /// Configured as the name of a `join` entry in `infoFrom`.
    /// </summary>
    [CommandOption("--info-from <FILE>")]
    public string? InfoFrom { get; set; }

    /// <summary>
    /// The prefix to put before every path of an input document, by the document's full path. A service that the
    /// proxy publishes under a prefix that it strips before the request reaches the service (API System,
    /// `/apisystem`) writes its paths without it, so the joined document needs it added to call the right URL.
    /// Configured in `pathPrefix` as the name of a `join` entry and the prefix.
    /// </summary>
    /// <remarks>
    /// The prefix of API System is written in each of these places, and they change together: `pathPrefix` in
    /// appsettings.json, <see cref="OpenapiSplitter.ApiSystemPathPrefix"/>, the endpoint pattern of
    /// <see cref="WebhookMarkdown"/>, `RaisingOperations` in ASC.Webhooks.Contract, `UsePathBase` in the `Startup` of
    /// ASC.ApiSystem and of ASC.Monolith, and the `/apisystem` location of the nginx router, whose configuration is
    /// outside this repository.
    /// </remarks>
    public Dictionary<string, string> PathPrefixes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public override ValidationResult Validate()
    {
        var configuration = new ConfigurationBuilder().AddJsonFile("appsettings.json").Build();

        if (!string.IsNullOrWhiteSpace(Output))
        {
            Output = Path.GetFullPath(Output);
        }
        else
        {
            var outputPath = configuration.GetSection("pathToFile").Get<string[]>();
            if (outputPath == null || outputPath.Length == 0)
            {
                return ValidationResult.Error("File path not specified. Use -o|--output <OUTPUT> or configure file in appsettings.json");
            }
            Output = Path.GetFullPath(Path.Combine(outputPath));
        }

        ServerUrl = configuration["serverUrl"];

        var publishPath = configuration.GetSection("publish").Get<string[]>();
        if (publishPath is { Length: > 0 })
        {
            PublishOutput = Path.GetFullPath(Path.Combine(publishPath));
        }

        if (Files == null || !Files.Any())
        {
            var list = ReadInputs(configuration);

            if (list.Count == 0)
            {
                return ValidationResult.Error("No input files specified and config is empty");
            }

            Files = [.. list];
        }
        else
        {
            Files = [.. Files.Select(Path.GetFullPath)];
        }

        if (!string.IsNullOrWhiteSpace(InfoFrom))
        {
            InfoFrom = Path.GetFullPath(InfoFrom);
        }
        else if (configuration["infoFrom"] is { Length: > 0 } infoFromEntry)
        {
            var infoFromPath = configuration.GetSection("join").GetSection(infoFromEntry).Get<string[]>();
            if (infoFromPath is not { Length: > 0 })
            {
                return ValidationResult.Error($"'infoFrom' names '{infoFromEntry}', which is not an entry of 'join' in appsettings.json");
            }

            InfoFrom = Path.GetFullPath(Path.Combine(infoFromPath));
        }

        if (ReadPathPrefixes(configuration, PathPrefixes) is { } pathPrefixError)
        {
            return ValidationResult.Error(pathPrefixError);
        }

        return ValidationResult.Success();
    }

    /// <summary>
    /// The full paths of the input documents `join` names.
    /// </summary>
    internal static List<string> ReadInputs(IConfiguration configuration)
    {
        var list = new List<string>();

        foreach (var child in configuration.GetSection("join").GetChildren())
        {
            AddFromConfig(child, list);
        }

        return list;
    }

    /// <summary>
    /// Reads `pathPrefix` into <paramref name="pathPrefixes"/>. Returns what is wrong with it, or null.
    /// </summary>
    internal static string? ReadPathPrefixes(IConfiguration configuration, IDictionary<string, string> pathPrefixes)
    {
        foreach (var prefixEntry in configuration.GetSection("pathPrefix").GetChildren())
        {
            var prefix = prefixEntry.Value;
            if (string.IsNullOrEmpty(prefix) || !prefix.StartsWith('/') || prefix.EndsWith('/'))
            {
                return $"'pathPrefix:{prefixEntry.Key}' must start with '/' and must not end with it, got '{prefix}'";
            }

            var entryPath = configuration.GetSection("join").GetSection(prefixEntry.Key).Get<string[]>();
            if (entryPath is not { Length: > 0 })
            {
                return $"'pathPrefix' names '{prefixEntry.Key}', which is not an entry of 'join' in appsettings.json";
            }

            pathPrefixes[Path.GetFullPath(Path.Combine(entryPath))] = prefix;
        }

        return null;
    }

    private static void AddFromConfig(IConfigurationSection section, List<string> list)
    {
        var parts = section.Get<string[]>();

        if (parts == null || parts.Length == 0)
        {
            return;
        }

        var fullPath = Path.GetFullPath(Path.Combine(parts));

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Swagger file not found: {fullPath}");
        }

        list.Add(fullPath);
    }
}
