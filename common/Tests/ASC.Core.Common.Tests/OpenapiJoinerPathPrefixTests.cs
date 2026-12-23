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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The `pathPrefix` of the documentation tool: a service published under a prefix that the proxy strips (API System,
/// `/apisystem`) writes its paths without it, and the join puts the prefix back so the SDKs call the right URL.
/// </summary>
public sealed class OpenapiJoinerPathPrefixTests
{
    private static readonly string[] _apiSystemEntry = ["..", "json", "apisystem_common.json"];

    [Fact]
    public void PrefixPaths_Document_PutsPrefixBeforeEveryPathAndKeepsOperations()
    {
        var document = Document("/portal/register", "/settings/get");
        var operation = document["paths"]!["/portal/register"]!.ToJsonString();

        OpenapiJoiner.PrefixPaths(document, "/apisystem");

        var paths = document["paths"]!.AsObject();
        paths.Select(p => p.Key).Should().BeEquivalentTo("/apisystem/portal/register", "/apisystem/settings/get");
        paths["/apisystem/portal/register"]!.ToJsonString().Should().Be(operation);
    }

    [Fact]
    public void PrefixPaths_Document_KeepsTheOrderOfThePaths()
    {
        var document = Document("/settings/save", "/portal/register", "/portal/get", "/settings/checkdomain");

        OpenapiJoiner.PrefixPaths(document, "/apisystem");

        document["paths"]!.AsObject().Select(p => p.Key).Should().Equal(
            "/apisystem/settings/save", "/apisystem/portal/register", "/apisystem/portal/get", "/apisystem/settings/checkdomain");
    }

    [Fact]
    public void PrefixPaths_DocumentWithoutPaths_StaysUnchanged()
    {
        var document = new JsonObject { ["openapi"] = "3.1.1" };
        var before = document.ToJsonString();

        OpenapiJoiner.PrefixPaths(document, "/apisystem");

        document.ToJsonString().Should().Be(before);
    }

    [Fact]
    public void ReadPathPrefixes_PrefixOfAJoinEntry_MapsTheFullPathOfTheEntryToThePrefix()
    {
        var prefixes = new Dictionary<string, string>();

        var error = JoinSettings.ReadPathPrefixes(Configuration("/apisystem"), prefixes);

        error.Should().BeNull();
        prefixes.Should().Equal(new Dictionary<string, string>
        {
            [Path.GetFullPath(Path.Combine(_apiSystemEntry))] = "/apisystem"
        });
    }

    [Theory]
    [InlineData("apisystem")]
    [InlineData("/apisystem/")]
    [InlineData("/")]
    [InlineData("")]
    public void ReadPathPrefixes_PrefixNotOfTheFormSlashName_ReturnsAnErrorAndReadsNothing(string prefix)
    {
        var prefixes = new Dictionary<string, string>();

        var error = JoinSettings.ReadPathPrefixes(Configuration(prefix), prefixes);

        error.Should().Be($"'pathPrefix:pathToJsonApiSystem' must start with '/' and must not end with it, got '{prefix}'");
        prefixes.Should().BeEmpty();
    }

    [Fact]
    public void ReadPathPrefixes_NameThatIsNoJoinEntry_ReturnsAnError()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["join:pathToJsonFiles:0"] = "files_2.0.json",
                ["pathPrefix:pathToJsonApiSystem"] = "/apisystem"
            })
            .Build();
        var prefixes = new Dictionary<string, string>();

        var error = JoinSettings.ReadPathPrefixes(configuration, prefixes);

        error.Should().Be("'pathPrefix' names 'pathToJsonApiSystem', which is not an entry of 'join' in appsettings.json");
        prefixes.Should().BeEmpty();
    }

    [Fact]
    public void ReadPathPrefixes_NoSection_ReturnsNoErrorAndNoPrefix()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["join:pathToJsonFiles:0"] = "files_2.0.json" })
            .Build();
        var prefixes = new Dictionary<string, string>();

        var error = JoinSettings.ReadPathPrefixes(configuration, prefixes);

        error.Should().BeNull();
        prefixes.Should().BeEmpty();
    }

    [Fact]
    public async Task JoinAsync_PrefixForOneInput_PrefixesOnlyThePathsOfThatInput()
    {
        var directory = Directory.CreateTempSubdirectory("join-prefix-").FullName;
        try
        {
            var portal = Path.Combine(directory, "portal.json");
            var system = Path.Combine(directory, "system.json");
            var output = Path.Combine(directory, "out.json");
            await File.WriteAllTextAsync(portal, Document("/api/2.0/portal").ToJsonString(), TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(system, Document("/portal/get").ToJsonString(), TestContext.Current.CancellationToken);

            await OpenapiJoiner.JoinAsync(output, null, null, null, [portal, system],
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [system] = "/apisystem" },
                cancellationToken: TestContext.Current.CancellationToken);

            var joined = JsonNode.Parse(await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken))!;
            joined["paths"]!.AsObject().Select(p => p.Key).Should().BeEquivalentTo("/api/2.0/portal", "/apisystem/portal/get");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task JoinAsync_RealDocumentsOfTheRepository_JoinWithTheApiSystemPathsUnderApisystem()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "ASC.Web.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        var tool = Path.Combine(root, "common", "Tools", "ASC.Api.Documentation", "ASC.Api.Documentation");
        var json = Path.Combine(tool, "json");
        var apiSystem = Path.Combine(json, "apisystem_common.json");
        string[] inputs =
        [
            Path.Combine(tool, "SDK", "json", "oauth.json"),
            Path.Combine(json, "backup_2.0.json"),
            Path.Combine(json, "files_2.0.json"),
            Path.Combine(json, "api_2.0.json"),
            Path.Combine(json, "people_2.0.json"),
            Path.Combine(json, "aichat_2.0.json"),
            apiSystem
        ];
        var output = Path.Combine(Path.GetTempPath(), $"join-real-{Guid.NewGuid():N}.json");
        try
        {
            await OpenapiJoiner.JoinAsync(output, null, null, inputs[1], inputs,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [apiSystem] = "/apisystem" },
                cancellationToken: TestContext.Current.CancellationToken);

            var joined = JsonNode.Parse(await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken))!;
            var paths = joined["paths"]!.AsObject();
            var apiSystemPaths = JsonNode.Parse(await File.ReadAllTextAsync(apiSystem, TestContext.Current.CancellationToken))!["paths"]!.AsObject();
            paths.Select(p => p.Key).Where(path => path.StartsWith("/apisystem/", StringComparison.Ordinal))
                .Should().NotBeEmpty().And.BeEquivalentTo(apiSystemPaths.Select(p => $"/apisystem{p.Key}"));
            paths.Should().NotContainKey("/portal/register");
            paths["/apisystem/settings/get"]!["get"]!["operationId"]!.GetValue<string>().Should().Be("getApiSystemSettings");
            joined["x-tagGroups"]!.AsArray().Select(g => g!["name"]!.GetValue<string>()).Should().Contain("API System");
        }
        finally
        {
            File.Delete(output);
        }
    }

    private static JsonObject Document(params string[] paths)
    {
        var pathsObject = new JsonObject();
        foreach (var path in paths)
        {
            pathsObject[path] = new JsonObject
            {
                ["get"] = new JsonObject { ["operationId"] = path.Replace("/", "_"), ["tags"] = new JsonArray("API System / Portal") }
            };
        }

        return new JsonObject { ["openapi"] = "3.1.1", ["paths"] = pathsObject };
    }

    private static IConfiguration Configuration(string prefix)
    {
        var values = new Dictionary<string, string?> { ["pathPrefix:pathToJsonApiSystem"] = prefix };
        for (var i = 0; i < _apiSystemEntry.Length; i++)
        {
            values[$"join:pathToJsonApiSystem:{i}"] = _apiSystemEntry[i];
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
