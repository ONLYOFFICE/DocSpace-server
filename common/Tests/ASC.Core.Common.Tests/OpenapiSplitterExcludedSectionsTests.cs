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
/// `markdown:excludeSections` of the documentation tool: the Markdown reference is rendered from a copy of the joined
/// document without those sections, which has to be the document the join would have made without them.
/// </summary>
public sealed class OpenapiSplitterExcludedSectionsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("excluded-sections-").FullName;

    private static readonly HashSet<string> _apiSystemOperations = new(StringComparer.OrdinalIgnoreCase) { "register", "getSettings", "newOperation" };

    private string OutputDirectory => Path.Combine(_directory, "split");

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    [Fact]
    public async Task WithoutSections_ExcludedSection_RemovesItsOperationsTagsAndGroup()
    {
        var result = await FilterAsync(Document(), "API System");

        var document = Read(result);
        document["paths"]!.AsObject().Select(p => p.Key).Should().Equal("/api/2.0/people", "/api/2.0/portal");
        document["tags"]!.AsArray().Select(t => t!["name"]!.ToString()).Should().Equal("People", "Portal / Users");
        document["x-tagGroups"]!.AsArray().Select(g => g!["name"]!.ToString()).Should().Equal("People", "Portal");
    }

    [Fact]
    public async Task WithoutSections_ExcludedSection_RemovesTheSchemasOnlyItReferencesAndKeepsTheRest()
    {
        var result = await FilterAsync(Document(), "API System");

        Read(result)["components"]!["schemas"]!.AsObject().Select(s => s.Key).Should().BeEquivalentTo(
            "Shared", "PortalOnly", "Unreferenced", "ReferencedByUnreferenced", "ReferencedByResponse");
    }

    [Fact]
    public async Task WithoutSections_SectionNameInAnotherCase_IsExcluded()
    {
        var result = await FilterAsync(Document(), "api system");

        Read(result)["paths"]!.AsObject().Should().NotContainKey("/apisystem/portal/register");
    }

    [Fact]
    public async Task WithoutSections_TagAKeptOperationStatesToo_StaysDeclared()
    {
        var source = Document();
        source["paths"]!["/apisystem/settings/get"]!["get"]!["tags"]!.AsArray().Add("Portal / Users");

        var result = await FilterAsync(source, "API System");

        Read(result)["tags"]!.AsArray().Select(t => t!["name"]!.ToString()).Should().Contain("Portal / Users");
    }

    [Fact]
    public async Task WithoutSections_PathLeftWithAnOperation_KeepsItAndAPathLeftWithParametersOnlyGoes()
    {
        var source = Document();
        source["paths"]!["/apisystem/portal/register"]!["parameters"] = new JsonArray();
        source["paths"]!["/api/2.0/portal"]!["post"] = Operation("API System / Portal", "newOperation", "SystemOnly");

        var result = await FilterAsync(source, "API System");

        var paths = Read(result)["paths"]!.AsObject();
        paths.Should().NotContainKey("/apisystem/portal/register");
        paths["/api/2.0/portal"]!.AsObject().Select(m => m.Key).Should().Equal("get");
    }

    [Fact]
    public async Task WithoutSections_PathAndGroupTheSectionNeverHad_StayAsTheyWere()
    {
        var source = Document();
        source["paths"]!["/api/2.0/shared"] = new JsonObject { ["parameters"] = new JsonArray() };
        source["x-tagGroups"]!.AsArray().Add(new JsonObject { ["name"] = "Empty", ["tags"] = new JsonArray() });

        var result = await FilterAsync(source, "API System");

        var document = Read(result);
        document["paths"]!.AsObject().Should().ContainKey("/api/2.0/shared");
        document["x-tagGroups"]!.AsArray().Select(g => g!["name"]!.ToString()).Should().Equal("People", "Portal", "Empty");
    }

    [Theory]
    [InlineData("System API")]
    [InlineData("Billing", "API System")]
    public async Task WithoutSections_SectionNotInTheDocument_FailsAndLeavesTheOutputAlone(params string[] excluded)
    {
        var before = await WritePreviousOutputAsync();

        var filter = () => FilterAsync(Document(), excluded);

        (await filter.Should().ThrowAsync<Exception>()).WithMessage(
            $"'markdown:excludeSections' in appsettings.json names '{excluded[0]}', which the joined document does not hold. " +
            "Its sections are 'API System', 'People', 'Portal'. *");
        ReadOutput().Should().Equal(before);
    }

    /// <summary>
    /// The path of an operation of API System depends on `pathPrefix`: the configured prefix, another one, none, and one
    /// that makes it look like a path of the portal API.
    /// </summary>
    [Theory]
    [InlineData("/apisystem/portal/new")]
    [InlineData("/system/portal/new")]
    [InlineData("/portal/new")]
    [InlineData("/api/2.0/portal/new")]
    public async Task WithoutSections_ApiSystemOperationWithATagOfAPublishedSection_FailsAndLeavesTheOutputAlone(string path)
    {
        var before = await WritePreviousOutputAsync();
        var source = Document();
        source["paths"]![path] = new JsonObject { ["get"] = Operation("Portal / Users", "NEWOPERATION", "Shared") };

        var filter = () => FilterAsync(source, "API System");

        (await filter.Should().ThrowAsync<Exception>()).WithMessage(
            $"The Markdown reference must not publish API System, but its document holds GET {path} (tag 'Portal / Users'). *");
        ReadOutput().Should().Equal(before);
    }

    /// <summary>
    /// An operation of a second document of the service, whose IDs are not among the known ones.
    /// </summary>
    [Theory]
    [InlineData("/apisystem/portal/second")]
    [InlineData("/ApiSystem/portal/second")]
    [InlineData("/apisystem")]
    [InlineData("/APISYSTEM")]
    public async Task WithoutSections_UnknownOperationUnderThePathOfApiSystem_FailsAndLeavesTheOutputAlone(string path)
    {
        var before = await WritePreviousOutputAsync();
        var source = Document();
        source["paths"]![path] = new JsonObject { ["get"] = Operation("Portal / Users", "second", "Shared") };

        var filter = () => FilterAsync(source, "API System");

        (await filter.Should().ThrowAsync<Exception>()).WithMessage(
            $"The Markdown reference must not publish API System, but its document holds GET {path} (tag 'Portal / Users'). *");
        ReadOutput().Should().Equal(before);
    }

    [Fact]
    public async Task WithoutSections_PathThatOnlyBeginsLikeTheApiSystemPrefix_IsPublished()
    {
        var source = Document();
        source["paths"]!["/apisystems/get"] = new JsonObject { ["get"] = Operation("Portal / Users", "other", "Shared") };

        var result = await FilterAsync(source, "API System");

        Read(result)["paths"]!.AsObject().Select(p => p.Key).Should().Equal("/api/2.0/people", "/api/2.0/portal", "/apisystems/get");
    }

    [Fact]
    public void ApiSystemPathPrefix_Settings_IsThePrefixTheJoinPutsBeforeTheApiSystemPaths()
    {
        var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(ToolDirectory(), "appsettings.json")).Build();

        OpenapiSplitter.ApiSystemPathPrefix.Should().Be(configuration["pathPrefix:pathToJsonApiSystem"]);
    }

    [Fact]
    public async Task WithoutSections_NoSectionExcludedWhileApiSystemIsJoined_FailsAndLeavesTheOutputAlone()
    {
        var before = await WritePreviousOutputAsync();

        var filter = () => FilterAsync(Document());

        await filter.Should().ThrowAsync<Exception>().WithMessage(
            "*its document holds POST /apisystem/portal/register (tag 'API System / Portal'), GET /apisystem/settings/get (tag 'API System / Settings'). *");
        ReadOutput().Should().Equal(before);
    }

    [Fact]
    public async Task WithoutSections_NoSectionExcluded_ReturnsTheJoinedDocumentAndWritesNothing()
    {
        var source = Document();
        source["paths"]!.AsObject().Remove("/apisystem/portal/register");
        source["paths"]!.AsObject().Remove("/apisystem/settings/get");

        var result = await FilterAsync(source);

        result.Should().Be(Path.Combine(_directory, "joined.json"));
        Directory.Exists(OutputDirectory).Should().BeFalse();
    }

    /// <summary>
    /// `join` can lead to another copy of the document, such as a newer one with an operation the committed one lacks.
    /// </summary>
    [Fact]
    public async Task ReadApiSystemOperations_InputThatSharesAnOperationWithTheDocument_AddsItsOperations()
    {
        var document = await WriteDocumentAsync("apisystem.json", "register", "getPortals");
        var copy = await WriteDocumentAsync("copy.json", "REGISTER", "newOperation");
        var other = await WriteDocumentAsync("files.json", "getFile");
        var untitled = await WriteDocumentAsync("oauth.json", [null]);

        var operations = OpenapiSplitter.ReadApiSystemOperations(document, [other, copy, untitled]);

        operations.Should().BeEquivalentTo("register", "getPortals", "newOperation");
        operations.Contains("GETPORTALS").Should().BeTrue();
    }

    [Fact]
    public async Task ReadApiSystemOperations_ApiSystemNotJoined_ReturnsTheOperationsOfItsDocument()
    {
        var document = await WriteDocumentAsync("apisystem.json", "register");

        OpenapiSplitter.ReadApiSystemOperations(document, []).Should().Equal("register");
    }

    /// <summary>
    /// Without the IDs nothing would be refused, so a document that does not give them all stops the run.
    /// </summary>
    [Fact]
    public async Task ReadApiSystemOperations_DocumentThatDoesNotNameItsOperations_Fails()
    {
        var empty = await WriteDocumentAsync("empty.json");
        var unnamed = await WriteDocumentAsync("unnamed.json", "register", null);
        var document = await WriteDocumentAsync("apisystem.json", "register");

        foreach (var read in new[]
        {
            () => OpenapiSplitter.ReadApiSystemOperations(empty, [document]),
            () => OpenapiSplitter.ReadApiSystemOperations(unnamed, []),
            () => OpenapiSplitter.ReadApiSystemOperations(document, [unnamed])
        })
        {
            read.Should().Throw<Exception>().WithMessage("The operations of API System cannot be kept out of the Markdown reference: *");
        }

        var missing = () => OpenapiSplitter.ReadApiSystemOperations(Path.Combine(_directory, "missing.json"), [document]);
        missing.Should().Throw<FileNotFoundException>();
    }

    /// <summary>
    /// The three edits of the settings that once let API System through, on the documents of the repository: the paths
    /// lose the prefix or get another one, and either nothing is excluded or an operation has a tag of the site.
    /// </summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData("/system", true)]
    public async Task WithoutSections_RealDocumentsWithoutTheConfiguredPrefix_Fail(string? prefix, bool publicTag)
    {
        var (inputs, infoFrom, _) = ReadJoin();
        var apiSystem = Path.Combine(_directory, "apisystem.json");
        var document = Read(ApiSystemDocument());
        if (publicTag)
        {
            document["paths"]!["/portal/get"]!["get"]!["tags"] = new JsonArray("Portal");
        }

        await File.WriteAllTextAsync(apiSystem, document.ToJsonString(), TestContext.Current.CancellationToken);

        List<string> files = [.. inputs.Select(input => input.Path == ApiSystemDocument() ? apiSystem : input.Path)];
        files.Should().Contain(apiSystem);
        var prefixes = new Dictionary<string, string>();
        if (prefix != null)
        {
            prefixes[apiSystem] = prefix;
        }

        var joined = Path.Combine(_directory, "joined.json");
        await OpenapiJoiner.JoinAsync(joined, null, null, infoFrom, [.. files], prefixes, cancellationToken: TestContext.Current.CancellationToken);

        var filter = () => OpenapiSplitter.WithoutSectionsAsync(
            joined, OutputDirectory, "published", publicTag ? ["API System"] : [],
            OpenapiSplitter.ReadApiSystemOperations(ApiSystemDocument(), files), TestContext.Current.CancellationToken);

        await filter.Should().ThrowAsync<Exception>().WithMessage($"*its document holds *GET {prefix}/portal/get (tag '{(publicTag ? "Portal" : "API System / Portal")}')*");
        Directory.Exists(OutputDirectory).Should().BeFalse();
    }

    [Fact]
    public void ApiSystemDocument_IsTheOneTheBuildOfTheServiceWrites()
    {
        var project = File.ReadAllText(Path.Combine(ToolDirectory(), "..", "..", "..", "services", "ASC.ApiSystem", "ASC.ApiSystem.csproj"));

        project.Should().Contain(@"\ASC.Api.Documentation\ASC.Api.Documentation\json\</OpenApiDocumentsDirectory>");
        // the tool runs from its output directory, three levels below the project
        Path.GetRelativePath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."), SdkPaths.ApiSystemDocument)
            .Should().Be(Path.GetRelativePath(ToolDirectory(), ApiSystemDocument()));
        File.Exists(ApiSystemDocument()).Should().BeTrue();
    }

    /// <summary>
    /// The inputs, their order and the prefixes are read from the tool's own settings the way <c>JoinSettings</c> reads
    /// them: <c>GetChildren</c> orders the entries by name, so API System is joined second and three schemas it shares
    /// with other services come from it. The copy keeps those where the joined document has them, so the documents are
    /// compared as JSON values, whose properties have no order.
    /// </summary>
    [Fact]
    public async Task WithoutSections_RealDocumentsOfTheRepository_HoldWhatTheJoinWithoutApiSystemHolds()
    {
        var (inputs, infoFrom, prefixes) = ReadJoin();
        prefixes.Should().ContainKey(ApiSystemDocument());

        var withApiSystem = Path.Combine(_directory, "with.json");
        var withoutApiSystem = Path.Combine(_directory, "without.json");

        await OpenapiJoiner.JoinAsync(withApiSystem, null, null, infoFrom, [.. inputs.Select(input => input.Path)], prefixes,
            cancellationToken: TestContext.Current.CancellationToken);
        await OpenapiJoiner.JoinAsync(withoutApiSystem, null, null, infoFrom,
            [.. inputs.Where(input => input.Path != ApiSystemDocument()).Select(input => input.Path)], prefixes,
            cancellationToken: TestContext.Current.CancellationToken);

        var apiSystemOperations = OpenapiSplitter.ReadApiSystemOperations(ApiSystemDocument(), inputs.Select(input => input.Path));
        var result = await OpenapiSplitter.WithoutSectionsAsync(
            withApiSystem, OutputDirectory, "published", ["API System"], apiSystemOperations, TestContext.Current.CancellationToken);

        var filtered = Read(result);
        var expected = Read(withoutApiSystem);
        Read(withApiSystem)["paths"]!.AsObject().Count.Should().BeGreaterThan(expected["paths"]!.AsObject().Count);
        filtered["paths"]!.AsObject().Select(p => p.Key).Should().Equal(expected["paths"]!.AsObject().Select(p => p.Key));
        filtered["components"]!["schemas"]!.AsObject().Select(s => s.Key).Should().Contain(
            ["ErrorApiResponse", "RecaptchaType", "TenantStatus"]).And.NotContain(
            ["DomainModel", "PortalRegistrationResponseDto", "ProvisionPortalRequestDto", "SettingsModel", "TenantModel", "TenantResponseDto"]);
        JsonNode.DeepEquals(filtered, expected).Should().BeTrue();

        // no other service has an operation that would be taken for one of API System
        apiSystemOperations.Should().HaveCount(Read(ApiSystemDocument())["paths"]!.AsObject().Sum(path => path.Value!.AsObject().Count));
        (await OpenapiSplitter.WithoutSectionsAsync(
            withoutApiSystem, OutputDirectory, "published", [], apiSystemOperations, TestContext.Current.CancellationToken)).Should().Be(withoutApiSystem);
    }

    [Fact]
    public void DeepEquals_ObjectsWithThePropertiesInAnotherOrder_AreEqual()
    {
        JsonNode.DeepEquals(JsonNode.Parse("""{"a":1,"b":{"c":2,"d":3}}"""), JsonNode.Parse("""{"b":{"d":3,"c":2},"a":1}""")).Should().BeTrue();
        JsonNode.DeepEquals(JsonNode.Parse("""{"a":1,"b":2}"""), JsonNode.Parse("""{"a":1,"b":3}""")).Should().BeFalse();
        JsonNode.DeepEquals(JsonNode.Parse("[1,2]"), JsonNode.Parse("[2,1]")).Should().BeFalse();
    }

    private async Task<string> FilterAsync(JsonObject document, params string[] excluded)
    {
        var joined = Path.Combine(_directory, "joined.json");
        await File.WriteAllTextAsync(joined, document.ToJsonString(), TestContext.Current.CancellationToken);

        return await OpenapiSplitter.WithoutSectionsAsync(
            joined, OutputDirectory, "published", excluded, _apiSystemOperations, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Writes a document with one operation per ID; null is an operation without one.
    /// </summary>
    private async Task<string> WriteDocumentAsync(string name, params string?[] ids)
    {
        var paths = new JsonObject();
        foreach (var id in ids)
        {
            var operation = Operation("Portal / Users", id ?? "", "Shared");
            if (id == null)
            {
                operation.Remove("operationId");
            }

            paths[$"/{paths.Count}"] = new JsonObject { ["get"] = operation };
        }

        var path = Path.Combine(_directory, name);
        await File.WriteAllTextAsync(path, new JsonObject { ["paths"] = paths }.ToJsonString(), TestContext.Current.CancellationToken);

        return path;
    }

    /// <summary>
    /// `join`, `infoFrom` and `pathPrefix` of the tool's settings, with the paths they lead to.
    /// </summary>
    private static (List<(string Key, string Path)> Inputs, string InfoFrom, Dictionary<string, string> Prefixes) ReadJoin()
    {
        var tool = ToolDirectory();
        var configuration = new ConfigurationBuilder().AddJsonFile(Path.Combine(tool, "appsettings.json")).Build();

        // the entries are relative to the tool's output directory, three levels below the project
        var outputDirectory = Path.Combine(tool, "bin", "configuration", "framework");
        string Resolve(IConfigurationSection entry) => Path.GetFullPath(Path.Combine([outputDirectory, .. entry.Get<string[]>()!]));

        configuration.GetSection("markdown:excludeSections").Get<string[]>().Should().Equal("API System");

        return (
            [.. configuration.GetSection("join").GetChildren().Select(entry => (entry.Key, Resolve(entry)))],
            Resolve(configuration.GetSection("join").GetSection(configuration["infoFrom"]!)),
            configuration.GetSection("pathPrefix").GetChildren().ToDictionary(
                prefix => Resolve(configuration.GetSection("join").GetSection(prefix.Key)),
                prefix => prefix.Value!,
                StringComparer.OrdinalIgnoreCase));
    }

    private static string ApiSystemDocument() => Path.Combine(ToolDirectory(), "json", "apisystem_common.json");

    /// <summary>
    /// Fills the output directory with what an earlier run could have left: the copy itself and a section.
    /// </summary>
    private async Task<Dictionary<string, string>> WritePreviousOutputAsync()
    {
        Directory.CreateDirectory(OutputDirectory);
        await File.WriteAllTextAsync(Path.Combine(OutputDirectory, "published.json"), "previous copy", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(OutputDirectory, "portal.json"), "previous section", TestContext.Current.CancellationToken);

        return ReadOutput();
    }

    private Dictionary<string, string> ReadOutput()
    {
        return Directory.EnumerateFiles(OutputDirectory).ToDictionary(path => Path.GetFileName(path), File.ReadAllText);
    }

    private static string ToolDirectory()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "ASC.Web.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        return Path.Combine(root, "common", "Tools", "ASC.Api.Documentation", "ASC.Api.Documentation");
    }

    private static JsonObject Read(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

    /// <summary>
    /// People and Portal stay, API System goes. `ReferencedByResponse` is referred to by API System and by a response
    /// of `components`, `ReferencedByUnreferenced` by API System and by a schema no operation uses.
    /// </summary>
    private static JsonObject Document() => new()
    {
        ["openapi"] = "3.1.1",
        ["paths"] = new JsonObject
        {
            ["/api/2.0/people"] = new JsonObject { ["get"] = Operation("People", "getPeople", "Shared") },
            ["/apisystem/portal/register"] = new JsonObject { ["post"] = Operation("API System / Portal", "register", "SystemOnly") },
            ["/api/2.0/portal"] = new JsonObject { ["get"] = Operation("Portal / Users", "getPortal", "PortalOnly") },
            ["/apisystem/settings/get"] = new JsonObject { ["get"] = Operation("API System / Settings", "getSettings", "Shared", "ReferencedByUnreferenced", "ReferencedByResponse") }
        },
        ["components"] = new JsonObject
        {
            ["schemas"] = new JsonObject
            {
                ["Shared"] = new JsonObject { ["type"] = "string" },
                ["SystemOnly"] = Refs("SystemNested"),
                ["SystemNested"] = new JsonObject { ["type"] = "string" },
                ["PortalOnly"] = new JsonObject { ["type"] = "string" },
                ["Unreferenced"] = Refs("ReferencedByUnreferenced"),
                ["ReferencedByUnreferenced"] = new JsonObject { ["type"] = "string" },
                ["ReferencedByResponse"] = new JsonObject { ["type"] = "string" }
            },
            ["responses"] = new JsonObject
            {
                ["Error"] = new JsonObject
                {
                    ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = Ref("ReferencedByResponse") } }
                }
            }
        },
        ["tags"] = new JsonArray(
            new JsonObject { ["name"] = "People" },
            new JsonObject { ["name"] = "Portal / Users" },
            new JsonObject { ["name"] = "API System / Portal" },
            new JsonObject { ["name"] = "API System / Settings" }),
        ["x-tagGroups"] = new JsonArray(
            new JsonObject { ["name"] = "People", ["tags"] = new JsonArray("People") },
            new JsonObject { ["name"] = "Portal", ["tags"] = new JsonArray("Portal / Users") },
            new JsonObject { ["name"] = "API System", ["tags"] = new JsonArray("API System / Portal", "API System / Settings") })
    };

    private static JsonObject Operation(string tag, string id, params string[] schemas) => new()
    {
        ["tags"] = new JsonArray(tag),
        ["operationId"] = id,
        ["responses"] = new JsonObject
        {
            ["200"] = new JsonObject
            {
                ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = Refs(schemas) } }
            }
        }
    };

    private static JsonObject Refs(params string[] schemas) => new()
    {
        ["allOf"] = new JsonArray([.. schemas.Select(schema => (JsonNode)Ref(schema))])
    };

    private static JsonObject Ref(string schema) => new() { ["$ref"] = $"#/components/schemas/{schema}" };
}
