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
/// How the document builder keeps the role marks of a PDF form, run against a real document service: the fill script
/// marks a role filled only as it is told, the signing build's re-save as "form" keeps the marks, and a save as "pdf"
/// leaves no form fields. Skipped unless DOCSPACE_TEST_DOCSERVICE_URL (the address the test calls the service by, such
/// as http://localhost:8085/) and DOCSPACE_TEST_DOCSERVICE_SECRET (its JWT secret) are set. The service fetches the
/// forms it saved at DOCSPACE_TEST_DOCSERVICE_SELF_URL, the address it reaches itself by, http://localhost/ by default.
/// </summary>
public class FillFormBuilderCharacterizationTests
{
    private static readonly string? _url = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_URL");
    private static readonly string? _secret = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_SECRET");
    private static readonly string _selfUrl = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_SELF_URL") ?? "http://localhost/";

    private static readonly IHttpClientFactory _clientFactory = new ServiceCollection().AddHttpClient().BuildServiceProvider().GetRequiredService<IHttpClientFactory>();

    // a form of two roles with a text field each
    private const string MakeFormScript = """
        builder.CreateFile("pdf");
        var doc = Api.GetDocument();
        var roles = doc.GetFormRoles();
        roles.Add("A", { color: Api.HexColor("#ff0000") });
        roles.Add("B", { color: Api.HexColor("#00ff00") });
        var p = doc.GetElement(0);
        var fa = Api.CreateTextForm({ key: "fa", required: false, placeholder: "a" });
        fa.SetRole("A");
        p.AddElement(fa);
        var fb = Api.CreateTextForm({ key: "fb", required: false, placeholder: "b" });
        fb.SetRole("B");
        p.AddElement(fb);
        builder.SaveFile("form", "source.pdf");
        builder.CloseFile();
        """;

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, true)]
    public async Task FillScript_SubmissionOfRoleA_MarksTheRolesItIsToldTo(bool roleFilled, bool completes, bool aFilled, bool bFilled)
    {
        var filled = await FillAsync(roleFilled, completes);

        var marks = await ReadMarksAsync(filled[DocumentBuilderFormFiller.GetFilledFileName(false)]);

        marks.Should().BeEquivalentTo(new Marks(true, aFilled, bFilled));
    }

    [Fact]
    public async Task ResaveScript_AsForm_KeepsTheFieldsAndTheRoleMarks()
    {
        var filled = await FillAsync(roleFilled: true, completes: false);
        var script = DocumentBuilderFormFiller.CreateResaveScript(Self(filled[DocumentBuilderFormFiller.GetFilledFileName(false)]), DocumentBuilderFormFiller.GetSaveFormat(false));

        var resaved = await RunAsync(script, null);

        (await ReadMarksAsync(resaved.Values.Single())).Should().BeEquivalentTo(new Marks(true, true, false));
    }

    [Fact]
    public async Task FillScript_FormSavedAsPdf_HasNoFormFields()
    {
        var filled = await FillAsync(roleFilled: true, completes: false);

        var marks = await ReadMarksAsync(filled[DocumentBuilderFormFiller.GetFilledFileName(true)]);

        marks.HasForms.Should().BeFalse();
    }

    private static async Task<Dictionary<string, string>> FillAsync(bool roleFilled, bool completes)
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(_url) && !string.IsNullOrEmpty(_secret),
            "DOCSPACE_TEST_DOCSERVICE_URL and DOCSPACE_TEST_DOCSERVICE_SECRET name no document service to run the builder on.");

        var source = (await RunAsync(MakeFormScript, null)).Values.Single();
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource("FillFormFields.docbuilder");
        var script = DocumentBuilderFormFiller.CreateFillScript(template!, Self(source), "A", roleFilled, true, completes);

        return await RunAsync(script, """{"fa":"filled"}""");
    }

    private static async Task<Marks> ReadMarksAsync(string url)
    {
        // a backslash in the script fails the build, so the address goes in as it is: it holds no quote
        var script = "builder.OpenFile(\"" + Self(url) + "\");\n" + """
            var doc = Api.GetDocument();
            var forms = typeof doc.GetAllForms == "function";
            var roles = forms ? doc.GetFormRoles() : null;
            GlobalVariable["marks"] = JSON.stringify({ hasForms: forms, a: roles ? roles.IsRoleFilled("A") : false, b: roles ? roles.IsRoleFilled("B") : false });
            builder.CloseFile();
            builder.CreateFile("docx");
            Api.GetDocument().GetElement(0).AddText(GlobalVariable["marks"]);
            builder.SaveFile("txt", "marks.txt");
            builder.CloseFile();
            """;

        var text = await _clientFactory.CreateClient().GetStringAsync((await RunAsync(script, null))["marks.txt"], TestContext.Current.CancellationToken);
        var marks = JsonNode.Parse(text.Trim('﻿', ' ', '\r', '\n'))!;

        return new Marks(marks["hasForms"]!.GetValue<bool>(), marks["a"]!.GetValue<bool>(), marks["b"]!.GetValue<bool>());
    }

    private static async Task<Dictionary<string, string>> RunAsync(string script, string? argument)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(script));
        var body = new DocumentService.BuilderFromFileBody { Async = false, Argument = argument == null ? null : JsonSerializer.Deserialize<JsonElement>(argument) };

        var (_, urls) = await DocumentService.DocbuilderRequestFromFileAsync(_url!.TrimEnd('/') + "/docbuilder/from-file", stream, "script.docbuilder", body, _secret, true, _clientFactory);

        return urls ?? throw new InvalidOperationException("The document service did not finish the build");
    }

    // the address of a saved form as the document service fetches it itself
    private static string Self(string url) => _selfUrl.TrimEnd('/') + "/" + url[_url!.TrimEnd('/').Length..].TrimStart('/');

    private sealed record Marks(bool HasForms, bool A, bool B);
}
