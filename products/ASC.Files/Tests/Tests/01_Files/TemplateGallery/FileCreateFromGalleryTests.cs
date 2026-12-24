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

namespace ASC.Files.Tests.Tests._01_Files.TemplateGallery;

/// <summary>
/// <c>createFile</c> with a <c>formUrl</c>, the address of a template file the catalog of the template gallery posts:
/// the server downloads it only under the trusted address of the gallery's files (<c>files:oform:trustedUrl</c>, which
/// the integration-test stack sets to <c>Constants.TemplateGalleryTrustedUrl</c> of the AppHost), and refuses any other
/// address with 400 before a request.
/// </summary>
/// <remarks>
/// The tests do not depend on the gallery's external file host, so they pin what is decided before the download: the
/// refused addresses, the length of the field, an empty <c>formUrl</c> and the 400 of a <c>formId</c> of an older
/// client. The download itself, the 404 of an installation without a trusted address or of a file the host does not
/// have, and the 502 of a failed download are covered by the unit tests of the gallery client
/// (OFormRequestManagerTests). <c>formUrl</c> is not in the SDK until the SDKs are regenerated, so the calls with it
/// go through RawApiClient and move to the SDK once its package has the field. The <c>formId</c> of older versions is
/// in the SDK, so that call goes through it.
/// </remarks>
[Trait("Bug", "78009")]
[Trait("Feature", "Files")]
public class FileCreateFromGalleryTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string TrustedUrl = ASC.AppHost.Configuration.Constants.TemplateGalleryTrustedUrl;

    // What the check of the trusted address answers; the check of the length names the field by its own key
    private const string RefusedAddress = "(Parameter 'formUrl')";

    [Fact]
    public async Task CreateFile_FormUrlOnAnotherHost_Returns400()
    {
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);

        using var response = await PostAsync($"api/2.0/files/{folderId}/file",
            new { title = "Autotest Gallery Form.pdf", formUrl = "https://templates.example.com/files/en/pdf/83312.pdf" });

        await AssertRefusedAddressAsync(response);
    }

    [Fact]
    public async Task CreateFile_FormUrlWithAnotherExtension_Returns400()
    {
        // The address is under the trusted one, but names a DOCX for a PDF title
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);

        using var response = await PostAsync($"api/2.0/files/{folderId}/file",
            new { title = "Autotest Gallery Form.pdf", formUrl = TrustedUrl + "en/docx/83312.docx" });

        await AssertRefusedAddressAsync(response);
    }

    [Fact]
    public async Task CreateFile_FormUrlOf2049Characters_Returns400()
    {
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);

        using var response = await PostAsync($"api/2.0/files/{folderId}/file",
            new { title = "Autotest Gallery Form.pdf", formUrl = AddressOfLength(TrustedUrl, 2049) });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.Should().Contain("2048").And.NotContain(RefusedAddress);
    }

    [Fact]
    public async Task CreateFile_FormUrlOf2048CharactersOnAnotherHost_IsCheckedAndReturns400()
    {
        // The longest address the field takes passes the check of the length and reaches the check of the address
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);

        using var response = await PostAsync($"api/2.0/files/{folderId}/file",
            new { title = "Autotest Gallery Form.pdf", formUrl = AddressOfLength("https://templates.example.com/files/", 2048) });

        await AssertRefusedAddressAsync(response);
    }

    [Fact]
    public async Task CreateFile_EmptyFormUrl_CreatesTheBlankFile()
    {
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);

        using var response = await PostAsync($"api/2.0/files/{folderId}/file",
            new { title = "Autotest Gallery Empty.docx", formUrl = "" });
        var created = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        await AssertBlankDocxAsync(created.GetProperty("id").GetInt32(), folderId);
    }

    [Fact]
    public async Task CreateFile_FormIdOfAnOlderClient_Returns400()
    {
        // An older client sends the catalog id it used to: it gets an error, not a blank file in place of the template
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);

        var exception = await Assert.ThrowsAsync<ApiException>(() => _filesApi.CreateFileAsync(folderId,
            new CreateFileRequest("Autotest Gallery Old Client.docx", formId: 21), TestContext.Current.CancellationToken));

        AssertRefusedFormId(exception);
    }

    [Fact]
    public async Task CreateFile_TemplateIdWithAFormUrlOnAnotherHost_CopiesTheTemplate()
    {
        // A templateId wins: the formUrl is not checked, and the file is created from the template
        var token = TestContext.Current.CancellationToken;
        await _filesClient.Authenticate(Owner);
        var folderId = await GetUserFolderIdAsync(Owner);
        var template = (await _filesApi.CreateFileAsync(folderId, new CreateFileRequest("Autotest Gallery Template.docx"), token)).Response;

        using var response = await PostAsync($"api/2.0/files/{folderId}/file",
            new { title = "Autotest Gallery From Template.docx", templateId = template.Id, formUrl = "https://templates.example.com/files/en/docx/1.docx" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var created = await new RawApiClient(_filesClient).ReadAsync<JsonElement>(response, token);
        var content = await DownloadAsync(created.GetProperty("id").GetInt32());
        Convert.ToHexString(SHA256.HashData(content)).Should().Be(Convert.ToHexString(SHA256.HashData(await DownloadAsync(template.Id))));
    }

    private async Task<HttpResponseMessage> PostAsync(string path, object body)
    {
        return await new RawApiClient(_filesClient).PostAsync(path, body, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// A 400 of the check of the trusted address, not of the check of the length of the field.
    /// </summary>
    internal static async Task AssertRefusedAddressAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.Should().Contain(RefusedAddress).And.NotContain("2048");
    }

    /// <summary>
    /// A 400 of the check of <c>formId</c>, which older versions took.
    /// </summary>
    internal static void AssertRefusedFormId(ApiException exception)
    {
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("(Parameter 'formId')");
    }

    /// <summary>
    /// The created file has the bytes of a DOCX created by title alone: the blank template of the caller.
    /// </summary>
    private async Task AssertBlankDocxAsync(int createdId, int folderId)
    {
        var blank = (await _filesApi.CreateFileAsync(folderId, new CreateFileRequest("Autotest Gallery Blank.docx"), TestContext.Current.CancellationToken)).Response;

        var content = await DownloadAsync(createdId);
        var expected = await DownloadAsync(blank.Id);

        Convert.ToHexString(SHA256.HashData(content)).Should().Be(Convert.ToHexString(SHA256.HashData(expected)));
    }

    private async Task<byte[]> DownloadAsync(int fileId)
    {
        var url = (await _filesApi.GetPresignedUriAsync(fileId, TestContext.Current.CancellationToken)).Response;

        return await _filesClient.GetByteArrayAsync(url, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// An address of exactly <paramref name="length"/> characters under <paramref name="folder"/>, naming a PDF.
    /// </summary>
    private static string AddressOfLength(string folder, int length)
    {
        return folder + new string('a', length - folder.Length - ".pdf".Length) + ".pdf";
    }
}
