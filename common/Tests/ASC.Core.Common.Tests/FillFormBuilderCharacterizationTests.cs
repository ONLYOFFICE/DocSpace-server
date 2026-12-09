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
/// leaves no form fields. Also what the fill and the signature of a submitted form rest on: the service signs the PDF
/// of a build asked to sign that saves one PDF and nothing else, and gives no signed PDF from the fill build, which
/// saves two and a text (version 10.0.5 refuses such a build with error -7); the fill script refuses a text over the
/// limit of its field, and a field of several parts given another number of parts. The role marks need document
/// service 10.0.5 or later: 10.0.0 and 10.0.3 have no SetRoleFilled or IsRoleFilled, and on 10.0.0 the tests of a
/// form with roles fail with error -3. The signing build needs a key store at Data/signing-keystore.p12 of the
/// service, which the image does not ship; without it the signing test fails with error -3. Skipped unless DOCSPACE_TEST_DOCSERVICE_URL (the address the test calls the service
/// by, such as http://localhost:8085/) and DOCSPACE_TEST_DOCSERVICE_SECRET (its JWT secret) are set. The service fetches
/// the forms it saved at DOCSPACE_TEST_DOCSERVICE_SELF_URL, the address it reaches itself by, http://localhost/ by
/// default.
/// </summary>
public class FillFormBuilderCharacterizationTests
{
    private static readonly string? _url = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_URL");
    private static readonly string? _secret = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_SECRET");
    private static readonly string _selfUrl = Environment.GetEnvironmentVariable("DOCSPACE_TEST_DOCSERVICE_SELF_URL") ?? "http://localhost/";

    // the error of the document service for a signed build that saves more than one file
    private const int MultipleOutputsSignRefused = -7;

    private static readonly JsonSerializerOptions _resultOptions = new() { PropertyNameCaseInsensitive = true };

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

    [Fact]
    public async Task ResaveScript_AskedToSign_SavesASignedPdf()
    {
        var filled = await FillAsync(roleFilled: true, completes: true);
        var script = DocumentBuilderFormFiller.CreateResaveScript(Self(filled[DocumentBuilderFormFiller.GetFilledFileName(false)]), DocumentBuilderFormFiller.GetSaveFormat(false));

        var signed = await RunAsync(script, null, DocumentBuilderFormFiller.CreateSubmitSign("https://portal.example.com"));

        IsSigned(await DownloadAsync(signed.Values.Single())).Should().BeTrue();
    }

    // Version 10.0.5 refuses a signed build that saves more than one file with error -7. A version that runs it must
    // sign neither PDF: only the signing build gives a signed form.
    [Fact]
    public async Task FillScript_AskedToSign_GivesNoSignedPdf()
    {
        Dictionary<string, string> filled;
        try
        {
            filled = await FillAsync(roleFilled: true, completes: true, DocumentBuilderFormFiller.CreateSubmitSign("https://portal.example.com"));
        }
        catch (DocumentService.DocumentServiceException e) when ((int)e.Code == MultipleOutputsSignRefused)
        {
            return;
        }

        IsSigned(await DownloadAsync(filled[DocumentBuilderFormFiller.GetFilledFileName(false)])).Should().BeFalse();
        IsSigned(await DownloadAsync(filled[DocumentBuilderFormFiller.GetFilledFileName(true)])).Should().BeFalse();
    }

    [Theory]
    [InlineData("12345", false)]
    [InlineData("123456", true)]
    [InlineData("123\U0001F600", false)]
    [InlineData("1234\U0001F600", true)]
    public async Task FillScript_TextOverTheLimitOfItsField_IsReportedInvalid(string value, bool invalid)
    {
        SkipWithoutService();

        var source = (await RunAsync(MakeLimitedFormScript, null)).Values.Single();
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource("FillFormFields.docbuilder");
        var script = DocumentBuilderFormFiller.CreateFillScript(template!, Self(source), null, false, false, false);

        var urls = await RunAsync(script, JsonSerializer.Serialize(new Dictionary<string, string> { ["short"] = value }));
        var text = await _clientFactory.CreateClient().GetStringAsync(urls["formsdata.txt"], TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<FillResult>(text.Trim('\uFEFF', ' ', '\r', '\n'), _resultOptions)!;

        (result.Invalid ?? []).Contains("short").Should().Be(invalid);
    }

    [Theory]
    [InlineData("12.34", false)]
    [InlineData("", false)]
    [InlineData("12", true)]
    [InlineData("1.2.3", true)]
    public async Task FillScript_FieldOfTwoPartsGivenAnotherNumberOfParts_IsReportedInvalid(string value, bool invalid)
    {
        SkipWithoutService();

        var source = (await RunAsync(MakeComplexFormScript, null)).Values.Single();
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource("FillFormFields.docbuilder");
        var script = DocumentBuilderFormFiller.CreateFillScript(template!, Self(source), null, false, false, false);

        var urls = await RunAsync(script, JsonSerializer.Serialize(new Dictionary<string, string> { ["phone"] = value }));
        var text = await _clientFactory.CreateClient().GetStringAsync(urls["formsdata.txt"], TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<FillResult>(text.Trim('\uFEFF', ' ', '\r', '\n'), _resultOptions)!;

        (result.Invalid ?? []).Contains("phone").Should().Be(invalid);
    }

    // a field of two text parts
    private const string MakeComplexFormScript = """
        builder.CreateFile("pdf");
        var doc = Api.GetDocument();
        var field = Api.CreateComplexForm({ key: "phone", required: false, placeholder: "p" });
        field.Add(Api.CreateTextForm({ key: "code", required: false, placeholder: "c" }));
        field.Add(".");
        field.Add(Api.CreateTextForm({ key: "number", required: false, placeholder: "n" }));
        doc.GetElement(0).AddElement(field);
        builder.SaveFile("form", "source.pdf");
        builder.CloseFile();
        """;

    // a text field that takes at most five characters
    private const string MakeLimitedFormScript = """
        builder.CreateFile("pdf");
        var doc = Api.GetDocument();
        var field = Api.CreateTextForm({ key: "short", required: false, placeholder: "s", maxCharacters: 5 });
        doc.GetElement(0).AddElement(field);
        builder.SaveFile("form", "source.pdf");
        builder.CloseFile();
        """;

    private static void SkipWithoutService()
    {
        Assert.SkipUnless(!string.IsNullOrEmpty(_url) && !string.IsNullOrEmpty(_secret),
            "DOCSPACE_TEST_DOCSERVICE_URL and DOCSPACE_TEST_DOCSERVICE_SECRET name no document service to run the builder on.");
    }

    // a signed PDF carries a signature dictionary with the byte range the signature covers
    private static bool IsSigned(byte[] pdf) => Encoding.Latin1.GetString(pdf).Contains("/ByteRange", StringComparison.Ordinal);

    private static async Task<byte[]> DownloadAsync(string url)
    {
        return await _clientFactory.CreateClient().GetByteArrayAsync(url, TestContext.Current.CancellationToken);
    }

    private static async Task<Dictionary<string, string>> FillAsync(bool roleFilled, bool completes, DocumentService.BuilderSign? sign = null)
    {
        SkipWithoutService();

        var source = (await RunAsync(MakeFormScript, null)).Values.Single();
        var template = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource("FillFormFields.docbuilder");
        var script = DocumentBuilderFormFiller.CreateFillScript(template!, Self(source), "A", roleFilled, true, completes);

        return await RunAsync(script, """{"fa":"filled"}""", sign);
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

    private static async Task<Dictionary<string, string>> RunAsync(string script, string? argument, DocumentService.BuilderSign? sign = null)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(script));
        var body = new DocumentService.BuilderFromFileBody { Async = false, Argument = argument == null ? null : JsonSerializer.Deserialize<JsonElement>(argument), Sign = sign };

        var (_, urls) = await DocumentService.DocbuilderRequestFromFileAsync(_url!.TrimEnd('/') + "/docbuilder/from-file", stream, "script.docbuilder", body, _secret, true, _clientFactory);

        return urls ?? throw new InvalidOperationException("The document service did not finish the build");
    }

    // the address of a saved form as the document service fetches it itself
    private static string Self(string url) => _selfUrl.TrimEnd('/') + "/" + url[_url!.TrimEnd('/').Length..].TrimStart('/');

    private sealed record Marks(bool HasForms, bool A, bool B);
}
