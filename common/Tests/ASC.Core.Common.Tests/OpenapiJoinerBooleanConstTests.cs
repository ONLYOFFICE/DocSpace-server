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
/// A boolean <c>const</c> of a service document: openapi-generator writes it as an enum whose member is <c>true</c>, which C# does not compile, so the document the SDKs are generated from states a plain boolean.
/// </summary>
public sealed class OpenapiJoinerBooleanConstTests
{
    [Fact]
    public async Task JoinAsync_BooleanConst_IsAPlainBooleanInTheSdkDocument()
    {
        var (sdk, _) = await JoinAsync("""
            {
              "type": "object",
              "properties": {
                "accepted": { "type": "boolean", "const": true, "description": "Taken." },
                "refused": { "type": "boolean", "const": false },
                "result": { "anyOf": [ { "type": "boolean", "const": true }, { "type": "string" } ] }
              }
            }
            """);

        var properties = sdk["properties"]!;
        properties["accepted"]!.ToJsonString().Should().Be("""{"type":"boolean","description":"Taken."}""");
        properties["refused"]!.ToJsonString().Should().Be("""{"type":"boolean"}""");
        properties["result"]!.ToJsonString().Should().Be("""{"anyOf":[{"type":"boolean"},{"type":"string"}]}""");
    }

    [Fact]
    public async Task JoinAsync_OtherConstAndSampleData_StayInTheSdkDocument()
    {
        var (sdk, _) = await JoinAsync("""
            {
              "type": "object",
              "properties": {
                "kind": { "type": "string", "const": "file" },
                "const": { "type": "boolean" }
              },
              "example": { "kind": "file", "const": true }
            }
            """);

        sdk["properties"]!["kind"]!["const"]!.GetValue<string>().Should().Be("file");
        sdk["properties"]!["const"]!["type"]!.GetValue<string>().Should().Be("boolean");
        sdk["example"]!["const"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task JoinAsync_BooleanConst_StaysInThePublishedContract()
    {
        var (_, published) = await JoinAsync("""{ "type": "boolean", "const": true }""");

        published.Should().Contain("const: true");
    }

    private static async Task<(JsonNode Sdk, string Published)> JoinAsync(string schema)
    {
        var directory = Directory.CreateTempSubdirectory("join-const-").FullName;
        try
        {
            var input = Path.Combine(directory, "input.json");
            var output = Path.Combine(directory, "out.json");
            var publish = Path.Combine(directory, "published.yaml");
            var document = new JsonObject
            {
                ["openapi"] = "3.1.1",
                ["paths"] = new JsonObject(),
                ["components"] = new JsonObject { ["schemas"] = new JsonObject { ["Answer"] = JsonNode.Parse(schema) } }
            };
            await File.WriteAllTextAsync(input, document.ToJsonString(), TestContext.Current.CancellationToken);

            await OpenapiJoiner.JoinAsync(output, publish, null, null, [input], new Dictionary<string, string>(), cancellationToken: TestContext.Current.CancellationToken);

            var joined = JsonNode.Parse(await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken))!;

            return (joined["components"]!["schemas"]!["Answer"]!, await File.ReadAllTextAsync(publish, TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
