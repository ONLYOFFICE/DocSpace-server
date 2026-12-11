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
/// How WebhookExamples of ASC.Api.Documentation reads the template of a webhook tab and fills in a trigger page, and
/// the behaviour of System.Text.Json the cURL tab relies on: the body stands between the single quotes of a shell.
/// </summary>
public sealed class WebhookExamplesTests : IDisposable
{
    private static readonly ExampleTabs.Tab _tab = new("curl", "cURL");

    private readonly string _directory = Directory.CreateTempSubdirectory("webhook-templates-").FullName;

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    private async Task<WebhookExamples> LoadAsync(params string[] lines)
    {
        await File.WriteAllLinesAsync(Path.Combine(_directory, "curl.mustache"), lines, TestContext.Current.CancellationToken);

        return await WebhookExamples.LoadAsync(_directory, [_tab], TestContext.Current.CancellationToken);
    }

    private static WebhookPage Page()
    {
        return new WebhookPage("files", "file-created", "file.created", "FileDelivery", new JsonObject());
    }

    /// <summary>
    /// The contract's example of payload.title of a FileDelivery, for a body line that gives the property no value.
    /// </summary>
    private static JsonObject Schemas()
    {
        return JsonNode.Parse("""{"FileDelivery":{"properties":{"payload":{"properties":{"title":{"example":"Report.docx"}}}}}}""")!.AsObject();
    }

    [Theory]
    [InlineData("file.created", "FileCreated")]
    [InlineData("room.member.added", "RoomMemberAdded")]
    [InlineData("user", "User")]
    public void Method_Trigger_IsEveryPartWithAnUpperCaseInitial(string trigger, string method)
    {
        WebhookExamples.Method(trigger).Should().Be(method);
    }

    [Fact]
    public void SplitItems_CommaInsideAJsonValue_StaysInTheValue()
    {
        WebhookExamples.SplitItems("""event.id, payload.tags=["a, b"], payload.title="x, y", payload.meta={"k":1,"l":2}""")
            .Should().Equal("event.id", """payload.tags=["a, b"]""", "payload.title=\"x, y\"", """payload.meta={"k":1,"l":2}""");
    }

    [Fact]
    public async Task Render_BodyWithAnApostrophe_StaysBetweenTheQuotesOfTheShell()
    {
        var examples = await LoadAsync(
            "{{! body *: event.id=\"e1\" }}",
            "{{! body FileDelivery: payload.title=\"it's\" }}",
            "```bash",
            "BODY='{{body}}'",
            "```");

        var lines = examples.For(Page(), Schemas())[0].Lines;

        lines[1].Should().Be("""BODY='{"event":{"id":"e1"},"payload":{"title":"it\u0027s"}}'""");
    }

    [Fact]
    public async Task Render_BodyPropertyGivenNull_TakesTheExampleOfTheContract()
    {
        var examples = await LoadAsync(
            "{{! body FileDelivery: payload.title=null }}",
            "```bash",
            "BODY='{{body}}'",
            "```");

        var lines = examples.For(Page(), Schemas())[0].Lines;

        lines[1].Should().Be("""BODY='{"payload":{"title":"Report.docx"}}'""");
    }

    [Theory]
    [InlineData("{{! field FileDelivery: }}")]
    [InlineData("{{! body FileDelivery }}")]
    [InlineData("{{! sorted run }}")]
    public async Task LoadAsync_DirectiveOfAWrongForm_Throws(string directive)
    {
        var load = () => LoadAsync(directive, "```bash", "echo", "```");

        await load.Should().ThrowAsync<Exception>().WithMessage("*line of a wrong form*");
    }

    [Fact]
    public async Task LoadAsync_MisspelledDirective_IsProse()
    {
        var examples = await LoadAsync("{{! fields FileDelivery: d.title }}", "```bash", "echo", "```");

        examples.For(Page(), Schemas())[0].Lines.Should().Equal("```bash", "echo", "```");
    }

    [Theory]
    [InlineData("echo {{unknown}}", "*only {{trigger}}*")]
    [InlineData("echo {{body", "*does not close on its line*")]
    public async Task LoadAsync_VariableItCannotFill_Throws(string line, string message)
    {
        var load = () => LoadAsync("```bash", line, "```");

        await load.Should().ThrowAsync<Exception>().WithMessage(message);
    }

    [Theory]
    [InlineData("{{! sorted }}", "{{! sorted }}", "*inside another*")]
    [InlineData("{{! /sorted }}", "a", "*has not opened*")]
    [InlineData("{{! sorted }}", "a", "*does not close*")]
    public async Task LoadAsync_SortedRunOutOfOrder_Throws(string first, string second, string message)
    {
        var load = () => LoadAsync("```bash", first, second, "```");

        await load.Should().ThrowAsync<Exception>().WithMessage(message);
    }

    [Fact]
    public async Task Render_SortedRun_IsInOrdinalOrderOnceFilledIn()
    {
        var examples = await LoadAsync("```bash", "{{! sorted }}", "import {{trigger}}", "import a", "{{! /sorted }}", "```");

        examples.For(Page(), Schemas())[0].Lines.Should().Equal("```bash", "import a", "import file.created", "```");
    }

    /// <summary>
    /// The cURL tab of the repository signs its test delivery as DocSpace signs a delivery: in uppercase hex
    /// (WebhookSender.GetSecretHash, Convert.ToHexString), which openssl does not write.
    /// </summary>
    [Fact]
    public async Task Render_RepositoryCurlTemplate_SignsInUpperCaseHex()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "common", "Tools", "ASC.Api.Documentation")))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull();
        var templates = Path.Combine(directory!.FullName, "common", "Tools", "ASC.Api.Documentation", "ASC.Api.Documentation", "SDK", "src", "main", "resources", "templates", "webhooks");
        var examples = await WebhookExamples.LoadAsync(templates, [_tab], TestContext.Current.CancellationToken);
        var schemas = JsonNode.Parse("""
            {"FileDelivery":{"properties":{
              "event":{"properties":{"id":{"example":"e1"},"createOn":{"example":"2026-01-01T00:00:00Z"}}},
              "webhook":{"properties":{"id":{"example":1},"name":{"example":"hook"}}},
              "payload":{"properties":{"title":{"example":"Report.docx"}}}}}}
            """)!.AsObject();

        var lines = examples.For(Page(), schemas)[0].Lines;

        lines.Should().ContainSingle(line => line.StartsWith("SIGNATURE=", StringComparison.Ordinal))
            .Which.Should().EndWith("| awk '{print $NF}' | tr a-f A-F)");
    }

    /// <summary>
    /// Characterization of System.Text.Json: the default encoder writes an apostrophe as a \u escape, which the cURL
    /// tab relies on (WebhookExamples, the "body" variable).
    /// </summary>
    [Fact]
    public void ToJsonString_DefaultEncoder_EscapesAnApostrophe()
    {
        JsonValue.Create("it's").ToJsonString().Should().Be("\"it\\u0027s\"");
    }

    /// <summary>
    /// Characterization of System.Text.Json: a JSON null parses to no node, which a body line's "=null" relies on.
    /// </summary>
    [Fact]
    public void Parse_JsonNull_IsNoNode()
    {
        JsonNode.Parse("null").Should().BeNull();
    }
}
